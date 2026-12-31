using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Handyman;
using UnityEngine;

// Builds the show plant: a solar field, an engine hall, a battery yard and a line out to two customers.
// The first run chooses a flat site, builds and saves. A restart checks that everything came back.
public class Lab:IModApi {
    const int X0=-1,X1=41,Z0=-47,Z1=58;
    static readonly Vector3i[] turn={new Vector3i(0,0,1),new Vector3i(1,0,0),new Vector3i(0,0,-1),new Vector3i(-1,0,0)};
    string dir;
    World w;
    Vector3i o;
    PlatformUserIdentifierAbs owner;
    readonly List<Vector3i> machines=new List<Vector3i>(),lights=new List<Vector3i>();
    static void Check(bool ok,string what){if(!ok)throw new Exception(what);Debug.Log("[lab] ok "+what);}

    public void InitMod(Mod m){
        if(!GamePrefs.GetString(EnumGamePrefs.GameName).StartsWith("Handyman"))return;
        dir=m.Path;
        ModEvents.GameStartDone.RegisterHandler(Start);
    }
    void Start(ref ModEvents.SGameStartDoneData d){w=GameManager.Instance.World;ThreadManager.StartCoroutine(Guard(Run()));}
    IEnumerator Guard(IEnumerator inner){
        string end="PASS";
        while(true){
            object next;
            try{if(!inner.MoveNext())break;next=inner.Current;}catch(Exception e){end="FAIL "+e;break;}
            yield return next;
        }
        Debug.Log("[lab] "+end);
        Application.Quit();
    }
    // Level ground without buildings close to the middle of the map.
    Vector3i Survey(){
        var ground=w.ChunkCache.ChunkProvider.GetTerrainGenerator();
        var decor=w.ChunkCache.ChunkProvider.GetDynamicPrefabDecorator();
        var best=Vector3i.zero;float score=float.MaxValue;
        for(int x=-2000;x<=2000;x+=24)for(int z=-2000;z<=2000;z+=24){
            float lo=999,hi=0,sum=0;int n=0;
            for(int i=X0;i<=X1;i+=7)for(int j=Z0;j<=Z1;j+=7){float h=ground.GetTerrainHeightAt(x+i,z+j);lo=Math.Min(lo,h);hi=Math.Max(hi,h);sum+=h;n++;}
            float s=(hi-lo)*10+new Vector2(x,z).magnitude/400;
            if(s>=score || lo<38)continue;
            var hit=new List<PrefabInstance>();
            decor.GetPrefabsAtXZ(x+X0-8,x+X1+8,z+Z0-8,z+Z1+8,hit);
            if(hit.Count>0)continue;
            score=s;best=new Vector3i(x,Mathf.RoundToInt(sum/n),z);
        }
        Debug.Log("[lab] site "+best+" score "+score+" biome "+w.GetBiomeInWorld(best.x,best.z).m_sBiomeName);
        return best;
    }
    Vector3i At(int x,int y,int z){return new Vector3i(o.x+x,o.y+y,o.z+z);}
    void Put(string block,int x,int y,int z,int r=0){
        var v=Block.GetBlockValue(block);
        if(v.isair)throw new Exception("Unknown block "+block);
        v.rotation=(byte)r;
        w.SetBlock(At(x,y,z),v,true,false);
    }
    void Fill(string block,int x0,int x1,int y0,int y1,int z0,int z1){for(int x=x0;x<=x1;x++)for(int y=y0;y<=y1;y++)for(int z=z0;z<=z1;z++)Put(block,x,y,z);}
    void Clear(int x0,int x1,int y0,int y1,int z0,int z1){for(int x=x0;x<=x1;x++)for(int y=y0;y<=y1;y++)for(int z=z0;z<=z1;z++)w.SetBlock(At(x,y,z),BlockValue.Air,true,false);}
    // Cacti and boulders are kept apart from the blocks, so clearing the blocks leaves them standing.
    int Plants(int x0,int z0,int x1,int z1){
        var d=DecoManager.Instance;var found=new List<Vector3i>();
        foreach(var chunk in d.decoChunks.Values)foreach(var list in chunk.decosPerSmallChunks.Values)
            foreach(var p in list)if(p.state!=DecoState.GeneratedInactive && p.pos.x>=o.x+x0 && p.pos.x<=o.x+x1 && p.pos.z>=o.z+z0 && p.pos.z<=o.z+z1)found.Add(p.pos);
        return found.Count;
    }
    void ClearPlants(){
        foreach(var a in new[]{new[]{-2,-6,42,59},new[]{8,-48,24,-6},new[]{19,-48,42,-28}}){
            int before=Plants(a[0],a[1],a[2],a[3]);
            DecoManager.Instance.ClearDecoObjectsInArea(new Vector3i(o.x+a[0],o.y-20,o.z+a[1]),new Vector3i(a[2]-a[0]+1,60,a[3]-a[1]+1));
            Debug.Log("[lab] plants on site "+before+" now "+Plants(a[0],a[1],a[2],a[3]));
        }
    }
    void Level(){
        for(int x=X0;x<=X1;x++)for(int z=Z0;z<=Z1;z++){
            var c=(Chunk)w.GetChunkFromWorldPos(At(x,0,z));
            int cx=(o.x+x)&15,cz=(o.z+z)&15,top=c.GetTerrainHeight(cx,cz);
            var soil=c.GetBlock(cx,top,cz);
            if(!soil.Block.shape.IsTerrain())soil=Block.GetBlockValue("terrForestGround");
            for(int y=o.y+22;y>o.y;y--)if(!c.GetBlock(cx,y,cz).isair)w.SetBlock(new Vector3i(o.x+x,y,o.z+z),BlockValue.Air,true,false);
            for(int y=o.y+22;y>o.y;y--)c.SetDensity(cx,y,cz,MarchingCubes.DensityAir);
            for(int y=Math.Min(top,o.y);y<=o.y;y++){w.SetBlock(new Vector3i(o.x+x,y,o.z+z),soil,true,false);c.SetDensity(cx,y,cz,MarchingCubes.DensityTerrain);}
            c.SetTerrainHeight(cx,cz,(byte)o.y);
        }
        ClearPlants();
    }
    TileEntityPowered Power(string block,int x,int y,int z,int r=0){
        Put(block,x,y,z,r);
        var p=At(x,y,z);
        var te=w.GetTileEntity(p) as TileEntityPowered;
        if(te==null){
            var c=(Chunk)w.GetChunkFromWorldPos(p);var kind=w.GetBlock(p).Block;
            te=kind is BlockPowerSource?((BlockPowerSource)kind).CreateTileEntity(c):((BlockPowered)kind).CreateTileEntity(c);
            te.localChunkPos=new Vector3i(p.x&15,p.y,p.z&15);te.IsPlayerPlaced=true;
            te.InitializePowerData();c.AddTileEntity(te);
        }else te.InitializePowerData();
        var s=te as TileEntityPowerSource;
        if(s!=null)s.SetOwner(owner);
        return te;
    }
    // Wires each block to the one before it, the way a player drags a cable along.
    void Line(TileEntityPowered from,params TileEntityPowered[] chain){foreach(var t in chain){t.SetParentWithWireTool(from,-1);from=t;}}
    TileEntityPowered Light(string block,int x,int y,int z,int r=0){lights.Add(At(x,y,z));return Power(block,x,y,z,r);}
    TileEntityPowered Meter(int x,int y,int z,int r){
        var te=Power("hmServiceMeter",x,y,z,r);
        HandymanMod.Book.Placed(HandymanMod.Key(At(x,y,z)),owner.CombinedString);
        return te;
    }
    TileEntityPowered Panel(int x,int y,int z,int r){
        var p=At(x,y,z);
        var te=Power("hmBreakerPanel",x,y,z,r);
        HandymanMod.Book.RecordOwner(p.x,p.y,p.z,owner.CombinedString);
        return te;
    }
    void Breaker(TileEntityPowered panel,Vector3i line,string name,int limit){
        string home=HandymanMod.Key(panel.ToWorldPos()),at=HandymanMod.Key(line);
        HandymanMod.Book.NameLine(home,at,name);HandymanMod.Book.LimitLine(home,at,limit);
    }
    // The cabin's own climate control. A mild day needs nothing, so change the target to hear it work.
    static readonly Vector3i dial=new Vector3i(25,2,-37),vent=new Vector3i(27,4,-37),vent2=new Vector3i(24,4,-43),cooler=new Vector3i(24,1,-34),pump=new Vector3i(27,1,-34),burner=new Vector3i(28,1,-42);
    void Comfort(TileEntityPowered panel){
        Put("hmThermostat",dial.x,dial.y,dial.z,2);Put("hmVent",vent.x,vent.y,vent.z,2);Put("hmVent",vent2.x,vent2.y,vent2.z,0);
        var a=Power("hmHeatPump",pump.x,pump.y,pump.z);var b=Power("hmAirConditioner",cooler.x,cooler.y,cooler.z);var c=Power("hmFurnace",burner.x,burner.y,burner.z);
        Line(panel,a,b,c);
        foreach(var p in new[]{dial,vent,vent2,pump,cooler,burner})Climate.Placed(o+p,w.GetBlock(o+p),owner);
        var f=o+burner;HandymanMod.Book.ClimateAt(f.x,f.y,f.z).Fuel=600;
        Climate.Survey(w,HandymanMod.Book,Unit(vent));Climate.Survey(w,HandymanMod.Book,Unit(vent2));
        foreach(var pair in new[]{new[]{pump,dial},new[]{cooler,dial},new[]{burner,dial},new[]{pump,vent},new[]{burner,vent2}})
            Debug.Log("[lab] "+Climate.Link(HandymanMod.Book,Unit(dial).Owner,Unit(pair[0]),Unit(pair[1])));
        Breaker(panel,o+pump,"Heating and cooling",2000);
    }
    ClimatePart Unit(Vector3i p){return HandymanMod.Book.ClimateAt(o.x+p.x,o.y+p.y,o.z+p.z);}
    PowerSource Machine(string block,int x,int z,int r,string part,int parts,string plant="East"){
        var te=Power(block,x,1,z,r);
        var s=(PowerSource)te.GetPowerItem();
        if(part!=null)s.SetSlots(Enumerable.Range(0,s.Stacks.Length).Select(i=>i<parts?new ItemStack(new ItemValue(ItemClass.GetItem(part).type,6,6),1):ItemStack.Empty.Clone()).ToArray());
        var g=s as PowerGenerator;
        if(g!=null && part!=null)g.CurrentFuel=g.MaxFuel;
        if(HandymanMod.PlantBlock(s.BlockID)){machines.Add(At(x,1,z));PlantOperations.Register(HandymanMod.Book,w,At(x,1,z),owner,plant);}
        if(!s.IsOn)s.IsOn=true;
        return s;
    }

