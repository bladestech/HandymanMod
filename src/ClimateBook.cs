using System;
using System.Collections.Generic;
using System.Linq;

namespace Handyman {
    // One placed piece of climate equipment. Thermostats keep the settings, vents remember their room.
    public class ClimatePart {
        public int X,Y,Z;
        public string Owner,Kind;
        public int Target=70,Mode; // Mode: 0 auto, 1 heat, 2 cool, 3 off.
        public double Fuel;
        public string Room; // Null when the vent serves no room.
        public int Cells,Walls,Gaps;
        public double Heat=70,Depth; // Depth is how far the room lies below the ground around it.
        public string Link;  // A unit's thermostat, or the unit or vent that feeds this vent. Written x,y,z.
        public string Path;  // The corners of the duct that comes in here.
        public int Inside,Outdoors; // Metres of that duct.
        public int Laid;     // The routing rules this duct was laid by.
        public int Break;    // Where that duct broke, counted from 1 along its cells. Zero while it is whole.
        internal bool Is(string kind){return Kind==kind;}
    }
    public sealed class Room {
        public string Id;
        public double Heat,Outside=70,Shell=Double.NaN,Loss; // Shell is what the walls feel. Loss is air that never arrives.
        public int Cells,Walls,Gaps,Vents;
    }
    public sealed class ClimateUnit {
        public string Kind;
        public bool Ready;    // Placed properly, fuelled, and not resting after a power shortage.
        public double Cap=1;  // The most a small supply has carried so far.
        public double Level;  // Share of full output being asked for.
        public double Output; // Heat units a second. Negative while cooling.
        public int Watts;
    }

    // Heat units are arbitrary: one warms one cubic metre by one degree.
    public static class ClimateMath {
        public const string Thermostat="thermostat",Vent="vent",Aircon="aircon",Pump="heatpump",Furnace="furnace";
        public static readonly string[] Kinds={Thermostat,Vent,Aircon,Pump,Furnace};
        public const int Reach=30,Large=4000,RoomLimit=12000,Coldest=50,Hottest=90,Idle=5;
        public const double Wall=.0023,Gap=.5,PerVent=90,Tank=1000,Burn=.18;
        const double Over=.6; // Units run slightly past the target, then rest.

        // Degrees a roof and walls take off the weather. The stock game takes off 30, which leaves heating without a purpose.
        public const double StockShelter=30;
        public static double Shelter=10;
        public static double Sheltered(double outside){return outside<70?Math.Min(70,outside+Shelter):Math.Max(70,outside-Shelter);}
        // A building evens out the weather, and the ground hardly changes at all.
        public const double Ground=58,Swing=.4,DepthScale=6;
        public static double Natural(double outside,double usual,double depth){
            double surface=Sheltered(usual+(outside-usual)*Swing);
            return surface+(Ground-surface)*(1-Math.Exp(-Math.Max(0,depth)/DepthScale));
        }
        // Where a room ends up on its own. Walls feel the building or the soil, holes let the weather straight in.
        public static double Rest(Room r){
            double leak=Leak(r);
            if(Double.IsNaN(r.Shell) || leak<1e-9)return r.Outside;
            return (Skin(r)*r.Shell+r.Gaps*Gap*r.Outside)/leak;
        }
        // Every joint leaks a little, and bare duct outdoors loses far more.
        public static double DuctLoss(int inside,int outdoors){return 1-Math.Exp(-(inside*.002+outdoors*.012));}
        // Close enough to 70 to rest well.
        public static bool Pleasant(double heat){return heat>=64 && heat<=76;}
        // One unit copes with a home of up to 4,000 cubic metres, so the cost of more room rises slowly until there.
        // Past that it rises in step with the size: twice the air takes twice as long, or twice the units.
        const double Small=300;
        public static double Ease(int cells){return cells<=Small?1:Math.Sqrt(Small/Math.Min(cells,Large));}
        static double Skin(Room r){return r.Walls*Wall*Ease(r.Cells);}
        public static double Leak(Room r){return Skin(r)+r.Gaps*Gap;}
        // Walls and floors store some heat too. A frozen cabin should take a few minutes to warm up, not half an hour.
        public static double Mass(Room r){return Math.Max(30,(r.Cells+r.Walls*.4)*Ease(r.Cells));}
        // How many vents it takes to hold a temperature against this weather.
        public static int VentsNeeded(int walls,int gaps,double outside,double target,int cells=0){
            return Math.Max(1,(int)Math.Ceiling((walls*Wall*Ease(cells)+gaps*Gap)*Math.Abs(target-outside)/PerVent-1e-9));
        }
        // What a room needs each second to hold the target and close the remaining distance.
        static double Need(Room r,double target,int way){
            double off=(target-r.Heat)*way+Over*2;
            if(off<=0)return 0;
            return Math.Max(0,Math.Min(r.Vents*PerVent,(Leak(r)*(r.Heat-Rest(r))*way+Mass(r)*off/90)/(1-r.Loss)));
        }
        public static double Heating(string kind,double outside){
            return kind==Furnace?110:kind==Pump?75*Math.Max(.5,Math.Min(1,.6+outside/100)):0;
        }
        public static double Cooling(string kind){return kind==Aircon?60:kind==Pump?50:0;}
        static int Draw(string kind,double level,double outside,int way){
            double full=kind==Furnace?55:kind==Pump?700:800;
            if(kind!=Furnace && way<0)full*=1+Math.Max(0,outside-85)*.01;
            if(kind==Pump && way>0)full*=1+Math.Max(0,40-outside)*.01;
            int step=kind==Furnace?5:25;
            return Idle+(int)Math.Ceiling(full*level/step)*step;
        }
        static bool Can(ClimateUnit u,int way){return u.Ready && (way>0?u.Kind!=Aircon:u.Kind!=Furnace);}

