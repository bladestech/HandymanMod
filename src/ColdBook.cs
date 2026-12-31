using System;
using System.Collections.Generic;
using System.Linq;

namespace Handyman {
    // A fridge, a freezer or the wall outlet they plug into.
    public class ColdPart {
        public int X,Y,Z;
        public string Owner,Kind;
        public double Heat=70,Air=70; // Inside, and around it when that was last known.
        public bool On;               // The compressor is asking to run.
        public double Aged;           // Hours at 70 degrees its food has lived through since it was last settled.
        public string Plug;           // The outlet it is plugged into, written x,y,z.
        public bool Told;             // The owner has heard that this one is warm.
        internal bool Is(string kind){return Kind==kind;}
    }
    // When a container's food was last looked at, so time spent out of sight still counts.
    public class Pantry {
        public int X,Y,Z;
        public double Seen; // World hours.
    }

    public static class FoodMath {
        public const string Fridge="fridge",Freezer="freezer",Outlet="outlet";
        public static readonly string[] Kinds={Fridge,Freezer,Outlet};
        public const int Reach=4,Plugs=4,Idle=1,Longest=7*24; // Metres of cord, sockets on an outlet, and the most hours one look may count.
        public static int Watts(string kind){return kind==Freezer?14:kind==Fridge?10:0;}
        public static double Target(string kind){return kind==Freezer?0:37;}
        public static double Safe(string kind){return kind==Freezer?25:45;} // Warmer than this deserves a warning.
        // How fast food ages, where 1 is a 70 degree room. Every 11 degrees colder halves it, and hard frost stops it.
        public static double Rate(double heat){
            if(Double.IsNaN(heat))return 1;
            double r=Math.Pow(2,(heat-70)/11);
            if(heat<30)r*=Math.Max(0,(heat-10)/20);
            return Math.Min(4,r);
        }
        // Moves a cabinet along by some hours. Insulation is slow, the compressor is quick.
        public static void Step(ColdPart p,bool powered,double hours){
            if(hours<=0)return;
            bool cold=p.Is(Freezer);
            // In small steps, or a long absence would jump past the thermostat.
            for(double left=hours;left>1e-9;){
                double h=Math.Min(.1,left);left-=h;
                Decide(p);
                bool runs=powered && p.On;
                double rest=runs?Target(p.Kind)-(cold?25:20):p.Air,pace=runs?(cold?5:2.5):cold?22:14;
                if(runs && p.Air<rest)rest=p.Air;
                p.Heat+=(rest-p.Heat)*(1-Math.Exp(-h/pace));
                p.Aged+=h*Rate(p.Heat);
            }
            Decide(p);
        }
        static void Decide(ColdPart p){
            double t=Target(p.Kind);
            if(p.Heat>t+1.5)p.On=true;else if(p.Heat<t-1.5)p.On=false;
        }
        // How many of a stack go bad. Chance settles the part that is not a whole item, so small stacks are fair too.
        public static int Lost(int count,double hours,double rate,double life,double chance){
            if(count<=0 || hours<=0 || rate<=0 || life<=0)return 0;
            double gone=count*(1-Math.Exp(-hours*rate/life));
            int whole=(int)Math.Floor(gone);
            return Math.Min(count,whole+(chance<gone-whole?1:0));
        }
        // Rotten food turns into a little rotting flesh, as when the game itself spoils a backpack.
        public static int Scraps(int lost,double chance){double n=lost/4.0;int whole=(int)Math.Floor(n);return whole+(chance<n-whole?1:0);}
        // "raw meat keeps 3 days", in words.
        public static string Span(double hours){
            if(hours<1.5)return "about an hour";
            if(hours<36)return Math.Round(hours)+" hours";
            return Math.Round(hours/24)+" days";
        }
    }

