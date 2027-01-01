using System;
using Handyman;

static class StormCases {
    public static int Run(){
        int n=0;
        Action<bool,string> check=(ok,what)=>{n++;if(!ok)throw new Exception(what);};
        check(StormMath.Downpour(.5)==0 && StormMath.Downpour(.95)==1 && StormMath.Downpour(.78)>.3,"drizzle is left alone and a downpour is a storm");
        check(StormMath.Blizzard(.4)==0 && StormMath.Blizzard(.95)==1,"light snow is left alone");
        double lo=1,hi=0,step=0;
        for(double t=0;t<4000;t+=.05){
            double g=StormMath.Gust(t),v=StormMath.Veil(t);
            lo=Math.Min(lo,g);hi=Math.Max(hi,g);step=Math.Max(step,Math.Abs(StormMath.Gust(t+.016)-g));
            check(g>=0 && g<=1 && v>=0 && v<=1,"wind and whiteout stay in range");
        }
        check(lo<.1 && hi>.9 && step<.03,"gusts use the whole range without jumping "+step);
        for(double t=0;t<600;t+=.5)check(StormMath.Haze(1,0,t)<.03 && StormMath.Haze(0,1,t)<.14,"you can always see through a storm");
        check(Math.Atan(StormMath.Lean(1))*180/Math.PI<20 && Math.Atan(StormMath.Lean(0))*180/Math.PI<5,"rain falls more than it flies");
        var r=new Random(5);double sum=0;int near=0;
        for(int i=0;i<4000;i++){
            double w=StormMath.Wait(1,r.NextDouble(),r.NextDouble()),d=StormMath.Distance(r.NextDouble(),r.NextDouble()),l=StormMath.Loudness(d);
            sum+=w;if(d<420)near++;
            check(w>=1.5 && w<30 && d>=90 && d<2200 && l>=.12 && l<=1,"strikes stay sensible");
        }
        check(sum/4000>4 && sum/4000<12,"a hard storm strikes every few seconds "+sum/4000);
        check(near>400 && near<1600,"most strikes are far off "+near);
        check(Math.Abs(StormMath.Delay(1029)-3)<.01,"thunder from a kilometre away takes three seconds");
        return n;
    }
}
