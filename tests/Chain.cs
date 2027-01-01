using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Handyman;
using UnityEngine;

// Huge branching networks behind one switchboard, changed at random and checked against an independent calculation.
public class Lab : IModApi {
    World w;string marker;float next;
    UtilityBook book;PowerGenerator board;
    readonly List<PowerGenerator> engines=new List<PowerGenerator>();
    readonly List<PowerItem> nodes=new List<PowerItem>();
    readonly System.Random r=new System.Random(71);
    const string Owner="Local_ChainOwner";
    static readonly Vector3i At=new Vector3i(1700,60,1800);
    int made;
    static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);Debug.Log("[lab] ok "+msg);}
    public void InitMod(Mod m){
        if(GamePrefs.GetString(EnumGamePrefs.GameName)!="HandymanAlphaLab")return;
        marker=Path.Combine(m.Path,"built");
        ModEvents.GameStartDone.RegisterHandler(Start);
        ModEvents.GameUpdate.RegisterHandler(Update);
    }
    void Start(ref ModEvents.SGameStartDoneData data){w=GameManager.Instance.World;next=Time.realtimeSinceStartup+3;}
    static int Id(string name){return Block.GetBlockValue(name).type;}
    PowerItem Make(PowerItem.PowerItemTypes kind,string block,Vector3i at,PowerItem parent){
        var n=PowerItem.CreateItem(kind);
        n.BlockID=(ushort)Id(block);n.Position=at;n.SetValuesFromBlock();
        PowerManager.Instance.AddPowerNode(n,parent);
        return n;
    }
    PowerItem Device(PowerItem parent){
        int k=r.Next(24);
        var at=new Vector3i(3000+made%200,10+made/40000,3000+made/200%200);made++;
        PowerItem n;
        if(k<10)n=Make(PowerItem.PowerItemTypes.ElectricWireRelay,"electricwirerelay",at,parent);
        else if(k<17){n=Make(PowerItem.PowerItemTypes.Consumer,"industrialLight01_player",at,parent);if(k==16)n.RequiredPower=(ushort)r.Next(0,900);}
        else if(k==17){n=Make(PowerItem.PowerItemTypes.ElectricWireRelay,"hmServiceMeter",at,parent);book.Placed(HandymanMod.Key(at),Owner);}
        else if(k<20)n=Make(PowerItem.PowerItemTypes.ElectricWireRelay,"hmBreakerPanel",at,parent);
        else{n=Switch(at,parent);((PowerTrigger)n).IsTriggered=r.Next(3)>0;}
        nodes.Add(n);
        return n;
    }
    PowerItem Switch(Vector3i at,PowerItem parent){
        var n=(PowerTrigger)Make(PowerItem.PowerItemTypes.Trigger,"switch",at,parent);
        n.TriggerType=PowerTrigger.TriggerTypes.Switch;
        return n;
    }
    // --- The same rules, worked out separately ---------------------------------------------------------
    readonly Dictionary<PowerItem,bool> want=new Dictionary<PowerItem,bool>();
    void Dark(PowerItem n){want[n]=false;foreach(var c in n.Children)Dark(c);}
    bool Panel(PowerItem n){return n==board || n.BlockID==Id("hmBreakerPanel");}
    int Walk(PowerItem n,int left){
        var b=Panel(n.Parent)?book.BreakerAt(HandymanMod.Key(n.Parent.Position),HandymanMod.Key(n.Position)):null;
        if(left==0 || b!=null && (b.Off || b.Tripped) || n.BlockID==Id("hmServiceMeter") && book.Closed(HandymanMod.Key(n.Position))){Dark(n);return 0;}
        if(left<n.RequiredPower){Dark(n);return left;}
        want[n]=true;
        int used=n.RequiredPower;
        // A switch that is off holds everything behind it back.
        var t=n as PowerTrigger;
        foreach(var c in n.Children)if(t!=null && !t.IsTriggered)Dark(c);else used+=Walk(c,left-used);
        return used;
    }
    int Budget(){return board.IsOn?Math.Min(60000,engines.Where(e=>e.IsOn).Sum(e=>(int)e.MaxOutput)):0;}
    void Tick(){
        foreach(var e in engines)e.CurrentFuel=5000;
        foreach(var s in new PowerSource[]{board}.Concat(engines))s.Update();
        foreach(var t in PowerManager.Instance.PowerTriggers.ToArray())t.CachedUpdateCall();
    }
    void Same(string what){
        want.Clear();
        int used=0,budget=Budget();
        foreach(var c in board.Children)used+=Walk(c,budget-used);
        if(board.LastPowerUsed!=used)throw new Exception(what+": reads "+board.LastPowerUsed+" W, should be "+used+" of "+budget+" W with "+want.Count+" devices");
        // A device nobody asks for power stays as it was, so only devices that need some count.
        var odd=want.FirstOrDefault(p=>p.Key.RequiredPower>0 && p.Key.IsPowered!=p.Value);
        if(odd.Key!=null)throw new Exception(what+": "+HandymanMod.Key(odd.Key.Position)+" ("+Block.list[odd.Key.BlockID].GetBlockName()+", "+odd.Key.RequiredPower+" W) powered "+odd.Key.IsPowered+", should be "+odd.Value+" | used "+used+" of "+budget);
        int made=engines.Sum(e=>(int)e.LastPowerUsed);
        if(made!=used)throw new Exception(what+": sources give "+made+" W for "+used+" W");
    }
    bool Under(PowerItem n,PowerItem top){for(;n!=null;n=n.Parent)if(n==top)return true;return false;}
    string Shake(){
        var n=nodes[r.Next(nodes.Count)];
        string key=HandymanMod.Key(n.Position);
        switch(r.Next(10)){
            case 9:{var t=n as PowerTrigger;if(t!=null)t.IsTriggered=!t.IsTriggered;return "pressed a switch";}
            case 0:case 1:{
                // A branch put together on the ground first, then wired in.
                var top=Device(null);var at=top;
                for(int i=r.Next(1,60);i>0;i--){var d=Device(at);if(r.Next(4)>0 || at.Children.Count>=9)at=d;}
                var to=nodes.Where(x=>x.Children.Count<9 && !Under(x,top) && Under(x,board)).OrderBy(x=>r.Next()).FirstOrDefault()??(PowerItem)board;
                if(to.Children.Count<9)PowerManager.Instance.SetParent(top,to);
                return "added a branch";}
            case 2:if(n.Parent!=null)PowerManager.Instance.RemoveParent(n);return "cut a wire";
            case 3:{
                // Whatever lies loose goes back on.
                var to=nodes[r.Next(nodes.Count)];
                if(n.Parent==null && !Under(to,n) && to.Children.Count<9)PowerManager.Instance.SetParent(n,to);
                return "rewired";}
            case 4:if(n.BlockID==Id("industrialLight01_player")){n.RequiredPower=(ushort)r.Next(0,900);n.SendHasLocalChangesToRoot();}return "changed a load";
            case 5:{var e=engines[r.Next(engines.Count)];e.IsOn=!e.IsOn;return "switched an engine";}
            case 6:if(n.Parent!=null && Panel(n.Parent)){string p=HandymanMod.Key(n.Parent.Position);var b=book.BreakerAt(p,key);book.SwitchLine(p,key,b!=null && b.Open0());n.Parent.SendHasLocalChangesToRoot();}return "flipped a breaker";
            case 7:if(n.Parent!=null && Panel(n.Parent)){book.LimitLine(HandymanMod.Key(n.Parent.Position),key,BreakerMath.Ratings[r.Next(9)]);}return "set a limit";
            default:if(n.BlockID==Id("hmServiceMeter")){book.SwitchMeter(Owner,key,book.Closed(key));foreach(var f in Flips())f.SendHasLocalChangesToRoot();}return "switched a meter";
        }
    }
    IEnumerable<PowerItem> Flips(){return book.TakeFlipped().Select(k=>nodes.First(n=>HandymanMod.Key(n.Position)==k)).ToArray();}
    void Update(ref ModEvents.SGameUpdateData data){
        if(w==null || Time.realtimeSinceStartup<next)return;
        try{
            book=(UtilityBook)typeof(HandymanMod).GetField("Book",BindingFlags.NonPublic|BindingFlags.Static).GetValue(null);
            if(!File.Exists(marker)){House();First();File.WriteAllText(marker,"built");}else Second();
            Debug.Log("[lab] PASS");
        }catch(Exception e){Debug.Log("[lab] FAIL "+e);}
        w=null;Application.Quit();
    }
    // The layout a player saw reading 1 W: three kinds of source, a meter, a breaker panel with a heat pump on one
    // breaker and a switch feeding another switch with many devices on the other.
    void House(){
        var at=new Vector3i(1500,60,1500);Func<int,int,Vector3i> by=(x,z)=>at+new Vector3i(x,0,z);
        book.Found("Local_HouseOwner","HousePower");
        var hub=(PowerGenerator)Make(PowerItem.PowerItemTypes.Generator,"hmSwitchboard",at,null);
        var gen=(PowerGenerator)Make(PowerItem.PowerItemTypes.Generator,"hmIndustrialGenerator",by(5,0),null);
        var sun=new[]{0,1,2}.Select(i=>(PowerSolarPanel)Make(PowerItem.PowerItemTypes.SolarPanel,"hmGridSolar",by(i*5,8),null)).ToArray();
        var bank=new[]{0,1}.Select(i=>(PowerBatteryBank)Make(PowerItem.PowerItemTypes.BatteryBank,"hmGridBattery",by(i*3,-6),null)).ToArray();
        var all=new PowerSource[]{hub,gen}.Concat(sun).Concat(bank).ToArray();
        foreach(var s in all)book.RegisterUnit("Local_HouseOwner","House",s.Position.x,s.Position.y,s.Position.z);
        Action<PowerSource,string> fill=(s,item)=>s.SetSlots(Enumerable.Range(0,s.Stacks.Length).Select(i=>new ItemStack(new ItemValue(ItemClass.GetItem(item).type,6,6),1)).ToArray());
        fill(gen,"smallEngine");foreach(var s in sun)fill(s,"solarCell");foreach(var s in bank)fill(s,"hmGridCell");
        gen.CurrentFuel=5000;foreach(var s in all)s.IsOn=true;
        Action<bool> light=on=>{foreach(var s in sun){s.lightUpdateTime=Time.time+100000;s.HasLight=on;}};
        foreach(bool meterFirst in new[]{true,false}){
            int y=meterFirst?0:20;
            Func<int,int,Vector3i> up=(x,z)=>by(x,z)+new Vector3i(0,y,20);
            var meter=PowerItem.PowerItemTypes.ElectricWireRelay;
            var first=Make(meter,meterFirst?"hmServiceMeter":"hmBreakerPanel",up(0,0),hub);
            var second=Make(meter,meterFirst?"hmBreakerPanel":"hmServiceMeter",up(1,0),first);
            var panel=meterFirst?second:first;
            book.Placed(HandymanMod.Key((meterFirst?first:second).Position),"Local_HouseOwner");
            var pump=Make(PowerItem.PowerItemTypes.Consumer,"hmHeatPump",up(2,0),panel);
            var one=(PowerTrigger)Switch(up(3,0),meterFirst?panel:second);var two=(PowerTrigger)Switch(up(4,0),one);
            PowerItem last=two;var many=new List<PowerItem>();
            for(int i=0;i<120;i++){
                if(i%8==0)last=Make(meter,"electricwirerelay",up(i,4),last);
                var l=Make(PowerItem.PowerItemTypes.Consumer,"industrialLight01_player",up(i,5),last);l.RequiredPower=(ushort)(5+i%40);many.Add(l);
            }
            string wall=HandymanMod.Key(panel.Position);
            int worst=int.MaxValue;
            for(int i=0;i<20000;i++){
                if(i%7==0){pump.RequiredPower=(ushort)new[]{5,400,1100,2400,3500}[r.Next(5)];pump.SendHasLocalChangesToRoot();}
                if(i%11==0)light(r.Next(2)==0);
                if(i%13==0)one.IsTriggered=r.Next(3)>0;
                if(i%17==0)two.IsTriggered=r.Next(3)>0;
                if(i%97==0){int k=r.Next(4);gen.CurrentFuel=(ushort)new[]{0,1,3,5000}[k];if(k>0)gen.IsOn=true;foreach(var s in bank){s.IsOn=true;foreach(var c in s.Stacks)c.itemValue.UseTimes=r.Next(3)==0?c.itemValue.MaxUseTimes-r.Next(3):r.Next(500);}}
                if(i%53==0){var c=panel.Children[r.Next(panel.Children.Count)];book.LimitLine(wall,HandymanMod.Key(c.Position),BreakerMath.Ratings[r.Next(9)]);}
                if(i%211==0)foreach(var c in panel.Children)book.SwitchLine(wall,HandymanMod.Key(c.Position),true);
                if(i%211==0)panel.SendHasLocalChangesToRoot();
                PlantPool.Invalidate();
                foreach(var s in all)s.Update();
                one.CachedUpdateCall();two.CachedUpdateCall();
                // Changes made during this update are due in the next one.
                if(hub.hasChangesLocal || i%7==0 || i%11==0)continue;
                want.Clear();
                int budget=PlantPool.Budget(hub),used=Side(first,budget,panel,wall);
                string state="house step "+i+(meterFirst?" meter first":" panel first")+": pump "+pump.RequiredPower+" W, switches "+one.IsTriggered+"/"+two.IsTriggered;
                if(hub.LastPowerUsed!=used)throw new Exception(state+", reads "+hub.LastPowerUsed+" W, should be "+used+" of "+budget);
                var odd=want.FirstOrDefault(p=>p.Key.RequiredPower>0 && p.Key.IsPowered!=p.Value);
                if(odd.Key!=null)throw new Exception(state+", "+Block.list[odd.Key.BlockID].GetBlockName()+" at "+HandymanMod.Key(odd.Key.Position)+" powered "+odd.Key.IsPowered+", used "+used+" of "+budget);
                if(used==1 && worst>1){worst=1;
                    var tell=Breakers.Halts(first);
                    if(Breakers.Why(tell)==null)throw new Exception(state+", reads 1 W and nothing says why");
                    Debug.Log("[lab] 1 W is explained: "+Breakers.Why(tell));Debug.Log("[lab] 1 W once: "+state+", budget "+budget+", breakers "+String.Join(" ",panel.Children.Select(c=>{var k=book.BreakerAt(wall,HandymanMod.Key(c.Position));return k==null?"closed":k.Tripped?"tripped":k.Off?"off":"closed";}).ToArray()));}
            }
            Check(true,"the house layout reads right for 20,000 updates, "+(meterFirst?"meter":"panel")+" first");
            PowerManager.Instance.RemoveParent(first);
        }
        foreach(var s in all)s.IsOn=false;
    }
    int Side(PowerItem n,int left,PowerItem panel,string wall){
        var b=n.Parent==panel?book.BreakerAt(wall,HandymanMod.Key(n.Position)):null;
        if(left==0 || b!=null && b.Open0()){Dark(n);return 0;}
        if(left<n.RequiredPower){Dark(n);return left;}
        want[n]=true;
        int used=n.RequiredPower;var t=n as PowerTrigger;
        foreach(var c in n.Children)if(t!=null && !t.IsTriggered)Dark(c);else used+=Side(c,left-used,panel,wall);
        return used;
    }
    void Settle(){PlantPool.Invalidate();for(int i=0;i<3;i++)Tick();}
    void First(){
        book.Found(Owner,"ChainPower");
        board=(PowerGenerator)Make(PowerItem.PowerItemTypes.Generator,"hmSwitchboard",At,null);
        book.RegisterUnit(Owner,"Chain",At.x,At.y,At.z);
        for(int i=0;i<20;i++){
            var p=At+new Vector3i(i%5-2,0,5+i/5*3);
            var e=(PowerGenerator)Make(PowerItem.PowerItemTypes.Generator,"hmIndustrialGenerator",p,null);
            e.MaxOutput=3000;e.CurrentFuel=5000;e.IsOn=true;engines.Add(e);
            book.RegisterUnit(Owner,"Chain",p.x,p.y,p.z);
        }
        board.IsOn=true;
        // One line, one thousand relays long, with a light on each.
        PowerItem at=board;
        for(int i=0;i<1000;i++){
            var n=Make(PowerItem.PowerItemTypes.ElectricWireRelay,"electricwirerelay",new Vector3i(4000+i%200,20,4000+i/200),at);nodes.Add(n);
            var l=Make(PowerItem.PowerItemTypes.Consumer,"industrialLight01_player",new Vector3i(4000+i%200,21,4000+i/200),n);l.RequiredPower=20;nodes.Add(l);
            at=n;
        }
        Settle();Same("long line");
        Check(board.LastPowerUsed==21000,"a line of 1,000 relays and 1,000 lights reads 21,000 W");
        foreach(var e in engines.Skip(3))e.IsOn=false;
        Settle();Same("long line, short of power");
        Check(board.LastPowerUsed==9000,"the same line on three generators reads 9,000 W");
        foreach(var e in engines)e.IsOn=true;
        Settle();Same("long line again");
        PowerManager.Instance.RemoveParent(board.Children[0]);
        foreach(var l in nodes.Where(n=>n.RequiredPower==20).ToArray())l.RequiredPower=70;
        PowerManager.Instance.SetParent(nodes[0],board);
        Settle();Same("more than one plant can give");
        Check(board.LastPowerUsed==60000,"demand past the 60,000 W limit reads 60,000 W");
        PowerManager.Instance.RemoveParent(nodes[0]);nodes.Clear();
        for(int i=0;i<9;i++)Device(board);
        Settle();Same("nine lines");
        int low=0,most=0;
        var watch=System.Diagnostics.Stopwatch.StartNew();
        for(int i=0;i<4000;i++){
            string what=Shake();
            Settle();
            for(int k=r.Next(30);k>0;k--)Tick();
            Same("step "+i+", "+what);
            if(board.LastPowerUsed==1)low++;
            most=Math.Max(most,want.Count);
        }
        Check(true,"4,000 random changes, up to "+most+" devices on one switchboard, every reading right ("+low+" times really 1 W) in "+watch.ElapsedMilliseconds/1000+"s");
        foreach(var e in engines)e.IsOn=true;
        Settle();Same("before the restart");
        HandymanMod.Flush();PowerManager.Instance.SavePowerManager();
        File.WriteAllText(marker+".state",board.LastPowerUsed+" "+want.Count);
    }
    void Second(){
        // At startup the game drops devices whose ground was never saved, and these stand on none. Read its file again.
        Check(PowerManager.Instance.PowerSources.Count==0,"only devices without blocks were dropped");
        using(var s=File.OpenRead(Path.Combine(GameIO.GetSaveGameDir(),"power.dat")))using(var br=MemoryPools.poolBinaryReader.AllocSync(false)){br.SetBaseStream(s);PowerManager.Instance.Read(br);}
        board=(PowerGenerator)PowerManager.Instance.GetPowerItemByWorldPos(At);
        // The mod lets go of machines whose block is gone for the same reason, so sign them up again.
        made=400000; // New devices go where none stood before.
        book.RegisterUnit(Owner,"Chain",At.x,At.y,At.z);
        for(int i=0;i<20;i++){
            var p=At+new Vector3i(i%5-2,0,5+i/5*3);
            var e=(PowerGenerator)PowerManager.Instance.GetPowerItemByWorldPos(p);e.MaxOutput=3000;engines.Add(e);
            book.RegisterUnit(Owner,"Chain",p.x,p.y,p.z);
        }
        var was=File.ReadAllText(marker+".state").Split(' ');
        var load=new Stack<PowerItem>(board.Children);
        while(load.Count>0){var n=load.Pop();nodes.Add(n);foreach(var c in n.Children)load.Push(c);}
        Check(engines.Count==20 && nodes.Count==int.Parse(was[1]),nodes.Count+" devices and "+engines.Count+" generators came back after a restart");
        Settle();Same("after the restart");
        for(int i=0;i<500;i++){string what=Shake();Settle();Same("restarted, step "+i+", "+what);}
        Check(true,"500 more changes after the restart");
    }
}
static class Peek {internal static bool Open0(this Breaker b){return b.Off || b.Tripped;}}
