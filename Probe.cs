using System;
using UnityEngine;

public class ChunkProbe : IModApi {
    World world;
    readonly Vector3i source = new Vector3i(104, 45, 104);
    readonly Vector3i load = new Vector3i(424, 45, 104);
    ChunkManager.ChunkObserver left, right;
    PowerGenerator gen;
    PowerItem lamp;
    int stage;
    float next, deadline;
    readonly int[] masks = {3,3,2,3,1,0,3};
    public void InitMod(Mod mod) {
        if (GamePrefs.GetString(EnumGamePrefs.GameName) != "HandymanProbe") return;
        Debug.Log("[probe] armed");
        ModEvents.GameStartDone.RegisterHandler(Start);
        ModEvents.GameUpdate.RegisterHandler(Update);
    }
    void Start(ref ModEvents.SGameStartDoneData data) {
        world = GameManager.Instance.World;
        Observe(3);
    }
    void Observe(int mask) {
        var cm = world.m_ChunkManager;
        if ((mask & 1)==0 && left!=null) { cm.RemoveChunkObserver(left); left=null; }
        if ((mask & 2)==0 && right!=null) { cm.RemoveChunkObserver(right); right=null; }
        if ((mask & 1)!=0 && left==null) left=cm.AddChunkObserver(new Vector3(104,45,104),false,3,-1);
        if ((mask & 2)!=0 && right==null) right=cm.AddChunkObserver(new Vector3(424,45,104),false,3,-1);
        cm.ForceUpdate();
        next=Time.realtimeSinceStartup+3;
        deadline=next+40;
        Debug.Log("[probe] waiting for mask "+mask);
    }
    void Place(Vector3i pos,string name) {
        world.SetBlock(pos,Block.GetBlockValue(name),true,true);
    }
    void Update(ref ModEvents.SGameUpdateData data) {
        if(world==null || Time.realtimeSinceStartup<next) return;
        next=Time.realtimeSinceStartup+1;
        try {
            var pm=PowerManager.Instance;
            int mask=(world.GetChunkFromWorldPos(source)==null?0:1)+(world.GetChunkFromWorldPos(load)==null?0:2);
            if(mask!=masks[stage]) {
                Debug.Log("[probe] actual mask "+mask);
                if(next>deadline) throw new Exception("chunk timeout");
                return;
            }
            if(world.Players.Count!=0) throw new Exception("expected empty server");
            if(stage==0) {
                Place(source,"generatorbank");
                Place(load,"industrialLight01_player");
                stage++;
                next+=2;
                return;
            }
            if(stage==1 && gen==null) {
                Debug.Log("[probe] entities "+world.GetTileEntity(source)+","+world.GetTileEntity(load)+" blocks="+world.GetBlock(source).Block.GetBlockName()+","+world.GetBlock(load).Block.GetBlockName());
                ((TileEntityPowered)world.GetTileEntity(source)).InitializePowerData();
                if(world.GetTileEntity(load)==null) {
                    var chunk=(Chunk)world.GetChunkFromWorldPos(load);
                    var te=((BlockPowered)world.GetBlock(load).Block).CreateTileEntity(chunk);
                    te.localChunkPos=new Vector3i(load.x & 15,load.y,load.z & 15);
                    te.IsPlayerPlaced=true;
                    te.InitializePowerData();
                    chunk.AddTileEntity(te);
                }
            }
            var g=(PowerGenerator)pm.GetPowerItemByWorldPos(source);
            var l=pm.GetPowerItemByWorldPos(load);
            Debug.Log("[probe] stage="+stage+" mask="+mask+" source="+g+" load="+l);
            if(stage==1 && gen==null) {
                gen=g; lamp=l;
                var slots=new ItemStack[g.Stacks.Length];
                for(int i=0;i<slots.Length;i++) slots[i]=ItemStack.Empty.Clone();
                slots[0]=new ItemStack(ItemClass.GetItem("smallEngine"),1);
                g.SetSlots(slots);
                g.CurrentFuel=100;
                pm.SetParent(l,g);
                g.IsOn=true;
                Debug.Log("[probe] idle start fuel="+g.CurrentFuel+" buffer="+g.CurrentPower+" demand="+l.RequiredPower+" max="+g.MaxOutput);
                next+=5;
                return;
            }
            Debug.Log("[probe] attached="+(g.TileEntity!=null)+","+(l.TileEntity!=null)+" same="+(g==gen)+","+(l==lamp)+" fuel="+g.CurrentFuel+" buffer="+g.CurrentPower);
            if((g.TileEntity!=null)!=((mask&1)!=0) || (l.TileEntity!=null)!=((mask&2)!=0)) throw new Exception("attachment mismatch");
            for(int i=0;i<2500;i++) g.Update();
            Debug.Log("[probe] after 2500 fuel="+g.CurrentFuel+" buffer="+g.CurrentPower+" used="+g.LastPowerUsed+" powered="+l.IsPowered);
            if(++stage==masks.Length) Finish("complete");
            else Observe(masks[stage]);
        } catch(Exception e) {Finish("error "+e);}
    }
    void Finish(string message) {
        Debug.Log("[probe] "+message);
        world=null;
        Application.Quit();
    }
}
