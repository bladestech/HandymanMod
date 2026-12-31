using System;
using System.Collections.Generic;
using System.Linq;

namespace Handyman {
    // Believable outdoor temperatures: a yearly cycle, days and nights, and passing weather. All in Fahrenheit.
    // The world starts with summer, so new players get two mild seasons before their first winter.
    // No game code, so the unit tests can check it.
    public static class Seasons {
        public static readonly string[] Names={"Summer","Autumn","Winter","Spring"};
        public const int Snow=0,Melts=1,Dry=2; // What falls when it is cold: always snow, snow when freezing, never snow.
        public sealed class Land {
            public double Winter,Summer,Swing,Storm; // Average in the middle of each season, half the day-night difference, storm change.
            public int Falls;
        }
        static readonly Dictionary<string,Land> lands=new Dictionary<string,Land>{
            {"pine_forest",new Land{Winter=27,Summer=72,Swing=10,Storm=-8,Falls=Melts}},
            {"burnt_forest",new Land{Winter=38,Summer=80,Swing=11,Storm=9,Falls=Dry}}, // Its storms carry hot ash.
            {"desert",new Land{Winter=54,Summer=92,Swing=15,Storm=8,Falls=Dry}},
            {"snow",new Land{Winter=6,Summer=32,Swing=8,Storm=-16,Falls=Snow}},
            {"wasteland",new Land{Winter=38,Summer=82,Swing=14,Storm=-4,Falls=Dry}}
        };
        public static Land For(string biome){Land l;return biome!=null && lands.TryGetValue(biome,out l)?l:null;}
        // Where in the year a moment falls, 0 to 1 from the first day of summer. Days count from zero.
        public static double Year(double days,int length){double y=days/(4.0*Math.Max(1,length));return y-Math.Floor(y);}
        public static int Index(double year){return Math.Min(3,(int)(year*4));}
        public static string Say(double days,int length){return Names[Index(Year(days,length))]+", day "+((int)Math.Floor(days%length+1e-6)+1)+" of "+length;}
        // What to tell a player who last saw the notice "seen". The key names the season and whether its last day has come.
        public static string Notice(double days,int length,string seen,out string key){
            long n=(long)Math.Floor(days/length+1e-9);
            bool eve=length>1 && days-n*length>=length-1;
            key=n+(eve?"e":"");
            if(key==seen)return null;
            int now=(int)(((n%4)+4)%4),next=(now+1)%4;
            if(seen==null && !eve){
                int wait=(int)Math.Ceiling(((2-now+4)%4)*length-(days-n*length)-1e-9);
                return "It is "+Names[now].ToLowerInvariant()+"."+(now==2?" Snow falls in the forest, so keep warm.":" Winter comes in about "+wait+(wait==1?" day.":" days."));
            }
            int s=eve?next:now;
            string head=eve?Names[s]+" starts tomorrow. ":Names[s]+" is here. ";
            return head+(s==0?"Expect hot days, over 90 in the desert. Check your air conditioning.":
                s==1?"The days are cooling down. Good time to build a furnace.":
                s==2?"Expect snow and freezing days in the forest. Fuel your furnace.":
                "The snow is melting and the days are getting milder.");
        }
        public static double Average(Land l,double year){return (l.Summer+l.Winter)/2+(l.Summer-l.Winter)/2*Math.Cos(2*Math.PI*(year-.125));}
        // Some days are simply warmer than others. Smooth, and the same after a restart.
        static double Mood(string biome,double days){
            double a=Math.Floor(days),t=days-a;t=t*t*(3-2*t);
            return Roll(biome,(long)a)*(1-t)+Roll(biome,(long)a+1)*t;
        }
        static double Roll(string biome,long day){
            uint h=2166136261;
            foreach(char c in biome)h=(h^c)*16777619;
            for(int i=0;i<8;i++)h=(h^(byte)(day>>(8*i)))*16777619;
            h^=h>>15;h*=2246822519;h^=h>>13;
            return h/(double)UInt32.MaxValue*2-1;
        }
        // Weather is the game's own name for it. Rain and clouds run from 0 to 100. NaN means the stock number should stand.
        public static double Temperature(string biome,string weather,double days,int length,double rain,double clouds){
            var l=For(biome);
            weather=weather??"";
            if(l==null || weather.StartsWith("twitch",StringComparison.Ordinal))return Double.NaN; // Viewer events keep their own weather.
            double hour=(days-Math.Floor(days))*24,cover=Math.Max(0,Math.Min(1,clouds/100)),wet=Math.Max(0,Math.Min(1,rain/100));
            // Warmest at three in the afternoon. Clouds keep days cooler and nights warmer.
            double t=Average(l,Year(days,length))+l.Swing*(1-.6*cover)*Math.Cos(2*Math.PI*(hour-15)/24)+5*Mood(biome,days)-6*wet;
            if(weather=="storm")t+=l.Storm;
            else if(weather=="stormbuild")t+=l.Storm/2;
            else if(weather=="fog")t-=3;
            else if(weather=="cold")t-=18;
            else if(weather=="hot")t+=16;
            return Bound(biome,rain,t);
        }
        // The game turns rain to snow at 32 and below.
        public static double Bound(string biome,double rain,double t){
            var l=For(biome);
            if(l==null || rain<30)return t;
            return l.Falls==Snow?Math.Min(t,30):l.Falls==Dry?Math.Max(t,35):t;
        }
        // Forest winters are wetter than the stock forecast, or snow would hardly ever fall. Stock rolls 0 to 1, driest first.
        public static double Forecast(string biome,double year,double roll){
            var l=For(biome);
            if(l==null || l.Falls!=Melts || Index(year)!=2)return roll;
            return roll<.55?roll/.55*.82:.90+(roll-.55)/.45*.0999;
        }
        // How white the ground is, 0 to 1. A good snowfall covers it in about four hours, and a mild day clears it.
        public static double Settle(double now,double t,double rain,double hours){
            if(t<=32 && rain>=30)now+=hours*(rain/100)*.45;
            else if(t>34)now-=hours*(t-34)*.012;
            return Math.Max(0,Math.Min(1,now));
        }
    }
}
