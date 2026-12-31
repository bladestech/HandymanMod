using System;
using System.Linq;
using Handyman;

// The yearly calendar against what each land should feel like.
static class SeasonCases {
    static int n;
    static void Check(bool ok,string what){n++;if(!ok)throw new Exception("Season: "+what);}
    static double[] Hours(string biome,string weather,int season,double rain,double clouds){
        // A whole season of hours, seven days long.
        return Enumerable.Range(0,7*24).Select(h=>Seasons.Temperature(biome,weather,season*7+h/24.0,7,rain,clouds)).ToArray();
    }
    public static int Run(){
        n=0;
        Check(Seasons.Say(0,7)=="Summer, day 1 of 7" && Seasons.Say(13.9,7)=="Autumn, day 7 of 7" && Seasons.Say(14,7)=="Winter, day 1 of 7" && Seasons.Say(28,7)=="Summer, day 1 of 7","calendar");
        for(int days=1;days<=100;days+=9)for(int s=0;s<4;s++)Check(Seasons.Index(Seasons.Year((s+.5)*days,days))==s,"season "+s+" at length "+days);
        Func<string,int,double> mean=(b,s)=>Hours(b,"default",s,0,20).Average();
        foreach(var b in new[]{"pine_forest","burnt_forest","desert","snow","wasteland"}){
            Check(mean(b,0)>mean(b,1)+3 && mean(b,1)>mean(b,2) && mean(b,3)>mean(b,2) && mean(b,0)>mean(b,3),b+" seasons in order");
            for(int s=0;s<4;s++){
                var h=Hours(b,"default",s,0,20);
                Check(h.All(t=>t>-25 && t<125),b+" stays believable, "+h.Min()+" to "+h.Max());
                double noon=Enumerable.Range(0,7).Average(d=>h[d*24+15]),night=Enumerable.Range(0,7).Average(d=>h[d*24+3]);
                Check(noon-night>10,b+" nights are colder");
                var clear=Hours(b,"default",s,0,0);var grey=Hours(b,"default",s,0,100);
                Check(clear.Max()-clear.Min()>grey.Max()-grey.Min(),b+" clouds even out the day");
                for(int i=1;i<h.Length;i++)Check(Math.Abs(h[i]-h[i-1])<7,b+" changes gradually");
            }
        }
        Check(mean("desert",0)>mean("pine_forest",0)+10 && mean("pine_forest",0)>mean("snow",0)+25,"lands differ in summer");
        Check(mean("snow",2)<mean("pine_forest",2)-10,"the snow biome is the coldest");
        // Rain turns to snow at 32.
        foreach(int s in new[]{0,1,2,3})foreach(var w in new[]{"rainlight","rainheavy","storm","stormbuild","fog","cold","default"}){
            Check(Hours("snow",w,s,60,80).All(t=>t<=32),"snow biome always snows");
            foreach(var b in new[]{"desert","burnt_forest","wasteland"})Check(Hours(b,w,s,60,80).All(t=>t>32),b+" never snows");
        }
        Check(Hours("pine_forest","rainlight",0,45,80).All(t=>t>40),"no snow in a forest summer");
        Check(Hours("pine_forest","rainlight",2,45,80).Count(t=>t<=32)>140,"forest winters are snowy "+Hours("pine_forest","rainlight",2,45,80).Count(t=>t<=32));
        Check(Double.IsNaN(Seasons.Temperature("pine_forest","twitch_snow",3,7,50,50)) && Double.IsNaN(Seasons.Temperature("moon","default",3,7,0,0)) && Double.IsNaN(Seasons.Temperature(null,null,3,7,0,0)),"viewer events and unknown lands keep stock weather");
        // More winter snowfall in the forest, everything else as stock.
        double last=-1;int wet=0;
        for(int i=0;i<1000;i++){
            double r=i/1000.0,f=Seasons.Forecast("pine_forest",.6,r);
            Check(f>=last && f>=0 && f<1,"forecast keeps its order");last=f;if(f>=.9)wet++;
            Check(Seasons.Forecast("pine_forest",.1,r)==r && Seasons.Forecast("desert",.6,r)==r,"other forecasts are stock");
        }
        Check(wet>400 && wet<500,"nearly half of winter rolls bring snow "+wet);
        double c=0;
        for(int i=0;i<4;i++)c=Seasons.Settle(c,25,60,1);
        Check(c>.9,"four hours of snow cover the ground "+c);
        Check(Seasons.Settle(c,30,0,24)==c,"it stays while it freezes");
        Check(Seasons.Settle(c,50,0,8)==0,"and melts on a mild day");
        Check(Seasons.Settle(0,50,80,8)==0,"rain leaves nothing");
        Check(Seasons.Bound("snow",80,40)==30 && Seasons.Bound("desert",80,20)==35 && Seasons.Bound("pine_forest",80,20)==20 && Seasons.Bound("desert",0,20)==20,"fronts keep the right kind of rain");
        // The longest link a player can make, straight through the open.
        var clock=System.Diagnostics.Stopwatch.StartNew();
        foreach(int first in new[]{-1,0}){
            var path=DuctRoute.Find(new Cell(0,60,0),new Cell(17,77,17),first,q=>3);
            Check(path!=null && path.Count<=60,"a long outdoor duct finds a way "+(path==null?0:path.Count));
        }
        Console.WriteLine("Longest open duct takes "+clock.ElapsedMilliseconds/2+" ms");
        Check(clock.ElapsedMilliseconds<3000,"and quickly");
        Notices();
        return n;
    }

    // What a player is told about the season, once per key.
    static void Notices(){
        string key;
        string t=Seasons.Notice(0.5,7,null,out key);
        Check(t!=null && key=="0" && t.Contains("It is summer") && t.Contains("Winter comes in about 14 days"),"first sight in summer says when winter comes");
        Check(Seasons.Notice(0.5,7,key,out key)==null && key=="0","the same season is not told twice");
        t=Seasons.Notice(6.5,7,"0",out key);
        Check(key=="0e" && t!=null && t.Contains("Autumn starts tomorrow"),"the last day of summer warns of autumn");
        t=Seasons.Notice(7.2,7,"0e",out key);
        Check(key=="1" && t!=null && t.StartsWith("Autumn is here"),"the first day of autumn is announced");
        Check(Seasons.Notice(7.9,7,"1",out key)==null && key=="1","nothing more through autumn");
        Check(Seasons.Notice(13.99,7,"1",out key)!=null && key=="1e","the last day of autumn gets its own key");
        t=Seasons.Notice(14.5,7,null,out key);
        Check(key=="2" && t!=null && t.Contains("Snow falls in the forest"),"first sight in winter warns about snow");
        t=Seasons.Notice(0.5,1,null,out key);
        Check(t!=null && key=="0","a one-day season gives a first notice");
        t=Seasons.Notice(1.5,1,"0",out key);
        Check(t!=null && key=="1","a one-day season is announced each new day");
        Check(Seasons.Notice(1.9,1,"1",out key)==null && key=="1","a one-day season is silent for the rest of its day");
    }
}
