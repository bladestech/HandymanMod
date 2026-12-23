using System;
using System.IO;
using System.Collections;
using Handyman;
using UnityEngine;

// Runs only in the isolated lab world. No quest reset calls ship in the mod.
public class ResetLab : IModApi {
    World w;
    string marker;
    float next;
    IEnumerator reset;
    bool started;
    // In Navezgane the west edge of this POI is -547. The exterior
    // meter and bank use chunks outside the reset footprint.
    static readonly Vector3i[] points={
        new Vector3i(-578,58,-453),new Vector3i(-564,58,-453),
        new Vector3i(-564,58,-450),new Vector3i(-545,58,-453)
    };
    void Check(bool ok,string msg){if(!ok)throw new Exception(msg);Debug.Log("[lab] ok "+msg);}
    public void InitMod(Mod m) {
        if(GamePrefs.GetString(EnumGamePrefs.GameName)!="HandymanAlphaLab")return;
        marker=Path.Combine(m.Path,"reset-complete");
        ModEvents.GameStartDone.RegisterHandler(Start);
        ModEvents.GameUpdate.RegisterHandler(Update);
    }
    void Start(ref ModEvents.SGameStartDoneData data) {
        w=GameManager.Instance.World;
        next=Time.realtimeSinceStartup+8;
        if(!File.Exists(marker))w.m_ChunkManager.AddChunkObserver(new Vector3(-540,65,-453),false,6,-1);
    }
    static PowerItem Node(int i){return PowerManager.Instance.GetPowerItemByWorldPos(points[i]);}
    void Build(){
        TileEntityPowered parent=null;
        for(int i=0;i<points.Length;i++){
            var p=points[i];
            string id=i==0?"hmIndustrialGenerator":i==2?"industrialLight01_player":"hmServiceMeter";
            w.SetBlock(p,Block.GetBlockValue(id),true,true);
            var te=(TileEntityPowered)w.GetTileEntity(p);
            if(te==null){
                var chunk=(Chunk)w.GetChunkFromWorldPos(p);
                te=((BlockPowered)w.GetBlock(p).Block).CreateTileEntity(chunk);
                te.localChunkPos=new Vector3i(p.x & 15,p.y,p.z & 15);
                te.IsPlayerPlaced=true;
                te.InitializePowerData();
                chunk.AddTileEntity(te);
            }else te.InitializePowerData();
            if(i==1 || i==2)te.SetParentWithWireTool(parent,-1);
            parent=te;
        }
        var g=(PowerGenerator)Node(0);
        var slots=new ItemStack[g.Stacks.Length];
        for(int i=0;i<slots.Length;i++)slots[i]=i==0?new ItemStack(ItemClass.GetItem("smallEngine"),1):ItemStack.Empty.Clone();
        g.SetSlots(slots);g.CurrentFuel=900;g.IsOn=true;
    }
    void Exercise(string phase) {
        var g=Node(0) as PowerGenerator;
        Debug.Log("[lab] "+phase+" generator="+g+" meter="+Node(1)+" customer="+Node(2));
        Check(g!=null && Node(1)!=null && Node(2)!=null,phase+" external nodes");
        long old=HandymanMod.Total(points[1]);
        for(int i=0;i<25;i++)g.Update();
        Check(Node(2).IsPowered && g.LastPowerUsed==8 && HandymanMod.Total(points[1])==old+175,phase+" external service");
    }
    UtilityBook Book(){
        return (UtilityBook)typeof(HandymanMod).GetField("Book",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).GetValue(null);
    }
    readonly Platform.Local.UserIdentifierLocal op=new Platform.Local.UserIdentifierLocal("Operator");
    void Commission(PrefabInstance poi){
        var b=Book();
        string actor=op.CombinedString;
        b.Found(actor,"PowerCo");
        ((TileEntityPowerSource)w.GetTileEntity(points[0])).SetOwner(op);
        PlantOperations.Register(b,w,points[0],op,"West");
        b.Placed(HandymanMod.Key(points[1]),actor);
        var min=poi.boundingBoxPosition;
        var size=poi.boundingBoxSize;
        for(int x=min.x;x<min.x+size.x;x++)for(int y=min.y;y<min.y+size.y;y++)for(int z=min.z;z<min.z+size.z;z++){
            var bv=w.GetBlock(x,y,z);
            if(bv.ischild || bv.Block.GetBlockName()!="questGeneratorLarge")continue;
            var here=new Vector3(x+.5f,y+.5f,z+.5f);
            bool denied=false;
            try{StationWork.Inspect(b,actor,w,here);}catch(InvalidOperationException){denied=true;}
            Check(denied,"idle equipment not accepted");
            // Simulate the final activation metadata in the disposable lab only.
            bv.meta2=(byte)QuestGeneratorController.GeneratorStates.On;
            w.SetBlock(new Vector3i(x,y,z),bv,false,false);
            Debug.Log("[lab] "+StationWork.Inspect(b,actor,w,here));
            Debug.Log("[lab] "+StationWork.Commission(b,actor,points[0]));
            Check(StationWork.Status(b,actor,1).Contains("serving"),"live site");
            return;
        }
        throw new Exception("Test quest generator unavailable");
    }
    void Update(ref ModEvents.SGameUpdateData data){
        if(w==null || Time.realtimeSinceStartup<next)return;
        try{
            if(File.Exists(marker)){
                Check(w.GetChunkFromWorldPos(points[0])==null && w.GetChunkFromWorldPos(points[1])==null,"cold after reset");
                Exercise("restart");
                Check(StationWork.Status(Book(),op.CombinedString,1).Contains("serving"),"service after cold restart");
                ((PowerGenerator)Node(0)).IsOn=false;
                Check(StationWork.Status(Book(),op.CombinedString,1).Contains("offline"),"station outage reported");
            }else if(!started){
                var poi=w.GetPOIAtPosition(new Vector3(-526,65,-453));
                Check(poi!=null && poi.name.StartsWith("utility_electric_co_01.") && poi.boundingBoxPosition.x==-547,"expected world fixture");
                Check(w.GetChunkFromWorldPos(points[1])!=w.GetChunkFromWorldPos(points[3]),"separate exterior chunk");
                Build();
                Exercise("before");
                Commission(poi);
                Check(w.GetBlock(points[3]).Block.GetBlockName()=="hmServiceMeter","inside control");
                reset=poi.ResetBlocksAndRebuild(w,FastTags<TagGroup.Global>.Parse("restore_power"),((Chunk)w.GetChunkFromWorldPos(points[3])).Key);
                started=true;
                return;
            }else if(reset!=null){
                if(reset.MoveNext())return;
                reset=null;next=Time.realtimeSinceStartup+4;return;
            }else{
                Check(w.GetBlock(points[3]).Block.GetBlockName()!="hmServiceMeter","reset replaced interior block");
                Debug.Log("[lab] interior node retained="+(Node(3)!=null));
                Check(w.GetBlock(points[1]).Block.GetBlockName()=="hmServiceMeter","outside meter survived");
                Exercise("after");
                Check(StationWork.Status(Book(),op.CombinedString,1).Contains("serving"),"service after reset");
                File.WriteAllText(marker,"complete");
            }
            Debug.Log("[lab] PASS");
        }catch(Exception e){Debug.Log("[lab] FAIL "+e);}
        w=null;Application.Quit();
    }
}
