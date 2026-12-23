using System;
using System.IO;
using System.Linq;
using UnityEngine;
using Clock=System.Diagnostics.Stopwatch;

public class LimitsProbe : IModApi {
    World world;
    string folder;
    float next;
    bool reload;
    static void Say(string s){Debug.Log("[limits] "+s);}
    public void InitMod(Mod m) {
        if(GamePrefs.GetString(EnumGamePrefs.GameName)!="HandymanLimits")return;
        folder=m.Path;
        ModEvents.GameStartDone.RegisterHandler(Start);
        ModEvents.GameUpdate.RegisterHandler(Update);
    }
    void Start(ref ModEvents.SGameStartDoneData data) {
        world=GameManager.Instance.World;
        reload=File.Exists(Path.Combine(folder,"built"));
        Say("reload="+reload);
        if(!reload)world.m_ChunkManager.AddChunkObserver(new Vector3(1608,45,1800),false,7,-1);
        next=Time.realtimeSinceStartup+4;
    }
    static Vector3i Pos(int line,int i) {
        if(line==0) return new Vector3i(1533+(i%21)*((i/21)%2==0?7:-7)+((i/21)%2)*140,45,1730+i/21*7);
        if(line==1) return new Vector3i(1533+(i==0?0:i==1?50:150),45,1845);
        return new Vector3i(1608+(i==0?0:(i-1)%3*3-3),45,1860+(i==0?0:2+(i-1)/3*2));
    }
    static int End(int line){return line==0?301:line==1?2:9;}
    PowerItem Node(int line,int i){return PowerManager.Instance.GetPowerItemByWorldPos(Pos(line,i));}
    static void Engines(PowerGenerator g,int count){
        var slots=new ItemStack[g.Stacks.Length];
        for(int i=0;i<slots.Length;i++)slots[i]=i<count?new ItemStack(ItemClass.GetItem("smallEngine"),1):ItemStack.Empty.Clone();
        g.SetSlots(slots);
    }
    void Build(int line){
        TileEntityPowered parent=null;
        for(int i=0;i<=End(line);i++){
            var p=Pos(line,i);
            string block=i==0?"generatorbank":line==1 && i==2?"industrialLight01_player":"electricwirerelay";
            world.SetBlock(p,Block.GetBlockValue(block),true,true);
            var te=(TileEntityPowered)world.GetTileEntity(p);
            if(te==null){
                var chunk=(Chunk)world.GetChunkFromWorldPos(p);
                te=((BlockPowered)world.GetBlock(p).Block).CreateTileEntity(chunk);
                te.localChunkPos=new Vector3i(p.x & 15,p.y,p.z & 15);
                te.IsPlayerPlaced=true;
                te.InitializePowerData();
                chunk.AddTileEntity(te);
            } else te.InitializePowerData();
            if(parent!=null)te.SetParentWithWireTool(parent,-1);
            if(i==0 || line!=2)parent=te;
        }
        var g=(PowerGenerator)Node(line,0);
        for(int n=1;n<=6;n++){
            Engines(g,n);
            if(line==0)Say("engines="+n+" output="+g.MaxOutput+" capacity="+g.MaxPower+" perFuel="+g.OutputPerFuel);
        }
        g.CurrentFuel=900;
        g.IsOn=true;
    }
    void Sample(int line){
        var g=(PowerGenerator)Node(line,0);
        int links=0,loaded=0;
        for(int i=0;i<=End(line);i++){
            if(world.GetChunkFromWorldPos(Pos(line,i))!=null)loaded++;
            if(i>0 && Node(line,i).Parent==Node(line,line==2?0:i-1))links++;
        }
        for(int j=0;j<100;j++)g.Update();
        int on=Enumerable.Range(1,End(line)).Count(i=>Node(line,i).IsPowered);
        Say("line="+line+" loaded="+loaded+" links="+links+" powered="+on+" last="+Node(line,End(line)).IsPowered+" watts="+g.LastPowerUsed+" fuel="+g.CurrentFuel+" max="+g.MaxOutput);
    }
    static void Supply(ushort output,ushort capacity,float perFuel,bool refresh=false) {
        var g=new PowerGenerator{CurrentFuel=5000,MaxPower=capacity,CurrentPower=capacity,OutputPerFuel=perFuel,MaxOutput=output,isOn=true};
        var load=new PowerItem{RequiredPower=output,Parent=g};
        g.Children.Add(load);
        g.hasChangesLocal=true;
        int wraps=0;
        long total=0;
        int full=0,first=0;
        for(int i=0;i<1100;i++){
            if(refresh)g.hasChangesLocal=true;
            g.Update();
            if(g.CurrentPower>capacity)wraps++;
            if(i==0)first=g.LastPowerUsed;
            if(i<100)continue;
            total+=g.LastPowerUsed;
            if(load.IsPowered)full++;
        }
        Say("refresh="+refresh+" wraps="+wraps+" requested="+output+" bufferCap="+capacity+" refill="+perFuel+" first="+first+" mean="+(total/1000.0)+" full="+full+"/1000");
    }
    static void Bench(int n,int width) {
        var nodes=new PowerItem[n];
        for(int i=0;i<n;i++){
            var v=nodes[i]=new PowerItem{RequiredPower=1,Position=new Vector3i(i,45,0),BlockID=(ushort)Block.GetBlockValue("electricwirerelay").type};
            if(i>0){v.Parent=nodes[(i-1)/width];v.Parent.Children.Add(v);}
        }
        ushort left=0;
        int loops=Math.Max(30,300000/n);
        var times=new double[7];
        for(int b=-1;b<7;b++){
            var clock=Clock.StartNew();
            for(int j=0;j<loops;j++){left=65535;nodes[0].HandlePowerReceived(ref left);}
            clock.Stop();
            if(b>=0)times[b]=clock.Elapsed.TotalMilliseconds*1000/loops;
        }
        Array.Sort(times);
        using(var stream=new MemoryStream())
        using(var writer=MemoryPools.poolBinaryWriter.AllocSync(false)){
            writer.SetBaseStream(stream);
            nodes[0].write(writer);
            writer.Flush();
            Say("nodes="+n+" width="+width+" draw="+(65535-left)+" powered="+nodes.Count(v=>v.IsPowered)+" median_us="+times[3].ToString("F2")+" bytes="+stream.Length);
        }
    }
    void Update(ref ModEvents.SGameUpdateData data){
        if(world==null || Time.realtimeSinceStartup<next)return;
        next=Time.realtimeSinceStartup+2;
        try{
            if(!reload){
                for(int line=0;line<3;line++)for(int i=0;i<=End(line);i++)if(world.GetChunkFromWorldPos(Pos(line,i))==null){Say("waiting "+Pos(line,i));return;}
                for(int line=0;line<3;line++)Build(line);
                File.WriteAllText(Path.Combine(folder,"built"),"built");
            }
            for(int line=0;line<3;line++)Sample(line);
            var tool=(ItemActionConnectPower)ItemClass.GetItemClass("meleeToolWireTool").Actions[1];
            Say("wire XML="+tool.maxWireLength+" default="+new ItemActionConnectPower().maxWireLength);
            if(!reload){
                foreach(ushort w in new ushort[]{300,1000,1001,1002,1500,3000,5000,6000,11250,12250,65535}){ Supply(w,12250,11250); Supply(w,12250,11250,true); }
                foreach(ushort w in new ushort[]{11250,11251,30000,65535}){ Supply(w,65535,11250); Supply(w,65535,11250,true); }
                Supply(65535,65535,65535);
                Supply(3000,15000,11250);
                Supply(3000,15000,11250,true);
                Supply(5000,18000,11250,true);
                foreach(int n in new[]{10,100,300,512})Bench(n,1);
                foreach(int n in new[]{10,100,300,1000,10000,50000})Bench(n,8);
            }
            Say("complete");
        }catch(Exception e){Say("error "+e);}
        world=null;
        Application.Quit();
    }
}