        // Decides whether to heat (1), cool (-1) or rest (0), then shares the work out between the units.
        public static int Plan(int mode,double target,int now,IList<Room> rooms,IList<ClimateUnit> units){
            foreach(var u in units){u.Level=u.Output=0;u.Watts=Idle;}
            if(mode==3 || rooms.Count==0)return 0;
            double cold=rooms.Max(r=>target-r.Heat),hot=rooms.Max(r=>r.Heat-target),outside=rooms.Average(r=>r.Outside);
            bool heats=mode!=2 && units.Any(u=>Can(u,1)),cools=mode!=1 && units.Any(u=>Can(u,-1));
            if(now>0 && (cold<=-Over || !heats) || now<0 && (hot<=-Over || !cools))now=0;
            // Two degrees of slack, so units rest between runs and heating never fights cooling.
            const double start=2;
            if(now==0){
                bool a=heats && cold>=start,b=cools && hot>=start;
                now=a && (!b || cold>=hot)?1:b?-1:0;
            }
            if(now==0)return 0;
            double need=rooms.Sum(r=>Need(r,target,now));
            if(need<=0)return 0;
            // A heat pump goes first in mild weather. In hard frost the furnace is the cheaper of the two.
            Func<ClimateUnit,int> turn=u=>u.Kind==Pump?(now>0 && outside<25?2:0):1;
            foreach(var u in units.Where(u=>Can(u,now)).OrderBy(turn)){
                double full=now>0?Heating(u.Kind,outside):Cooling(u.Kind);
                if(need<=.01)break;
                u.Level=Math.Min(u.Cap,Math.Max(.1,Math.Min(1,need/full)));
                u.Output=full*u.Level*now;
                u.Watts=Draw(u.Kind,u.Level,outside,now);
                need-=full*u.Level;
            }
            return now;
        }
        // Dampers send the most air to the rooms furthest from the target.
        public static double[] Share(double output,double target,IList<Room> rooms){
            int way=Math.Sign(output);
            var need=rooms.Select(r=>way==0?0:Need(r,target,way)).ToArray();
            double sum=need.Sum();
            return need.Select(n=>sum<=0?0:output*n/sum).ToArray();
        }
        // Weather pulls on a room and equipment pushes back. Exact over any step, so long steps stay stable.
        public static void Drift(Room r,double gain,double seconds){
            if(r.Cells<=0)return;
            double k=Leak(r)/Mass(r);
            if(k<1e-9){r.Heat+=gain/Mass(r)*seconds;return;}
            double rest=Rest(r)+gain/Leak(r);
            r.Heat=rest+(r.Heat-rest)*Math.Exp(-k*seconds);
        }
    }

