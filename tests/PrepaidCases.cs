using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Handyman;

// Dukes in and out, lines that shut off when the balance runs out, company names, and the saved book.
static class PrepaidCases {
    static int checks;
    static void Check(bool ok,string what){if(!ok)throw new Exception("Prepaid: "+what);checks++;}
    static void Refuse(Action op,string what){
        try{op();}catch(InvalidOperationException){checks++;return;}
        throw new Exception("Prepaid: allowed but should be refused: "+what);
    }
    static bool ValidName(string name){return name!=null && Regex.IsMatch(name,@"\A[A-Za-z0-9_-]{2,24}\z");}
    static long Total(UtilityBook b,params string[] who){return who.Sum(w=>b.For(w).Balance);}

    // Seller S owns meter m. Customer C is offered it at 100 micro-Dukes per watt-tick, so 10000 W costs one Duke a tick.
    static UtilityBook Grid(out ServiceAgreement c){
        var b=new UtilityBook();
        b.Found("S","Grid");
        b.Placed("m","S");
        c=b.Offer("S","C","m",100);
        return b;
    }

    static void Defaults(){
        Check(UtilityBook.ShutOff,"shut-off is the server rule by default");
        var b=new UtilityBook();
        Check(b.For("x").Balance==0,"balances start at nothing");
        Check(UtilityBook.Unit==1000000,"one Duke is the unit");
    }

    static void OfferClosesTheLineUntilAccepted(){
        ServiceAgreement c;
        var b=Grid(out c);
        Check(b.Closed("m"),"an offer closes the line");
        Refuse(()=>b.Accept("C",1),"accepting with no Dukes");
        Refuse(()=>b.Deposit("C",0),"depositing nothing");
        Refuse(()=>b.Deposit("C",-3),"depositing a negative amount");
        b.Deposit("C",1);
        Refuse(()=>b.Accept("S",1),"the seller accepting its own offer");
        b.Accept("C",1);
        Check(!b.Closed("m") && c.CustomerId=="C" && c.Status==ServiceAgreementStatus.Accepted,"accepting opens the line and records who accepted");
        Check(b.For("C").Balance==UtilityBook.Unit,"accepting does not take Dukes");
    }

    static void PublicOfferAnyoneWithDukesMayAccept(){
        var b=new UtilityBook();
        b.Found("S","Grid");
        b.Placed("m","S");
        var pub=b.Offer("S",null,"m",100);
        Check(b.Closed("m") && pub.CustomerId==null,"a public offer closes the line");
        Refuse(()=>b.Accept("S",1),"the seller accepting its own public offer");
        Refuse(()=>b.Accept("D",1),"a stranger with no Dukes accepting");
        b.Deposit("D",2);
        b.Accept("D",1);
        Check(pub.CustomerId=="D" && !b.Closed("m"),"a stranger with Dukes may accept a public offer, and is recorded");
    }

    static void DeliverWithoutMoneyShutsOffOnce(){
        ServiceAgreement c;
        var b=Grid(out c);
        b.Deposit("C",1);b.Accept("C",1);
        b.TakeNotices("S");b.TakeNotices("C");
        long before=Total(b,"S","C");
        b.Deliver("m",10000);
        Check(c.TotalMicroCredits==UtilityBook.Unit && b.For("C").Balance==0 && b.For("S").Balance==UtilityBook.Unit,"a paid tick moves the Duke to the seller");
        b.TakeNotices("C");// The low-balance warning from that last paid tick.
        b.Deliver("m",1);
        Check(c.Unpaid && b.Closed("m") && c.Status==ServiceAgreementStatus.Accepted,"running out shuts the line but keeps the agreement");
        Check(b.For("C").Balance==0 && c.TotalMicroCredits==UtilityBook.Unit && b.For("S").Balance==UtilityBook.Unit,"nothing is charged and nothing is overdrawn");
        Check(Total(b,"S","C")==before,"money is conserved");
        Check(b.TakeNotices("C").Length==1 && b.TakeNotices("S").Length==1,"both sides are told once");
        b.Deliver("m",1);
        Check(b.TakeNotices("C").Length==0 && b.TakeNotices("S").Length==0,"the shut-off is not reported again");
    }

