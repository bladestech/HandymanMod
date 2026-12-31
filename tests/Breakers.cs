using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Handyman;
using UnityEngine;

// A plant feeding a paying house through a wall panel, and a second panel on an ordinary generator.
public class Lab:IModApi {
    sealed class Fake:Commands.Participant {
        internal Vector3 at;internal PlatformUserIdentifierAbs id;
        public override int Number {get{return 7;}}
        public override PlatformUserIdentifierAbs Id {get{return id;}}
        public override Vector3 Position(){return at;}
        public override Commands.Participant Find(int n){return null;}
        public override void Send(string text){}
    }
    const int Board=0,Engine=1,Meter=2,House=3,Kitchen=4,Shop=5,Yard=6,Stock=7,Shed=8,Lamp=9,Spare=10;
    static readonly string[] blocks={"hmSwitchboard","hmIndustrialGenerator","hmServiceMeter","hmBreakerPanel","industrialLight01_player","industrialLight01_player","industrialLight01_player","generatorbank","hmBreakerPanel","industrialLight01_player","industrialLight01_player"};
    static readonly Vector3i[] at={new Vector3i(1708,45,1800),new Vector3i(1714,45,1810),new Vector3i(1708,45,1792),new Vector3i(1708,45,1788),new Vector3i(1706,45,1784),new Vector3i(1710,45,1784),new Vector3i(1700,45,1800),
        new Vector3i(1722,45,1800),new Vector3i(1722,45,1794),new Vector3i(1720,45,1790),new Vector3i(1724,45,1790)};
    static readonly int[][] wires={new[]{Board,Meter},new[]{Meter,House},new[]{House,Kitchen},new[]{House,Shop},new[]{Board,Yard},new[]{Stock,Shed},new[]{Shed,Lamp},new[]{Shed,Spare}};
    readonly Fake owner=new Fake{id=new Platform.Local.UserIdentifierLocal("PlantOwner")},buyer=new Fake{id=new Platform.Local.UserIdentifierLocal("HouseOwner")};
    World w;string marker;float next;
    static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);Debug.Log("[lab] ok "+msg);}
    static PowerItem Node(int i){return PowerManager.Instance.GetPowerItemByWorldPos(at[i]);}
    static string Key(int i){return HandymanMod.Key(at[i]);}
    static UtilityBook Book {get{return HandymanMod.Book;}}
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
                First();File.WriteAllText(marker,"built");
            }else Second();
            Debug.Log("[lab] PASS");
        }catch(Exception e){Debug.Log("[lab] FAIL "+e);}
        w=null;Application.Quit();
    }
    static void Tick(int n){for(int i=0;i<n;i++)foreach(var j in new[]{Board,Engine,Stock})((PowerSource)Node(j)).Update();}
    static void Load(int i,int watts){Node(i).RequiredPower=(ushort)watts;Node(i).SendHasLocalChangesToRoot();}
    static bool Lit(int i){return Node(i).IsPowered;}
    static bool Tripped(int i){var b=Breakers.Of(Node(i));return b!=null && b.Tripped;}
    static long Paid(){return 1000*UtilityBook.Unit-Book.For("Local_HouseOwner").Balance;}
    void Press(Fake who,int panel,string act,bool ok=true){
        who.at=at[panel].ToVector3();
        var d=Panel.Handle(Book,who,"lines",at[panel],0,act);
        if((d["said_rgb"]=="121,206,110")!=ok)throw new Exception(act+" answered "+d["said"]);
        Debug.Log("[lab] "+act+" > "+d["said"]);
    }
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
            if(src!=null)src.SetOwner(owner.id);
        }
        foreach(var l in wires)((TileEntityPowered)w.GetTileEntity(at[l[1]])).SetParentWithWireTool((TileEntityPowered)w.GetTileEntity(at[l[0]]),-1);
        foreach(int i in new[]{Engine,Stock}){
            var g=(PowerGenerator)Node(i);
            g.SetSlots(Enumerable.Range(0,g.Stacks.Length).Select(n=>new ItemStack(new ItemValue(ItemClass.GetItem("smallEngine").type,6,6),1)).ToArray());
            g.CurrentFuel=g.MaxFuel;g.IsOn=true;
        }
        Book.Placed(Key(Meter),owner.id.CombinedString);
        Book.RecordOwner(at[House].x,at[House].y,at[House].z,buyer.id.CombinedString);
        Book.RecordOwner(at[Shed].x,at[Shed].y,at[Shed].z,owner.id.CombinedString);
    }
    void First(){
        Build();
        string me=owner.id.CombinedString,them=buyer.id.CombinedString;
        Book.Found(me,"NorthGrid");
        PlantOperations.Register(Book,w,at[Board],owner.id,"East");PlantOperations.Register(Book,w,at[Engine],owner.id,"East");
        Book.For(them).Balance=1000*UtilityBook.Unit;
        Book.Accept(them,Book.Offer(me,them,Key(Meter),1).Number);
        Load(Kitchen,400);Load(Shop,300);Load(Yard,200);Load(Lamp,100);Load(Spare,50);
        Tick(3);Book.TakeNotices(me);Book.TakeNotices(them);
        var board=(PowerGenerator)Node(Board);
        Check(board.LastPowerUsed==902 && Breakers.Watts(Node(Meter))==702 && Breakers.Watts(Node(Kitchen))==400 && Breakers.Watts(Node(Yard))==200,"each line shows its own load");
        Check(Lit(Lamp) && Lit(Spare) && ((PowerSource)Node(Stock)).LastPowerUsed==151,"wall panel works on an ordinary generator");
        long paid=Paid();Tick(100);
        Check(Paid()-paid==701*100,"customer pays for everything behind the panel "+(Paid()-paid));

        Press(owner,House,"limit:"+Key(Kitchen)+",500",false);
        Press(buyer,Board,"flip:"+Key(Meter),false);
        Press(buyer,House,"flip:"+Key(Yard),false);
        Press(buyer,House,"limit:"+Key(Kitchen)+",499",false);
        Press(buyer,House,"limit:"+Key(Kitchen)+",500");
        Press(buyer,House,"name:"+Key(Kitchen)+",Kitchen");
        Tick(200);Check(Lit(Kitchen) && !Tripped(Kitchen),"stays on below the limit");
        Load(Kitchen,600);Tick(10);Load(Kitchen,400);Tick(40);
        Check(Lit(Kitchen) && !Tripped(Kitchen),"rides out a short surge");
        Load(Kitchen,600);Tick(BreakerMath.Delay);
        Check(Lit(Kitchen),"overload lasts a few seconds first");
        Tick(2);
        Check(Tripped(Kitchen) && !Lit(Kitchen) && Lit(Shop) && Lit(Yard),"only the overloaded line trips");
        Check(board.LastPowerUsed==502,"a tripped line draws nothing "+board.LastPowerUsed);
        var told=Book.TakeNotices(them);
        Check(told.Length==1 && told[0].Contains("Kitchen") && told[0].Contains("600 W") && Book.TakeNotices(me).Length==0,"the panel owner is told: "+told[0]);
        paid=Paid();Tick(1000);
        Check(Tripped(Kitchen) && !Lit(Kitchen),"never resets by itself");
        Check(Paid()-paid==301*1000,"tripped line is not billed");
        Press(buyer,House,"flip:"+Key(Kitchen));Tick(2);Check(Lit(Kitchen),"reset restores power");
        Tick(BreakerMath.Delay+2);Check(Tripped(Kitchen),"trips again while overloaded");
        Load(Kitchen,400);Press(buyer,House,"flip:"+Key(Kitchen));Tick(200);Check(Lit(Kitchen) && !Tripped(Kitchen),"holds once the load is fixed");
        Book.TakeNotices(them);

        Press(owner,Board,"limit:"+Key(Meter)+",500");Tick(BreakerMath.Delay+2);
        Check(Tripped(Meter) && new[]{Meter,House,Kitchen,Shop}.All(i=>!Lit(i)) && Lit(Yard) && board.LastPowerUsed==200,"switchboard line trips with everything behind it");
        Check(Book.TakeNotices(me).Single().Contains("Line 1 at East") && Book.TakeNotices(them).Single().Contains("not billed"),"supplier and customer are told");
        paid=Paid();Tick(300);Check(Paid()==paid,"no billing while the supply breaker is open");
        Press(owner,Board,"limit:"+Key(Meter)+",1000");Press(owner,Board,"flip:"+Key(Meter));Tick(3);
        Check(new[]{Meter,House,Kitchen,Shop}.All(Lit),"whole house returns");
        Press(owner,Board,"flip:"+Key(Yard));Tick(2);Check(!Lit(Yard) && board.LastPowerUsed==702,"line switched off by hand");

        Press(owner,Shed,"limit:"+Key(Lamp)+",50");Tick(BreakerMath.Delay+2);
        Check(Tripped(Lamp) && Lit(Spare) && ((PowerSource)Node(Stock)).LastPowerUsed==51,"trips on an ordinary generator too");
        // Too little supply darkens the last line without tripping it.
        Load(Shop,2900);Tick(3);
        Check(Lit(Kitchen) && !Lit(Shop) && !Tripped(Shop),"shortage is not a trip");
        var d=Panel.Page(Book,buyer,"lines",at[House],0,null,true);
        Check(d["l1_note"].StartsWith("Not enough power"),"screen explains the shortage");
        Load(Shop,300);Tick(3);
        var r=Gauges.Read(Node(Shed));
        Check((r.Lamps>>16&3)==1 && (r.Lamps&1<<10)!=0 && (r.Lamps&3)==2,"handles and lamps match "+r.Lamps);
        HandymanMod.Flush();
        File.WriteAllText(marker+".state",Paid().ToString());
    }
    void Second(){
        Check(Tripped(Lamp) && Breakers.Open(Node(Yard)) && Breakers.Label(Node(Kitchen))=="Kitchen" && Breakers.Of(Node(Kitchen)).Limit==500,"breakers survive a restart");
        Check(Paid()==long.Parse(File.ReadAllText(marker+".state")),"nothing billed for the restart");
        Load(Kitchen,400);Load(Shop,300);Load(Yard,200);Load(Lamp,100);Load(Spare,50);Tick(5);
        Check(!Lit(Yard) && !Lit(Lamp) && Lit(Spare) && Lit(Kitchen),"open lines stay open after a restart");
        // Nobody logs in to this lab, so owners come from the saved book alone.
        Press(owner,Shed,"limit:"+Key(Lamp)+",250");Press(owner,Shed,"flip:"+Key(Lamp));Press(owner,Board,"flip:"+Key(Yard));Tick(3);
        Check(Lit(Yard) && Lit(Lamp),"lines close again after a restart");
        Load(Kitchen,600);Tick(BreakerMath.Delay+3);Check(Tripped(Kitchen),"trips after a restart");
        var lamp=Node(Lamp);lamp.RemoveSelfFromParent();Breakers.Prune(Book);
        Check(Book.BreakerAt(Key(Shed),Key(Lamp))==null,"unwired line is forgotten");
        HandymanMod.Flush();
        var log=Debug.unityLogger.logEnabled;Debug.unityLogger.logEnabled=false;
        HandymanMod.Pause(new Exception("lab"));Debug.unityLogger.logEnabled=log;
        Load(Shop,310);Tick(50);
        Check(!Lit(Kitchen) && !Lit(Shop) && !Lit(Meter),"a sold line is off while nothing can be billed");
        Check(Lit(Yard) && Lit(Spare),"lines nobody pays for stay on");
        Check(HandymanMod.Recover() && Book!=null,"accounting returns once the save works");
        long paid=Paid();Tick(100);
        Check(!Lit(Kitchen) && Tripped(Kitchen) && Lit(Shop) && Paid()-paid==311*100,"the customer has power again and pays for it, "+(Paid()-paid));
    }
}