    public sealed partial class UtilityBook {
        public List<ColdPart> Cold=new List<ColdPart>();
        public List<Pantry> Pantries=new List<Pantry>();
        readonly Dictionary<string,ColdPart> cold=new Dictionary<string,ColdPart>();
        readonly Dictionary<string,Pantry> pantries=new Dictionary<string,Pantry>();
        void IndexCold(){
            foreach(var p in Cold){
                Require(!String.IsNullOrWhiteSpace(p.Owner) && Array.IndexOf(FoodMath.Kinds,p.Kind)>=0 && !cold.ContainsKey(Spot(p.X,p.Y,p.Z)),"Invalid appliance.");
                if(!(p.Heat>-100 && p.Heat<200))p.Heat=70;
                if(!(p.Aged>=0 && p.Aged<1e6))p.Aged=0;
                if(!(p.Air>-100 && p.Air<200))p.Air=70;
                cold.Add(Spot(p.X,p.Y,p.Z),p);
            }
            foreach(var p in Cold)if(p.Plug!=null && OutletOf(p)==null)p.Plug=null;
            // Only a note of the last look, so a bad entry is dropped instead of stopping the books.
            foreach(var p in Pantries.ToArray())if(Double.IsNaN(p.Seen) || p.Seen<0 || pantries.ContainsKey(Spot(p.X,p.Y,p.Z)))Pantries.Remove(p);else pantries.Add(Spot(p.X,p.Y,p.Z),p);
        }
        public ColdPart ColdAt(int x,int y,int z){ColdPart p;return cold.TryGetValue(Spot(x,y,z),out p)?p:null;}
        public ColdPart PlaceCold(int x,int y,int z,string kind,string owner,double air){
            RemoveCold(x,y,z);
            if(String.IsNullOrWhiteSpace(owner))return null;
            var p=new ColdPart{X=x,Y=y,Z=z,Kind=kind,Owner=owner,Heat=air,Air=air,Told=true};
            Cold.Add(p);cold.Add(Spot(x,y,z),p);
            PlugIn();
            return p;
        }
        public bool RemoveCold(int x,int y,int z){
            var p=ColdAt(x,y,z);
            if(p==null)return false;
            string at=Spot(x,y,z);
            cold.Remove(at);Cold.Remove(p);
            foreach(var a in Cold)if(a.Plug==at)a.Plug=null;
            PlugIn();
            return true;
        }
        public ColdPart OutletOf(ColdPart p){ColdPart o;return p.Plug!=null && cold.TryGetValue(p.Plug,out o) && o.Is(FoodMath.Outlet)?o:null;}
        static long Gap(ColdPart a,ColdPart b){long x=a.X-b.X,y=a.Y-b.Y,z=a.Z-b.Z;return x*x+y*y+z*z;}
        // Whatever has no socket takes the nearest free one within reach that belongs to the same company.
        public void PlugIn(){
            foreach(var p in Cold.Where(p=>!p.Is(FoodMath.Outlet) && p.Plug==null).ToArray()){
                var best=Cold.Where(o=>o.Is(FoodMath.Outlet) && Gap(o,p)<=FoodMath.Reach*FoodMath.Reach && Mates(o.Owner,p.Owner) && PluggedInto(o).Count()<FoodMath.Plugs).OrderBy(o=>Gap(o,p)).FirstOrDefault();
                if(best!=null)p.Plug=Spot(best.X,best.Y,best.Z);
            }
        }
        public IEnumerable<ColdPart> PluggedInto(ColdPart outlet){string at=Spot(outlet.X,outlet.Y,outlet.Z);return Cold.Where(p=>p.Plug==at);}
        // Hours since this container was last looked at. The first look only starts the clock.
        public double Since(int x,int y,int z,double now){
            Pantry p;string at=Spot(x,y,z);
            if(!pantries.TryGetValue(at,out p)){Pantries.Add(p=new Pantry{X=x,Y=y,Z=z,Seen=now});pantries.Add(at,p);return 0;}
            double h=now-p.Seen;p.Seen=now;
            return h<=0?0:Math.Min(h,FoodMath.Longest);
        }
        public bool Clear(int x,int y,int z){
            Pantry p;string at=Spot(x,y,z);
            return pantries.TryGetValue(at,out p) && pantries.Remove(at) && Pantries.Remove(p);
        }
        // An admin moved the clock. Food should not age, or grow younger, because of it.
        public void Jump(double hours){foreach(var p in Pantries)p.Seen=Math.Max(0,p.Seen+hours);}
    }
}
