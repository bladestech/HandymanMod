using System;
using System.IO;
using System.Linq;
using Handyman;

static class BreakerCases {
    static void Is(bool ok,string what){if(!ok)throw new Exception("Breaker "+what);}
    static bool Refused(Action a){try{a();return false;}catch(InvalidOperationException){return true;}}
    public static int Run(string path){
        int over=0,trips=0;
        for(int i=0;i<1000;i++)if(BreakerMath.Step(ref over,500,500))trips++;
        for(int i=0;i<1000;i++)if(BreakerMath.Step(ref over,60000,0))trips++;
        Is(trips==0,"at or without a limit never trips");
        for(int i=1;i<BreakerMath.Delay;i++)Is(!BreakerMath.Step(ref over,501,500),"early trip");
        Is(BreakerMath.Step(ref over,501,500) && over==0,"trips on time");
        // Short surges with longer rests between them never add up.
        for(int n=0;n<50;n++){for(int i=0;i<10;i++)Is(!BreakerMath.Step(ref over,900,500),"surge");for(int i=0;i<10;i++)BreakerMath.Step(ref over,100,500);}
        Is(BreakerMath.Next(0,-1)==0 && BreakerMath.Next(5000,1)==5000 && BreakerMath.Next(500,1)==1000,"rating steps");
        var b=new UtilityBook();
        b.Found("own","North");b.Placed("1,2,3","own");b.Deposit("buy",1);b.Accept("buy",b.Offer("own","buy","1,2,3",5).Number);b.TakeNotices("own");b.TakeNotices("buy");
        b.LimitLine("0,0,0","1,2,3",500);
        b.TripLine("0,0,0","1,2,3",620,"Line 1","East","own");
        var line=b.BreakerAt("0,0,0","1,2,3");
        Is(line.Tripped && !line.Off,"records a trip");
        Is(b.TakeNotices("own").Single().Contains("620 W") && b.TakeNotices("buy").Single().Contains("not billed"),"tells both sides");
        Is(b.BreakerAt("9,9,9","1,2,3")==null,"belongs to one feeder");
        b.SwitchLine("0,0,0","1,2,3",true);Is(!line.Tripped && line.Limit==500,"reset keeps the limit");
        b.NameLine("0,0,0","1,2,3","Main street");
        Is(Refused(()=>b.NameLine("0,0,0","4,5,6","main STREET")),"names are unique on a panel");
        foreach(var bad in new[]{"","x"," ab","ab ","a,b","<b>","123456789012345678901"})Is(Refused(()=>b.NameLine("0,0,0","1,2,3",bad)),"refuses name "+bad);
        Is(Refused(()=>b.LimitLine("0,0,0","1,2,3",7)),"refuses odd limits");
        b.SwitchLine("0,0,0","1,2,3",false);b.Save(path);
        var again=UtilityBook.Load(path).BreakerAt("0,0,0","1,2,3");
        Is(again.Off && again.Limit==500 && again.Name=="Main street","survives saving");
        string text=File.ReadAllText(path);
        File.WriteAllText(path,text.Replace("<Limit>500</Limit>","<Limit>-1</Limit>"));
        bool refused=false;try{UtilityBook.Load(path);}catch(Exception){refused=true;}
        Is(refused,"refuses damaged records");
        b.LimitLine("8,8,8","1,2,3",100);
        Is(b.Breakers.Count==1 && b.BreakerAt("0,0,0","1,2,3")==null,"rewiring starts fresh");
        Is(b.DropBreakers(l=>l.Panel=="8,8,8") && b.Breakers.Count==0,"removal forgets lines");
        return 16;
    }
}
