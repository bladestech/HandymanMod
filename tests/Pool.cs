using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Handyman;
using UnityEngine;

// A physical plant: switchboard, solar bank, battery bank and industrial bank feeding one metered customer.
public class Lab : IModApi {
    World w;
    string marker;
    float next;
    static readonly string[] blocks={"hmSwitchboard","hmGridSolar","hmGridBattery","hmIndustrialGenerator","hmServiceMeter","industrialLight01_player","hmGridSolar"};
    static readonly Vector3i[] points={new Vector3i(1708,45,1800),new Vector3i(1700,45,1810),new Vector3i(1708,45,1812),new Vector3i(1714,45,1810),
        new Vector3i(1708,45,1792),new Vector3i(1708,45,1786),new Vector3i(1700,45,1820)};
    readonly Platform.Local.UserIdentifierLocal op=new Platform.Local.UserIdentifierLocal("PlantOwner");
    static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);Debug.Log("[lab] ok "+msg);}
    static PowerItem Node(int i){return PowerManager.Instance.GetPowerItemByWorldPos(points[i]);}
    PowerGenerator board,engine;PowerSolarPanel sun;PowerBatteryBank cells;PowerItem lamp;
    UtilityBook book;
    bool lightTest;
    readonly Vector3i[] sky=new Vector3i[2];
    public void InitMod(Mod m){
        if(GamePrefs.GetString(EnumGamePrefs.GameName)!="HandymanAlphaLab")return;
        marker=Path.Combine(m.Path,"built");
        ModEvents.GameStartDone.RegisterHandler(Start);
        ModEvents.GameUpdate.RegisterHandler(Update);
    }
    void Start(ref ModEvents.SGameStartDoneData data){
        w=GameManager.Instance.World;
        if(!File.Exists(marker))w.m_ChunkManager.AddChunkObserver(new Vector3(1708,45,1802),false,6,-1);
        next=Time.realtimeSinceStartup+4;
    }
    static ItemStack[] Fill(PowerSource s,string item){
        return Enumerable.Range(0,s.Stacks.Length).Select(i=>new ItemStack(new ItemValue(ItemClass.GetItem(item).type,6,6),1)).ToArray();
    }
    void Build(){
        for(int i=0;i<points.Length;i++){
            var p=points[i];
            w.SetBlock(p,Block.GetBlockValue(blocks[i]),true,true);
            var te=(TileEntityPowered)w.GetTileEntity(p);
            if(te==null){
                var chunk=(Chunk)w.GetChunkFromWorldPos(p);
                var kind=w.GetBlock(p).Block;
                te=kind is BlockPowerSource?((BlockPowerSource)kind).CreateTileEntity(chunk):((BlockPowered)kind).CreateTileEntity(chunk);
                te.localChunkPos=new Vector3i(p.x & 15,p.y,p.z & 15);
                te.IsPlayerPlaced=true;
                te.InitializePowerData();
                chunk.AddTileEntity(te);
            }else te.InitializePowerData();
            var src=te as TileEntityPowerSource;
            if(src!=null)src.SetOwner(op);
        }
        ((TileEntityPowered)w.GetTileEntity(points[4])).SetParentWithWireTool((TileEntityPowered)w.GetTileEntity(points[0]),-1);
        ((TileEntityPowered)w.GetTileEntity(points[5])).SetParentWithWireTool((TileEntityPowered)w.GetTileEntity(points[4]),-1);
    }
    void Find(){
        board=(PowerGenerator)Node(0);sun=(PowerSolarPanel)Node(1);cells=(PowerBatteryBank)Node(2);engine=(PowerGenerator)Node(3);lamp=Node(5);
        Sun(true);
    }
    void Sun(bool on){sun.lightUpdateTime=Time.time+100000;sun.HasLight=on;}
    void Load(int watts){lamp.RequiredPower=(ushort)watts;lamp.SendHasLocalChangesToRoot();}
    static double Worn(PowerBatteryBank b){return b.Stacks.Sum(s=>s.IsEmpty()?0:(double)s.itemValue.UseTimes);}
    double Stored(){return cells.CurrentPower-Worn(cells)*cells.OutputPerCharge;}
    double Fuel(){return engine.CurrentPower+engine.CurrentFuel*(double)engine.OutputPerFuel;}
    // Vary the order in which the game would reach each source. Every update must balance.
    void Run(int n,string label,bool expectLight,int load){
        long meter=HandymanMod.Total(points[4]),loss=HandymanMod.Loss(points[4]);
        long paid=1000*UtilityBook.Unit-book.For("poolBuyer").Balance;
        for(int t=0;t<n;t++){
            double stored=Stored(),fuel=Fuel();
            var all=new PowerSource[]{board,sun,cells,engine};
            for(int i=0;i<4;i++)all[(i+t)%4].Update();
            int used=board.LastPowerUsed;
            int fromCells=(int)Math.Round(stored-Stored()),fromFuel=(int)Math.Round(fuel-Fuel());
            int charging=0;
            if(fromCells<0){charging=sun.LastPowerUsed-used;fromCells=0;}
            else if(cells.LastPowerUsed==0 && sun.LastPowerUsed>used)charging=sun.LastPowerUsed-used;
            if(sun.LastPowerUsed-charging+fromCells+fromFuel!=used || sun.LastPowerUsed>(sun.HasLight && sun.IsOn?sun.MaxOutput:0))
                throw new Exception(label+" does not balance at "+t+": used "+used+" sun "+sun.LastPowerUsed+" cells "+fromCells+" fuel "+fromFuel+" charging "+charging);
            if(lamp.IsPowered!=expectLight)throw new Exception(label+" lamp at "+t+" is "+lamp.IsPowered);
        }
        meter=HandymanMod.Total(points[4])-meter;loss=HandymanMod.Loss(points[4])-loss;
        paid=1000*UtilityBook.Unit-book.For("poolBuyer").Balance-paid;
        Debug.Log("[lab] "+label+" | "+PlantPool.Describe(board)+" | metered "+meter+" unbilled "+loss);
        long billed=expectLight?(long)load*n:0;
        if(meter-loss!=billed || paid!=billed)throw new Exception(label+" billing "+meter+"/"+loss+"/"+paid);
        Check(true,label);
    }
    void Update(ref ModEvents.SGameUpdateData data){
        if(w==null || Time.realtimeSinceStartup<next)return;
        next=Time.realtimeSinceStartup+2;
        try{
            book=(UtilityBook)typeof(HandymanMod).GetField("Book",BindingFlags.NonPublic|BindingFlags.Static).GetValue(null);
            if(!File.Exists(marker) && !lightTest){
                if(points.Any(p=>w.GetChunkFromWorldPos(p)==null))return;
                // Compare our wide array with the stock panel under open sky before the main run.
                for(int i=0;i<2;i++){
                    int x=1700+i*10;
                    sky[i]=new Vector3i(x,w.GetHeight(x,1780)+1,1780);
                    w.SetBlock(sky[i],Block.GetBlockValue(i==0?"hmGridSolar":"solarbank"),true,true);
                }
                lightTest=true;next=Time.realtimeSinceStartup+5;
                return;
            }
            if(lightTest){
                var seen=sky.Select(p=>(int)((Chunk)w.GetChunkFromWorldPos(p)).GetLight(p.x&15,p.y,p.z&15,Chunk.LIGHT_TYPE.SUN)).ToArray();
                Debug.Log("[lab] sunlight at grid array "+seen[0]+", stock panel "+seen[1]);
                Check(seen[0]==15 && seen[1]==15,"array does not shade its own sensor");
                foreach(var p in sky)w.SetBlock(p,BlockValue.Air,true,true);
                lightTest=false;
                First();
                File.WriteAllText(marker,"built");
            }else Second();
            Debug.Log("[lab] PASS");
        }catch(Exception e){Debug.Log("[lab] FAIL "+e);}
        w=null;Application.Quit();
    }
    PlantUnit Cell(){return book.Units.Single(u=>u.At(points[2].x,points[2].y,points[2].z));}
    void Bind(int i){PlantOperations.Register(book,w,points[i],op,"East");}
    void First(){
        Build();Find();
        string id=op.CombinedString;
        book.Found(id,"MixedPower");
        sun.SetSlots(Fill(sun,"solarCell"));cells.SetSlots(Fill(cells,"hmGridCell"));engine.SetSlots(Fill(engine,"smallEngine"));
        foreach(var s in cells.Stacks)s.itemValue.UseTimes=500;
        engine.CurrentFuel=500;
        for(int i=0;i<4;i++)Bind(i);
        var stock=points[6]+new Vector3i(0,0,8);
        bool refused=false;
        w.SetBlock(stock,Block.GetBlockValue("generatorbank"),true,true);
        ((TileEntityPowerSource)w.GetTileEntity(stock)).SetOwner(op);
        try{PlantOperations.Register(book,w,stock,op,"East");}catch(InvalidOperationException){refused=true;}
        Check(refused,"stock generator stays outside the plant");
        w.SetBlock(stock,BlockValue.Air,true,true);
        Check(board.IsOn,"switchboard starts when registered");
        bool denied=false;
        try{book.UnregisterUnit(id,points[0].x,points[0].y,points[0].z);Bind(0);PlantOperations.Register(book,w,points[0],op,"East");}catch(InvalidOperationException){denied=true;}
        Check(denied && book.Units.Count==4,"one registration per source");
        Bind(6);
        w.SetBlock(points[6],BlockValue.Air,true,true);
        Check(book.Units.Count==4,"destroyed solar bank leaves the plant");
        string key=HandymanMod.Key(points[4]);
        book.Placed(key,id);book.For("poolBuyer").Balance=1000*UtilityBook.Unit;book.Accept("poolBuyer",book.Offer(id,"poolBuyer",key,1).Number);
        sun.IsOn=true;cells.IsOn=true;engine.IsOn=true;
        PlantPool.Invalidate();
        int s0=sun.MaxOutput,c0=cells.MaxOutput,g0=engine.MaxOutput;
        Debug.Log("[lab] ratings solar "+s0+" battery "+c0+" generator "+g0);
        Check(s0>60 && c0>60 && g0==3000,"source ratings");
        Check(s0==600 && c0==1200,"grid equipment ratings");
        Load(40);
        foreach(var s in new PowerSource[]{board,sun,cells,engine})s.Update();
        long fuel0=engine.CurrentFuel;
        double worn=Worn(cells);long spare=0;
        // Buffer top-ups use charge, so settle first and measure from there.
        for(int i=0;i<3;i++)board.Update();
        worn=Worn(cells);int rest=Cell().Charge;
        for(int i=0;i<400;i++){board.Update();spare+=sun.LastPowerUsed-board.LastPowerUsed;}
        double restored=worn-Worn(cells);
        Debug.Log("[lab] charging in "+spare+" restored "+restored+" steps worth "+restored*360);
        Check(restored>50 && restored*360<=0.8*(spare+rest) && spare==restored*450+Cell().Charge-rest,"surplus solar charges at 80 percent");
        Check(engine.CurrentFuel>=fuel0-1 && engine.LastPowerUsed==0,"engines idle in sunlight");
        Run(50,"solar only",true,40);
        Load(s0+50);Run(50,"solar with battery",true,s0+50);
        Check(sun.LastPowerUsed==s0 && cells.LastPowerUsed==51 && engine.LastPowerUsed==0,"battery fills the gap");
        Load(s0+c0+500);Run(50,"all three sources",true,s0+c0+500);
        Check(engine.LastPowerUsed==501,"generator covers the rest");
        Sun(false);Run(50,"sunset under load",true,s0+c0+500);
        cells.IsOn=false;Run(50,"battery switched off",true,s0+c0+500);
        engine.IsOn=false;Run(20,"no supply",false,0);
        Check(board.IsOn && board.LastPowerUsed==0,"switchboard waits for supply");
        engine.IsOn=true;Run(20,"supply returns",true,s0+c0+500);
        Load(3500);Run(20,"overload",false,0);
        Check(board.LastPowerUsed==3000,"overload uses the full budget");
        cells.IsOn=true;Sun(true);Load(3200);Run(20,"extra sources clear an overload",true,3200);
        // A source with its own line leaves the pool and comes back when unwired.
        var stray=new PowerItem{Parent=engine,RequiredPower=9};
        engine.Children.Add(stray);engine.hasChangesLocal=true;
        Load(100);
        for(int i=0;i<5;i++){engine.Update();board.Update();}
        Check(engine.LastPowerUsed==9 && stray.IsPowered && PlantPool.Budget(board)==s0+c0 && lamp.IsPowered,"separately wired generator serves its own line");
        engine.Children.Clear();engine.hasChangesLocal=true;
        // The same for a solar array that carries more than a plant would ask of it, while the batteries are charging.
        var lone=new PowerItem{Parent=sun,RequiredPower=(ushort)s0};
        sun.Children.Add(lone);sun.hasChangesLocal=true;
        foreach(var s in cells.Stacks)s.itemValue.UseTimes=500;
        for(int i=0;i<30;i++){sun.Update();board.Update();}
        Check(sun.LastPowerUsed==s0 && lone.IsPowered && lamp.IsPowered && PlantPool.Budget(board)==c0+g0,"a separately wired solar array leaves the plant working");
        sun.Children.Clear();sun.hasChangesLocal=true;sun.Update();
        engine.Update();
        Run(20,"generator rejoins",true,100);
        string text=PlantOperations.Summary(book,id,"East");
        Debug.Log("[lab] "+text);
        Check(text.Contains("pooled") && text.Contains("3/3 sources on"),"plant summary");
        Debug.Log("[lab] "+PlantOperations.Bank(book,id,"East",4));
        text=PlantOperations.Plan(book,id,"East",new[]{"3000!","2000?"});
        Debug.Log("[lab] "+text);
        Check(text.Contains("2000? -> no fit"),"planner uses pooled capacity");
        var tile=(TileEntityPowerSource)w.GetTileEntity(points[0]);
        Check(tile.MaxOutput==s0+c0+g0,"switchboard panel shows plant capacity");
        File.WriteAllText(marker+".state",book.For("poolBuyer").Balance+" "+HandymanMod.Total(points[4])+" "+Worn(cells)+" "+engine.CurrentFuel);
    }
    void Second(){
        Check(points.Take(6).All(p=>w.GetChunkFromWorldPos(p)==null),"cold plant");
        Find();
        var state=File.ReadAllText(marker+".state").Split(' ');
        Check(book.For("poolBuyer").Balance==long.Parse(state[0]) && HandymanMod.Total(points[4])==long.Parse(state[1]),"ledger before power after restart");
        Check(Math.Abs(Worn(cells)-double.Parse(state[2]))<1 && engine.CurrentFuel==int.Parse(state[3]),"battery and fuel persisted");
        Check(book.Units.Count==4 && board.IsOn && board.Children.Count==1,"plant registration persisted");
        Load(sun.MaxOutput+cells.MaxOutput+200);
        Run(50,"pooled after restart",true,sun.MaxOutput+cells.MaxOutput+200);
        Check(cells.LastPowerUsed==cells.MaxOutput && engine.LastPowerUsed==201,"dispatch order after restart");
        Sun(false);Load(80);
        Run(50,"night on battery",true,80);
        Check(engine.LastPowerUsed==0,"no fuel burned while the battery holds");
    }
}