    public sealed partial class UtilityBook {
        public List<ClimatePart> Climate=new List<ClimatePart>();
        readonly Dictionary<string,ClimatePart> climate=new Dictionary<string,ClimatePart>();
        void IndexClimate(){
            foreach(var p in Climate){
                Require(!String.IsNullOrWhiteSpace(p.Owner) && Array.IndexOf(ClimateMath.Kinds,p.Kind)>=0 && !climate.ContainsKey(Spot(p.X,p.Y,p.Z))
                    && p.Target>=ClimateMath.Coldest && p.Target<=ClimateMath.Hottest && p.Mode>=0 && p.Mode<=3
                    && p.Fuel>=0 && p.Fuel<=ClimateMath.Tank && p.Heat>-200 && p.Heat<300 && p.Cells>=0 && p.Walls>=0 && p.Gaps>=0,"Invalid climate equipment.");
                climate.Add(Spot(p.X,p.Y,p.Z),p);
            }
            // A link to something that is gone, or to the wrong kind of machine, is dropped rather than fatal.
            foreach(var p in Climate)if(p.Link!=null && !Fits(Source(p),p) || Loops(p))Loose(p);
        }
        ClimatePart Source(ClimatePart p){ClimatePart s;return p.Link!=null && climate.TryGetValue(p.Link,out s)?s:null;}
        static bool Fits(ClimatePart source,ClimatePart child){
            if(source==null || child.Is(ClimateMath.Thermostat))return false;
            return child.Is(ClimateMath.Vent) || source.Is(ClimateMath.Thermostat); // A vent on a thermostat waits for a unit.
        }
        bool Loops(ClimatePart p){
            var at=p;
            for(int i=0;i<=Climate.Count;i++){at=Source(at);if(at==null)return false;if(at==p)return true;}
            return true;
        }
        static void Loose(ClimatePart p){p.Link=p.Path=null;p.Inside=p.Outdoors=p.Break=p.Laid=0;}
        // Decides what a link between two machines means. The first is the one picked first.
        public void Match(string actor,ClimatePart a,ClimatePart b,out ClimatePart source,out ClimatePart child){
            Pair(actor,a,b,out source,out child);
            // The two clicked machines may stand for others behind them, and those have to be in reach as well.
            Require(Apart(source,child)<=ClimateMath.Reach*ClimateMath.Reach,(source.Is(ClimateMath.Thermostat)?"That is over "+ClimateMath.Reach+" m from its thermostat.":"Too far. The limit is "+ClimateMath.Reach+" m."));
        }
        void Pair(string actor,ClimatePart a,ClimatePart b,out ClimatePart source,out ClimatePart child){
            Require(a!=null && b!=null,"That is not climate equipment.");
            Require(a.Owner==actor && b.Owner==actor,"Both machines must be yours.");
            Require(a!=b,"Pick a different machine.");
            long x=a.X-b.X,y=a.Y-b.Y,z=a.Z-b.Z;
            Require(x*x+y*y+z*z<=ClimateMath.Reach*ClimateMath.Reach,"Too far. The limit is "+ClimateMath.Reach+" m.");
            bool dialA=a.Is(ClimateMath.Thermostat),dialB=b.Is(ClimateMath.Thermostat),ventA=a.Is(ClimateMath.Vent),ventB=b.Is(ClimateMath.Vent);
            Require(!(dialA && dialB),"Link a unit or a vent, not two thermostats.");
            if(ventA && ventB){
                // Carry on from whichever vent already has a duct or wire. Neither needs one yet.
                bool swap=Feed(a)==null && Feed(b)!=null;
                source=swap?b:a;child=swap?a:b;
                // Two runs without air may be joined from either end, but never into a loop.
                Require(!Run(source).Contains(child) && !(Feed(child)==null && Run(child).Contains(source)),"That would feed the duct back into itself.");
                return;
            }
            if(dialA || dialB){
                var dial=dialA?a:b;var to=dialA?b:a;
                if(!to.Is(ClimateMath.Vent)){source=dial;child=to;return;}
                var unit=Feed(to);
                // The vent already has air, so what is missing is the wire to the unit behind it.
                if(unit!=null && !unit.Is(ClimateMath.Thermostat) && Source(unit)==null){source=dial;child=unit;return;}
                var units=Climate.Where(p=>!p.Is(ClimateMath.Vent) && Source(p)==dial).OrderBy(p=>Apart(p,to)).ToArray();
                source=units.FirstOrDefault();child=to;
                if(source==null){source=dial;return;} // It waits here for the first unit.
                Require(Apart(source,to)<=ClimateMath.Reach*ClimateMath.Reach,"Every unit on this thermostat is over "+ClimateMath.Reach+" m from that vent. Link it from a closer vent.");
                return;
            }
            if(ventA || ventB){
                var vent=ventA?a:b;var unit=ventA?b:a;var feed=Feed(vent);
                source=unit;child=vent;
                if(feed==null || feed==unit)return;
                if(feed.Is(ClimateMath.Thermostat)){if(Source(unit)!=feed){source=feed;child=unit;}return;}
                Share(feed,unit,out source,out child);
                return;
            }
            Share(a,b,out source,out child);
        }
        // Two units work together by sharing one thermostat.
        void Share(ClimatePart a,ClimatePart b,out ClimatePart source,out ClimatePart child){
            var da=Source(a);var db=Source(b);
            Require(da!=null || db!=null,"Link one of these units to a thermostat first, then click the other.");
            Require(da==null || db==null,da==db?"These units already share a thermostat.":"These units have different thermostats. Cut one of the links first.");
            source=da??db;child=da==null?a:b;
        }
        // The unit behind a run of vents, or the thermostat it waits on. Null for ducts that lead nowhere yet.
        internal ClimatePart Feed(ClimatePart vent){
            var at=vent;
            for(int i=0;at!=null && at.Is(ClimateMath.Vent) && i<=Climate.Count;i++)at=Source(at);
            return at==null || at.Is(ClimateMath.Vent)?null:at;
        }
        // Air really arrives: a unit at the end and no broken duct on the way.
        public bool Served(ClimatePart vent){
            var unit=Feed(vent);
            return unit!=null && !unit.Is(ClimateMath.Thermostat) && Torn(vent)==null;
        }
        // The nearest broken duct between this vent and its unit.
        public ClimatePart Torn(ClimatePart vent){
            int hops=0;
            for(var at=vent;at!=null && at.Is(ClimateMath.Vent) && hops++<=Climate.Count;at=Source(at))if(at.Break>0)return at;
            return null;
        }
        // Vents that were linked to this thermostat before it had a unit.
        internal ClimatePart[] Waiting(ClimatePart dial){return Climate.Where(p=>p.Is(ClimateMath.Vent) && Source(p)==dial).ToArray();}
        List<ClimatePart> Run(ClimatePart vent){
            var run=new List<ClimatePart>();
            for(var at=vent;at!=null && at.Is(ClimateMath.Vent) && run.Count<=Climate.Count;at=Source(at))run.Add(at);
            return run;
        }
        // Air may enter a run at any vent, so the ducts before it turn around.
        void Turn(ClimatePart vent){
            var run=Run(vent);
            for(int i=run.Count-1;i>0;i--){
                var from=run[i-1];var to=run[i];
                to.Link=Spot(from.X,from.Y,from.Z);
                var way=DuctRoute.Read(from.Path);way.Reverse();
                to.Path=DuctRoute.Write(way);to.Inside=from.Inside;to.Outdoors=from.Outdoors;to.Laid=from.Laid;
                to.Break=from.Break==0?0:Math.Max(1,DuctRoute.Cells(way).Count+1-from.Break);
            }
            Loose(vent);
        }
        // Breaks every duct with a cell the caller picks. Returns the vents whose duct broke.
        // Mending a trunk mends it for every duct of the same unit that shares the broken metre. A neighbour's duct crossing there is theirs to mend.
        public void Mend(ClimatePart torn){
            var way=DuctRoute.Cells(DuctRoute.Read(torn.Path));
            int at=torn.Break-1;torn.Break=0;
            var unit=Feed(torn);
            if(at<0 || at>=way.Count || unit==null)return;
            foreach(var p in Climate){
                if(p.Break<=0 || p.Path==null || p.Owner!=torn.Owner || Feed(p)!=unit)continue;
                var other=DuctRoute.Cells(DuctRoute.Read(p.Path));
                if(p.Break<=other.Count && other[p.Break-1].Equals(way[at]))p.Break=0;
            }
        }
        public List<ClimatePart> Break(Func<Cell,bool> hit){
            var list=new List<ClimatePart>();
            foreach(var p in Climate){
                if(p.Path==null || p.Break>0 || !p.Is(ClimateMath.Vent))continue;
                var way=DuctRoute.Cells(DuctRoute.Read(p.Path));
                int at=way.FindIndex(c=>hit(c));
                if(at<0)continue;
                p.Break=at+1;list.Add(p);
            }
            return list;
        }
        static long Apart(ClimatePart a,ClimatePart b){long x=a.X-b.X,y=a.Y-b.Y,z=a.Z-b.Z;return x*x+y*y+z*z;}
        public void Join(ClimatePart source,ClimatePart child,string path,int inside,int outdoors){
            Require(Fits(source,child),"Those two do not connect.");
            if(child.Is(ClimateMath.Vent) && Source(child)!=null && Feed(child)==null)Turn(child);
            child.Break=0;
            child.Link=Spot(source.X,source.Y,source.Z);child.Path=path;child.Inside=inside;child.Outdoors=outdoors;
        }
        // Takes off every wire and duct that touches this machine. Returns how many.
        public int Unlink(ClimatePart p){
            string key=Spot(p.X,p.Y,p.Z);int n=0;
            foreach(var q in Climate)if(q==p && q.Link!=null || q.Link==key){Loose(q);n++;}
            return n;
        }
        // Air lost between the unit and this vent, along every duct on the way.
        public double LossTo(ClimatePart vent){
            int inside=0,outdoors=0,hops=0;
            for(var at=vent;at!=null && at.Is(ClimateMath.Vent) && hops++<=Climate.Count;at=Source(at)){inside+=at.Inside;outdoors+=at.Outdoors;}
            return ClimateMath.DuctLoss(inside,outdoors);
        }
        // Slow averages of the weather in each biome, so a cold night does not chill a house at once.
        public List<Norm> Norms=new List<Norm>();
        public sealed class Norm {public string Biome;public double Heat,Snow;}
        public double SeasonShift; // Days an admin has moved the calendar.
        public ClimatePart ClimateAt(int x,int y,int z){ClimatePart p;return climate.TryGetValue(Spot(x,y,z),out p)?p:null;}
        public ClimatePart PlaceClimate(int x,int y,int z,string kind,string owner){
            RemoveClimate(x,y,z);
            if(String.IsNullOrWhiteSpace(owner))return null;
            var p=new ClimatePart{X=x,Y=y,Z=z,Kind=kind,Owner=owner};
            Climate.Add(p);climate.Add(Spot(x,y,z),p);
            return p;
        }
        public bool RemoveClimate(int x,int y,int z){
            var p=ClimateAt(x,y,z);
            if(p==null)return false;
            Unlink(p);
            climate.Remove(Spot(x,y,z));
            return Climate.Remove(p);
        }
        // Follows the links: a vent to its unit, a unit to its thermostat. Null when something is missing on the way.
        public ClimatePart ThermostatFor(ClimatePart p){
            for(int i=0;p!=null && i<=Climate.Count;i++){
                if(p.Is(ClimateMath.Thermostat))return p;
                p=Source(p);
            }
            return null;
        }
        ClimatePart Control(string actor,int x,int y,int z){
            var p=ClimateAt(x,y,z);
            Require(p!=null && p.Is(ClimateMath.Thermostat),"That is not a thermostat.");
            Require(p.Owner==actor,"Only the owner can do that.");
            return p;
        }
        public int SetTarget(string actor,int x,int y,int z,int target){
            var p=Control(actor,x,y,z);
            Require(target>=ClimateMath.Coldest && target<=ClimateMath.Hottest,"Pick between "+ClimateMath.Coldest+" and "+ClimateMath.Hottest+" degrees.");
            return p.Target=target;
        }
        public int NextMode(string actor,int x,int y,int z){var p=Control(actor,x,y,z);return p.Mode=(p.Mode+1)%4;}
        // Returns how much of the offered gasoline went in.
        public int Refuel(string actor,int x,int y,int z,int offered){
            var p=ClimateAt(x,y,z);
            Require(p!=null && p.Is(ClimateMath.Furnace),"That is not a furnace.");
            Require(p.Owner==actor,"Only the owner can do that.");
            Require(offered>0,"You are not carrying any gasoline.");
            int room=(int)Math.Floor(ClimateMath.Tank-p.Fuel);
            Require(room>0,"The tank is full.");
            int take=Math.Min(room,offered);
            p.Fuel+=take;
            return take;
        }
    }
}