    void Building(){
        const string wall="corrugatedMetalShapes:cube",base_="concreteShapes:cube",steel="concreteShapes:cube",glass="glassBusinessBlock";
        Fill(base_,4,27,0,0,6,21);
        for(int x=4;x<=27;x++)for(int z=6;z<=21;z++){
            bool ew=x==4 || x==27,ns=z==6 || z==21;
            if(!ew && !ns)continue;
            bool post=ew && ns || ns && (x-4)%23%5==0 && x>4 || ew && (z-6)%5==0;
            for(int y=1;y<=6;y++)Put(post?steel:y<=2?base_:y==5?glass:wall,x,y,z);
        }
        Fill(wall,4,27,7,7,6,21);
        Fill(glass,7,24,7,7,13,14);
        Clear(11,17,1,4,6,6);  // Bay door facing the gate.
        Clear(7,8,1,3,21,21);  // Way out to the panels.
        Fill(base_,12,16,0,0,-46,5);
        for(int x=8;x<=11;x++)Put("controlPanelBase0"+(x-7),x,1,20,2);
        // Battery yard under a light roof.
        Fill(base_,28,38,0,0,7,18);
        foreach(int z in new[]{7,18})foreach(int x in new[]{33,38})for(int y=1;y<=3;y++)Put(steel,x,y,z);
        Fill("corrugatedMetalShapes:plate",32,38,4,4,7,18);
        // Fence with an open gateway.
        for(int y=1;y<=2;y++){
            string f=y==1?"chainlinkFenceBottomRail":"chainlinkFenceTopRail";
            for(int x=0;x<=40;x++){if(x<11 || x>17)Put(f,x,y,0);Put(f,x,y,57);}
            for(int z=1;z<=56;z++){Put(f,0,y,z,1);Put(f,40,y,z,1);}
        }
        // A cabin down the road.
        Fill("woodShapes:cube",22,30,0,0,-44,-36);
        for(int x=22;x<=30;x++)for(int z=-44;z<=-36;z++)if(x==22 || x==30 || z==-44 || z==-36)
            for(int y=1;y<=4;y++)Put(y==3 && (x+z)%4==0?glass:"woodShapes:cube",x,y,z);
        Fill("corrugatedMetalShapes:cube",21,31,5,5,-45,-35);
        Clear(22,22,1,2,-38,-38);
        Put("commercialDoorV1White",22,1,-38,1);
        Fill(base_,23,28,0,0,-35,-33); // Pad for the outdoor units.
        Fill(base_,19,19,1,2,-3,-3); // Carries the street lighting meter.
    }
    void Electrics(){
        var book=HandymanMod.Book;string me=owner.CombinedString;
        book.Found(me,"NorthGrid");
        var board=Power("hmSwitchboard",14,1,20,2);machines.Add(At(14,1,20));
        PlantOperations.Register(book,w,At(14,1,20),owner,"East");
        // Ten arrays across and seven deep fill a 30 by 28 field with walkways. One cell each leaves room to upgrade.
        for(int z=0;z<7;z++)for(int x=0;x<10;x++)Machine("hmGridSolar",3+x*3,29+z*4,0,"solarCell",1);
        foreach(int z in new[]{9,11,13,15}){var b=Machine("hmGridBattery",36,z,3,"hmGridCell",6);foreach(var s in b.Stacks)s.itemValue.UseTimes=s.itemValue.MaxUseTimes*.35f;}
        foreach(int z in new[]{9,13,17})Machine("hmIndustrialGenerator",24,z,3,"smallEngine",6);
        PlantOperations.Neaten(book);
        // Two ordinary generators keep emergency lights on a circuit of their own.
        var a=Machine("generatorbank",7,9,1,"smallEngine",2);var c=Machine("generatorbank",7,14,1,"smallEngine",2);
        Line((TileEntityPowered)a.TileEntity,Light("industrialLight01_player",5,4,9,1));
        Line((TileEntityPowered)c.TileEntity,Light("industrialLight01_player",5,4,14,1));

        // The hall lights hang off a wall panel, one breaker for each row.
        var hall=Panel(5,2,18,1);
        Line(board,hall);
        Line(hall,Light("hmHighBayLight",9,6,17),Light("hmHighBayLight",15,6,17),Light("hmHighBayLight",21,6,17));
        Line(hall,Light("hmHighBayLight",9,6,10),Light("hmHighBayLight",15,6,10),Light("hmHighBayLight",21,6,10));
        Breaker(hall,At(9,6,17),"Back row",250);Breaker(hall,At(9,6,10),"Front row",250);
        Line(board,Light("hmBulkheadLight",9,4,22,0),Light("hmYardLight",1,1,30,1),Light("hmYardLight",1,1,42,1),Light("hmYardLight",1,1,54,1));
        Line(board,Light("hmBulkheadLight",28,3,14,1),Light("hmBulkheadLight",28,3,10,1),Light("hmYardLight",33,1,30,3),Light("hmYardLight",33,1,42,3),Light("hmYardLight",33,1,54,3));
        Line(board,Light("hmBulkheadLight",9,4,5,2),Light("hmBulkheadLight",19,4,5,2),Light("hmYardLight",18,1,2,0),Light("hmYardLight",10,1,2,0));
        // The line out: over the roof, along three poles, past a street lighting meter and on to the cabin.
        var roof=Power("electricwirerelay",18,8,18);var p1=Power("hmTransmissionPole",21,1,-3);var p2=Power("hmTransmissionPole",21,1,-18);var p3=Power("hmTransmissionPole",21,1,-33);
        Line(board,roof,p1,p2,p3);
        Line(p1,Meter(19,2,-4,2),Light("hmYardLight",18,1,-10,3),Light("hmYardLight",18,1,-22,3),Light("hmYardLight",18,1,-34,3));
        var home=Panel(21,2,-42,3);
        // The cabin makes its own power behind a transfer switch, and buys from the plant when that runs low.
        var cabin=Power("hmSwitchboard",33,1,-38,3);machines.Add(At(33,1,-38));
        PlantOperations.Register(book,w,At(33,1,-38),owner,"Cabin");
        for(int z=0;z<4;z++)for(int x=0;x<2;x++)Machine("hmGridSolar",36+x*3,-43+z*4,0,"solarCell",3,"Cabin");
        var store=Machine("hmGridBattery",33,-43,3,"hmGridCell",6,"Cabin");foreach(var s in store.Stacks)s.itemValue.UseTimes=s.itemValue.MaxUseTimes*.3f;
        Machine("hmIndustrialGenerator",33,-32,3,"smallEngine",3,"Cabin");
        var swap=Power("hmTransferSwitch",21,2,-43,3);var spot=At(21,2,-43);
        book.PlaceTransfer(spot.x,spot.y,spot.z,me);
        Line(p3,Meter(21,2,-41,3));Line(swap,home);
        foreach(var from in new[]{At(21,2,-41),At(33,1,-38)})Debug.Log("[lab] "+Transfer.Connect(book,spot,from,me));
        Line(home,Light("hmBulkheadLight",21,3,-39,3));Line(home,Light("hmHighBayLight",26,4,-40));
        Breaker(home,At(21,3,-39),"Porch",100);Breaker(home,At(26,4,-40),"Living room",250);
        Comfort(home);
        // A kitchen along the wall by the door, on a breaker of its own.
        var socket=Power("hmOutlet",23,2,-40,1);Line(home,socket);Breaker(home,At(23,2,-40),"Kitchen",100);
        foreach(var k in new[]{At(23,2,-40),At(23,1,-41),At(23,1,-42)}){
            if(k!=At(23,2,-40)){Put(k==At(23,1,-41)?"hmFridge":"hmFreezer",k.x-o.x,1,k.z-o.z,1);var box=(TileEntityComposite)w.GetTileEntity(k);box.SetOwner(owner);
                var food=box.GetFeature<TEFeatureStorage>().ItemGrid;food.Touch();food.PlayerOwned=true;int slot=0;
                foreach(var f in new[]{"foodRawMeat","foodEgg","foodCropCorn","foodMeatStew","foodBlueberryPie","foodCropPotato"})food.SetItem(slot++,new ItemStack(ItemClass.GetItem(f),12));}
            Cold.Placed(k,w.GetBlock(k),owner);
        }
        Breaker(board,At(5,2,18),"Hall",500);Breaker(board,At(9,4,22),"West field",500);Breaker(board,At(28,3,14),"East field",500);Breaker(board,At(9,4,5),"Gate",500);Breaker(board,At(18,8,18),"Town line",5000);
        foreach(var deal in new[]{new{id="CountyRoads",at=At(19,2,-4)},new{id="AshCreek",at=At(21,2,-41)}}){
            string them=new Platform.Local.UserIdentifierLocal("Resident"+deal.id).CombinedString;
            book.Found(them,deal.id);book.Deposit(them,1000000); // Neighbours who never run dry.
            var offer=book.Offer(me,them,HandymanMod.Key(deal.at),5);
            book.Accept(them,offer.Number,null);
        }
    }
    // Asks the game's own physics what would fall if something nearby changed.
    void Sturdy(string when,bool expect=true){
        var calc=new StabilityCalculator();calc.Init(w);
        var falls=new HashSet<Vector3i>();int seen=0;
        for(int x=X0;x<=X1;x++)for(int z=Z0;z<=Z1;z++)for(int y=0;y<=9;y++){
            var p=At(x,y,z);var v=w.GetBlock(p);
            if(v.isair || v.ischild || v.Block.shape.IsTerrain() || falls.Contains(p))continue;
            seen++;float s;
            var list=calc.CalcPhysicsStabilityToFall(p,200,out s);
            if(list!=null)foreach(var f in list)falls.Add(f);
        }
        calc.Cleanup();
        if(!expect){Check(falls.Count>0,when+": the check notices "+falls.Count+" unsupported blocks");return;}
        foreach(var g in falls.GroupBy(p=>(p.z-o.z<-30?"cabin ":p.x-o.x>27?"yard ":"hall ")+w.GetBlock(p).Block.GetBlockName()+" y"+(p.y-o.y)).Take(14))Debug.Log("[lab] would fall: "+g.Key+" x"+g.Count()+" near "+(g.First()-o));
        Check(falls.Count==0,when+": nothing would collapse, "+seen+" blocks");
    }
    void Tick(int n){for(int i=0;i<n;i++)foreach(var s in PowerManager.Instance.PowerSources.ToArray())s.Update();}
    void Inspect(string when){
        var board=(PowerGenerator)PowerManager.Instance.GetPowerItemByWorldPos(machines[0]);
        Tick(60);
        Debug.Log("[lab] "+when+" | "+PlantPool.Describe(board));
        var f=PlantPool.Read(board);
        Check(f.SunCount==70 && f.CellCount==4 && f.FuelCount==3,when+": every machine is in the plant");
        var dark=lights.Where(p=>!PowerManager.Instance.GetPowerItemByWorldPos(p).IsPowered).ToArray();
        Check(dark.Length==0,when+": all "+lights.Count+" lights powered"+(dark.Length>0?", dark "+String.Join(" ",dark.Select(p=>(p-o).ToString()).ToArray()):""));
        Check(HandymanMod.Book.Breakers.Count==11 && HandymanMod.Book.Breakers.All(b=>!b.Tripped && b.Name!=null),when+": eleven named breakers, none tripped");
        var t=HandymanMod.Book.TransferAt((o.x+21)+","+(o.y+2)+","+(o.z-43));var v=Transfer.Look(HandymanMod.Book,t,Transfer.Node(t));
        Check(t.Home!=null && t.Grid!=null && v.GridUp && v.Some && v.Charge>.5 && Transfer.Node(t).IsPowered,when+": the cabin has both supplies, sun "+v.Sun+" W, batteries "+v.Cell+" W, load "+v.Load+" W");
        foreach(var c in HandymanMod.Book.Contracts)Check(c.Status==ServiceAgreementStatus.Accepted && c.TotalMicroCredits>0,when+": customer "+c.Number+" is billed");
        var air=o+vent;var room=HandymanMod.Book.ClimateAt(air.x,air.y,air.z);
        Check(HandymanMod.Book.Climate.Count==6 && room!=null && HandymanMod.Book.LossTo(room)>0,when+": cabin climate equipment is registered");
        var outlet=HandymanMod.Book.ColdAt(o.x+23,o.y+2,o.z-40);
        Check(outlet!=null && HandymanMod.Book.PluggedInto(outlet).Count()==2 && Cold.Live(HandymanMod.Book,outlet),when+": the kitchen is plugged in and has power");
        Climate.Survey(w,HandymanMod.Book,room);
        Check(Climate.RoomFault(room)==null && room.Gaps==0,when+": the cabin is sealed, "+room.Cells+" cells");
        foreach(var u in new[]{pump,cooler,burner}){var q=o+u;var part=HandymanMod.Book.ClimateAt(q.x,q.y,q.z);Check(Climate.Snag(part)==null,when+": "+part.Kind+" is ready"+(Climate.Snag(part)==null?"":" but "+Climate.Snag(part)));}
        int lit=PowerManager.Instance.PowerSources.OfType<PowerSolarPanel>().Count(p=>((Chunk)w.GetChunkFromWorldPos(p.Position)).GetLight(p.Position.x&15,p.Position.y,p.Position.z&15,Chunk.LIGHT_TYPE.SUN)==15);
        Debug.Log("[lab] "+when+" arrays under open sky "+lit+" with light "+PowerManager.Instance.PowerSources.OfType<PowerSolarPanel>().Count(p=>p.HasLight)+" daylight "+w.IsDaytime());
        Check(lit==78,when+": sky reaches every array");
    }
    IEnumerator Run(){
        string note=Path.Combine(dir,"site.txt");
        bool again=File.Exists(note);
        owner=PlatformUserIdentifierAbs.FromCombinedString(File.ReadAllText(Path.Combine(dir,"owner.txt")).Trim(),true);
        Check(owner!=null,"owner known");
        if(again){
            var n=File.ReadAllLines(note).Select(l=>l.Split(',').Select(Int32.Parse).ToArray()).Select(l=>new Vector3i(l[0],l[1],l[2])).ToArray();
            o=n[0];machines.AddRange(n.Skip(2).Take(n[1].x));lights.AddRange(n.Skip(2+n[1].x));
        }else o=Survey();
        w.m_ChunkManager.AddChunkObserver(new Vector3(o.x+20,o.y,o.z+5),false,7,-1);
        for(int t=0;t<120;t++){
            bool all=true;
            for(int x=X0-16;x<=X1+16;x+=8)for(int z=Z0-16;z<=Z1+16;z+=8)all&=w.GetChunkFromWorldPos(At(x,0,z))!=null;
            if(all)break;
            if(t==119)throw new Exception("Ground did not load");
            yield return new WaitForSecondsRealtime(.5f);
        }
        yield return new WaitForSecondsRealtime(3);
        if(!again){
            foreach(var b in new[]{"glassBusinessBlock","corrugatedMetalShapes:cube","corrugatedMetalShapes:plate","concreteShapes:cube","steelShapes:cube","woodShapes:cube","chainlinkFenceBottomRail","chainlinkFenceTopRail","controlPanelBase01","commercialDoorV1White","electricwirerelay","generatorbank"})
                if(Block.GetBlockValue(b).isair)throw new Exception("Unknown block "+b);
            Check(!w.IsWater(At(16,1,16)) && !w.IsWater(At(16,0,-30)),"dry ground");
            Level();yield return null;
            Building();yield return null;
            Electrics();yield return null;
            // Support is only worked out for generated ground. Without this the first block hung here brings a building down.
            Sturdy("before",false);
            var hold=new StabilityInitializer(w);
            foreach(var c in Chunks().ToArray())c.ResetStability();
            foreach(var c in Chunks().ToArray())hold.DistributeStability(c);
            Dump();
            // The same steps the lighting thread takes for a new chunk.
            var sky=new LightProcessor(w);
            var chunks=Chunks().ToArray();
            foreach(var c in chunks){c.RecalcHeights();c.ResetLights(0);}
            foreach(var c in chunks)sky.GenerateSunlight(c,false);
            foreach(var c in chunks){sky.LightChunk(c);c.isModified=true;}
            w.SetTime(8000);
            File.WriteAllLines(note,new[]{o,new Vector3i(machines.Count,0,0)}.Concat(machines).Concat(lights).Select(p=>p.x+","+p.y+","+p.z).ToArray());
        }
        Sturdy(again?"after restart":"built");
        Inspect(again?"after restart":"built");
    }
    IEnumerable<Chunk> Chunks(){for(int x=X0-16;x<=X1+31;x+=16)for(int z=Z0-16;z<=Z1+31;z+=16){var c=(Chunk)w.GetChunkFromWorldPos(At(x,0,z));if(c!=null)yield return c;}}
    // A list of what stands where, for run/plan.py to draw.
    void Dump(){
        using(var f=new StreamWriter(Path.Combine(dir,"plan.txt")))for(int x=X0;x<=X1;x++)for(int y=0;y<=12;y++)for(int z=Z0;z<=Z1;z++){
            var v=w.GetBlock(At(x,y,z));
            if(!v.isair)f.WriteLine(x+" "+y+" "+z+" "+v.Block.GetBlockName()+" "+v.rotation+" "+(v.ischild?1:0));
        }
    }
}
