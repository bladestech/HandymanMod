using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace Handyman {
    // Moves a house between its own supply and the grid by really moving its wire, so meters, breakers
    // and batteries on each side see exactly what they would see with that wire plugged in or pulled out.
    static partial class Transfer {
        sealed class State {internal int load;internal float moved=-99,since=-1,cut=-99;internal bool told;}
        static readonly Dictionary<PowerItem,State> states=new Dictionary<PowerItem,State>();
        internal static Func<float> Clock=()=>Time.time;
        static float due;
        internal static void Reset(){states.Clear();due=0;}
        static State Of(PowerItem i){State s;if(!states.TryGetValue(i,out s))states.Add(i,s=new State());return s;}
        internal static bool Is(PowerItem i){return i!=null && HandymanMod.TransferBlock>0 && HandymanMod.Worn(i.BlockID)==HandymanMod.TransferBlock;}
        internal static PowerItem Node(TransferSwitch t){
            var i=PowerManager.Instance.GetPowerItemByWorldPos(new Vector3i(t.X,t.Y,t.Z));
            return Is(i)?i:null;
        }
        // A wall block joins the power system only when a wire first touches it. Until then only the block itself can say it is there.
        internal static bool Gone(Vector3i p,int type){
            var node=PowerManager.Instance.GetPowerItemByWorldPos(p);
            if(node!=null)return HandymanMod.Worn(node.BlockID)!=type;
            var w=GameManager.Instance.World;
            return w!=null && w.GetChunkFromWorldPos(p)!=null && HandymanMod.Worn(w.GetBlock(p).type)!=type;
        }
        // Gives a freshly hung switch its place in the power system, as the stock wire tool does for its own blocks.
        internal static bool Ready(Vector3i p){
            var w=GameManager.Instance.World;
            if(Is(PowerManager.Instance.GetPowerItemByWorldPos(p)))return true;
            var c=w==null?null:w.GetChunkFromWorldPos(p) as Chunk;
            if(c==null || HandymanMod.TransferBlock<=0 || HandymanMod.Worn(w.GetBlock(p).type)!=HandymanMod.TransferBlock)return false;
            var te=w.GetTileEntity(p) as TileEntityPowered;
            if(te==null){
                te=((BlockPowered)w.GetBlock(p).Block).CreateTileEntity(c);
                te.localChunkPos=World.toBlock(p);te.IsPlayerPlaced=true;te.InitializePowerData();c.AddTileEntity(te);
            }else te.InitializePowerData();
            return Is(PowerManager.Instance.GetPowerItemByWorldPos(p));
        }
        static PowerItem At(string key){return key==null?null:HandymanMod.MeterNode(key);}
        internal static int Load(PowerItem i){return Of(i).load;}
        // Seconds until the engine is up to speed, while a dead house waits for it.
        internal static bool Starting(PowerItem i){return Of(i).since>=0;}

        static PowerSource Root(PowerItem via){
            for(int depth=0;via!=null && depth<65535;depth++){if(via is PowerSource)return (PowerSource)via;via=via.Parent;}
            return null;
        }
        // The meter that bills this input, if there is one. The one nearest the supplier counts.
        internal static PowerItem Meter(PowerItem via){
            PowerItem found=null;
            for(int depth=0;via!=null && depth<65535;depth++){if(HandymanMod.Worn(via.BlockID)==HandymanMod.MeterBlock)found=via;via=via.Parent;}
            return found;
        }
        // Whether this input would carry power to the switch, whichever side is live.
        internal static bool Up(UtilityBook b,PowerItem via,PowerItem me){
            var root=Root(via);
            if(root==null || !root.IsOn)return false;
            var line=b.BreakerAt(HandymanMod.Key(via.Position),HandymanMod.Key(me.Position));
            if(line!=null && line.Open)return false;
            if(!(via is PowerSource) && (!via.IsPowered || !via.PowerChildren()))return false;
            var v=Supply(root);
            return v.Some;
        }
        static TransferView Supply(PowerSource root){
            var v=new TransferView{Charge=-1};
            if(root==null || !root.IsOn)return v;
            if(PlantPool.IsBoard(root)){
                var f=PlantPool.Read((PowerGenerator)root);
                if(f==null)return v;
                v.Sun=f.SunMax;v.Cell=f.CellMax;v.Engine=f.FuelMax;
                if(f.Size>0)v.Charge=f.Left/f.Size;
                return v;
            }
            var panel=root as PowerSolarPanel;
            var g=root as PowerGenerator;
            if(panel!=null){if(panel.HasLight)v.Sun=panel.MaxOutput;}
            else if(g!=null){if(g.CurrentFuel>0 || g.CurrentPower>0)v.Engine=g.MaxOutput;}
            else{
                double left=0,size=0;
                PlantPool.Cells(root,ref left,ref size);
                if(size>0){v.Charge=left/size;if(left>0)v.Cell=root.MaxOutput;}
            }
            return v;
        }
        // Energy on the home side in watt-updates, and what is moving in and out of it now.
        internal struct Reserves {
            internal double Stored,Full,Room,Fuel;internal int Draw,Charging,Sun,Others;
            // How long it carries the whole home side at this load. The sun helps first.
            internal double Lasts(double energy,int load){return energy/Math.Max(1,load+Others-Sun);}
            internal bool SunAlone(int load){return Sun>=load+Others;}
        }
        internal static Reserves Hold(TransferSwitch t,PowerItem me){
            var r=new Reserves();
            var home=At(t.Home);var root=home==null?null:Root(home);
            if(root==null)return r;
            r.Others=Math.Max(0,root.LastPowerUsed-(me.Parent==home?Load(me):0));
            if(PlantPool.IsBoard(root)){
                var f=PlantPool.Read((PowerGenerator)root);
                if(f==null)return r;
                r.Stored=f.Stored;r.Full=f.Left>0?f.Stored/f.Left*f.Size:0;r.Room=f.Room;r.Fuel=f.Joules;r.Draw=f.Cell;r.Charging=f.Charging;r.Sun=f.SunMax;
                return r;
            }
            var panel=root as PowerSolarPanel;var g=root as PowerGenerator;var bank=root as PowerBatteryBank;
            if(panel!=null)r.Sun=panel.HasLight?panel.MaxOutput:0;
            else if(g!=null)r.Fuel=g.CurrentFuel*(double)g.OutputPerFuel;
            else if(bank!=null){double left=0,size=0;PlantPool.Cells(bank,ref left,ref size);r.Stored=left*bank.OutputPerCharge;r.Full=size*bank.OutputPerCharge;r.Draw=bank.LastPowerUsed;}
            return r;
        }
        // Updates until the batteries pass this share of full, or below zero when they are not heading there.
        internal static double Until(Reserves r,double share){
            double gap=r.Stored-share*r.Full;
            if(gap>=0)return r.Draw>0?gap/r.Draw:-1;
            return r.Charging>0 && r.Full>r.Stored?r.Room*(-gap/(r.Full-r.Stored))/r.Charging:-1;
        }
        internal static TransferView Look(UtilityBook b,TransferSwitch t,PowerItem me){
            int load=Of(me).load;
            var home=At(t.Home);var grid=At(t.Grid);
            var v=new TransferView{Charge=-1};
            if(home!=null && Up(b,home,me)){
                var root=Root(home);
                v=Supply(root);
                v.Share(root.LastPowerUsed-(me.Parent==home?load:0));
            }
            v.Load=load;
            if(grid!=null && Up(b,grid,me)){
                var root=Root(grid);
                var s=Supply(root);
                v.GridUp=true;
                v.GridFree=Math.Max(0,s.Sun+s.Cell+s.Engine-root.LastPowerUsed+(me.Parent==grid?load:0));
            }
            return v;
        }
        internal static void Tick(){
            var b=HandymanMod.Book;
            if(b==null || b.Transfers.Count==0 || Time.realtimeSinceStartup<due)return;
            due=Time.realtimeSinceStartup+.5f;
            foreach(var t in b.Transfers.ToArray())Step(b,t);
        }
        internal static void Step(UtilityBook b,TransferSwitch t){
            var me=Node(t);
            if(me==null)return;
            Settle(t,me);
            Today(b,t);
            var s=Of(me);
            var v=Look(b,t,me);
            bool want=TransferMath.Want(t,v);
            string target=want?t.Grid:t.Home;
            if(target==null && t.Mode!=0 && want!=t.OnGrid && me.Parent!=null){
                // Held on a side without a wire: let go of the other one, so a player who says HOME stops buying.
                Hook(me,null);t.OnGrid=want;s.moved=Clock();s.since=-1;HandymanMod.Changed=true;
                return;
            }
            if(target==null || want==t.OnGrid && me.Parent!=null){s.since=-1;if(v.GridUp)s.told=false;return;}
            float now=Clock();
            if(s.since<0)s.since=now;
            if(me.Parent!=null){
                float wait=TransferMath.Wait(t,v,want,now-s.moved);
                // A planned move counts from the last move, an engine from the moment it was called for.
                if(wait>0 && (wait!=TransferMath.Start || now-s.since<wait))return;
            }
            bool failed=t.Mode==0 && !want && t.OnGrid && !v.GridUp;
            Move(t,want);
            s.moved=now;s.since=-1;
            if(failed && !s.told){s.told=true;b.Notify(t.Owner,"The grid is down. Your home switched to its own power.");}
        }
        // Wires can also go away on their own: a block is destroyed, or a storm takes the line.
        static void Settle(TransferSwitch t,PowerItem me){
            string was=t.Home+"/"+t.Grid;
            if(t.Home!=null && At(t.Home)==null)t.Home=null;
            if(t.Grid!=null && At(t.Grid)==null)t.Grid=null;
            string now=me.Parent==null?null:HandymanMod.Key(me.Parent.Position);
            if(now!=t.Live){
                if(now==null){if(t.OnGrid)t.Grid=null;else t.Home=null;}
                else if(now==t.Parked)t.OnGrid=!t.OnGrid;
                else if(t.OnGrid)t.Grid=now;else t.Home=now;
            }
            if(was!=t.Home+"/"+t.Grid)HandymanMod.Changed=true;
        }
        static void Move(TransferSwitch t,bool grid){
            var me=Node(t);
            var to=At(grid?t.Grid:t.Home);
            if(me==null || to==null)return;
            Hook(me,to);
            t.OnGrid=grid;
            HandymanMod.Changed=true;
            Audio.Manager.BroadcastPlay(me.Position.ToVector3()+Vector3.one*.5f,"hm_transfer",0);
        }
        static void Hook(PowerItem me,PowerItem to){
            var from=me.Parent;
            // The game never tells the old supply that its load is gone. Without this it would keep billing it.
            if(from!=null)from.SendHasLocalChangesToRoot();
            if(to==null)me.RemoveSelfFromParent();else PowerManager.Instance.SetParent(me,to);
            foreach(var i in new[]{from,to,me}){
                var tile=i==null?null:i.TileEntity;
                if(tile==null)continue;
                tile.CreateWireDataFromPowerItem();tile.SendWireData();tile.RemoveWires();tile.DrawWires();tile.SetModified();
            }
            PlantPool.Invalidate();
        }
        // Whose power this is, going up from where the wire starts. The first owner or paying customer on the way decides.
        // A meter without a customer is open to anyone, because that is where people sign up.
        static void Permit(UtilityBook b,PowerItem via,string actor){
            var w=GameManager.Instance.World;
            var id=PlatformUserIdentifierAbs.FromCombinedString(actor,false);
            var all=GameManager.Instance.GetPersistentPlayerList();
            var data=all==null || id==null?null:all.GetPlayerData(id);
            // The game's own rule for its wire tool, checked again here because a client only asks.
            if(data!=null && !Crew.Admin(actor) && !w.CanPlaceBlockAt(via.Position,data,false))throw new InvalidOperationException("That stands on somebody else's land claim.");
            int depth=0;
            for(var i=via;i!=null && depth++<65535;i=i.Parent){
                var p=i.Position;string key=HandymanMod.Key(p),owner;
                if(HandymanMod.Worn(i.BlockID)==HandymanMod.MeterBlock){
                    var c=b.OpenAt(key);
                    if(c==null || c.Status!=ServiceAgreementStatus.Accepted || Breakers.Friend(c.CustomerId,actor) || Breakers.Friend(c.OwnerId,actor))return;
                    throw new InvalidOperationException("Somebody else pays for that line.");
                }
                var tile=i.TileEntity as TileEntityPowerSource;var other=b.TransferAt(key);
                owner=other!=null?other.Owner:tile!=null?PlantOperations.OwnerOf(tile):b.MachineOwner(p.x,p.y,p.z);
                if(owner==null)continue;
                if(Breakers.Friend(owner,actor))return;
                throw new InvalidOperationException("That power belongs to someone else. Wire from a service meter instead.");
            }
        }
        // A wire pulled to the switch. Returns what to tell the player.
        internal static string Connect(UtilityBook b,Vector3i pos,Vector3i from,string actor){
            var me=PowerManager.Instance.GetPowerItemByWorldPos(pos);
            var via=PowerManager.Instance.GetPowerItemByWorldPos(from);
            if(!Is(me) || via==null)throw new InvalidOperationException("Nothing to connect here.");
            var t=Mine(b,pos,actor);
            if(Vector3.Distance(pos.ToVector3(),from.ToVector3())>110)throw new InvalidOperationException("That wire is too long.");
            for(var i=via;i!=null;i=i.Parent)if(i==me)throw new InvalidOperationException("That is fed by this switch, so it cannot feed it.");
            Permit(b,via,actor);
            var source=via as PowerSource;
            if(source!=null && !PlantPool.IsBoard(source) && b.Units.Any(u=>u.At(from.x,from.y,from.z)))throw new InvalidOperationException("That machine belongs to a plant. Run the wire from its switchboard.");
            if(via.Children.Count>=9 && me.Parent!=via)throw new InvalidOperationException("That already has nine wires.");
            Settle(t,me);
            string key=HandymanMod.Key(from);
            if(t.Grid==key)return "Connected to GRID."; // The tool may ask twice for one click.
            if(t.Home==key)return "Connected to HOME.";
            bool grid=b.FitWire(t,key,Meter(via)!=null);
            // Replacing the live wire moves it straight away. Otherwise the switch decides.
            if(grid==t.OnGrid || me.Parent==null && (t.Mode==0 || grid==(t.Mode==2))){Hook(me,via);t.OnGrid=grid;Of(me).moved=Clock();}
            due=0;HandymanMod.Changed=true;
            return grid?"Connected to GRID."+(t.Home==null?" Now wire your own supply to it.":""):"Connected to HOME."+(t.Grid==null?" Now wire the grid to it.":"");
        }
        // The grid wire comes off first, then the home wire.
        internal static string Cut(UtilityBook b,Vector3i pos,string actor){
            var me=PowerManager.Instance.GetPowerItemByWorldPos(pos);
            var t=Mine(b,pos,actor);
            Settle(t,me);
            // The stock tool fires again while the button is held. One press takes one wire, however long it lasts.
            float since=Time.realtimeSinceStartup-Of(me).cut;Of(me).cut=Time.realtimeSinceStartup;
            if(since<1.5f)return t.Home!=null?"Grid wire removed. Press again to remove the home wire.":"No wires left.";
            if(t.Home==null && t.Grid==null)return "Nothing is wired to its inputs.";
            bool grid=t.Grid!=null,live=grid==t.OnGrid;
            if(grid)t.Grid=null;else t.Home=null;
            if(live)Hook(me,null);
            due=0;HandymanMod.Changed=true;
            return grid?"Grid wire removed.":"Home wire removed.";
        }
        internal static void Swap(UtilityBook b,TransferSwitch t){
            string h=t.Home;t.Home=t.Grid;t.Grid=h;t.OnGrid=!t.OnGrid;due=0;
        }
        internal static TransferSwitch Mine(UtilityBook b,Vector3i pos,string actor){
            var t=b.TransferAt(HandymanMod.Key(pos));
            if(t==null || !Breakers.Friend(t.Owner,actor))throw new InvalidOperationException("Only the owner can do that.");
            return t;
        }
        internal static ServiceAgreement Deal(UtilityBook b,TransferSwitch t){
            var m=Meter(At(t.Grid));
            var c=m==null?null:b.OpenAt(HandymanMod.Key(m.Position));
            return c!=null && c.Status==ServiceAgreementStatus.Accepted?c:null;
        }
        internal static long Today(UtilityBook b,TransferSwitch t){
            var w=GameManager.Instance.World;
            return b.SpentToday(t,w==null?0:GameUtils.WorldTimeToDays(w.worldTime),Deal(b,t));
        }
        // Forget switches that are gone.
        internal static bool Prune(UtilityBook b){
            foreach(var p in states.Keys.Where(p=>PowerManager.Instance.GetPowerItemByWorldPos(p.Position)!=p).ToArray())states.Remove(p);
            bool any=false;
            foreach(var t in b.Transfers.Where(t=>Gone(new Vector3i(t.X,t.Y,t.Z),HandymanMod.TransferBlock)).ToArray())any|=b.RemoveTransfer(t.X,t.Y,t.Z);
            return any;
        }

        [HarmonyPatch(typeof(PowerItem),"HandlePowerReceived")]
        static class Through {
            static void Prefix(ushort __0,out int __state){__state=__0;}
            static void Postfix(PowerItem __instance,ushort __0,int __state){
                if(!Is(__instance) || __state==0)return;
                int used=__state-__0;
                // With nothing left over the house may have wanted more, so ask for at least a little more.
                Of(__instance).load=__0==0?used+1:used;
            }
        }
    }
}
