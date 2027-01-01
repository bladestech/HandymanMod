using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Handyman;
using UnityEngine;

// A fridge, a freezer, an outlet and some crates of food on a real server.
public class Lab:IModApi {
    const int X=1711,Z=1801;
    readonly PlatformUserIdentifierAbs owner=new Platform.Local.UserIdentifierLocal("Cook"),other=new Platform.Local.UserIdentifierLocal("Neighbour");
    World w;string marker;float next;int Y;
    Vector3i gen,outlet,fridge,freezer,crate,cans,wild;
    static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);Debug.Log("[lab] ok "+msg);}
    static UtilityBook Book {get{return HandymanMod.Book;}}
    static PowerItem Node(Vector3i p){return PowerManager.Instance.GetPowerItemByWorldPos(p);}
    static ColdPart Part(Vector3i p){return Book.ColdAt(p.x,p.y,p.z);}
    public void InitMod(Mod m){
        if(GamePrefs.GetString(EnumGamePrefs.GameName)!="HandymanAlphaLab")return;
        marker=Path.Combine(m.Path,"built");
        ModEvents.GameStartDone.RegisterHandler(Start);
        ModEvents.GameUpdate.RegisterHandler(Update);
    }
    void Start(ref ModEvents.SGameStartDoneData d){
        w=GameManager.Instance.World;
        w.m_ChunkManager.AddChunkObserver(new Vector3(X,45,Z),false,6,-1);
        next=Time.realtimeSinceStartup+4;
    }
    void Update(ref ModEvents.SGameUpdateData d){
        if(w==null || Time.realtimeSinceStartup<next)return;
        next=Time.realtimeSinceStartup+1;
        try{
            for(int x=X-20;x<=X+30;x+=10)for(int z=Z-20;z<=Z+30;z+=10)if(w.GetChunkFromWorldPos(new Vector3i(x,45,z))==null)return;
            Y=File.Exists(marker)?int.Parse(File.ReadAllText(marker)):Enumerable.Range(X-3,24).SelectMany(x=>Enumerable.Range(Z-4,20).Select(z=>(int)w.GetHeight(x,z))).Max()+2;
            gen=new Vector3i(X+8,Y,Z+4);outlet=new Vector3i(X+2,Y+1,Z+4);fridge=new Vector3i(X,Y,Z+3);freezer=new Vector3i(X+4,Y,Z+3);
            crate=new Vector3i(X,Y,Z);cans=new Vector3i(X+2,Y,Z);wild=new Vector3i(X+4,Y,Z);
            WeatherManager.forceTemperature=70;
            if(!File.Exists(marker)){First();File.WriteAllText(marker,Y.ToString());}else Second();
            Debug.Log("[lab] PASS");
        }catch(Exception e){Debug.Log("[lab] FAIL "+e);}
        w=null;Application.Quit();
    }
    static void Rule(bool on){Block.GetBlockByName("hmThermostat",false).Properties.Values["HmSpoil"]=on?"true":"false";Cold.Reset();}
    void Put(Vector3i p,string name){w.SetBlock(p,Block.GetBlockValue(name),true,true);if(w.GetBlock(p).isair)throw new Exception(name+" missing");}
    void Machine(Vector3i p,string name,PlatformUserIdentifierAbs who){
        Put(p,name);
        var kind=w.GetBlock(p).Block;
        if(kind is BlockPowered || kind is BlockPowerSource){
            var te=w.GetTileEntity(p) as TileEntityPowered;
            if(te==null){
                var chunk=(Chunk)w.GetChunkFromWorldPos(p);
                te=kind is BlockPowerSource?((BlockPowerSource)kind).CreateTileEntity(chunk):((BlockPowered)kind).CreateTileEntity(chunk);
                te.localChunkPos=new Vector3i(p.x&15,p.y,p.z&15);te.IsPlayerPlaced=true;te.InitializePowerData();chunk.AddTileEntity(te);
            }else te.InitializePowerData();
            var src=te as TileEntityPowerSource;
            if(src!=null)src.SetOwner(who);
        }else if(who!=null)((TileEntityComposite)w.GetTileEntity(p)).SetOwner(who);
        Cold.Placed(p,w.GetBlock(p),who);
    }
    TEFeatureStorage Box(Vector3i p){return ((TileEntityComposite)w.GetTileEntity(p)).GetFeature<TEFeatureStorage>();}
    void Fill(Vector3i p,string item,int slots){
        var g=Box(p).ItemGrid;g.ClearItems();
        for(int i=0;i<slots;i++)g.SetItem(i,new ItemStack(ItemClass.GetItem(item),100));
    }
    int Count(Vector3i p,string item){return Box(p).CountItem(ItemClass.GetItemClass(item,false));}
    double now=1000;
    // Lets time pass: machines first, then a look into every container, as the running server does.
    void Pass(double hours){
        for(double h=0;h<hours-1e-9;h+=.25){
            now+=.25;
            Cold.Step(w,Book,.25);
            for(int n=0;n<3;n++)((PowerSource)Node(gen)).Update();
        }
        for(int i=0;i<20;i++)Cold.Visit(w,Book,now,i);
    }
    // The kitchen moves behind a paid meter for a while. Every watt of the compressors has to reach the bill as they come and go.
    void Sold(){
        var meter=new Vector3i(X+8,Y,Z+1);string key=HandymanMod.Key(meter),me=owner.CombinedString,them=other.CombinedString;
        Machine(meter,"hmServiceMeter",owner);Book.Placed(key,me);
        if(Book.For(me).Company==null)Book.Found(me,"ColdPower");
        Action<Vector3i,Vector3i> wire=(to,from)=>((TileEntityPowered)w.GetTileEntity(to)).SetParentWithWireTool((TileEntityPowered)w.GetTileEntity(from),-1);
        wire(meter,gen);wire(outlet,meter);
        var deal=Book.Offer(me,them,key,30);Book.Deposit(them,1000);Book.Accept(them,deal.Number);MeterGate.Tick(Book);
        ((PowerSource)Node(gen)).Update();
        long due=0,seen=deal.TotalDeliveredWattTicks,paid=deal.TotalMicroCredits;var loads=new HashSet<int>();
        for(int i=0;i<200;i++){
            if(i==100){Book.Reprice(me,deal.Number,40);Book.Answer(them,deal.Number,40,true);Check(deal.TotalMicroCredits-paid==due*30,"the first hundred updates at the first price");paid=deal.TotalMicroCredits;}
            Cold.Step(w,Book,.25);((PowerSource)Node(gen)).Update();
            Check2(Node(outlet).IsPowered);
            loads.Add(Node(outlet).RequiredPower);due+=Node(outlet).RequiredPower;
            if(i==99)hundred=due;
        }
        Check(deal.TotalDeliveredWattTicks-seen==due && loads.Count>1,"a paid meter counts a fridge exactly, "+due+" watt-updates over loads of "+String.Join(", ",loads.OrderBy(l=>l).Select(l=>l.ToString()).ToArray())+" W");
        Check(deal.TotalMicroCredits-paid==(due-hundred)*40,"and the rest at the new price, with the power on throughout");
        Book.Cancel(me,deal.Number);wire(outlet,gen);w.SetBlock(meter,BlockValue.Air,true,true);Book.Removed(key);
        for(int i=0;i<3;i++)((PowerSource)Node(gen)).Update();
        Check(Node(outlet).IsPowered,"back on the owner's own line");
        Pass(0); // Nothing was inside for those hours, so they are settled before the food goes in.
    }
    long hundred;
    static void Check2(bool on){if(!on)throw new Exception("the kitchen lost power while it was sold");}
    void First(){
        for(int x=X-2;x<=X+12;x++)for(int z=Z-2;z<=Z+8;z++){Put(new Vector3i(x,Y-1,z),"concreteShapes:cube");for(int y=Y;y<Y+4;y++)w.SetBlock(new Vector3i(x,y,z),BlockValue.Air,true,true);}
        Rule(true);
        Machine(gen,"hmIndustrialGenerator",owner);
        var g=(PowerGenerator)Node(gen);
        g.SetSlots(Enumerable.Range(0,g.Stacks.Length).Select(n=>new ItemStack(new ItemValue(ItemClass.GetItem("smallEngine").type,6,6),1)).ToArray());
        g.CurrentFuel=g.MaxFuel;g.IsOn=true;
        Machine(fridge,"hmFridge",owner);Machine(freezer,"hmFreezer",owner);
        Check(Part(fridge)!=null && Part(freezer)!=null && Part(fridge).Plug==null,"placed, with nothing to plug into");
        Check(Box(fridge).ItemGrid.Length==40 && Box(freezer).ItemGrid.Length==48,"both hold food");
        Check(w.GetBlock(fridge+Vector3i.up).ischild,"the fridge is two blocks tall");
        Machine(outlet,"hmOutlet",other);Check(Part(fridge).Plug==null,"a neighbour's outlet is left alone");
        w.SetBlock(outlet,BlockValue.Air,true,true);Check(Part(outlet)==null,"a removed outlet is forgotten");
        Machine(outlet,"hmOutlet",owner);
        Check(Book.PluggedInto(Part(outlet)).Count()==2,"both plug themselves in");
        ((TileEntityPowered)w.GetTileEntity(outlet)).SetParentWithWireTool((TileEntityPowered)w.GetTileEntity(gen),-1);
        Pass(.5);
        Check(Node(outlet).RequiredPower==25 && Node(outlet).IsPowered,"the outlet draws for both, "+Node(outlet).RequiredPower+" W");
        Pass(24);
        Check(Part(fridge).Heat<41 && Part(freezer).Heat<5,"cold inside, "+Part(fridge).Heat.ToString("0.0")+" and "+Part(freezer).Heat.ToString("0.0"));
        var r=Cold.Read(Book,Part(fridge));
        Check((r.Lamps&5)==1 && Math.Abs(r.B-Part(fridge).Heat)<.01,"the door shows it");
        Sold();
        foreach(var c in new[]{crate,cans,wild})Put(c,"cntWoodWritableCrate");
        foreach(var c in new[]{crate,cans})((TileEntityComposite)w.GetTileEntity(c)).SetOwner(owner);
        foreach(var c in new[]{crate,fridge,freezer})Fill(c,"foodRawMeat",10);
        Fill(cans,"foodCanBeef",10);
        Pass(0);
        Pass(24);
        int open=Count(crate,"foodRawMeat"),cool=Count(fridge,"foodRawMeat"),hard=Count(freezer,"foodRawMeat");
        Debug.Log("[lab] after a day of 1000: crate "+open+", fridge "+cool+", freezer "+hard);
        Check(open>650 && open<780,"a crate loses about a quarter in a day");
        Check(cool>930 && cool<990,"a fridge loses little");
        Check(hard==1000,"a freezer loses nothing");
        Check(Count(cans,"foodCanBeef")==1000 && Book.Pantries.Count==1,"cans keep for ever");
        int flesh=Count(crate,"foodRottingFlesh");
        Check(flesh>=(1000-open)/4-1 && flesh<=(1000-open)/4+1,"it turns into rotting flesh, "+flesh);
        // A day away in one look must match a day watched closely.
        Fill(crate,"foodRawMeat",10);Pass(0);
        for(int i=0;i<96;i++)Pass(.25);
        Check(Math.Abs(Count(crate,"foodRawMeat")-open)<50,"watching it does not change how fast it goes, "+Count(crate,"foodRawMeat"));
        // Power cut.
        g.IsOn=false;Pass(2);
        Check(!Node(outlet).IsPowered && Part(fridge).Heat<55 && Part(freezer).Heat<15,"two hours into a power cut, "+Part(fridge).Heat.ToString("0.0")+" and "+Part(freezer).Heat.ToString("0.0"));
        Pass(22);
        Check(Part(fridge).Heat>60 && Part(freezer).Heat>40,"a day into it, "+Part(fridge).Heat.ToString("0.0")+" and "+Part(freezer).Heat.ToString("0.0"));
        Check(Book.For(owner.CombinedString).Notices.Count(n=>n.Contains("getting warm") && n.Contains("no power"))==2,"the owner hears about both once");
        Check(Count(fridge,"foodRawMeat")<cool-100,"food spoils in a warm fridge");
        g.IsOn=true;g.CurrentFuel=g.MaxFuel;Pass(24);
        Check(Part(fridge).Heat<41 && Part(freezer).Heat<5,"cold again");
        // Food in a cellar, or in winter, keeps longer.
        WeatherManager.forceTemperature=36;Fill(crate,"foodRawMeat",10);Pass(0);Pass(24);
        Check(Count(crate,"foodRawMeat")>930,"a cold day keeps food, "+Count(crate,"foodRawMeat"));
        WeatherManager.forceTemperature=70;
        // Settings and clock.
        Fill(crate,"foodRawMeat",10);Pass(0);
        Book.Jump(5000);now+=5000;Pass(0);
        Check(Count(crate,"foodRawMeat")==1000,"moving the clock spoils nothing");
        Rule(false);Check(!Food.On && Book.Pantries.Count==0,"turned off, nothing is timed");
        for(int i=0;i<200;i++)Food.Age(Box(crate).ItemGrid,100,()=>0);
        Check(Count(crate,"foodRawMeat")==1000,"turned off, nothing spoils");
        Rule(true);
        Check(Food.Life(ItemClass.GetItem("foodRawMeat").type)==72 && Food.Life(ItemClass.GetItem("foodCanBeef").type)==0,"shelf lives are read");
        // A locked, open container waits.
        Machine(wild,"hmFridge",null);Check(Part(wild)==null,"a fridge nobody placed is not run");
        w.SetBlock(outlet,BlockValue.Air,true,true);Check(Part(fridge).Plug==null && Part(freezer).Plug==null,"taking the outlet unplugs both");
        Machine(outlet,"hmOutlet",owner);
        ((TileEntityPowered)w.GetTileEntity(outlet)).SetParentWithWireTool((TileEntityPowered)w.GetTileEntity(gen),-1);
        Fill(fridge,"foodRawMeat",10);Fill(freezer,"foodRawMeat",10);Pass(6);
        HandymanMod.Flush();
    }
    void Second(){
        Check(Part(fridge)!=null && Part(freezer)!=null && Part(outlet)!=null && Book.PluggedInto(Part(outlet)).Count()==2,"plugs survive a restart");
        Check(Part(fridge).Heat<45 && Part(freezer).Heat<15,"still cold after a restart, "+Part(fridge).Heat.ToString("0.0")+" and "+Part(freezer).Heat.ToString("0.0"));
        Check(Count(freezer,"foodRawMeat")>950 && Count(fridge,"foodRawMeat")>950,"the food is still there");
        Check(!Food.On,"spoiling is off unless a server turns it on");
        w.SetBlock(fridge,BlockValue.Air,true,true);
        Check(Part(fridge)==null && Book.Cold.Count==2,"a removed fridge is forgotten");
    }
}
