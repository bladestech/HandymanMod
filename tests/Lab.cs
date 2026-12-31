using System;
using System.IO;
using Handyman;
using UnityEngine;
public partial class Lab : IModApi {
    World w;
    string marker;
    float next;
    static Vector3i P(int i){return new Vector3i(1608+100*i,45,1800);}
    static void Check(bool success,string msg){if(!success)throw new Exception(msg);Debug.Log("[lab] ok "+msg);}
    public void InitMod(Mod m){
        if(GamePrefs.GetString(EnumGamePrefs.GameName)!="HandymanAlphaLab")return;
        marker=Path.Combine(m.Path,"built");
        ModEvents.GameStartDone.RegisterHandler(Start);
        ModEvents.GameUpdate.RegisterHandler(Update);
    }
    void Start(ref ModEvents.SGameStartDoneData data) {
        w=GameManager.Instance.World;
        if(!File.Exists(marker))w.m_ChunkManager.AddChunkObserver(new Vector3(1708,45,1800),false,8,-1);
        next=Time.realtimeSinceStartup+4;
    }
    void Build(){
        TileEntityPowered parent=null;
        for(int i=0;i<3;i++){
            var p=P(i);
            w.SetBlock(p,Block.GetBlockValue(new[]{"hmIndustrialGenerator","hmServiceMeter","industrialLight01_player"}[i]),true,true);
            var te=(TileEntityPowered)w.GetTileEntity(p);
            if(te==null){
                var chunk=(Chunk)w.GetChunkFromWorldPos(p);
                te=((BlockPowered)w.GetBlock(p).Block).CreateTileEntity(chunk);
                te.localChunkPos=new Vector3i(p.x & 15,p.y,p.z & 15);
                te.IsPlayerPlaced=true;
                te.InitializePowerData();
                chunk.AddTileEntity(te);
            }else te.InitializePowerData();
            if(parent!=null)te.SetParentWithWireTool(parent,-1);
            parent=te;
        }
        var g=(PowerGenerator)Node(0);
        var slots=new ItemStack[g.Stacks.Length];
        for(int i=0;i<slots.Length;i++)slots[i]=new ItemStack(ItemClass.GetItem("smallEngine"),1);
        g.SetSlots(slots);
        g.CurrentFuel=900;
        g.IsOn=true;
        File.WriteAllText(marker,"built");
    }
    PowerItem Node(int i){return PowerManager.Instance.GetPowerItemByWorldPos(P(i));}
    void Update(ref ModEvents.SGameUpdateData data){
        if(w==null || Time.realtimeSinceStartup<next)return;
        next=Time.realtimeSinceStartup+2;
        try{
            bool restored=File.Exists(marker);
            if(!restored){
                for(int i=0;i<3;i++)if(w.GetChunkFromWorldPos(P(i))==null)return;
                Build();
            }else for(int i=0;i<3;i++)Check(w.GetChunkFromWorldPos(P(i))==null,"cold "+i);
            var g=(PowerGenerator)Node(0);
            Debug.Log("[lab] generator "+g.MaxOutput+" capacity "+g.MaxPower+" fuel "+g.CurrentFuel);
            Check(g.MaxOutput==3000 && g.MaxPower==15000 && g.OutputPerFuel==11250,"industrial generator");
            Check(((ItemActionConnectPower)ItemClass.GetItemClass("meleeToolWireTool").Actions[1]).maxWireLength==15,"stock wire tool");
            var tool=ItemClass.GetItemClass("hmLineTool");
            Check(tool.Actions[0] is ItemActionDisconnectPower && ((ItemActionConnectPower)tool.Actions[1]).maxWireLength==106,"transmission tool");
            var book=(UtilityBook)typeof(HandymanMod).GetField("Book",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).GetValue(null);
            var operatorId=new Platform.Local.UserIdentifierLocal("Operator");
            var second=new Vector3i(1708,45,1810);
            if(!restored){
                book.Found(operatorId.CombinedString,"Delta");
                w.SetBlock(second,Block.GetBlockValue("hmIndustrialGenerator"),true,true);
                var spare=(PowerGenerator)PowerManager.Instance.GetPowerItemByWorldPos(second);
                var single=new ItemStack[spare.Stacks.Length];
                for(int k=0;k<single.Length;k++)single[k]=k==0?new ItemStack(ItemClass.GetItem("smallEngine"),1):ItemStack.Empty.Clone();
                spare.SetSlots(single);
                spare.CurrentFuel=450;
                spare.IsOn=false;
                foreach(var pos in new[]{P(0),second}){
                    ((TileEntityPowerSource)w.GetTileEntity(pos)).SetOwner(operatorId);
                    PlantOperations.Register(book,w,pos,operatorId,"East");
                }
                book.Found("testSeller","Volt");
                book.Placed(HandymanMod.Key(P(1)),"testSeller");
                foreach(var who in new[]{"testSeller","testBuyer"})book.For(who).Balance=1000*UtilityBook.Unit;
                book.Offer("testSeller","testBuyer",HandymanMod.Key(P(1)),5);
                book.Accept("testBuyer",1,25);
                // Simulate stale entries left behind by a reset when the server prunes power.dat.
                book.Placed("-548,58,-450","testSeller");
                book.Offer("testSeller","testBuyer","-548,58,-450",5);
                book.Accept("testBuyer",2);
                book.RegisterUnit("testSeller","Ghost",-548,58,-450);
            }
            if(restored){
                Check(book.Get("testBuyer",2).Status==ServiceAgreementStatus.Cancelled,"missing service retired");
                Check(book.Units.Count==2,"missing bank retired");
                Check(book.Get("testBuyer",1).LimitMicroCredits==25000000L,"customer cap persisted");
            }else{
#if DYNAMIC
                book.Removed("-548,58,-450");
                book.DestroyUnit(-548,58,-450);
#endif
            }
            long start=HandymanMod.Total(P(1));
            Check(start==(restored?700:0),"starting total "+start);
            for(int j=0;j<100;j++)g.Update();
            Check(g.LastPowerUsed==8 && Node(2).IsPowered,"two 100 m links");
            string report=PlantOperations.Summary(book,operatorId.CombinedString,"East");
            Debug.Log("[lab] "+report);
            Check(report.Contains("1/2 running") && report.Contains("3500 W installed") && report.Contains("8 W drawn"),"plant status");
            Check(Reports.Trace(Node(1)).Contains("100 m"),"trace 100 m supply");
            long total=HandymanMod.Total(P(1));
            Check(total==start+700,"meter excludes overhead "+total);
            g.IsOn=false;
            for(int j=0;j<20;j++)g.Update();
            Check(!Node(2).IsPowered && HandymanMod.Total(P(1))==total,"outage");
            Check(Reports.Trace(Node(1)).Contains("Source off"),"trace outage");
            g.IsOn=true;
            Check(book.For("testBuyer").Balance==1000*UtilityBook.Unit-total*5,"buyer ledger");
            Check(book.For("testSeller").Balance==1000*UtilityBook.Unit+total*5,"seller ledger");

#if DYNAMIC
            UserFlow(g,book);
            Dynamic(g,book,HandymanMod.Total(P(1)));
#endif
            Debug.Log("[lab] PASS");
        }catch(Exception e){Debug.Log("[lab] FAIL "+e);}
        w=null;
        Application.Quit();
    }
}