    static void PartOfADukeIsNotEnough(){
        ServiceAgreement c;
        var b=Grid(out c);
        b.Deposit("C",1);b.Accept("C",1);
        b.Deliver("m",10000);
        b.For("C").Balance=500000;
        b.Deliver("m",10000);
        Check(c.Unpaid && b.Closed("m") && b.For("C").Balance==500000,"half a Duke does not pay a Duke tick");
        Check(!b.Resume() && c.Unpaid,"half a Duke does not turn the power back on");
        b.Deposit("C",1);
        Check(!c.Unpaid && !b.Closed("m"),"a Duke deposit turns the power back on");
        var back=b.TakeNotices("C");
        Check(back.Any(t=>t.Contains("back on")),"the customer is told the power is back");
    }

    static void LowBalanceWarnsOncePerDeposit(){
        ServiceAgreement c;
        var b=Grid(out c);
        b.Deposit("C",2);b.Accept("C",1);
        b.TakeNotices("C");
        b.Deliver("m",10000);
        var low=b.TakeNotices("C");
        Check(low.Length==1 && low[0].Contains("running low"),"a low balance is warned about");
        b.Deliver("m",10000);
        Check(b.TakeNotices("C").Length==0,"the low balance is warned about only once");
        b.Deposit("C",3);
        b.Deliver("m",10000);
        Check(b.TakeNotices("C").Any(t=>t.Contains("running low")),"a new deposit rearms the warning");
    }

    static void ShutOffOffEndsTheAgreement(){
        UtilityBook.ShutOff=false;
        try{
            ServiceAgreement c;
            var b=Grid(out c);
            Check(!b.Closed("m"),"without shut-off nothing is closed");
            b.Deposit("C",1);b.Accept("C",1);
            b.Deliver("m",10000);
            b.Deliver("m",1);
            Check(c.Status==ServiceAgreementStatus.Cancelled && c.EndReason=="out of Dukes","an unaffordable update ends the agreement with out of Dukes");
            Check(!b.Closed("m"),"closed is always false without shut-off");
        } finally {
            UtilityBook.ShutOff=true;
        }
    }

    static void EndingLeavesClosedAndWithdrawingReopens(){
        ServiceAgreement c;
        var b=Grid(out c);
        b.Deposit("C",1);b.Accept("C",1);
        b.Cancel("S",1);
        Check(b.Closed("m") && c.Status==ServiceAgreementStatus.Cancelled,"ending a paid agreement leaves the line closed");

        var d=Grid(out c);
        Check(d.Closed("m"),"setup: the offer is closed");
        d.Cancel("C",1);
        Check(!d.Closed("m") && c.Status==ServiceAgreementStatus.Cancelled,"withdrawing an unaccepted offer reopens the line");
    }

