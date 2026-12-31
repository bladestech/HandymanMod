using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Handyman;
using UnityEngine;

// A house behind a transfer switch: its own sun, batteries and engine on one side, a paid meter from a neighbour's plant on the other.
public class Lab:IModApi {
    sealed class Fake:Commands.Participant {
        internal Vector3 at;internal PlatformUserIdentifierAbs id;
        public override int Number {get{return 7;}}
        public override PlatformUserIdentifierAbs Id {get{return id;}}
        public override Vector3 Position(){return at;}
        public override Commands.Participant Find(int n){return null;}
        public override void Send(string text){}
    }
    const int Board=0,Engine=1,Meter=2,Home=3,Sun=4,Cells=5,Backup=6,Switch=7,Panel_=8,Lamp=9,Stock=10,Small=11,Bulb=12,Other=13;
    static readonly string[] blocks={"hmSwitchboard","hmIndustrialGenerator","hmServiceMeter","hmSwitchboard","hmGridSolar","hmGridBattery","hmIndustrialGenerator","hmTransferSwitch","hmBreakerPanel","industrialLight01_player","generatorbank","hmTransferSwitch","industrialLight01_player","industrialLight01_player"};
    static readonly Vector3i[] at={new Vector3i(1708,45,1812),new Vector3i(1714,45,1818),new Vector3i(1708,45,1802),new Vector3i(1700,45,1796),new Vector3i(1694,45,1804),new Vector3i(1694,45,1810),new Vector3i(1700,45,1812),
        new Vector3i(1706,45,1796),new Vector3i(1706,45,1792),new Vector3i(1706,45,1788),new Vector3i(1722,45,1800),new Vector3i(1722,45,1796),new Vector3i(1722,45,1792),new Vector3i(1700,45,1790)};
    readonly Fake grid=new Fake{id=new Platform.Local.UserIdentifierLocal("GridOwner")},home=new Fake{id=new Platform.Local.UserIdentifierLocal("HomeOwner")};
    World w;string marker;float next;static float now=100;
    static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);Debug.Log("[lab] ok "+msg);}
    static PowerItem Node(int i){return PowerManager.Instance.GetPowerItemByWorldPos(at[i]);}
    static PowerSource Source(int i){return (PowerSource)Node(i);}
    static string Key(int i){return HandymanMod.Key(at[i]);}
    static UtilityBook Book {get{return HandymanMod.Book;}}
    static TransferSwitch T(int i=Switch){return Book.TransferAt(Key(i));}
    public void InitMod(Mod m){
        if(GamePrefs.GetString(EnumGamePrefs.GameName)!="HandymanAlphaLab")return;
        marker=Path.Combine(m.Path,"built");
        ModEvents.GameStartDone.RegisterHandler(Start);
        ModEvents.GameUpdate.RegisterHandler(Update);
    }
    void Start(ref ModEvents.SGameStartDoneData d){
        w=GameManager.Instance.World;
        if(!File.Exists(marker))w.m_ChunkManager.AddChunkObserver(new Vector3(1708,45,1802),false,6,-1);
        next=Time.realtimeSinceStartup+4;
    }
    void Update(ref ModEvents.SGameUpdateData d){
        if(w==null || Time.realtimeSinceStartup<next)return;
        next=Time.realtimeSinceStartup+1;
        try{
            if(!File.Exists(marker)){
                if(at.Any(p=>w.GetChunkFromWorldPos(p)==null))return;
                Transfer.Clock=()=>now;First();File.WriteAllText(marker,"built");
            }else{Transfer.Clock=()=>now;Second();}
            Debug.Log("[lab] PASS");
        }catch(Exception e){Debug.Log("[lab] FAIL "+e);}
        w=null;Application.Quit();
    }
    // One second: six power updates, then two looks by the switches.
    static void Seconds(int n){
        for(int s=0;s<n;s++){
            for(int i=0;i<6;i++)foreach(int j in new[]{Board,Engine,Home,Sun,Cells,Backup,Stock}){var p=Node(j) as PowerSource;if(p!=null)p.Update();}
            now++;MeterGate.Tick(Book);
            foreach(var t in Book.Transfers.ToArray())Transfer.Step(Book,t);
        }
        foreach(int j in new[]{Board,Home,Stock}){var p=Node(j) as PowerSource;if(p!=null)p.Update();}
    }
    static void Load(int i,int watts){Node(i).RequiredPower=(ushort)watts;Node(i).SendHasLocalChangesToRoot();}
    static bool Lit(int i=Lamp){return Node(i).IsPowered;}
    static void Light(bool on){var s=(PowerSolarPanel)Node(Sun);s.lightUpdateTime=Time.time+100000;s.HasLight=on;}
    // Leaves the batteries at this share of full.
    static void Charge(double part){foreach(var s in Source(Cells).Stacks)s.itemValue.UseTimes=(float)(s.itemValue.MaxUseTimes*(1-part));Source(Cells).CurrentPower=0;}
    static long Paid(){return 5000*UtilityBook.Unit-Book.For("Local_HomeOwner").Balance;}
    static double Fuel(int i){var g=(PowerGenerator)Node(i);return g.CurrentPower+g.CurrentFuel*(double)g.OutputPerFuel;}
    string Press(Fake who,string page,int where,string act,bool ok=true){
        who.at=at[where].ToVector3();
        var d=Panel.Handle(Book,who,page,at[where],0,act);
        if((d.ContainsKey("said_rgb")?d["said_rgb"]=="121,206,110":d.ContainsKey("ok") && d["ok"]=="true")!=ok)throw new Exception(act+" answered "+d["said"]);
        Debug.Log("[lab] "+act+" > "+d["said"]);
        return d["said"];
    }
    static ItemStack[] Fill(PowerSource s,string item){return Enumerable.Range(0,s.Stacks.Length).Select(n=>new ItemStack(new ItemValue(ItemClass.GetItem(item).type,6,6),1)).ToArray();}
    static void Wire(World w,int from,int to){((TileEntityPowered)w.GetTileEntity(at[to])).SetParentWithWireTool((TileEntityPowered)w.GetTileEntity(at[from]),-1);}
    void Build(){
        for(int i=0;i<at.Length;i++){
            w.SetBlock(at[i],Block.GetBlockValue(blocks[i]),true,true);
            var te=(TileEntityPowered)w.GetTileEntity(at[i]);
            if(te==null){
                var chunk=(Chunk)w.GetChunkFromWorldPos(at[i]);var kind=w.GetBlock(at[i]).Block;
                te=kind is BlockPowerSource?((BlockPowerSource)kind).CreateTileEntity(chunk):((BlockPowered)kind).CreateTileEntity(chunk);
                te.localChunkPos=new Vector3i(at[i].x&15,at[i].y,at[i].z&15);te.IsPlayerPlaced=true;te.InitializePowerData();chunk.AddTileEntity(te);
            }else te.InitializePowerData();
            var src=te as TileEntityPowerSource;
            if(src!=null)src.SetOwner(i==Board || i==Engine?grid.id:home.id);
        }
        Wire(w,Board,Meter);Wire(w,Switch,Panel_);Wire(w,Panel_,Lamp);Wire(w,Small,Bulb);Wire(w,Home,Other);
        foreach(int i in new[]{Engine,Backup,Stock}){var g=(PowerGenerator)Node(i);g.SetSlots(Fill(g,"smallEngine"));g.CurrentFuel=g.MaxFuel;g.IsOn=true;}
        Source(Sun).SetSlots(Fill(Source(Sun),"solarCell"));Source(Cells).SetSlots(Fill(Source(Cells),"hmGridCell"));
        Source(Sun).IsOn=Source(Cells).IsOn=true;
        Book.Placed(Key(Meter),grid.id.CombinedString);
        Book.RecordOwner(at[Panel_].x,at[Panel_].y,at[Panel_].z,home.id.CombinedString);
        foreach(int i in new[]{Switch,Small})Book.PlaceTransfer(at[i].x,at[i].y,at[i].z,home.id.CombinedString);
    }
    void First(){
        Build();
        string me=home.id.CombinedString,them=grid.id.CombinedString;
        Book.Found(them,"NorthGrid");Book.Found(me,"HomeSweet");
        foreach(int i in new[]{Board,Engine})PlantOperations.Register(Book,w,at[i],grid.id,"North");
        foreach(int i in new[]{Home,Sun,Cells,Backup})PlantOperations.Register(Book,w,at[i],home.id,"House");
        Book.For(me).Balance=5000*UtilityBook.Unit;
        Book.Accept(me,Book.Offer(them,me,Key(Meter),1).Number);
        Light(true);Charge(.9);Load(Lamp,300);Load(Other,40);Load(Bulb,50);
        Seconds(2);

        Press(grid,"wire",Switch,"wire:"+Key(Meter),false);
        Check(Press(home,"wire",Switch,"wire:"+Key(Meter)).StartsWith("Connected to GRID"),"the meter goes to the grid side");
        Seconds(2);Check(Lit() && T().OnGrid && Node(Switch).Parent==Node(Meter),"grid alone feeds the house");
        long paid=Paid();Seconds(10);Check(Paid()-paid==302*61,"and is billed "+(Paid()-paid));
        Press(home,"wire",Switch,"wire:"+Key(Sun),false);
        Check(Press(home,"wire",Switch,"wire:"+Key(Home)).StartsWith("Connected to HOME"),"the home switchboard goes to the other side");
        Press(home,"wire",Panel_,"wire:"+Key(Lamp),false);
        Seconds(TransferMath.Dwell+2);
        Check(Lit() && !T().OnGrid && Node(Switch).Parent==Node(Home),"the house moves to its own power");
        paid=Paid();Seconds(20);
        Check(Paid()==paid && !Node(Meter).Children.Any() && Source(Board).LastPowerUsed==1,"the grid is no longer billed or loaded");
        Check(Source(Home).LastPowerUsed==342 && Transfer.Load(Node(Switch))==302,"the home side carries it");

        // Sunset, then the reserve.
        Light(false);double fuel=Fuel(Backup);Charge(.5);Seconds(30);
        Check(Lit() && !T().OnGrid && Fuel(Backup)==fuel,"batteries carry the night");
        Charge(.2);Seconds(TransferMath.Dwell+2);
        Check(Lit() && T().OnGrid && Fuel(Backup)==fuel,"at the reserve it buys, with the engine still resting");
        paid=Paid();Seconds(10);Check(Paid()-paid==302*61,"billed again only now "+(Paid()-paid));
        Check(Transfer.Today(Book,T())>0,"the day's cost is counted");
        Charge(.4);Seconds(60);Check(T().OnGrid,"a little charge does not bring it back");
        Charge(.55);Seconds(3);Check(!T().OnGrid && Lit(),"enough charge does");
        Light(true);Charge(.1);Seconds(60);Check(!T().OnGrid,"sun carries the house while the batteries fill");

        // The times on the screens have to come true. Compare each promise with what one minute really uses.
        Light(false);Charge(.6);Seconds(TransferMath.Dwell+2);
        Func<double,double,bool> near=(a,z)=>Math.Abs(a-z)<=z*.02+12;
        var h=Transfer.Hold(T(),Node(Switch));double edge=Transfer.Until(h,.2),all=h.Lasts(h.Stored,302);
        Seconds(60);var h2=Transfer.Hold(T(),Node(Switch));
        Check(!T().OnGrid && near(edge-Transfer.Until(h2,.2),366) && near(all-h2.Lasts(h2.Stored,302),366),"battery time counts down in real time, "+Panel.Span(edge)+" to the reserve, "+Panel.Span(all)+" in all");
        Light(true);Seconds(2);h=Transfer.Hold(T(),Node(Switch));edge=Transfer.Until(h,.9);
        Seconds(60);h2=Transfer.Hold(T(),Node(Switch));
        Check(h.Charging>0 && near(edge-Transfer.Until(h2,.9),366),"charging time too, "+Panel.Span(edge)+" at "+h.Charging+" W");
        var deal=Book.OpenAt(Key(Meter));T().Mode=2;Seconds(3);double can=Panel.Afford(Book,deal);
        Seconds(60);Check(near((can-Panel.Afford(Book,deal))/302,366),"and the Dukes, "+Panel.Span(can/302));T().Mode=0;Light(false);Charge(0);
        Source(Board).IsOn=false;Seconds(TransferMath.Dwell+8);double tank=Fuel(Backup);h=Transfer.Hold(T(),Node(Switch));
        Seconds(60);h2=Transfer.Hold(T(),Node(Switch));
        Check(Lit() && !T().OnGrid && near((tank-Fuel(Backup))/342,366) && Math.Abs(h.Fuel-h2.Fuel-342*366)<=((PowerGenerator)Node(Backup)).OutputPerFuel*2,"and the fuel, "+Panel.Span(h.Lasts(h.Fuel,302)));
        Source(Board).IsOn=true;Light(true);Charge(.1);Seconds(TransferMath.Dwell+3);
        // Breaker settings stay with the line on each side.
        Press(home,"lines",Home,"limit:"+Key(Switch)+",500");Press(home,"lines",Home,"name:"+Key(Switch)+",House");
        Light(false);Charge(.1);Seconds(TransferMath.Dwell+2);
        Breakers.Prune(Book);
        Check(T().OnGrid && Book.BreakerAt(Key(Home),Key(Switch)).Name=="House","a resting line keeps its breaker");
        // The breaker of a resting line still works from its own panel.
        Func<string,string> rest=k=>{var p=Panel.Page(Book,home,"lines",at[Home],0,null,true);string row=p.First(x=>x.Key.EndsWith("_at") && x.Value==Key(Switch)).Key;return p[row.Substring(0,row.Length-2)+k];};
        Check(rest("btn")=="TURN OFF","a resting line keeps its controls");
        Book.TripLine(Key(Home),Key(Switch),600,"House","Home",null);
        Check(rest("btn")=="RESET" && rest("note").StartsWith("TRIPPED"),"and shows a trip");
        Press(home,"lines",Home,"flip:"+Key(Switch));Press(home,"lines",Home,"limit:"+Key(Switch)+",500");
        Check(!Book.BreakerAt(Key(Home),Key(Switch)).Open && Node(Switch).Parent==Node(Meter),"which can be reset while the house is on the grid");

        // The supplier goes dark. Batteries below the reserve take over at once.
        Book.TakeNotices(me);
        Source(Board).IsOn=false;Seconds(1);
        Check(Lit() && !T().OnGrid,"batteries take over within a second");
        Check(Book.TakeNotices(me).Count(n=>n.Contains("grid is down"))==1,"and the owner is told once");
        Source(Board).IsOn=true;Seconds(TransferMath.Dwell+3);Check(T().OnGrid,"it goes back when the grid returns");
        // Flat batteries: the engine needs a few seconds.
        Charge(0);Seconds(2);Source(Board).IsOn=false;Seconds(2);
        Check(!Lit() && T().OnGrid && Transfer.Starting(Node(Switch)),"dark while the engine starts");
        Seconds(5);fuel=Fuel(Backup);Seconds(5);
        Check(Lit() && !T().OnGrid && Fuel(Backup)<fuel,"then the engine carries the house");
        Source(Board).IsOn=true;Seconds(TransferMath.Dwell+3);Check(T().OnGrid && Lit(),"and rests again when the grid returns");

        // Out of Dukes is a dead grid too.
        Book.For(me).Balance=0;Seconds(12);
        Check(Lit() && !T().OnGrid,"no Dukes: the house runs on its own power");
        Book.Deposit(me,1000);MeterGate.Tick(Book);Seconds(TransferMath.Dwell+3);Check(T().OnGrid && Lit(),"paying brings the grid back");
        // The supplier's breaker, too.
        Press(grid,"lines",Board,"flip:"+Key(Meter));Seconds(8);Check(!T().OnGrid && Lit(),"a breaker opened at the supplier counts as an outage");
        Press(grid,"lines",Board,"flip:"+Key(Meter));Seconds(TransferMath.Dwell+3);Check(T().OnGrid,"and closing it as a return");

        // Off-grid first, and by hand.
        T().OffGrid=true;Seconds(TransferMath.Dwell+2);Check(!T().OnGrid && Lit(),"off-grid first runs the engine before buying");
        ((PowerGenerator)Node(Backup)).CurrentFuel=0;Source(Backup).CurrentPower=0;Seconds(3);Check(T().OnGrid && Lit(),"and buys when the tank is dry");
        T().OffGrid=false;((PowerGenerator)Node(Backup)).CurrentFuel=500;
        T().Mode=1;Seconds(2);Check(!T().OnGrid,"HOME by hand");T().Mode=2;Charge(.9);Light(true);Seconds(60);Check(T().OnGrid,"GRID by hand");T().Mode=0;Seconds(TransferMath.Dwell+2);Check(!T().OnGrid,"AUTO takes over again");
        // More load than the home can carry.
        Press(home,"lines",Home,"limit:"+Key(Switch)+",0");
        Load(Lamp,9000);Seconds(TransferMath.Dwell+3);bool sent=T().OnGrid;int moves=0;
        for(int i=0;i<90;i++){bool side=T().OnGrid;Seconds(1);if(T().OnGrid!=side)moves++;}
        Check(moves<2,"an impossible load does not make it chatter "+moves);
        Load(Lamp,300);Seconds(TransferMath.Dwell+3);
        Check(!T().OnGrid && Lit(),"recovers from an impossible load, tried the grid "+sent);

        // Two ordinary supplies of your own: a stock generator behind a second switch.
        // Somebody else's switch may take power from a free meter, but not from another customer's line or an owner's machine.
        var thief=new Fake{id=new Platform.Local.UserIdentifierLocal("Neighbour")};
        T(Small).Owner=thief.id.CombinedString;
        foreach(int i in new[]{Meter,Board,Home,Stock,Lamp})Press(thief,"wire",Small,"wire:"+Key(i),false);
        T(Small).Owner=me;Press(home,"wire",Small,"wire:"+Key(Board),false);
        Check(T(Small).Home==null && T(Small).Grid==null,"power is only taken with permission");
        Check(Press(home,"wire",Small,"wire:"+Key(Stock)).StartsWith("Connected to HOME"),"a stock generator is a home supply");
        Check(Press(home,"wire",Small,"wire:"+Key(Home)).StartsWith("Connected to GRID"),"a second supply of your own takes the free side");
        Seconds(TransferMath.Dwell+3);Check(Lit(Bulb) && T(Small).OnGrid,"the engine only backs it up");
        ((PowerGenerator)Node(Home)).IsOn=false;Seconds(8);Check(Lit(Bulb) && !T(Small).OnGrid && Lit(),"it starts when the other side fails, and the big house moves too");
        ((PowerGenerator)Node(Home)).IsOn=true;Seconds(TransferMath.Dwell+3);

        // Wires going away.
        Check(Press(home,"wire",Small,"unwire").StartsWith("Grid wire removed"),"the grid wire comes off first");Seconds(8);
        Check(Lit(Bulb) && Node(Small).Parent==Node(Stock) && T(Small).Grid==null,"and the house falls back");
        // Held on a side without a wire.
        T(Small).Mode=2;Seconds(2);
        Check(!Lit(Bulb) && Node(Small).Parent==null && T(Small).Home==Key(Stock),"GRID without a wire lets go of the other side and remembers it");
        T(Small).Mode=0;Seconds(TransferMath.Dwell+8);Check(Lit(Bulb) && Node(Small).Parent==Node(Stock),"AUTO brings it back");
        w.SetBlock(at[Stock],BlockValue.Air,true,true);
        Seconds2();Check(!Lit(Bulb) && T(Small).Home==null && Node(Small).Parent==null,"a destroyed supply is forgotten");
        Press(home,"wire",Small,"wire:"+Key(Home));Seconds(2);
        Check(Lit(Bulb),"and can be wired again");
        w.SetBlock(at[Small],BlockValue.Air,true,true);
        Check(T(Small)==null && PowerManager.Instance.GetPowerItemByWorldPos(at[Small])==null && Node(Home).Children.All(c=>c.Position!=at[Small]),"a removed switch leaves nothing behind");
        Press(home,"lines",Home,"limit:"+Key(Switch)+",500");

        // Hung on the wall, but no wire has touched it yet. The game has no power item for it then.
        w.SetBlock(at[Small],Block.GetBlockValue("hmTransferSwitch"),true,true);
        if(Node(Small)!=null)throw new Exception("this case needs an untouched switch");
        Book.PlaceTransfer(at[Small].x,at[Small].y,at[Small].z,me);Transfer.Prune(Book);
        Check(T(Small)!=null && Panel.Page(Book,home,"transfer",at[Small],0,null,true)["h_state"]=="NOT WIRED","an unwired switch keeps its owner");
        Press(home,"transfer",Small,"tmode:1");
        Press(home,"wire",Small,"wire:"+Key(Home));Check(Press(home,"wire",Small,"wire:"+Key(Home))=="Connected to HOME.","a repeated click is harmless");
        Check(Node(Small)!=null && Node(Small).Parent==Node(Home),"and takes its first wire");
        w.SetBlock(at[Small],BlockValue.Air,true,true);Transfer.Prune(Book);Check(T(Small)==null,"and is forgotten when it is taken down");

        // Every state must add up: nobody pays for power from the wrong side.
        var r=new System.Random(3);
        for(int n=0;n<400;n++){
            switch(r.Next(6)){
                case 0:Light(r.Next(2)==0);break;
                case 1:Charge(r.NextDouble());break;
                case 2:Source(Board).IsOn=r.Next(3)>0;break;
                case 3:Load(Lamp,r.Next(1,450));break;
                case 4:T().Mode=r.Next(3);break;
                case 5:T().OffGrid=r.Next(2)==0;break;
            }
            paid=Paid();bool was=T().OnGrid;
            Seconds2();bool side=T().OnGrid;
            if(!was && !side && Paid()!=paid)throw new Exception("billed on home power at "+n);
            if((Node(Switch).Parent==Node(Meter))!=side || Node(Meter).Children.Count+Node(Home).Children.Count(c=>c==Node(Switch))!=1)throw new Exception("wire and switch disagree at "+n);
            if(side && was && Source(Board).IsOn && Lit() && Paid()==paid)throw new Exception("free grid power at "+n);
        }
        Check(true,"400 random changes, billed on the right side every time");
        T().Mode=0;T().OffGrid=false;Source(Board).IsOn=true;Load(Lamp,300);Light(false);Charge(.1);Seconds(TransferMath.Dwell+5);
        Check(T().OnGrid && Lit(),"settles on the grid");
        // A fallen line must stop being billed at once.
        paid=Paid();Seconds(3);bool billed=Paid()>paid;
        Hazards.Fall(Node(Panel_));Seconds(2);paid=Paid();Seconds(10);
        Check(billed && Paid()-paid<=2*61,"a line brought down by a storm is no longer billed, "+(Paid()-paid));
        Wire(w,Switch,Panel_);Seconds(2);Check(Lit(),"and works again once reconnected");
        T().Reserve=30;
        HandymanMod.Flush();
        File.WriteAllText(marker+".state",Paid().ToString());
    }
    static void Seconds2(){
        for(int s=0;s<3;s++){
            for(int i=0;i<6;i++)foreach(int j in new[]{Board,Engine,Home,Sun,Cells,Backup})Source(j).Update();
            now++;MeterGate.Tick(Book);
            foreach(var t in Book.Transfers.ToArray())Transfer.Step(Book,t);
        }
    }
    void Second(){
        Check(T()!=null && T().OnGrid && T().Reserve==30 && T().Home==Key(Home) && T().Grid==Key(Meter) && Node(Switch).Parent==Node(Meter),"both wires survive a restart");
        Check(Book.BreakerAt(Key(Home),Key(Switch)).Limit==500,"so does the breaker on the resting side");
        Light(false);Charge(.1);Load(Lamp,300);Load(Other,40);Seconds2();
        Check(Lit(),"the house is still lit");
        Charge(.9);for(int i=0;i<9;i++)Seconds2();
        Check(!T().OnGrid && Lit(),"and still switches");
    }
}
