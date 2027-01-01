using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace Handyman {
    // A switchboard feeds its lines from every unwired source registered to the same plant.
    // Vanilla circuits allow one parent, so sources are joined by registration and distance.
    public static class PlantPool {
        public const int Range=40;
        const int Limit=60000; // Vanilla watts are unsigned 16-bit.
        sealed class Member {
            internal PlantUnit unit;
            internal PowerSource node;
            internal int capacity;
        }
        sealed class Site {
            internal PowerGenerator board;
            internal List<Member> members=new List<Member>();
            internal int budget;
            internal bool shed;
        }
        static Dictionary<PowerSource,Site> boards=new Dictionary<PowerSource,Site>();
        static Dictionary<PowerSource,Site> owned=new Dictionary<PowerSource,Site>();
        static float due;

        internal static void Reset(){boards.Clear();owned.Clear();due=0;}
        internal static void Invalidate(){due=0;}
        internal static bool IsBoard(PowerItem s){return s!=null && HandymanMod.Worn(s.BlockID)==HandymanMod.SwitchBlock && s is PowerGenerator;}
        // A source with its own wires keeps working exactly as vanilla.
        static bool Free(PowerSource s){return s.Parent==null && s.Children.Count==0;}
        internal static bool Owns(PowerSource s){return owned.ContainsKey(s) && Free(s);}
        internal static bool InRange(PowerItem a,PowerItem b){
            return Vector3.Distance(a.Position.ToVector3(),b.Position.ToVector3())<=Range;
        }

        static void Rebuild(){
            var book=HandymanMod.Book;
            if(book==null || Time.realtimeSinceStartup<due)return; // Keep the last layout if accounting is suspended.
            due=Time.realtimeSinceStartup+1;
            var newBoards=new Dictionary<PowerSource,Site>();
            var newOwned=new Dictionary<PowerSource,Site>();
            foreach(var unit in book.Units){
                var board=PlantOperations.Resolve(unit) as PowerGenerator;
                if(!IsBoard(board))continue;
                Site site;
                if(!boards.TryGetValue(board,out site)){site=new Site{board=board};board.hasChangesLocal=true;}
                var old=site.members;
                site.members=new List<Member>();
                foreach(var u in book.Plant(unit.Owner,unit.Name)){
                    var node=PlantOperations.Resolve(u);
                    if(node==null || IsBoard(node) || newOwned.ContainsKey(node) || !InRange(board,node))continue;
                    if(!(node is PowerGenerator || node is PowerSolarPanel || node is PowerBatteryBank))continue;
                    site.members.Add(old.Find(m=>m.node==node && m.unit==u)??new Member{unit=u,node=node});
                    newOwned.Add(node,site);
                }
                newBoards.Add(board,site);
            }
            foreach(var s in owned.Keys)if(!newOwned.ContainsKey(s)){s.LastPowerUsed=0;s.hasChangesLocal=true;}
            foreach(var s in newOwned.Keys)if(!owned.ContainsKey(s) && Free(s))s.LastPowerUsed=0;
            boards=newBoards;owned=newOwned;
        }

        static int Capacity(PowerSource s){
            var panel=s as PowerSolarPanel;
            if(panel!=null){
                if(!panel.IsOn)return 0;
                if(Time.time>panel.lightUpdateTime){panel.lightUpdateTime=Time.time+2;panel.CheckLightLevel();}
                return panel.HasLight?panel.MaxOutput:0;
            }
            if(!s.IsOn)return 0;
            if(s.CurrentPower<s.MaxPower)s.TickPowerGeneration();
            else s.CurrentPower=s.MaxPower;
            if(s.ShouldAutoTurnOff()){s.CurrentPower=0;s.IsOn=false;return 0;}
            return Math.Min(s.MaxOutput,s.CurrentPower);
        }
        // Runs before the update is measured, because a change in supply must force a fresh
        // traversal and the meter needs to know that in advance.
        internal static void Prepare(PowerGenerator board){
            Rebuild();
            board.CurrentFuel=1; // The stock panel refuses to switch on an empty generator.
            Site site;
            if(!boards.TryGetValue(board,out site)){
                if(board.LastPowerUsed>0 || board.MaxOutput>0)board.hasChangesLocal=true;
                board.MaxOutput=board.CurrentPower=0;
                return;
            }
            int before=site.budget;
            long sum=0;
            foreach(var m in site.members){
                m.capacity=board.IsOn && Free(m.node)?Capacity(m.node):0;
                sum+=m.capacity;
            }
            site.budget=(int)Math.Min(sum,Limit);
            site.shed=site.budget<board.LastPowerUsed;
            // Unchanged supply reuses vanilla's cached demand. So does extra supply nobody was short of.
            if(site.shed || (site.budget>before && board.LastPowerUsed>=before))board.hasChangesLocal=true;
            board.MaxOutput=board.CurrentPower=(ushort)site.budget;
        }
        static readonly HashSet<PowerItem> reached=new HashSet<PowerItem>();
        static bool walking;
        internal static void Reached(PowerItem i){if(walking)reached.Add(i);}
        static void Darken(PowerItem top){
            var todo=new Stack<PowerItem>();todo.Push(top);
            while(todo.Count>0){
                var i=todo.Pop();
                if(i is PowerSource)continue; // A battery further down the line runs its own side.
                if(!reached.Contains(i)){if(i.IsPowered || i.Children.Any(c=>c.IsPowered))i.HandleDisconnect();else foreach(var c in i.Children)todo.Push(c);continue;}
                foreach(var c in i.Children)todo.Push(c);
            }
        }
        static void Send(PowerGenerator board){
            Site site;
            boards.TryGetValue(board,out site);
            if(board.IsOn && board.hasChangesLocal){
                // Vanilla stops walking a line at zero power, which leaves lights beyond it lit.
                if(site==null || site.shed)foreach(var child in board.Children)child.HandleDisconnect();
                board.LastPowerUsed=0;
                reached.Clear();walking=true;
                ushort left=(ushort)(site==null?0:site.budget);
                try{
                    foreach(var child in board.Children){
                        ushort had=left;
                        Breakers.Feed(child,ref left);
                        board.LastPowerUsed+=(ushort)(had-left);
                    }
                }finally{walking=false;}
                // Demand can also outgrow a steady supply. Whatever the walk did not get to goes dark.
                if(left==0)foreach(var child in board.Children)Darken(child);
                reached.Clear();
            }
            if(site!=null)Settle(site,board.IsOn?board.LastPowerUsed:0);
        }
        // Free sunlight first, then stored energy, then fuel.
        static void Settle(Site site,int demand){
            // A machine with its own wires runs alone, and its reading is not the plant's to touch.
            var free=site.members.Where(m=>Free(m.node)).ToArray();
            var solar=free.Where(m=>m.node is PowerSolarPanel).ToArray();
            var cells=free.Where(m=>m.node is PowerBatteryBank).ToArray();
            var engines=free.Where(m=>m.node is PowerGenerator).ToArray();
            int spare=solar.Sum(m=>m.capacity)-demand;
            demand=Draw(solar,demand);
            demand=Draw(cells,demand);
            Draw(engines,demand);
            if(spare<=0)return;
            int charged=0;
            foreach(var m in cells)if(m.node.LastPowerUsed==0)charged+=Charge(m,spare-charged);
            if(charged==0)return;
            var extra=PoolMath.Share(solar.Select(m=>m.capacity-m.node.LastPowerUsed).ToArray(),charged);
            for(int i=0;i<solar.Length;i++)solar[i].node.LastPowerUsed+=(ushort)extra[i];
        }
        static int Draw(Member[] group,int demand){
            var share=PoolMath.Share(group.Select(m=>m.capacity).ToArray(),demand);
            for(int i=0;i<group.Length;i++){
                var s=group[i].node;
                if(!Free(s))continue;
                s.LastPowerUsed=(ushort)share[i];
                if(!(s is PowerSolarPanel))s.CurrentPower-=(ushort)share[i];
                demand-=share[i];
            }
            return demand;
        }
        static int Charge(Member m,int spare){
            var bank=(PowerBatteryBank)m.node;
            if(spare<=0 || !bank.IsOn || !Free(bank) || bank.OutputPerCharge==0)return 0;
            var worn=bank.Stacks.Where(s=>!s.IsEmpty() && s.itemValue.UseTimes>=1).ToArray();
            int room=worn.Sum(s=>(int)s.itemValue.UseTimes);
            if(room==0)return 0;
            int take=Math.Min(spare,bank.MaxOutput);
            int steps=PoolMath.Steps(ref m.unit.Charge,take,PoolMath.ChargeCost(bank.OutputPerCharge),room);
            foreach(var s in worn){
                int n=Math.Min(steps,(int)s.itemValue.UseTimes);
                s.itemValue.UseTimes-=n;
                steps-=n;
                if(steps==0)break;
            }
            HandymanMod.Changed=true;
            return take;
        }

        public static int Budget(PowerGenerator board){
            Site site;
            return boards.TryGetValue(board,out site)?site.budget:0;
        }
        // Everything the panel, the needles and chat need to know about one plant.
        internal sealed class Flow {
            internal int Budget,Used,Sun,SunMax,SunCount,Cell,CellMax,CellCount,Fuel,FuelMax,FuelCount;
            internal double Left,Size,Tank,TankMax,Joules; // Joules counts watt-updates still in the tanks.
            internal double Stored; // Watt-updates the batteries can still return.
            internal double Room;   // Watt-updates of spare power that would fill them.
            internal int Charging {get{return Math.Max(0,Sun+Cell+Fuel-Used);}}
            internal bool Shed;
        }
        internal static void Cells(PowerSource bank,ref double left,ref double size){
            foreach(var s in bank.Stacks){
                if(s.IsEmpty())continue;
                size+=s.itemValue.MaxUseTimes;
                left+=Math.Max(0,s.itemValue.MaxUseTimes-s.itemValue.UseTimes);
            }
        }
        internal static Flow Read(PowerGenerator board){
            Site site;
            if(!boards.TryGetValue(board,out site))return null;
            var f=new Flow{Budget=site.budget,Used=board.LastPowerUsed,Shed=site.shed};
            foreach(var m in site.members){
                var n=m.node;
                if(!Free(n))continue;
                if(n is PowerSolarPanel){f.Sun+=n.LastPowerUsed;f.SunMax+=m.capacity;f.SunCount++;}
                else if(n is PowerGenerator){
                    var g=(PowerGenerator)n;
                    f.Fuel+=n.LastPowerUsed;f.FuelMax+=m.capacity;f.FuelCount++;f.Tank+=g.CurrentFuel;f.TankMax+=g.MaxFuel;f.Joules+=g.CurrentFuel*(double)g.OutputPerFuel;
                }else{
                    double left=0;
                    Cells(n,ref left,ref f.Size);
                    f.Left+=left;f.Stored+=left*((PowerBatteryBank)n).OutputPerCharge;
                    f.Room+=n.Stacks.Where(s=>!s.IsEmpty()).Sum(s=>(double)s.itemValue.UseTimes)*PoolMath.ChargeCost(((PowerBatteryBank)n).OutputPerCharge);
                    f.Cell+=n.LastPowerUsed;f.CellMax+=m.capacity;f.CellCount++;
                }
            }
            return f;
        }
        public static string Describe(PowerGenerator board){
            var f=Read(board);
            if(f==null)return "starting";
            return (board.IsOn?"":"switched off | ")+board.LastPowerUsed+" of "+f.Budget+" W | solar "+f.Sun+", battery "+f.Cell+", generators "+f.Fuel+
                " W"+(f.Size>0?" | batteries "+(int)(100*f.Left/f.Size)+"%":"");
        }

        [HarmonyPatch]
        static class Supply {
            [HarmonyTargetMethods]
            static IEnumerable<System.Reflection.MethodBase> Methods(){
                foreach(var t in new[]{typeof(PowerSource),typeof(PowerSolarPanel),typeof(PowerBatteryBank)})
                    yield return AccessTools.DeclaredMethod(t,"HandleSendPower");
            }
            static bool Prefix(PowerSource __instance){
                if(IsBoard(__instance)){Send((PowerGenerator)__instance);return false;}
                return !Owns(__instance);
            }
        }
    }
}
