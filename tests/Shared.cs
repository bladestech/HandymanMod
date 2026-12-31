using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Handyman;
using UnityEngine;

// Two paying branches on one saved physical bank, over three boots.
// 1 build and bill, 2 cold load then cut the south branch, 3 cold load with it still cut, then reconnect.
public partial class Lab : IModApi {
    World w;
    string marker;
    float next;
    // bank, north meter, south meter, north lamp, south lamp
    static readonly Vector3i[] points={new Vector3i(1708,45,1800),new Vector3i(1712,45,1808),new Vector3i(1712,45,1792),
        new Vector3i(1716,45,1808),new Vector3i(1716,45,1792)};
    static readonly int[] rates={3,11};
    // South pays 11 for 7 W, 77 microcredits an update. Its limit is one credit.
    static readonly string[] buyers={"northUser","southUser"};
    const string Seller="sharedSupplier";
    static Vector3i P(int i){return points[i];}
    static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);Debug.Log("[lab] ok "+msg);}
    static PowerItem Node(int i){return PowerManager.Instance.GetPowerItemByWorldPos(points[i]);}
    public void InitMod(Mod m){
        if(GamePrefs.GetString(EnumGamePrefs.GameName)!="HandymanAlphaLab")return;
        marker=Path.Combine(m.Path,"stage");
        ModEvents.GameStartDone.RegisterHandler(Start);
        ModEvents.GameUpdate.RegisterHandler(Update);
    }
    void Start(ref ModEvents.SGameStartDoneData data){
        w=GameManager.Instance.World;
        if(!File.Exists(marker))w.m_ChunkManager.AddChunkObserver(new Vector3(1712,45,1800),false,6,-1);
        next=Time.realtimeSinceStartup+4;
    }
    void Build(UtilityBook book){
        for(int i=0;i<points.Length;i++){
            var p=points[i];
            w.SetBlock(p,Block.GetBlockValue(i==0?"hmIndustrialGenerator":i<3?"hmServiceMeter":"industrialLight01_player"),true,true);
            var te=(TileEntityPowered)w.GetTileEntity(p);
            if(te==null){
                var chunk=(Chunk)w.GetChunkFromWorldPos(p);
                te=((BlockPowered)w.GetBlock(p).Block).CreateTileEntity(chunk);
                te.localChunkPos=new Vector3i(p.x & 15,p.y,p.z & 15);
                te.IsPlayerPlaced=true;
                te.InitializePowerData();
                chunk.AddTileEntity(te);
            }else te.InitializePowerData();
            if(i>0)te.SetParentWithWireTool((TileEntityPowered)w.GetTileEntity(points[i<3?0:i-2]),-1);
        }
        var g=(PowerGenerator)Node(0);
        g.SetSlots(Enumerable.Range(0,g.Stacks.Length).Select(i=>new ItemStack(ItemClass.GetItem("smallEngine"),1)).ToArray());
        g.CurrentFuel=900;g.IsOn=true;
        book.Found(Seller,"SharedGrid");book.For(Seller).Balance=1000*UtilityBook.Unit;
        for(int i=0;i<2;i++){
            string key=HandymanMod.Key(P(i+1));
            book.Placed(key,Seller);
            book.For(buyers[i]).Balance=1000*UtilityBook.Unit;
            book.Accept(buyers[i],book.Offer(Seller,buyers[i],key,rates[i]).Number,i==1?(int?)1:null);
        }
    }
    // Everything is derived from how many updates each branch should have been billed for.
    void Ledger(UtilityBook book,int north,int south,string when){
        var ticks=new[]{north,south};
        long earned=0;
        for(int i=0;i<2;i++){
            var c=book.Get(buyers[i],i+1);
            long due=7L*ticks[i]*rates[i];
            earned+=due;
            Debug.Log("[lab] "+when+" #"+c.Number+" "+c.MeterId+" total "+HandymanMod.Total(P(i+1))+" paid "+c.TotalMicroCredits+" "+c.Status);
            if(c.MeterId!=HandymanMod.Key(P(i+1)) || c.OwnerId!=Seller || c.MicroCreditsPerWattTick!=rates[i])throw new Exception("Contract identity "+when);
            if(HandymanMod.Total(P(i+1))!=7L*ticks[i] || HandymanMod.Loss(P(i+1))!=0)throw new Exception("Meter total "+when);
            if(c.TotalMicroCredits!=due || book.For(buyers[i]).Balance!=1000*UtilityBook.Unit-due)throw new Exception("Buyer balance "+when);
        }
        if(book.For(Seller).Balance!=1000*UtilityBook.Unit+earned)throw new Exception("Seller balance "+when);
        Check(true,"ledger "+when);
    }
    static void Run(PowerGenerator g,int n){for(int i=0;i<n;i++)g.Update();}
    void Update(ref ModEvents.SGameUpdateData data){
        if(w==null || Time.realtimeSinceStartup<next)return;
        next=Time.realtimeSinceStartup+2;
        try{
            int stage=File.Exists(marker)?int.Parse(File.ReadAllText(marker)):0;
            var book=(UtilityBook)typeof(HandymanMod).GetField("Book",BindingFlags.NonPublic|BindingFlags.Static).GetValue(null);
            if(stage==0){
                if(points.Any(p=>w.GetChunkFromWorldPos(p)==null))return;
                Build(book);
                var g=(PowerGenerator)Node(0);
                Run(g,100);
                Check(g.LastPowerUsed==16 && Node(3).IsPowered && Node(4).IsPowered,"two live branches");
                Ledger(book,100,100,"first boot");
            }else if(stage==1){
                Check(points.All(p=>w.GetChunkFromWorldPos(p)==null),"cold two-customer circuit");
                Ledger(book,100,100,"before power after restart");
                var g=(PowerGenerator)Node(0);
                Check(Node(1).Parent==g && Node(2).Parent==g && Node(3).Parent==Node(1) && Node(4).Parent==Node(2),"saved wiring");
                Run(g,50);
                Ledger(book,150,150,"after restart");
                PowerManager.Instance.RemoveParent(Node(2));
                Run(g,40);
                Check(Node(3).IsPowered && !Node(4).IsPowered && g.LastPowerUsed==8,"south branch cut");
                Ledger(book,190,150,"during outage");
            }else if(stage==2){
                Check(points.All(p=>w.GetChunkFromWorldPos(p)==null),"cold interrupted circuit");
                Check(Node(2)!=null && Node(2).Parent==null,"outage persisted");
                Check(book.Get("southUser",2).Status==ServiceAgreementStatus.Accepted,"interrupted agreement stays open");
                Ledger(book,190,150,"interrupted restart");
                var g=(PowerGenerator)Node(0);
                Run(g,30);
                Ledger(book,220,150,"outage after restart");
                PowerManager.Instance.SetParent(Node(2),g);
                Ledger(book,220,150,"reconnect alone");
                Run(g,60);
                Check(Node(4).IsPowered && g.LastPowerUsed==16,"south branch restored");
                Ledger(book,280,210,"after reconnect");
                Notices(g,book);
            }else throw new Exception("Fixture finished");
            File.WriteAllText(marker,(stage+1).ToString());
            Debug.Log("[lab] PASS");
        }catch(Exception e){Debug.Log("[lab] FAIL "+e);}
        w=null;Application.Quit();
    }
    sealed class Listener:Commands.Participant {
        readonly PlatformUserIdentifierAbs id;
        public bool here;
        public readonly System.Collections.Generic.List<string> heard=new System.Collections.Generic.List<string>();
        public Listener(string name){id=new Platform.Local.UserIdentifierLocal(name);}
        public override int Number{get{return 1;}}
        public override PlatformUserIdentifierAbs Id{get{return id;}}
        public override Vector3 Position(){return Vector3.zero;}
        public override Commands.Participant Find(int n){return null;}
        public override bool Ready{get{return here;}}
        public override void Send(string text){heard.Add(text);Debug.Log("[lab] notice "+text);}
    }
    void Notices(PowerGenerator g,UtilityBook book){
        book.TakeNotices(Seller);
        // One credit covers 12,987 updates at 77 microcredits. The next one ends the agreement.
        int left=(int)((UtilityBook.Unit-book.Get("southUser",2).TotalMicroCredits)/77);
        Run(g,left);
        Check(book.Get("southUser",2).Status==ServiceAgreementStatus.Accepted && book.TakeNotices("southUser").Length==0,"limit not reached early");
        Run(g,1);
        MeterGate.Tick(book);Run(g,2);
        Check(book.Get("southUser",2).EndReason=="spending limit" && !Node(4).IsPowered && Node(3).IsPowered,"limit ends billing and switches the line off");
        Check(book.Get("northUser",1).Status==ServiceAgreementStatus.Accepted,"other customer unaffected");
        Check(book.TakeNotices(Seller).Single().Contains("The line is off") && book.TakeNotices("southUser").Length==1
            && book.TakeNotices("northUser").Length==0,"both parties told, third party not");
        // An empty balance stops the power, and Dukes bring it back.
        var north=book.For("northUser");long owed=north.Balance;north.Balance=5;
        Run(g,1);MeterGate.Tick(book);Run(g,3);
        Check(!Node(3).IsPowered && north.Balance==5 && book.Get("northUser",1).Unpaid && book.Get("northUser",1).Status==ServiceAgreementStatus.Accepted,"no Dukes, no power, no overdraft");
        Check(book.TakeNotices("northUser").Length>0 && book.TakeNotices(Seller).Single().Contains("ran out of Dukes"),"both sides are told");
        north.Balance=owed-UtilityBook.Unit*2;book.Deposit("northUser",2);MeterGate.Tick(book);Run(g,3);
        Check(Node(3).IsPowered && !book.Get("northUser",1).Unpaid,"paying turns it back on");
        book.TakeNotices("northUser");
        book.SwitchMeter(Seller,HandymanMod.Key(P(2)),true);MeterGate.Tick(book);Run(g,2);
        Check(Node(4).IsPowered,"the installer can open an unsold line");

        var op=new Listener("FuelOperator");
        string id=op.Id.CombinedString;
        book.Found(id,"FuelCo");
        book.RegisterUnit(id,"Main",P(0).x,P(0).y,P(0).z);
        g.CurrentFuel=900;PlantOperations.WatchFuel(book);
        Check(book.For(id).Notices.Count==0,"full tank quiet");
        g.CurrentFuel=1;g.CurrentPower=(ushort)(g.MaxPower-g.OutputPerFuel+16*20);
        long remaining=PlantOperations.RemainingUpdates(g);
        PlantOperations.WatchFuel(book);PlantOperations.WatchFuel(book);
        Check(remaining==20 && !Commands.DeliverNotices(book,new[]{op}) && op.heard.Count==0,"notice waits for spawn");
        op.here=true;
        Commands.DeliverNotices(book,new[]{op});
        Commands.DeliverNotices(book,new[]{op});
        Check(op.heard.Count==1 && op.heard[0].Contains("about 20 updates"),"low fuel delivered once");
        Run(g,20);
        Check(g.IsOn && Node(3).IsPowered,"forecast updates delivered");
        Run(g,1);
        PlantOperations.WatchFuel(book);
        Commands.DeliverNotices(book,new[]{op});
        Check(!Node(3).IsPowered && op.heard.Count==2 && op.heard[1].Contains("out of fuel"),"dry bank delivered");
    }
}
