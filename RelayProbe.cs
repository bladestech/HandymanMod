using System;
using System.IO;
using System.Linq;
using UnityEngine;

public class RelayProbe : IModApi {
    const int End=41;
    static Vector3i Pos(int i) {return new Vector3i(1608+8*i,45,1800);}
    World w;
    string folder, mode;
    float next;
    ChunkManager.ChunkObserver[] obs=new ChunkManager.ChunkObserver[3];
    public void InitMod(Mod m) {
        if(GamePrefs.GetString(EnumGamePrefs.GameName)!="HandymanRelay") return;
        folder=m.Path;
        ModEvents.GameStartDone.RegisterHandler(Start);
        ModEvents.GameUpdate.RegisterHandler(Update);
        Debug.Log("[relay] armed");
    }
    void Start(ref ModEvents.SGameStartDoneData data) {
        w=GameManager.Instance.World;
        mode=File.Exists(Path.Combine(folder,"built"))?"cold":"build";
        if(mode=="build") Watch(7);
        Debug.Log("[relay] boot "+mode);
    }
    void Watch(int bits) {
        var cm=w.m_ChunkManager;
        for(int i=0;i<3;i++) {
            bool want=(bits & (1<<i))!=0;
            if(want && obs[i]==null) {
                var p=Pos(i==2?End:i*20);
                obs[i]=cm.AddChunkObserver(new Vector3(p.x,p.y,p.z),false, i==1?7:4,-1);
            }
            if(!want && obs[i]!=null){ cm.RemoveChunkObserver(obs[i]); obs[i]=null; }
        }
        cm.ForceUpdate();
    }
    bool Loaded(int i){return w.GetChunkFromWorldPos(Pos(i))!=null;}
    PowerItem Node(int i){return PowerManager.Instance.GetPowerItemByWorldPos(Pos(i));}
    void Build(){
        TileEntityPowered prev=null;
        for(int i=0;i<=End;i++){
            var p=Pos(i);
            w.SetBlock(p,Block.GetBlockValue(i==0?"generatorbank":i==End?"industrialLight01_player":"electricwirerelay"),true,true);
            var te=(TileEntityPowered)w.GetTileEntity(p);
            if(te==null){
                var chunk=(Chunk)w.GetChunkFromWorldPos(p);
                te=((BlockPowered)w.GetBlock(p).Block).CreateTileEntity(chunk);
                te.localChunkPos=new Vector3i(p.x & 15,p.y,p.z & 15);
                te.IsPlayerPlaced=true;
                te.InitializePowerData();
                chunk.AddTileEntity(te);
            } else te.InitializePowerData();
            if(prev!=null) te.SetParentWithWireTool(prev,-1);
            prev=te;
        }
        var g=(PowerGenerator)Node(0);
        var slots=new ItemStack[g.Stacks.Length];
        for(int i=0;i<slots.Length;i++)slots[i]=i<2?new ItemStack(ItemClass.GetItem("smallEngine"),1):ItemStack.Empty.Clone();
        g.SetSlots(slots);
        g.CurrentFuel=900;
        g.IsOn=true;
        File.WriteAllText(Path.Combine(folder,"built"),"Do not rebuild on restart");
        mode="all";
    }
    void Update(ref ModEvents.SGameUpdateData data){
        if(w==null || Time.realtimeSinceStartup<next)return;
        next=Time.realtimeSinceStartup+2;
        try {
            string path=Path.Combine(folder,"command");
            if(File.Exists(path)){
                string cmd=File.ReadAllText(path).Trim();
                File.Delete(path);
                if(cmd=="stop"){Debug.Log("[relay] shutdown");w=null;Application.Quit();return;}
                if(cmd=="break" && Loaded(20)){
                    w.SetBlock(Pos(20),BlockValue.Air,true,true);
                    mode="broken";
                }else if(cmd=="none"||cmd=="ends"||cmd=="source"||cmd=="load"||cmd=="all"){
                    Watch(cmd=="all"?7:cmd=="ends"?5:cmd=="source"?1:cmd=="load"?4:0);
                    mode=cmd;
                }
            }
            if(mode=="build" && Enumerable.Range(0,End+1).All(Loaded))Build();
            var g=Node(0) as PowerGenerator;
            var l=Node(End);
            int relays=0,attached=0,links=0,active=0;
            for(int i=1;i<=End;i++){
                var n=Node(i);
                if(n!=null && n.Parent!=null && n.Parent==Node(i-1))links++;
                if(i==End)continue;
                if(Loaded(i))relays++;
                if(n!=null && n.TileEntity!=null)attached++;
                if(n!=null && n.IsPowered)active++;
            }
            Debug.Log("[relay] t="+(int)Time.realtimeSinceStartup+" "+mode+" players="+w.Players.Count+" src="+Loaded(0)+" dst="+Loaded(End)+" mid="+Loaded(20)+" loadedRelays="+relays+" attached="+attached+" links="+links+" active="+active+" light="+(l!=null && l.IsPowered)+(g==null?" noGen":" fuel="+g.CurrentFuel+" buffer="+g.CurrentPower+" watts="+g.LastPowerUsed+" on="+g.IsOn));
        }catch(Exception e){Debug.Log("[relay] error "+e);mode="error";}
    }
}