    // Each update costs 1.2 Dukes. One Duke in the account must not buy the line back every two seconds.
    static void DearLinesNeedTheWholeUpdate(string path){
        ServiceAgreement c;
        var b=Grid(out c);
        b.Deposit("C",1);b.Accept("C",1);
        b.Deliver("m",12000);
        Check(c.Unpaid && c.Due==1200000 && b.For("C").Balance==UtilityBook.Unit,"an update dearer than the balance shuts the line");
        for(int i=0;i<5;i++)Check(!b.Resume() && b.Closed("m"),"the same balance never reopens it");
        b.Save(path);b=UtilityBook.Load(path);c=b.Get("C",1);
        Check(!b.Resume() && b.Closed("m"),"not after a restart either");
        b.Deposit("C",1);
        Check(!c.Unpaid && c.Due==0 && !b.Closed("m"),"enough for one update does");
        b.Deliver("m",12000);
        Check(c.TotalMicroCredits==1200000 && !c.Unpaid,"and that update is paid");
    }
    static void DecliningKeepsAClosedLineClosed(string path){
        ServiceAgreement c;
        var b=Grid(out c);
        b.Deposit("C",1);b.Accept("C",1);b.Cancel("S",1);
        b.Offer("S","C","m",50);
        b.Save(path);b=UtilityBook.Load(path);
        b.Cancel("C",2);
        Check(b.Closed("m"),"declining a new offer does not switch an ended line back on");
        b.Offer("S",null,"m",50);b.Cancel("S",3);
        Check(b.Closed("m"),"nor does withdrawing one");
        b.SwitchMeter("S","m",true);b.Offer("S",null,"m",50);b.Cancel("S",4);
        Check(!b.Closed("m"),"a line that was on goes back on");
    }
    static void APayoutSurvivesARestart(string path){
        var b=new UtilityBook();
        b.Deposit("C",10);b.Withdraw("C",4);int slip=b.For("C").Slip;
        b.Save(path);b=UtilityBook.Load(path);
        Check(b.For("C").Owed==4 && b.For("C").Slip==slip && b.For("C").Balance==6*UtilityBook.Unit,"a payout nobody confirmed is still owed after a restart");
        File.WriteAllText(path,System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(path),"<(Owed|Slip|Due|WasOff)>[^<]*</[^>]*>",""));
        Check(UtilityBook.Load(path).For("C").Owed==0,"a book from before payouts were tracked loads");
    }

    static void SwitchMeterOnlyForInstallerWithoutAgreement(){
        var b=new UtilityBook();
        b.Found("S","Grid");
        b.Placed("m","S");
        Refuse(()=>b.SwitchMeter("X","m",true),"someone else switching the meter");
        b.SwitchMeter("S","m",false);
        Check(b.Closed("m"),"the installer can switch a meter off");
        b.SwitchMeter("S","m",true);
        Check(!b.Closed("m"),"the installer can switch it back on");
        b.Offer("S","C","m",100);
        Refuse(()=>b.SwitchMeter("S","m",true),"switching a meter with an agreement");
    }

    static void WithdrawGivesWholeDukesAtMost20000(){
        var b=new UtilityBook();
        b.For("W").Balance=25000L*UtilityBook.Unit+500000;
        Check(b.Withdraw("W",30000)==20000,"at most 20000 Dukes at a time");
        Check(b.For("W").Balance==5000L*UtilityBook.Unit+500000,"the rest stays, the half Duke too");
        Refuse(()=>b.Withdraw("W",3),"taking out more before the last payout arrived");
        int slip=b.For("W").Slip;
        Check(b.For("W").Owed==20000 && slip>0 && !b.Arrived("W",slip+1) && !b.Arrived("X",slip) && b.For("W").Owed==20000,"a payout is owed until its own number comes back");
        Check(b.Arrived("W",slip) && b.For("W").Owed==0 && !b.Arrived("W",slip),"and is settled once");
        Check(b.Withdraw("W",3)==3 && b.For("W").Slip!=slip && b.For("W").Balance==4997L*UtilityBook.Unit+500000,"a smaller amount is taken exactly");
        Refuse(()=>b.Withdraw("W",0),"withdrawing nothing");
        b.For("P").Balance=500000;
        Refuse(()=>b.Withdraw("P",5),"half a Duke has no whole Dukes to take out");
        Check(b.For("P").Balance==500000,"a refused withdrawal takes nothing");
    }

    static void CompanyNamesAreValidAndUnique(){
        var b=new UtilityBook();
        string a=b.Company("p1","Ash!?");
        Check(a=="Ash-Power","symbols are dropped from the stem");
        Check(b.Company("p1","zzz")==a,"a company is only made once");
        string e=b.Company("p2","");
        Check(e=="County-Power","an empty name still gets a company");
        string n=b.Company("p3",null);
        Check(ValidName(n),"a null name gives a valid company");
        string l=b.Company("p4",new string('x',40));
        Check(ValidName(l) && l.Length<=24,"a long name is cut to a valid company");
        string d=b.Company("p5","ASH");
        Check(d=="ASH-Power2","a duplicate name gets a number");
        string f=b.Company("p6","%%");
        Check(ValidName(f) && f!=e && f!=n,"a name of only symbols gets a unique valid company");
        Check(!b.Company("p7","ASH").Equals(d),"a later duplicate does not reuse a name");
    }

    static void RenameKeepsTheOldNameWhenRefused(){
        var b=new UtilityBook();
        b.Found("A","Volt");
        b.Found("B","West");
        Refuse(()=>b.Rename("A","West"),"renaming to a taken name");
        Check(b.For("A").Company=="Volt","a taken name keeps the old one");
        Refuse(()=>b.Rename("A","<>"),"renaming to an invalid name");
        Check(b.For("A").Company=="Volt","an invalid name keeps the old one");
        Refuse(()=>b.Rename("A",null),"renaming to nothing");
        Check(b.For("A").Company=="Volt","nothing keeps the old one");
        b.Rename("A","Bolt");
        Check(b.For("A").Company=="Bolt","a valid free name is taken");
    }

    static void SaveAndLoadKeepsEverything(string path){
        var b=new UtilityBook();
        b.Found("S","Grid");
        b.Placed("off","S");
        b.SwitchMeter("S","off",false);
        b.Placed("unp","S");
        var unpaid=b.Offer("S","C","unp",100);
        b.Deposit("C",1);b.Accept("C",1);
        b.Deliver("unp",10000);
        b.Deliver("unp",1);
        Check(unpaid.Unpaid,"setup: the agreement is unpaid");
        b.Placed("pub","S");
        var pending=b.Offer("S",null,"pub",50);
        b.Placed("gone","S");
        b.Offer("S",null,"gone",50);
        b.Cancel("S",3);
        b.RegisterUnit("S","East",1,2,3);
        b.RegisterUnit("S","East",4,2,3);
        b.Units[1].Wire="1,2,3";
        var t=b.PlaceClimate(0,0,0,ClimateMath.Thermostat,"S");
        var v=b.PlaceClimate(4,0,0,ClimateMath.Vent,"S");
        b.Join(t,v,"0,0,0;4,0,0",4,0);
        b.Break(c=>c.Equals(new Cell(2,0,0)));
        b.Save(path);

        var l=UtilityBook.Load(path);
        Check(l.Closed("off") && !l.Closed("gone"),"a switched-off meter stays off, a withdrawn offer stays open");
        Check(l.Get("S",unpaid.Number).Unpaid && l.Closed("unp"),"an unpaid customer stays shut off");
        Check(l.Get("S",unpaid.Number).Status==ServiceAgreementStatus.Accepted,"the unpaid agreement is kept");
        Check(l.Get("Z",pending.Number).CustomerId==null && l.Get("Z",pending.Number).Status==ServiceAgreementStatus.Pending,"a public pending offer is kept");
        Check(l.Get("S",3).Status==ServiceAgreementStatus.Cancelled && l.Get("S",3).EndReason=="ended by supplier","a withdrawn public offer is kept");
        Check(l.Units.Count==2 && l.Units[1].Wire=="1,2,3","a wire is kept");
        Check(l.ClimateAt(4,0,0).Break==3 && l.ClimateAt(4,0,0).Path=="0,0,0;4,0,0","a broken duct is kept");
    }

    static void VersionOneBooksLoseTheirCredits(string path){
        var b=new UtilityBook();
        b.Found("S","Grid");
        b.Placed("m","S");
        b.Offer("S","C","m",100);
        b.For("S").Balance=3*UtilityBook.Unit;
        b.For("C").Balance=2*UtilityBook.Unit;
        b.Save(path);
        string text=File.ReadAllText(path);
        File.WriteAllText(path,text.Replace("<Version>2</Version>","<Version>1</Version>"));
        var v=UtilityBook.Load(path);
        Check(v.For("S").Balance==0 && v.For("C").Balance==0,"old test credits do not become Dukes");
        Check(v.Version==2,"the book is version 2 after loading");
        Check(File.Exists(path+".credits"),"a copy of the old book is kept");
        Check(v.Get("S",1).Status==ServiceAgreementStatus.Pending && v.Get("S",1).CustomerId=="C","agreements are kept");
        foreach(string f in new[]{path+".credits",path+".bak",path+".new"})if(File.Exists(f))File.Delete(f);
    }

    public static int Run(string path){
        checks=0;
        Defaults();
        OfferClosesTheLineUntilAccepted();
        PublicOfferAnyoneWithDukesMayAccept();
        DeliverWithoutMoneyShutsOffOnce();
        PartOfADukeIsNotEnough();
        LowBalanceWarnsOncePerDeposit();
        ShutOffOffEndsTheAgreement();
        EndingLeavesClosedAndWithdrawingReopens();
        SwitchMeterOnlyForInstallerWithoutAgreement();
        WithdrawGivesWholeDukesAtMost20000();
        CompanyNamesAreValidAndUnique();
        RenameKeepsTheOldNameWhenRefused();
        DearLinesNeedTheWholeUpdate(path+".dear");
        DecliningKeepsAClosedLineClosed(path+".closed");
        APayoutSurvivesARestart(path+".owed");
        SaveAndLoadKeepsEverything(path+".book");
        VersionOneBooksLoseTheirCredits(path+".v1");
        return checks;
    }
}
