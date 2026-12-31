using System;
using System.IO;
using System.Linq;
using Handyman;

static class NoticeCases {
    static int checks;
    static void Check(bool ok,string msg){if(!ok)throw new Exception("Notices: "+msg);checks++;}
    static string One(UtilityBook b,string who){
        var n=b.TakeNotices(who);
        Check(n.Length==1,who+" expected one notice, got "+n.Length+" "+String.Join(" / ",n));
        return n[0];
    }
    public static int Run(string path){
        checks=0;
        var b=new UtilityBook();
        b.Found("S","Grid");
        b.Placed("m","S");
        b.Offer("S","C","m",100);
        Check(b.TakeNotices("S").Length==0 && b.TakeNotices("nobody").Length==0 && b.Accounts.Count==2,"reading creates nothing");
        b.Deposit("C",500000);
        b.Accept("C",1,1);
        Check(One(b,"S").Contains("signed up"),"supplier told of acceptance");
        b.Deliver("m",10000);
        Check(b.TakeNotices("S").Length==0,"no notice while billing");
        b.Deliver("m",1);
        b.Save(path);b=UtilityBook.Load(path);
        string s=One(b,"S"),c=One(b,"C");
        Check(s.Contains("spending limit") && s.Contains("The line is off"),"supplier told the line is off after reload");
        Check(c.Contains("spending limit") && !c.Contains("unbilled"),"customer told billing stopped");
        b.Deliver("m",1);
        Check(b.TakeNotices("S").Length==0,"ended once");

        b.Offer("S","C","m",1);b.Cancel("C",2);
        Check(One(b,"S").Contains("withdrawn: ended by customer") && b.TakeNotices("C").Length==0,"decline reaches the other party only");
        b.Offer("S","C","m",1);b.Accept("C",3);b.TakeNotices("S");b.Cancel("S",3);
        Check(One(b,"C").Contains("ended by supplier") && b.TakeNotices("S").Length==0,"supplier cancel reaches customer only");
        b.Offer("S","C","m",1);b.Accept("C",4);b.TakeNotices("S");b.Removed("m");
        Check(!One(b,"S").Contains("unbilled") && One(b,"C").Contains("meter removed"),"removed meter carries no power");

        for(int i=0;i<25;i++)b.Notify("C","n"+i);
        b.Save(path);b=UtilityBook.Load(path);
        var kept=b.TakeNotices("C");
        Check(kept.Length==UtilityBook.NoticeLimit && kept[0]=="n15" && kept.Last()=="n24","keeps the newest");

        b.RegisterUnit("S","East",1,2,3);
        var u=b.Units[0];
        Check(!b.ObserveFuel(u,false,0,0) && b.TakeNotices("S").Length==0,"new empty bank is quiet");
        Check(!b.ObserveFuel(u,true,900,-1),"idle bank has no estimate");
        b.ObserveFuel(u,true,900,2001);
        Check(b.TakeNotices("S").Length==0,"plenty of fuel");
        b.ObserveFuel(u,true,500,2000);
        Check(One(b,"S").Contains("about 2000 updates"),"low fuel warning");
        Check(!b.ObserveFuel(u,true,400,9000) && !b.ObserveFuel(u,true,390,10),"changing load does not repeat it");
        b.Save(path);b=UtilityBook.Load(path);u=b.Units[0];
        Check(!b.ObserveFuel(u,true,380,10) && b.TakeNotices("S").Length==0,"restart does not repeat it");
        b.ObserveFuel(u,true,900,5000);
        b.ObserveFuel(u,true,800,1500);
        Check(One(b,"S").Contains("about 1500"),"refill rearms");
        b.ObserveFuel(u,false,0,0);b.ObserveFuel(u,false,0,0);
        Check(One(b,"S").Contains("out of fuel"),"dry bank reported once");
        Check(!b.ObserveFuel(u,false,50,0) && b.TakeNotices("S").Length==0,"switched off by hand is quiet");

        // Books written before notices existed have none of the new elements.
        string text=File.ReadAllText(path);
        text=System.Text.RegularExpressions.Regex.Replace(text,@"<Notices>.*?</Notices>|<Notices />|<Fuel>\w+</Fuel>|<WarnedFuel>\d+</WarnedFuel>","",System.Text.RegularExpressions.RegexOptions.Singleline);
        Check(!text.Contains("Notices") && !text.Contains("Fuel"),"old format fixture");
        File.WriteAllText(path,text);
        b=UtilityBook.Load(path);
        Check(b.Units.Count==1 && b.Units[0].Fuel==FuelWatch.Unseen && b.For("S").Notices.Count==0,"old book loads");
        return checks;
    }
}
