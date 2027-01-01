using System;
using UnityEngine;
using Handyman;

public partial class Lab {
    sealed class Tester:Commands.Participant {
        int n;
        PlatformUserIdentifierAbs id;
        public Tester other;
        public Vector3 location;
        public string last;
        public Tester(int number,string name){
            n=number;id=new Platform.Local.UserIdentifierLocal(name);
        }
        public override int Number {get{return n;}}
        public override PlatformUserIdentifierAbs Id {get{return id;}}
        public override Vector3 Position(){return location;}
        public override Commands.Participant Find(int i){return i==n?this:(other!=null && other.Number==i?other:null);}
        public override void Send(string text){last=text;}
        public void Run(string command,string expected){
            last=null;
            Commands.Execute(this,"/hm "+command);
            if(last==null || !last.Contains(expected))throw new Exception(command+" returned "+last+" expected "+expected);
        }
    }
    void UserFlow(PowerGenerator g,UtilityBook book){
        var seller=new Tester(10,"GridOwner");
        var buyer=new Tester(20,"Subscriber");
        var stranger=new Tester(30,"Other");
        var op=new Tester(52,"Operator");
        g.Update();
        op.Run("bank East 1","2992 W");
        op.Run("bank East 2","off");
        op.Run("plan East 2992! 1?","1? -> no fit");
        op.Run("plan East 3000!","3000! -> no fit");
        Check(g.Children.Count==1 && g.LastPowerUsed==8,"preview preserves wiring");
        seller.other=buyer;
        buyer.other=seller;
        seller.location=P(0).ToVector3();
        buyer.Run("account","20");
        seller.Run("company SunCurrent","now SunCurrent");
        seller.Run("bind South","Only the owner");
        seller.Run("meter","within four blocks");
        seller.location=P(1).ToVector3();
        seller.Run("meter","707 W-updates");
        seller.Run("meter","7 W drawn, 7 W delivered");
        seller.Run("trace","100 m");
        string key=HandymanMod.Key(P(1));
        book.Cancel("testBuyer",1);
        book.Placed(key,seller.Id.CombinedString);
        seller.Run("offer 20 2251","23 to 2250");seller.Run("offer 20 5","23 to 2250");
        seller.Run("offer 20 157","157.5 Dukes per kWh");
        var number=book.Contracts.Count;
        Check(buyer.last.Contains("SunCurrent") && buyer.last.Contains("157.5 Dukes"),"customer receives offer");
        stranger.Run("show "+number,"Private agreement");
        stranger.Run("usage "+number,"Private agreement");
        buyer.Run("usage "+number,"0.049 Dukes per 1000 updates");
        Check(HandymanMod.Total(P(1))==707,"private price preview leaves usage unchanged");
        seller.Run("accept "+number,"Only the customer");
        buyer.Run("list","#"+number+" buy Pending");
        MeterGate.Tick(book);
        for(int i=0;i<10;i++)g.Update();
        Check(!Node(2).IsPowered && HandymanMod.Total(P(1))==707,"an offered line stays off until someone signs up");
        buyer.Run("statement","purchases 0,");
        buyer.Run("accept "+number,"Add some Dukes");
        book.For(buyer.Id.CombinedString).Balance=1000*UtilityBook.Unit;
        buyer.Run("accept "+number+" 5","Accepted");
        MeterGate.Tick(book);g.Update();
        seller.Run("usage "+number,"Accepted | 7 W drawn");
        for(int i=0;i<99;i++)g.Update();
        buyer.Run("show "+number,"0.0049 of 5");
        buyer.Run("statement","purchases 0.0049");
        seller.Run("statement","sales 0.0049");
        buyer.Run("cancel "+number,"ended by customer");
        buyer.Run("usage "+number,"Agreement closed");
        for(int i=0;i<20;i++)g.Update();
        buyer.Run("statement","balance 999.9951");
        Check(true,"simulated customer offer, private access, payment, cap and cancellation");
        // Preserve the installation for the rest of the circuit tests.
        book.Placed(key,"testSeller");
        book.Offer("testSeller","testBuyer",key,5);
        book.Accept("testBuyer",book.Contracts.Count);
        MeterGate.Tick(book);g.Update();
    }
}
