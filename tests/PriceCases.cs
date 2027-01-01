using System;
using System.IO;
using System.Linq;
using Handyman;

// Prices per kWh, and changing one while a customer is connected.
static class PriceCases {
    static int checks;
    static void Check(bool ok,string what){if(!ok)throw new Exception("Prices: "+what);checks++;}
    static void Refuse(Action op,string what){
        try{op();}catch(InvalidOperationException){checks++;return;}
        throw new Exception("Prices: allowed but should be refused: "+what);
    }
    static UtilityBook Sold(out ServiceAgreement c,int rate=20,int? limit=null){
        var b=new UtilityBook();b.Found("S","Grid");b.Placed("m","S");c=b.Offer("S","C","m",rate);
        b.Deposit("C",100);b.Accept("C",1,limit);b.TakeNotices("S");b.TakeNotices("C");return b;
    }
    internal static int Run(string path){
        checks=0;ServiceAgreement c;
        Check(Math.Abs(1000/(.16/3600)/UtilityBook.Unit-UtilityBook.PerKwh)<1e-9,"a kWh is 22.5 million watt-updates");
        for(int r=1;r<=100;r++)Check(UtilityBook.Rate(r*UtilityBook.PerKwh)==r,"price "+r+" converts back");
        Check(UtilityBook.Rate(23)==1 && UtilityBook.Rate(2250)==100 && UtilityBook.Priced(20)=="450 Dukes per kWh" && UtilityBook.Priced(5)=="112.5 Dukes per kWh","prices read well "+UtilityBook.Priced(5));
        Refuse(()=>UtilityBook.Rate(5),"an old style rate of five");Refuse(()=>UtilityBook.Rate(2251),"too high");

        var b=Sold(out c);
        b.Deliver("m",1000);
        Check(c.TotalMicroCredits==20000,"billed at the first price");
        Refuse(()=>b.Reprice("C",1,30),"the customer setting the price");
        Refuse(()=>b.Reprice("S",1,20),"the same price");
        Refuse(()=>b.Reprice("S",1,0),"nothing");Refuse(()=>b.Reprice("S",1,101),"too much");
        Check(!b.Reprice("S",1,30) && c.NewRate==30 && c.MicroCreditsPerWattTick==20 && !b.Closed("m"),"a raise waits and the power stays on");
        Check(b.TakeNotices("C").Any(n=>n.Contains("675 Dukes per kWh")),"the customer hears about it");
        b.Deliver("m",1000);Check(c.TotalMicroCredits==40000,"still billed at the old price");
        Refuse(()=>b.Answer("S",1,30,true),"the supplier answering");
        Refuse(()=>b.Answer("X",1,30,true),"a stranger answering");
        Refuse(()=>b.Reprice("S",1,30),"asking twice");
        b.Reprice("S",1,40);Refuse(()=>b.Answer("C",1,30,true),"agreeing to a price that has changed since");
        b.Save(path);var again=UtilityBook.Load(path);Check(again.Contracts[0].NewRate==40,"an open question survives a restart");
        b.Answer("C",1,40,true);
        Check(c.MicroCreditsPerWattTick==40 && c.NewRate==0 && c.OldWattTicks==2000 && c.OldMicroCredits==40000,"agreed");
        Check(b.TakeNotices("S").Any(n=>n.Contains("agreed")),"the supplier hears the answer");
        b.Deliver("m",1000);Check(c.TotalMicroCredits==80000 && c.TotalDeliveredWattTicks==3000,"billed at the new price");
        Check(b.For("C").Balance==100*UtilityBook.Unit-80000 && b.For("S").Balance==80000,"every Duke is accounted for");
        Check(b.Reprice("S",1,10) && c.MicroCreditsPerWattTick==10 && !b.Closed("m"),"a cut starts at once");
        b.Deliver("m",1000);Check(c.TotalMicroCredits==90000,"billed at the lower price");
        b.Save(path);again=UtilityBook.Load(path);
        again.Deliver("m",1000);Check(again.Contracts[0].TotalMicroCredits==100000,"totals across prices load and carry on");
        b.Reprice("S",1,50);b.Answer("C",1,50,false);Check(c.MicroCreditsPerWattTick==10 && c.NewRate==0,"no means the old price stays");
        b.Reprice("S",1,50);b.Reprice("S",1,10);Check(c.NewRate==0,"the supplier can take it back");Refuse(()=>b.Answer("C",1,50,true),"agreeing after that");
        b.Reprice("S",1,50);b.Reprice("S",1,5);Check(c.NewRate==0 && c.MicroCreditsPerWattTick==5,"a cut clears an open question");
        b.Reprice("S",1,60);b.Cancel("C",1);Check(c.NewRate==0,"ending clears it too");Refuse(()=>b.Reprice("S",1,2),"repricing a closed agreement");
        b.Save(path);UtilityBook.Load(path);checks++;

        b=new UtilityBook();b.Found("S","Grid");b.Placed("m","S");b.Offer("S",null,"m",20);Refuse(()=>b.Reprice("S",1,10),"repricing before anyone signs");

        // An unpaid line restarts at what one update costs now.
        b=new UtilityBook();b.Found("S","Grid");b.Placed("m","S");c=b.Offer("S","C","m",100);b.Deposit("C",1);b.Accept("C",1);
        b.Deliver("m",50000);Check(c.Unpaid && c.Due==5000000,"unpaid");
        b.Reprice("S",1,10);Check(c.Due==500000 && c.Unpaid,"the amount owed to restart follows the price");
        b.Resume();Check(!c.Unpaid,"a price cut can bring the power back");

        b=Sold(out c,20,1);b.Reprice("S",1,40);b.Answer("C",1,40,true);b.Deliver("m",20000);Check(c.Status==ServiceAgreementStatus.Accepted,"within the limit");
        b.Deliver("m",10000);Check(c.Status==ServiceAgreementStatus.Cancelled && c.TotalMicroCredits==800000,"the limit holds across prices");

        // A file somebody edited does not load.
        b=Sold(out c);b.Deliver("m",10);c.OldMicroCredits=5;b.Save(path);Refuse(()=>UtilityBook.Load(path),"totals that do not add up");
        c.OldMicroCredits=0;c.NewRate=5;b.Save(path);Refuse(()=>UtilityBook.Load(path),"a raise below the price");
        return checks;
    }
}
