using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Handyman;
using UnityEngine;

// A two room house with a real door, three climate units and an ordinary generator.
public class Lab:IModApi {
    sealed class Fake:Commands.Participant {
        internal Vector3 at;internal PlatformUserIdentifierAbs id;
        public override int Number {get{return 7;}}
        public override PlatformUserIdentifierAbs Id {get{return id;}}
        public override Vector3 Position(){return at;}
        public override Commands.Participant Find(int n){return null;}
        public override void Send(string text){}
    }
    const int X=1711,Z=1801;
    readonly Fake owner=new Fake{id=new Platform.Local.UserIdentifierLocal("HomeOwner")},guest=new Fake{id=new Platform.Local.UserIdentifierLocal("Guest")};
    World w;string marker;float next;int Y;
    Vector3i door,dial,ventA,ventB,ac,pump,gas,gen;
    static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);Debug.Log("[lab] ok "+msg);}
    static UtilityBook Book {get{return HandymanMod.Book;}}
    static PowerItem Node(Vector3i p){return PowerManager.Instance.GetPowerItemByWorldPos(p);}
    static ClimatePart Part(Vector3i p){return Book.ClimateAt(p.x,p.y,p.z);}
    public void InitMod(Mod m){
        if(GamePrefs.GetString(EnumGamePrefs.GameName)!="HandymanAlphaLab")return;
        marker=Path.Combine(m.Path,"built");
        ModEvents.GameStartDone.RegisterHandler(Start);
        ModEvents.GameUpdate.RegisterHandler(Update);
    }
    // A cabin with a deep porch around its open door. The porch is outdoors, and the door is two gaps however big the porch is.
    void Porches(){
        var from=new Vector3i(X+30,120,Z+20);var made=new List<Vector3i>();var stone=Block.GetBlockValue("concreteShapes:cube");
        Action<int,int,int,bool> put=(x,y,z,on)=>{var p=from+new Vector3i(x,y,z);w.SetBlock(p,on?stone:BlockValue.Air,false,false);if(on)made.Add(p);};
        for(int x=0;x<=6;x++)for(int y=0;y<=4;y++)for(int z=0;z<=6;z++)if(x==0 || y==0 || z==0 || x==6 || y==4 || z==6)put(x,y,z,true);
        var vent=from+new Vector3i(3,2,3);
        var shut=Climate.Explore(w,vent);
        Check(shut.Cells.Count==75 && shut.Gaps==0,"closed cabin "+shut.Cells.Count+" m3, "+shut.Gaps+" gaps");
        put(3,1,0,false);put(3,2,0,false);
        var bare=Climate.Explore(w,vent);
        Check(bare.Cells.Count==77 && bare.Gaps==2,"open door "+bare.Cells.Count+" m3, "+bare.Gaps+" gaps");
        // A wide roof out front, 5 deep and 13 wide, with posts at the corners.
        for(int x=-3;x<=9;x++)for(int z=-5;z<0;z++)put(x,4,z,true);
        for(int y=1;y<4;y++){put(-3,y,-5,true);put(9,y,-5,true);}
        var deep=Climate.Explore(w,vent);
        Check(deep.Cells.Count==77 && deep.Gaps==2,"open door onto a deep porch "+deep.Cells.Count+" m3, "+deep.Gaps+" gaps");
        Check(Climate.Explore(w,from+new Vector3i(3,2,-3)).Fault!=null,"a vent out on the porch is outdoors");
        // A window as well, and a second door straight across: still one room.
        put(0,2,3,false);put(3,1,6,false);put(3,2,6,false);
        var airy=Climate.Explore(w,vent);
        Check(airy.Fault==null && airy.Cells.Count==80 && airy.Gaps==5,"two doors and a window "+airy.Cells.Count+" m3, "+airy.Gaps+" gaps "+airy.Fault);
        // Closing in the porch makes it part of the room.
        for(int x=-3;x<=9;x++)for(int y=1;y<4;y++)put(x,y,-5,true);
        for(int z=-4;z<0;z++)for(int y=1;y<4;y++){put(-3,y,z,true);put(9,y,z,true);}
        for(int x=-3;x<=9;x++)for(int z=-5;z<0;z++)put(x,0,z,true);
        for(int x=-3;x<=9;x++)if(x<0 || x>6)for(int y=1;y<4;y++)put(x,y,0,true);
        var hall=Climate.Explore(w,vent);
        Check(hall.Cells.Count==80+11*3*4 && hall.Gaps==3,"a walled porch joins the room "+hall.Cells.Count+" m3, "+hall.Gaps+" gaps");
        foreach(var p in made)w.SetBlock(p,BlockValue.Air,false,false);
    }
    // What a found house looks like: windows, eaves along a long wall, a hole in the roof. Each opening counts once.
    void Openings(){
        var from=new Vector3i(X-25,120,Z+20);var made=new List<Vector3i>();
        Action<int,int,int,string> put=(x,y,z,name)=>{
            var v=name==null?BlockValue.Air:Block.GetBlockValue(name);
            Check(name==null || !v.isair,"there is a "+name);
            var p=from+new Vector3i(x,y,z);w.SetBlock(p,v,false,false);made.Add(p);
        };
        var stone=Block.GetBlockValue("concreteShapes:cube");
        for(int x=0;x<=20;x++)for(int y=0;y<=4;y++)for(int z=0;z<=6;z++)if(x==0 || y==0 || z==0 || x==20 || y==4 || z==6){var p=from+new Vector3i(x,y,z);w.SetBlock(p,stone,false,false);made.Add(p);}
        var vent=from+new Vector3i(4,2,3);
        Func<int> gaps=()=>{var s=Climate.Explore(w,vent);Check(s!=null && s.Fault==null && s.Cells.Count>=19*3*5 && s.Cells.Count<19*3*5+12,"the long house is one room "+(s==null?"unloaded":s.Cells.Count+" "+s.Fault));return s.Gaps;};
        Check(gaps()==0,"a closed long house has no gaps");
        foreach(var glass in new[]{"woodShapes:window01","woodShapes:windowCentered","woodShapes:windowStoreOneSidedFull","woodShapes:windowBoarded"}){put(10,2,0,glass);int n=gaps();Check(n==0,glass+" keeps the air in, "+n);}
        put(10,2,0,"woodShapes:window01Broken");Check(gaps()==1,"a broken window is one gap");
        for(int x=-1;x<=21;x++)put(x,4,-1,"concreteShapes:cube");
        int eaves=gaps();Check(eaves==1,"and still one under a long eave, "+eaves);
        put(4,2,0,"woodShapes:window01Broken");put(16,2,6,"woodShapes:window01Broken");
        int three=gaps();Check(three==3,"three broken windows are three gaps, "+three);
        // The red frames sit on the openings themselves, and a broken message draws nothing.
        var open=Climate.Explore(w,vent);
        var lines=open.Openings.Select(o=>LeakView.Write(o.Key,o.Value)).ToArray();
        Vector3i cell;int face;
        Check(lines.Length==3 && lines.All(l=>LeakView.Read(l,out cell,out face)),"every gap has its frame, "+String.Join(" ",lines));
        Check(open.Openings.All(o=>open.Cells.Contains(o.Key) && !open.Cells.Contains(o.Key+Rooms.Steps[o.Value])),"each frame has the room on one side only");
        Check(open.Openings.Select(o=>o.Value).OrderBy(f=>f).SequenceEqual(new[]{2,4,4}),"two face south and one north");
        foreach(var l in new[]{"L","L1,2,3","L1,2,3/6","L1,2,3/x","Lfoo/2","L/2"})Check(!LeakView.Read(l,out cell,out face),"refuses "+l);
        put(12,4,3,null);
        int roof=gaps();Check(roof==4,"a hole in the roof adds one, "+roof);
        put(12,4,3,"woodShapes:cubeHalf");put(4,2,0,"woodShapes:ramp");put(16,2,6,"concreteShapes:cube");put(10,2,0,"concreteShapes:cube");
        int joints=gaps();Check(joints==0,"half blocks and ramps in the walls are joints, not holes, "+joints);
        put(4,2,0,"woodShapes:windowTopRound");
        int bare=gaps();Check(bare>0,"a window frame without glass is a hole, "+bare);
        foreach(var p in made)w.SetBlock(p,BlockValue.Air,false,false);
    }
    // A hall bigger than the old limit, the same hall past the new one, and how long the server needs to measure it.
    void Big(){
        var from=new Vector3i(X-20,120,Z-20);var made=new List<Vector3i>();var stone=Block.GetBlockValue("concreteShapes:cube");
        Action<int,int,int> box=(x,y,z)=>{
            for(int i=0;i<=x+1;i++)for(int j=0;j<=y+1;j++)for(int k=0;k<=z+1;k++)
                if(i==0 || j==0 || k==0 || i==x+1 || j==y+1 || k==z+1){var p=from+new Vector3i(i,j,k);w.SetBlock(p,stone,false,false);made.Add(p);}
        };
        Check(w.GetChunkFromWorldPos(from)!=null && w.GetChunkFromWorldPos(from+new Vector3i(50,0,50))!=null,"ground for the big hall is loaded");
        box(40,10,28);
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var s=Climate.Explore(w,from+new Vector3i(5,5,5));
        double first=clock.Elapsed.TotalMilliseconds;
        Check(s.Fault==null && s.Cells.Count==11200 && s.Gaps==0,"a sealed hall of 11,200 cubic metres is one room "+s.Cells.Count+" "+s.Fault);
        clock.Restart();for(int i=0;i<10;i++)s=Climate.Explore(w,from+new Vector3i(5,5,5));
        double ms=clock.Elapsed.TotalMilliseconds/10;
        Debug.Log("[lab] measuring 11,200 cubic metres takes "+ms.ToString("0.0")+" ms, the first time "+first.ToString("0.0")+" ms");
        Check(ms<40,"which is quick enough for a server");
        foreach(var p in made)w.SetBlock(p,BlockValue.Air,false,false);made.Clear();
        box(42,10,40);
        clock.Restart();s=Climate.Explore(w,from+new Vector3i(5,5,5));ms=clock.Elapsed.TotalMilliseconds;
        Debug.Log("[lab] giving up on a room past the limit takes "+ms.ToString("0.0")+" ms");
        Check(ms<100,"also quick enough, once every few seconds");
        Check(s.Fault!=null && s.Fault.Contains("12,000") && s.Cells.Count==0 && s.Tried>=12000,"past 12,000 it says so: "+s.Fault);
        foreach(var p in made)w.SetBlock(p,BlockValue.Air,false,false);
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
            door=new Vector3i(X+2,Y,Z-1);dial=new Vector3i(X+4,Y+1,Z+2);ventA=new Vector3i(X,Y+2,Z+2);ventB=new Vector3i(X,Y+2,Z+8);
            ac=new Vector3i(X+8,Y,Z);pump=new Vector3i(X+8,Y,Z+3);gas=new Vector3i(X+4,Y,Z+9);gen=new Vector3i(X+12,Y,Z+6);
            if(!File.Exists(marker)){First();Porch();Review();File.WriteAllText(marker,Y.ToString());}else Second();
            Debug.Log("[lab] PASS");
        }catch(Exception e){Debug.Log("[lab] FAIL "+e);}
        w=null;Application.Quit();
    }
    void Put(Vector3i p,string name){w.SetBlock(p,Block.GetBlockValue(name),true,true);}
    void Machine(Vector3i p,string name){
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
            if(src!=null)src.SetOwner(owner.id);
        }
        Climate.Placed(p,w.GetBlock(p),owner.id);
    }
    void Wire(Vector3i from,Vector3i to){((TileEntityPowered)w.GetTileEntity(to)).SetParentWithWireTool((TileEntityPowered)w.GetTileEntity(from),-1);}
    void Look(){foreach(var v in new[]{ventA,ventB})if(Part(v)!=null)Climate.Survey(w,Book,Part(v));}
    void Run(int seconds){
        for(int i=0;i<seconds;i++){
            if(i%5==0)Look();
            Climate.Step(w,Book,1);
            for(int n=0;n<3;n++)((PowerSource)Node(gen)).Update();
        }
    }
    void Open(bool open){
        TileEntityComposite te;
        var v=w.GetBlock(door);
        Check(((BlockCompositeTileEntity)v.Block).TryGetTileEntity(door,v,out te),"door is real");
        te.GetFeature<TEFeatureDoor>().SetOpen(open,false);
        Look();
    }
    Dictionary<string,string> Press(Fake who,Vector3i where,string act,bool ok=true){
        var d=Panel.Handle(Book,who,"climate",where,0,act);
        if((d["said_rgb"]=="121,206,110")!=ok)throw new Exception(act+" answered "+d["said"]);
        Debug.Log("[lab] "+act+" > "+d["said"]);
        return d;
    }
    string Tool(Vector3i from,Vector3i to,bool ok=true){
        owner.at=to.ToVector3();
        var d=Panel.Handle(Book,owner,"duct",to,0,from==to?"cut":"link:"+HandymanMod.Key(from));
        Debug.Log("[lab] tool > "+d["said"]);
        if((d["ok"]=="true")!=ok)throw new Exception("duct tool answered "+d["said"]);
        return d["said"];
    }
    static double Heat(Vector3i vent){return Part(vent).Heat;}
    string Note(string name){
        var d=Panel.Page(Book,owner,"climate",dial,0,null,true);
        for(int i=0;i<Panel.Rows;i++)if(d.ContainsKey("r"+i) && d["r"+i].StartsWith(name))return d["r"+i+"_note"];
        return "";
    }
    void Build(){
        for(int x=X-1;x<=X+5;x++)for(int y=Y-1;y<=Y+3;y++)for(int z=Z-1;z<=Z+11;z++){
            bool shell=x==X-1 || x==X+5 || y==Y-1 || y==Y+3 || z==Z-1 || z==Z+11 || z==Z+5;
            w.SetBlock(new Vector3i(x,y,z),shell?Block.GetBlockValue("concreteShapes:cube"):BlockValue.Air,true,true);
        }
        w.SetBlock(door+Vector3i.up,BlockValue.Air,true,true);w.SetBlock(door,BlockValue.Air,true,true);
        Put(door,"commercialDoorV1White");
        for(int x=X+7;x<=X+16;x++)for(int z=Z-1;z<=Z+11;z++)Put(new Vector3i(x,Y-1,z),"concreteShapes:cube");
        Machine(dial,"hmThermostat");Machine(ventA,"hmVent");Machine(ventB,"hmVent");
        Machine(gen,"hmIndustrialGenerator");Machine(ac,"hmAirConditioner");Machine(pump,"hmHeatPump");Machine(gas,"hmFurnace");
        foreach(var u in new[]{ac,pump,gas})Wire(gen,u);
        var g=(PowerGenerator)Node(gen);
        g.SetSlots(Enumerable.Range(0,g.Stacks.Length).Select(n=>new ItemStack(new ItemValue(ItemClass.GetItem("smallEngine").type,6,6),1)).ToArray());
        g.CurrentFuel=g.MaxFuel;g.IsOn=true;
    }
    void First(){
        Debug.Log("[lab] stock weather here "+Climate.Weather(new ClimatePart{X=X,Y=60,Z=Z})+" biome "+w.GetBiome(X,Z).m_sBiomeName);
        WeatherManager.forceTemperature=30;
        Build();
        Check(Book.Climate.Count==6,"all equipment is registered "+Book.Climate.Count);
        Check(Climate.Snag(Part(ac))!="Needs a power wire","units are wired");
        Look();
        var tool=ItemClass.GetItemClass("hmDuctTool");
        Check(tool!=null && tool.Actions[0] is ItemActionHmDuct && tool.Actions[1] is ItemActionHmDuct,"the duct tool is loaded");
        // Nothing joins by itself. The duct tool makes every link.
        Run(60);
        Check(!Climate.Running(Part(pump)) && Climate.Snag(Part(pump)).StartsWith("Not linked"),"an unlinked unit rests: "+Climate.Snag(Part(pump)));
        Check(Panel.Page(Book,owner,"climate",dial,0,null,true)["next"].Contains("Duct Tool"),"screen points to the tool");
        // Any order works. Here the vents and thermostat come first, and the unit last.
        Tool(pump,ac,false);Tool(ventA,ventB);Tool(ventA,dial);
        Check(!Book.Served(Part(ventA)),"a waiting vent has no air");
        Tool(dial,pump);Look();
        Check(Book.Served(Part(ventA)) && Book.Served(Part(ventB)) && Book.ThermostatFor(Part(ventB))==Part(dial),"its duct runs once the unit joins");
        // A blast tears a duct, air stops, and the tool mends it.
        var cells=DuctRoute.Cells(DuctRoute.Read(Part(ventA).Path));var mid=cells[cells.Count/2];
        Book.TakeNotices(owner.id.CombinedString);
        // A real explosion through the game, too weak to hurt the house.
        var boom=new ExplosionData{BlockRadius=1,EntityRadius=1,BlockDamage=0,EntityDamage=0,BlastPower=0,BlockTags="",IgnoreHeatMap=true};
        GameManager.Instance.ExplosionServer(new Vector3(mid.X+.5f,mid.Y+.5f,mid.Z+.5f),new Vector3i(mid.X,mid.Y,mid.Z),Quaternion.identity,boom,-1,0,false,null);
        Check(Part(ventA).Break>0 && !Book.Served(Part(ventA)) && !Book.Served(Part(ventB)) && Book.TakeNotices(owner.id.CombinedString).Length>0,"a blast breaks the duct for every vent behind it");
        Check(Note("Room 1").Contains("broken"),"screen says so: "+Note("Room 1"));
        owner.at=ventA.ToVector3();Check(Panel.Handle(Book,owner,"duct",ventA,0,"fix")["said"]=="Duct repaired." && Book.Served(Part(ventB)),"one click repairs it");
        // And a real beating for the block the duct hangs from.
        var above=new Vector3i(mid.X,mid.Y+1,mid.Z);var roof=w.GetBlock(above);
        Put(above,"woodShapes:cube");
        for(int i=0;i<6 && !w.GetBlock(above).isair;i++){var v=w.GetBlock(above);v.Block.DamageBlock(w,new BlockValueRef(above),v,100000,-1,null,false,true);}
        Check(w.GetBlock(above).isair,"the ceiling block is gone");
        Hazards.Tick();
        Check(Part(ventA).Break>0,"a smashed ceiling brings the duct down");w.SetBlock(above,roof,true,true);Tool(pump,ventA);Check(Part(ventA).Break==0,"linking again repairs it too");
        w.SetBlock(above,BlockValue.Air,true,true);Hazards.Tick();Check(Part(ventA).Break==0,"taking a block away gently leaves the duct alone");w.SetBlock(above,roof,true,true);
        // A line on poles comes down and can be put back.
        var one=new Vector3i(X+10,Y,Z+10);var two=new Vector3i(X+15,Y,Z+10);
        Machine(one,"hmTransmissionPole");Machine(two,"hmTransmissionPole");Wire(gen,one);Wire(one,two);
        Check(Hazards.On && Hazards.Span(Node(two)) && Hazards.Chance(5)==0 && Hazards.Chance(100)==.2,"only long spans are at risk");
        Hazards.Fall(Node(two));
        Check(Node(two).Parent==null && Node(one).Parent!=null && Book.TakeNotices(owner.id.CombinedString).Any(t=>t.Contains("brought down")),"a fallen line is reported");
        Wire(one,two);Check(Node(two).Parent==Node(one),"and reconnected");
        // Storms only trouble long lines: a 40 m span comes down sooner or later, one line at a time, and the short ones hold.
        var far=new Vector3i(X-18,Y,Z+10);Machine(far,"hmTransmissionPole");Wire(two,far);
        var falling=(System.Collections.IList)typeof(Hazards).GetField("falling",BindingFlags.NonPublic|BindingFlags.Static).GetValue(null);
        var sky=WeatherManager.Instance.biomeWeather.First(b=>b.biomeDefinition!=null && b.biomeDefinition.m_sBiomeName==w.GetBiome(far.x,far.z).m_sBiomeName);
        int storm=0;
        for(;storm<400 && falling.Count==0;storm++){sky.stormState=0;Hazards.Tick();sky.stormState=2;Hazards.Tick();}
        Check(falling.Count==1,"a storm catches the long line after "+storm+" tries");
        Hazards.Tick();Check(Node(far).Parent==Node(two),"it falls during the storm, not at once");
        var due=falling[0].GetType().GetField("at",BindingFlags.NonPublic|BindingFlags.Instance);
        // Rewired before it fell: the new line is not the one the storm loosened.
        Wire(one,far);due.SetValue(falling[0],0f);Hazards.Tick();
        Check(falling.Count==0 && Node(far).Parent==Node(one),"a replaced line stays up");
        Wire(two,far);
        for(storm=0;storm<400 && falling.Count==0;storm++){sky.stormState=0;Hazards.Tick();sky.stormState=2;Hazards.Tick();}
        due.SetValue(falling[0],0f);
        Hazards.Tick();sky.stormState=0;Hazards.Tick();
        Check(Node(far).Parent==null && Node(two).Parent==Node(one),"only the long span falls");
        w.SetBlock(far,BlockValue.Air,true,true);
        w.SetBlock(two,BlockValue.Air,true,true);w.SetBlock(one,BlockValue.Air,true,true);
        foreach(var part in new[]{dial,ventA,ventB,pump})Tool(part,part);
        foreach(var u in new[]{pump,ac,gas})Tool(u,dial);
        Tool(pump,ventA);Tool(ventA,ventB);Tool(ventB,ventA,false);
        var duct=DuctRoute.Read(Part(ventA).Path);var back=Climate.Behind(w,Part(ventA));
        Check(duct[0].Equals(new Cell(pump.x,pump.y+1,pump.z)) && duct[duct.Count-1].Equals(new Cell(back.x,back.y,back.z)),"the duct runs from the unit to the wall behind the vent: "+Part(ventA).Path);
        // Between the outside wall and the vents, nothing may show in the rooms.
        // These vents hang free, so the ends of each duct have to be in the open.
        Func<ClimatePart,Cell[]> bare=v=>DuctRoute.Cells(DuctRoute.Read(v.Path)).Where(c=>!c.Equals(DuctRoute.Read(v.Path)[0]) && !c.Equals(DuctRoute.Read(v.Path).Last()) && c.X>=X && c.X<=X+4 && c.Y>=Y && c.Y<=Y+2 && c.Z>=Z && c.Z<=Z+10 && w.GetBlock(new Vector3i(c.X,c.Y,c.Z)).isair).ToArray();
        Check(bare(Part(ventA)).Length==0 && bare(Part(ventB)).Length==0,"ducts stay inside the walls: "+Part(ventA).Path+" and "+Part(ventB).Path);
        // A duct from before hung in the room. It moves into the walls by itself.
        string good=Part(ventA).Path;int within=Part(ventA).Inside,beyond=Part(ventA).Outdoors;
        var old=Part(ventA);old.Laid=0;old.Path=DuctRoute.Write(new List<Cell>{new Cell(pump.x,pump.y+1,pump.z),new Cell(X+2,pump.y+1,pump.z),new Cell(back.x,back.y,back.z)});
        for(int i=0;i<3;i++)Climate.Renew(w,Book);
        Check(old.Path==good && old.Inside==within && old.Outdoors==beyond && old.Laid==DuctRoute.Rules && Book.Served(Part(ventB)),"an older duct is laid again inside the walls");
        Tool(pump,ventA); // Clicking a finished link again is harmless.
        Check(old.Path==good && Book.Served(Part(ventB)),"and keeps a good route");
        Check(Part(ventA).Outdoors>0 && Part(ventB).Outdoors<=Part(ventA).Outdoors && Book.LossTo(Part(ventB))>Book.LossTo(Part(ventA)) && Book.LossTo(Part(ventB))<.3,"longer ducts lose more, "+Book.LossTo(Part(ventA)).ToString("0.000")+" and "+Book.LossTo(Part(ventB)).ToString("0.000"));
        owner.at=dial.ToVector3();guest.at=owner.at;
        Check(Panel.Handle(Book,guest,"duct",dial,0,"cut")["ok"]!="true" && Book.ThermostatFor(Part(ventB))==Part(dial),"strangers cannot cut ducts");
        Part(ventA).Heat=Part(ventB).Heat=40;
        var a=Part(ventA);
        Check(a.Room!=null && a.Gaps==0 && a.Cells==75,"closed door seals a 5 x 3 x 5 room, cells "+a.Cells+" gaps "+a.Gaps+" walls "+a.Walls+" fault "+Climate.RoomFault(a));
        Check(Part(ventB).Room!=a.Room && Part(ventB).Gaps==0,"a wall separates two rooms");
        Check(Air.Roof()==10 && Math.Abs(Heat(ventA)-40)<.1,"a roof takes ten degrees off the weather "+Heat(ventA));
        Run(400);
        Check(Math.Abs(Heat(ventA)-70)<2.7 && Math.Abs(Heat(ventB)-70)<2.7,"heat pump warms both rooms "+Heat(ventA).ToString("0.0")+" and "+Heat(ventB).ToString("0.0"));
        Check(Climate.Snag(Part(gas))=="Out of gasoline" && Climate.Snag(Part(pump))==null && !Climate.Running(Part(ac)),"only the heat pump works in the cold");
        int peak=0;double sealedWatts=0;
        for(int i=0;i<200;i++){Run(1);sealedWatts+=Climate.Watts(Part(pump))/200.0;peak=Math.Max(peak,((PowerSource)Node(gen)).LastPowerUsed);}
        Check(peak>100,"the generator carries it, peak "+peak+" W");

        // Doors, walls and joined rooms.
        Open(true);
        Check(Part(ventA).Gaps>0 && Part(ventB).Gaps==0,"an open door leaks "+Part(ventA).Gaps);
        double openWatts=0;for(int i=0;i<200;i++){Run(1);openWatts+=Climate.Watts(Part(pump))/200.0;}
        Check(openWatts>sealedWatts*1.7,"an open door costs more, "+sealedWatts.ToString("0")+" W to "+openWatts.ToString("0")+" W, room at "+Heat(ventA).ToString("0.0"));
        Check(Note("Room 1").Contains("gap"),"screen reports the gap: "+Note("Room 1"));
        Part(gas).Fuel=500;string next=Panel.Page(Book,owner,"climate",dial,0,null,true)["next"];Check(next.Contains("Air escapes") && next.Contains(" m "),"and says where: "+next);Part(gas).Fuel=0;
        Open(false);Run(300);
        Check(Part(ventA).Gaps==0 && Heat(ventA)>67,"closing it recovers "+Heat(ventA).ToString("0.0"));
        var hole=new Vector3i(X+2,Y+3,Z+2);
        w.SetBlock(hole,BlockValue.Air,true,true);Look();
        Check(Part(ventA).Gaps>0,"a hole in the roof leaks "+Part(ventA).Gaps);
        Put(hole,"concreteShapes:cube");Look();Check(Part(ventA).Gaps==0,"mending it seals the room");
        var gate=new Vector3i(X+2,Y,Z+5);
        Part(ventA).Heat=50;Part(ventB).Heat=90;double before=70; // Two rooms of the same size.
        w.SetBlock(gate,BlockValue.Air,true,true);Look();
        Check(Part(ventA).Room==Part(ventB).Room && Part(ventA).Cells==151 && Math.Abs(Heat(ventA)-before)<.6,"joined rooms mix their air "+Heat(ventA).ToString("0.0"));
        Put(gate,"concreteShapes:cube");Look();Check(Part(ventA).Room!=Part(ventB).Room,"and separate again");
        foreach(var shape in new[]{"glassBulletproofMaster","woodShapes:cube","steelShapes:cube"}){
            if(Block.GetBlockByName(shape,false)==null)continue;
            Put(gate,shape);Look();Check(Part(ventA).Gaps==0 && Part(ventA).Room!=Part(ventB).Room,"airtight "+shape);
        }

        // Cold snaps, heat waves and the thermostat.
        owner.at=dial.ToVector3();guest.at=owner.at;
        Press(guest,dial,"mode",false);Press(guest,dial,"target:60",false);Press(owner,dial,"target:120",false);
        Press(owner,ventA,"target:62");Run(300);
        Check(Math.Abs(Heat(ventA)-62)<2.7,"any machine opens the same controls, now "+Heat(ventA).ToString("0.0"));
        Press(owner,dial,"target:70");
        WeatherManager.forceTemperature=105;Run(400);
        Check(Math.Abs(Heat(ventA)-70)<2.7 && Climate.Way(Part(dial))<=0,"cools in a heat wave "+Heat(ventA).ToString("0.0"));
        Press(owner,dial,"mode");Run(60);
        Check(Climate.Way(Part(dial))==0 && !Climate.Running(Part(pump)) && !Climate.Running(Part(ac)),"heat mode never cools");
        for(int i=0;i<3;i++)Press(owner,dial,"mode");
        Check(Part(dial).Mode==0,"mode returns to automatic");

        // The furnace takes over in hard frost and burns fuel.
        WeatherManager.forceTemperature=5;
        owner.at=gas.ToVector3();
        Press(owner,gas,"fuel:"+HandymanMod.Key(gas)+",0",false);
        var d=Press(owner,gas,"fuel:"+HandymanMod.Key(gas)+",300");
        Check(d["take"]=="300" && Part(gas).Fuel==300,"the tank takes what the pack holds");
        d=Press(owner,gas,"fuel:"+HandymanMod.Key(gas)+",5000");Check(d["take"]=="700","never more than fits");
        Press(owner,gas,"fuel:"+HandymanMod.Key(gas)+",50",false);
        owner.at=dial.ToVector3()+new Vector3(0,0,-9);Press(owner,dial,"fuel:"+HandymanMod.Key(gas)+",50",false);owner.at=dial.ToVector3();
        Run(300);double tank=Part(gas).Fuel;
        Check(tank<1000 && tank>700 && Math.Abs(Heat(ventA)-70)<3,"furnace holds hard frost, tank "+tank.ToString("0")+", room "+Heat(ventA).ToString("0.0"));

        // A room with too few vents says so.
        var roomy=Part(ventA);int walls=roomy.Walls;roomy.Walls=3000;
        var page=Panel.Page(Book,owner,"climate",dial,0,null,true);
        Check(page["next"].Contains("vents to hold"),"screen asks for more vents: "+page["next"]);
        roomy.Walls=walls;Check(!Panel.Page(Book,owner,"climate",dial,0,null,true)["next"].Contains("vents to hold"),"and stops asking");

        // Supply trouble.
        var g=(PowerGenerator)Node(gen);
        double warm=Heat(ventA);tank=Part(gas).Fuel;
        g.IsOn=false;g.Update();Run(60);
        Check(Heat(ventA)<warm && Heat(ventA)>warm-12 && Climate.Snag(Part(pump))!=null && Part(gas).Fuel==tank,"without power rooms cool slowly and no fuel burns "+Heat(ventA).ToString("0.0")+", "+Climate.Snag(Part(pump)));
        Run(900);Check(Heat(ventA)<45,"a long outage turns the house cold "+Heat(ventA).ToString("0.0"));
        g.IsOn=true;Run(40);
        Check(Climate.Running(Part(gas)) || Climate.Running(Part(pump)),"units start again by themselves");
        // A supply too small for the heat pump still runs the furnace.
        for(int i=0;i<g.Stacks.Length;i++)g.Stacks[i]=ItemStack.Empty.Clone();
        g.SetSlots(g.Stacks.Select((s,i)=>i==0?new ItemStack(new ItemValue(ItemClass.GetItem("smallEngine").type,1,1),1):ItemStack.Empty.Clone()).ToArray());
        g.OutputPerStack=240;g.SetSlots(g.Stacks);
        WeatherManager.forceTemperature=35;Part(ventA).Heat=Part(ventB).Heat=40;Run(45);
        Check(g.MaxOutput<=150 && !Climate.Running(Part(pump)) && Climate.Running(Part(gas)),"the furnace covers a weak supply of "+g.MaxOutput+" W: "+Climate.Snag(Part(pump)));

        // One ordinary 300 W bank keeps a home cool. The units run gently instead of giving up.
        g.OutputPerStack=600;g.SetSlots(g.Stacks);
        Climate.Ease(Part(pump));Climate.Ease(Part(ac));
        WeatherManager.forceTemperature=100;Part(ventA).Heat=Part(ventB).Heat=90;Run(900);
        Check(g.MaxOutput<=320 && Heat(ventA)<77 && Heat(ventB)<77,"a "+g.MaxOutput+" W supply cools the home to "+Heat(ventA).ToString("0.0"));

        // Who feels it.
        var inside=new Vector3(X+2.5f,Y,Z+2.5f);
        Check(Climate.VentFor(Book,inside)!=null && Climate.VentFor(Book,new Vector3(X+9.5f,Y,Z+.5f))==null,"only people inside feel it");
        Air.Set(true,69);Check(Air.Feel(40)==69 && Air.Feel(70)==70,"a player indoors feels the room");
        Air.Set(true,35);Check(Air.Feel(58)==58,"never worse than shelter alone");
        Air.Set(false,0);Check(Air.Feel(20)==20,"outside is the weather");
        Air.Set(true,70,true);Check(Air.Resting,"rest starts in a pleasant room");
        Air.Set(false,0);Check(!Air.Resting,"and stops at the door");
        Air.Set(true,70,true);Air.Reset();Check(!Air.Resting && Air.Feel(20)==20,"nothing follows a player into another world");
        var stock=typeof(PlayerEntityStats).GetMethod("GetOutsideTemperature");
        Check(HarmonyLib.Harmony.GetPatchInfo(stock)!=null,"the game's own temperature call is connected");
        Check(Air.Swapped==2,"the stock shelter rule is replaced");
        Check(BuffManager.GetBuff("hmComfort")!=null,"comfort effect is loaded");
        g.OutputPerStack=500;g.SetSlots(Enumerable.Range(0,g.Stacks.Length).Select(n=>new ItemStack(new ItemValue(ItemClass.GetItem("smallEngine").type,6,6),1)).ToArray());
        Part(ventA).Heat=70;Run(45);Part(ventA).Heat=70;
        Check(Climate.Restful(Book,Part(ventA)),"a powered room at 70 is restful");
        var stray=new ClimatePart{X=ventA.x,Y=ventA.y+500,Z=ventA.z,Kind=ClimateMath.Vent,Owner="EOS_stranger",Room=Part(ventA).Room,Heat=70};
        Check(Climate.Restful(Book,stray),"a neighbour's vent in the room does not spoil it");
        Part(ventA).Heat=60;Check(!Climate.Restful(Book,Part(ventA)),"a chilly room is not");Part(ventA).Heat=70;
        Part(dial).Mode=3;Check(!Climate.Restful(Book,Part(ventA)),"nor one that is switched off");Part(dial).Mode=0;
        g.IsOn=false;g.Update();Run(3);Part(ventA).Heat=70;Check(!Climate.Restful(Book,Part(ventA)),"nor one without power");g.IsOn=true;

        // Buildings and the ground hold a steadier temperature than the weather.
        WeatherManager.forceTemperature=20;Climate.Norm=60;
        double shell=Climate.Shell(Part(ventA));Check(Math.Abs(shell-54)<.1,"a cold snap reaches a building slowly "+shell.ToString("0.0"));
        double deep=Climate.Shell(w,ventA,12,20);Check(deep>56.5 && deep<58,"a basement hardly notices "+deep.ToString("0.0"));
        Climate.Norm=null;
        int ground=w.GetTerrainHeight(X-10,Z-10);Check(Climate.DepthAt(w,new Vector3i(X-10,ground-9,Z-10))>4 && Climate.DepthAt(w,ventA)==0,"depth is measured from the ground around");
        Winter();
        // Cutting a duct stops the air.
        Tool(ventB,ventB);Check(Book.ThermostatFor(Part(ventB))==null && Book.ThermostatFor(Part(ventA))!=null,"cutting one vent leaves the other");
        Tool(ventA,ventB);
        // Removing equipment.
        w.SetBlockRPC(ac,BlockValue.Air);Climate.Gone(ac);
        Check(Part(ac)==null && Book.Climate.Count==5,"removed equipment is forgotten");
        var bad=Climate.Explore(w,new Vector3i(X+9,Y+1,Z+9));Check(bad.Fault!=null && bad.Fault.StartsWith("Outdoors"),"a vent outdoors says so");
        Part(ventA).Heat=66.5;
        HandymanMod.Flush();
        WeatherManager.forceTemperature=-100;
    }
    // The season sets every biome's temperature, and the game decides between rain and snow from it.
    void Winter(){
        WeatherManager.forceTemperature=-100;
        Check(Outdoors.On && Outdoors.Now!="","seasons are on: "+Outdoors.Now);
        string first=Outdoors.Now;
        for(int season=0;season<4;season++){
            Outdoors.Pick(season);
            Check(Outdoors.Now.StartsWith(Seasons.Names[season]),"calendar moves to "+Outdoors.Now);
            foreach(var b in WeatherManager.Instance.biomeWeather){
                string n=b.biomeDefinition.m_sBiomeName;
                if(Seasons.For(n)==null)continue;
                b.SetWeather("rainheavy");if(n=="snow")b.SetWeather("snowheavy");
                b.parameters[1].value=b.parameters[1].target=80;b.parameters[2].value=b.parameters[2].target=90;
                for(int i=0;i<3000;i++)b.FrameUpdate(true);
                bool snows=b.snowFallParam.target>0,rains=b.rainParam.target>0;
                Debug.Log("[lab] "+Seasons.Names[season]+" "+n+" "+b.parameterFinals[0].ToString("0.0")+"F "+(snows?"snow":rains?"rain":"dry"));
                bool want=n=="snow" || n=="pine_forest" && season==2;
                if(n!="pine_forest" || season==0 || season==2)Check(snows==want && rains!=want,n+" in "+Seasons.Names[season]+(want?" snows":" rains"));
            }
        }
        Book.SeasonShift=0;
    }
    void Porch(){
        var roof=new Vector3i(X+2,Y+3,Z+2);
        // A porch over the front door and the heat pump. Opening the door must not make the pump an indoor unit.
        var porch=new List<Vector3i>();
        for(int x=X-1;x<=X+9;x++)for(int z=Z-5;z<=Z+4;z++)if(x>X+5 || z<Z-1){porch.Add(new Vector3i(x,Y+3,z));if(x<X+7 || z<Z-1)porch.Add(new Vector3i(x,Y-1,z));}
        foreach(var p in porch)Put(p,"concreteShapes:cube");
        Open(true);Look();
        Check(!Climate.Explore(w,ventA).Cells.Contains(pump),"an open door does not make the porch part of the room");
        Check(Climate.Snag(Part(pump))!="Move it outdoors","a heat pump on the porch keeps running with the door open: "+(Climate.Snag(Part(pump))??"running"));
        Check(!Climate.Vented(w,new Vector3i(X+2,Y+1,Z+2)),"a unit in the room itself is still indoors");
        Open(false);
        w.SetBlock(roof,BlockValue.Air,true,true);Check(!Climate.Vented(w,new Vector3i(X+4,Y,Z+3)),"and one hole in the roof does not change that");
        Put(roof,"concreteShapes:cube");
        foreach(var p in porch)w.SetBlock(p,BlockValue.Air,true,true);
        Look();
    }
    // Cases from the 0.4.0 code review.
    void Review(){
        WeatherManager.forceTemperature=30;
        // A shed without a vent is still indoors.
        var shed=new Vector3i(X+13,Y,Z+1);var built=new List<Vector3i>();
        for(int x=-1;x<=1;x++)for(int y=-1;y<=2;y++)for(int z=-1;z<=1;z++)if(x!=0 || z!=0 || y<0 || y>1){var p=shed+new Vector3i(x,y,z);built.Add(p);}
        Machine(shed,"hmHeatPump");Tool(dial,shed);
        var weak=new Vector3i(X+16,Y,Z+3);Machine(weak,"hmIndustrialGenerator");Wire(weak,shed);Climate.Ease(Part(shed));
        Check(Climate.Snag(Part(shed))!="Move it outdoors","a heat pump under the sky is fine");
        foreach(var p in built)Put(p,"concreteShapes:cube");
        Climate.Ease(Part(shed));Check(!Climate.Vented(w,shed) && Climate.Snag(Part(shed))=="Move it outdoors","a sealed shed without a vent counts as indoors");
        foreach(var p in built)if(p.y>=Y)w.SetBlock(p,BlockValue.Air,true,true);
        Climate.Ease(Part(shed));
        // Two heat pumps on two supplies. The one with power must not keep the other from asking for less.
        var g=(PowerGenerator)Node(gen);g.OutputPerStack=600;g.SetSlots(g.Stacks.Select(s=>new ItemStack(new ItemValue(ItemClass.GetItem("smallEngine").type,6,6),1)).ToArray());g.CurrentFuel=g.MaxFuel;g.IsOn=true;
        var small=(PowerGenerator)Node(weak);small.OutputPerStack=300;
        small.SetSlots(small.Stacks.Select((s,i)=>i==0?new ItemStack(new ItemValue(ItemClass.GetItem("smallEngine").type,1,1),1):ItemStack.Empty.Clone()).ToArray());
        small.CurrentFuel=small.MaxFuel;small.IsOn=true;
        Press(owner,dial,"target:80");double tank=Part(gas).Fuel;Part(gas).Fuel=0;
        foreach(var p in new[]{pump,shed})Climate.Ease(Part(p));
        int both=0;
        for(int i=0;i<240;i++){
            if(i%5==0)Look();
            Part(ventA).Heat=Part(ventB).Heat=55; // Kept cold, so both are always wanted.
            Climate.Step(w,Book,1);
            for(int n=0;n<3;n++){g.Update();small.Update();}
            if(Climate.Running(Part(pump)) && Climate.Running(Part(shed)))both++;
        }
        Check(both>60,"a second heat pump on a weak "+small.MaxOutput+" W supply runs gently beside the first, "+both+" s of 240, "+(Climate.Snag(Part(shed))??"running"));
        // One torn duct in a room with two vents.
        var spare=new Vector3i(X,Y+2,Z);Machine(spare,"hmVent");Tool(pump,spare);Look();
        Part(spare).Break=2;
        Check(Note("Room 1").Contains("roken"),"a broken duct shows even if the room has another vent: "+Note("Room 1"));
        Part(spare).Break=0;Part(ventA).Break=2;Check(Note("Room 1").Contains("roken"),"whichever vent it is");
        Part(ventA).Break=0;
        // A collapse smashes hundreds of blocks in one go.
        var many=Enumerable.Range(0,500).Select(i=>new Vector3i(X+i%25,Y+i/25%8,Z+i/200)).ToArray();
        var clock=System.Diagnostics.Stopwatch.StartNew();Climate.Smashed(many);long ms=clock.ElapsedMilliseconds;
        Check(ms<500 && Part(ventA).Break>0,"500 smashed blocks are handled together in "+ms+" ms");
        Climate.Smashed(new Vector3i[0]);
        foreach(var v in new[]{ventA,ventB,spare})if(Part(v)!=null)Part(v).Break=0;
        foreach(var p in new[]{spare,shed,weak}){w.SetBlockRPC(p,BlockValue.Air);Climate.Gone(p);}
        foreach(var p in built)w.SetBlock(p,BlockValue.Air,true,true);
        Press(owner,dial,"target:70");Look();
        Check(Book.Climate.Count==5,"the test equipment is gone again");
        Part(gas).Fuel=tank;Part(ventA).Heat=66.5;HandymanMod.Flush();
        WeatherManager.forceTemperature=-100;
    }
    void Second(){
        WeatherManager.forceTemperature=30;
        Check(Book.Climate.Count==5 && Part(dial)!=null && Part(gas).Fuel>300,"equipment and fuel survive a restart");
        Check(Book.ThermostatFor(Part(ventB))==Part(dial) && Part(ventA).Path!=null,"links and ducts survive a restart");
        Check(Math.Abs(Heat(ventA)-66.5)<6,"rooms keep their warmth over a restart "+Heat(ventA).ToString("0.0"));
        var g=(PowerGenerator)Node(gen);
        Check(g!=null && Node(pump)!=null && Node(pump).Parent==g,"wiring survives");
        g.SetSlots(Enumerable.Range(0,g.Stacks.Length).Select(n=>new ItemStack(new ItemValue(ItemClass.GetItem("smallEngine").type,6,6),1)).ToArray());
        g.CurrentFuel=g.MaxFuel;g.IsOn=true;
        Run(300);
        Check(Part(ventA).Cells==75 && Part(ventA).Gaps==0 && Math.Abs(Heat(ventA)-70)<2.7,"climate control carries on after a restart "+Heat(ventA).ToString("0.0"));
        var clock=System.Diagnostics.Stopwatch.StartNew();
        for(int i=0;i<100;i++)Climate.Explore(w,ventA);
        Debug.Log("[lab] measuring a 75 cell room takes "+(clock.Elapsed.TotalMilliseconds/100).ToString("0.000")+" ms");
        clock.Restart();for(int i=0;i<1000;i++)Climate.Step(w,Book,1);
        Debug.Log("[lab] one climate step takes "+(clock.Elapsed.TotalMilliseconds/1000).ToString("0.000")+" ms");
        Porches();Openings();Big();
        WeatherManager.forceTemperature=-100;
    }
}
