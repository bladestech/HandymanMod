using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Handyman;

static class ClimateCases {
    static int checks;
    static void Is(bool ok,string what){checks++;if(!ok)throw new Exception("Climate "+what);}
    static bool Refused(Action a){try{a();return false;}catch(InvalidOperationException){return true;}}
    static Room Box(int x,int y,int z,double outside,double heat,int gaps=0){
        return new Room{Cells=x*y*z,Walls=2*(x*y+y*z+x*z),Gaps=gaps,Outside=outside,Heat=heat,Vents=1};
    }
    static ClimateUnit Unit(string kind){return new ClimateUnit{Kind=kind,Ready=true};}
    // Runs a home and returns average watts, average gasoline a minute and starts over the last ten minutes.
    static double[] Run(int mode,double target,Room[] rooms,ClimateUnit[] units,int seconds,bool power=true){
        int now=0,starts=0;
        double watts=0,fuel=0;
        for(int t=0;t<seconds;t++){
            int was=now;
            now=ClimateMath.Plan(mode,target,now,rooms,units);
            double push=power?units.Sum(u=>u.Output):0;
            var share=ClimateMath.Share(push,target,rooms);
            Is(Math.Abs(share.Sum()-push)<1e-6 || share.All(s=>s==0),"air is shared, never invented");
            for(int i=0;i<rooms.Length;i++)ClimateMath.Drift(rooms[i],share[i],1);
            if(t<seconds-600)continue;
            if(now!=0 && was==0)starts++;
            watts+=units.Sum(u=>u.Watts)/600.0;
            fuel+=units.Where(u=>u.Kind==ClimateMath.Furnace).Sum(u=>u.Level)*ClimateMath.Burn/10;
        }
        return new[]{watts,fuel,starts};
    }
    static string report="";
    static double[] Steady(string name,int mode,double target,Room[] rooms,params ClimateUnit[] units){
        var r=Run(mode,target,rooms,units,2400);
        report+=name+": "+String.Join(", ",rooms.Select(x=>x.Heat.ToString("0.0")))+" F, "+r[0].ToString("0")+" W, "+r[1].ToString("0.0")+" gas/min, "+r[2]+" starts in 10 min\n";
        return r;
    }
    public static int Run(string path){
        checks=0;
        string ac=ClimateMath.Aircon,hp=ClimateMath.Pump,gas=ClimateMath.Furnace;
        // What a home costs, by size and weather.
        var small=Box(5,3,5,30,58);var a=Steady("Cabin, snow, heat pump",0,70,new[]{small},Unit(hp));
        Is(Math.Abs(small.Heat-70)<2.4,"cabin holds its target");
        var big=new[]{Box(8,4,10,30,58),Box(6,3,6,30,58),Box(6,3,6,30,58)};foreach(var r in big)r.Vents=2;
        var b=Steady("House, snow, heat pump",0,70,big,Unit(hp));
        Is(big.All(r=>Math.Abs(r.Heat-70)<2.4),"house holds its target");
        Is(b[0]>a[0]*1.8,"a bigger home costs more");
        var mild=Box(5,3,5,60,65);Is(Steady("Cabin, mild",0,70,new[]{mild},Unit(hp))[0]<a[0],"mild weather costs less");
        var hot=Box(5,3,5,105,75);Steady("Cabin, desert, air conditioner",0,70,new[]{hot},Unit(ac));Is(Math.Abs(hot.Heat-70)<2.4,"air conditioner beats the desert");
        var warm=Box(5,3,5,28,58);var f=Steady("Cabin, snow, furnace",0,70,new[]{warm},Unit(gas));Is(Math.Abs(warm.Heat-70)<2.6 && f[1]>0,"furnace holds and burns");
        var door=Box(5,3,5,30,70,2);var d=Steady("Cabin, snow, open door",0,70,new[]{door},Unit(hp));
        Is(d[0]>a[0]*2,"an open door costs far more");
        var hole=Box(5,3,5,30,70,6);Steady("Cabin, snow, missing wall",0,70,new[]{hole},Unit(hp));Is(hole.Heat<62,"a missing wall cannot be kept warm");
        Console.Write(report);
        Is(a[2]<5 && f[2]<5 && b[2]<5,"units do not chatter");
        // Without power a room drifts to the weather, slowly.
        var dark=Box(5,3,5,30,70);
        Run(0,70,new[]{dark},new[]{Unit(hp)},60,false);Is(dark.Heat>60,"a minute without power is no drama");
        double minute=dark.Heat;Run(0,70,new[]{dark},new[]{Unit(hp)},900,false);Is(dark.Heat<48 && dark.Heat>30 && minute>dark.Heat,"a quarter of an hour without power is cold");
        // Modes.
        foreach(int way in new[]{1,2,3}){
            var r=Box(5,3,5,way==1?100:20,way==1?90:50);
            Is(ClimateMath.Plan(way,70,0,new[]{r},new[]{Unit(hp)})==0,"mode "+way+" refuses the wrong job");
        }
        Is(ClimateMath.Plan(0,70,0,new[]{Box(5,3,5,20,50)},new[]{Unit(ac)})==0,"an air conditioner cannot heat");
        Is(ClimateMath.Plan(0,70,0,new[]{Box(5,3,5,100,90)},new[]{Unit(gas)})==0,"a furnace cannot cool");
        var duo=new[]{Unit(hp),Unit(gas)};
        ClimateMath.Plan(0,70,0,new[]{Box(5,3,5,40,66)},duo);Is(duo[0].Level>0 && duo[1].Level==0,"heat pump first in mild weather");
        ClimateMath.Plan(0,70,0,new[]{Box(5,3,5,10,66)},duo);Is(duo[0].Level==0 && duo[1].Level>0,"furnace first in hard frost");
        duo[0].Ready=false;ClimateMath.Plan(0,70,0,new[]{Box(5,3,5,40,60)},duo);Is(duo[1].Level>0 && duo[0].Watts==ClimateMath.Idle,"the other unit covers a failure");
        var two=new[]{Box(5,3,5,30,69.5),Box(5,3,5,30,60)};var s=ClimateMath.Share(20,70,two);Is(s[1]>s[0],"colder rooms get more air");
        // Automatic never swings between heating and cooling.
        var calm=Box(5,3,5,70,70);int now=0,flips=0,last=0;var both=new[]{Unit(hp)};
        for(int t=0;t<20000;t++){
            calm.Outside=70+25*Math.Sin(t/700.0);
            now=ClimateMath.Plan(0,70,now,new[]{calm},both);
            if(now!=0 && last!=0 && now!=last && t%4400<100)flips++;
            if(now!=0)last=now;
            ClimateMath.Drift(calm,both[0].Output,1);
            Is(Math.Abs(calm.Heat-70)<3.5,"automatic stays close all day "+calm.Heat);
        }
        Is(flips==0,"no fighting");
        // One long step equals many short ones.
        var one=Box(6,3,6,20,70);var many=Box(6,3,6,20,70);
        ClimateMath.Drift(one,8,300);for(int i=0;i<300;i++)ClimateMath.Drift(many,8,1);
        Is(Math.Abs(one.Heat-many.Heat)<1e-6,"steps of any length agree");
        Is(ClimateMath.Sheltered(28)==38 && ClimateMath.Sheltered(65)==70 && ClimateMath.Sheltered(110)==100,"a roof takes off ten degrees");
        // What the weather in each biome feels like indoors. The stock game hurts below 50 and above 85.
        Is(ClimateMath.Sheltered(65)>50 && ClimateMath.Sheltered(80)<85,"forest homes need nothing");
        Is(ClimateMath.Sheltered(32)<50 && ClimateMath.Sheltered(100)>85,"snow and desert homes need equipment");
        Is(ClimateMath.Sheltered(30)+20>=50,"a campfire makes an ordinary snow day bearable");
        ClimateMath.Shelter=ClimateMath.StockShelter;
        Is(ClimateMath.Sheltered(28)==58 && ClimateMath.Sheltered(60)==70 && ClimateMath.Sheltered(110)==80,"stock rule can be restored");
        ClimateMath.Shelter=10;
        // Random homes stay sane.
        var dice=new Random(5);
        for(int n=0;n<400;n++){
            var rooms=Enumerable.Range(0,dice.Next(1,6)).Select(i=>Box(dice.Next(1,12),dice.Next(1,6),dice.Next(1,12),dice.Next(-20,125),dice.Next(-20,125),dice.Next(0,9))).ToArray();
            var units=Enumerable.Range(0,dice.Next(0,5)).Select(i=>Unit(new[]{ac,hp,gas}[dice.Next(3)])).ToArray();
            foreach(var u in units)u.Ready=dice.Next(4)>0;
            int way=0,mode=dice.Next(4);
            for(int t=0;t<200;t++){
                way=ClimateMath.Plan(mode,dice.Next(50,91),way,rooms,units);
                Is(units.All(u=>u.Level>=0 && u.Level<=1 && u.Watts>=5 && u.Watts<=1400 && (u.Ready || u.Level==0)),"units stay within rating");
                var share=ClimateMath.Share(units.Sum(u=>u.Output),70,rooms);
                for(int i=0;i<rooms.Length;i++){ClimateMath.Drift(rooms[i],share[i],1);Is(rooms[i].Heat>-60 && rooms[i].Heat<220,"temperature stays sane "+rooms[i].Heat);}
            }
        }
        // How long someone waits after walking into an unheated cabin.
        Func<string,double,double,double> wait=(kind,sky,start)=>{
            var r=new Room{Cells=196,Walls=210,Outside=sky,Heat=start,Vents=1};var us=kind.Split('+').Select(Unit).ToArray();var rs=new[]{r};int phase=0,t=0;
            for(;t<3600 && !ClimateMath.Pleasant(r.Heat);t++){phase=ClimateMath.Plan(0,70,phase,rs,us);ClimateMath.Drift(r,ClimateMath.Share(us.Sum(u=>u.Output),70,rs)[0],1);}
            Console.WriteLine("Unheated cabin at "+sky+" with "+kind+": pleasant after "+t+" s");return t;
        };
        Is(wait("furnace",12,22)<240 && wait("heatpump",12,22)<480 && wait("heatpump",28,38)<240,"cold cabins warm up in minutes");
        Is(wait("aircon",105,95)<240 && wait("heatpump",105,95)<240,"hot cabins cool down in minutes");
        // The advice on vents agrees with where a room really settles.
        foreach(int walls in new[]{60,210,600,1400})foreach(double sky in new[]{-10.0,12,45,105})foreach(double goal in new[]{60.0,70,88}){
            int n=ClimateMath.VentsNeeded(walls,0,sky,goal);
            Func<int,double> settles=k=>k*ClimateMath.PerVent/ClimateMath.Leak(new Room{Walls=walls});
            Is(settles(n)>=Math.Abs(goal-sky)-1e-6 && (n==1 || settles(n-1)<Math.Abs(goal-sky)),"vents for "+walls+" walls at "+sky+" to "+goal);
        }
        // The saved book.
        var book=new UtilityBook();
        var t1=book.PlaceClimate(0,60,0,ClimateMath.Thermostat,"me");book.PlaceClimate(20,60,0,ClimateMath.Thermostat,"me");book.PlaceClimate(9,60,0,ClimateMath.Thermostat,"other");
        var v=book.PlaceClimate(8,60,0,ClimateMath.Vent,"me");
        Is(book.ThermostatFor(v)==null && book.ThermostatFor(t1)==t1,"nothing joins by itself");
        Is(Refused(()=>book.SetTarget("other",0,60,0,60)) && Refused(()=>book.SetTarget("me",0,60,0,91)) && Refused(()=>book.NextMode("me",8,60,0)),"controls are guarded");
        book.SetTarget("me",0,60,0,64);book.NextMode("me",0,60,0);
        book.PlaceClimate(3,60,3,gas,"me");
        Is(book.Refuel("me",3,60,3,600)==600 && book.Refuel("me",3,60,3,600)==400 && Refused(()=>book.Refuel("me",3,60,3,5)) && Refused(()=>book.Refuel("me",8,60,0,5)),"tank takes what fits");
        Is(Refused(()=>book.Refuel("other",3,60,3,5)),"only the owner fills a furnace");
        v.Room="1,2,3";v.Heat=61.5;v.Cells=75;
        book.Save(path);var again=UtilityBook.Load(path);
        var p=again.ClimateAt(0,60,0);
        Is(p.Target==64 && p.Mode==1 && again.ClimateAt(8,60,0).Heat==61.5 && again.ClimateAt(3,60,3).Fuel==1000,"settings survive saving");
        string text=File.ReadAllText(path);File.WriteAllText(path,text.Replace("<Fuel>1000</Fuel>","<Fuel>-4</Fuel>"));
        bool refused=false;try{UtilityBook.Load(path);}catch(Exception){refused=true;}
        Is(refused,"damaged records are refused");
        Is(again.RemoveClimate(8,60,0) && !again.RemoveClimate(8,60,0) && again.Climate.Count==4,"removal");
        // A thermostat between them must not stretch a duct past its limit.
        var wide=new UtilityBook();ClimatePart from,to;
        var mid=wide.PlaceClimate(0,60,0,ClimateMath.Thermostat,"me");var far=wide.PlaceClimate(-30,60,0,ClimateMath.Pump,"me");var end=wide.PlaceClimate(30,60,0,ClimateMath.Vent,"me");
        wide.Join(mid,far,null,0,0);
        Is(Refused(()=>wide.Match("me",mid,end,out from,out to)),"ducts through a thermostat keep the limit");
        var near=wide.PlaceClimate(10,60,0,ClimateMath.Pump,"me");wide.Join(mid,near,null,0,0);
        wide.Match("me",mid,end,out from,out to);Is(from==near && to==end,"and use a unit in reach");
        // Two machines that are close can stand for others that are not.
        var chain=new UtilityBook();
        var d1=chain.PlaceClimate(-30,60,0,ClimateMath.Thermostat,"me");var u1=chain.PlaceClimate(0,60,0,ClimateMath.Pump,"me");var u2=chain.PlaceClimate(30,60,0,ClimateMath.Pump,"me");
        chain.Join(d1,u1,null,0,0);
        Is(Refused(()=>chain.Match("me",u1,u2,out from,out to)),"two close units cannot join a far thermostat");
        var v1=chain.PlaceClimate(15,60,0,ClimateMath.Vent,"me");chain.Join(u1,v1,"0,60,0;15,60,0",15,0);
        Is(Refused(()=>chain.Match("me",v1,u2,out from,out to)),"nor through a vent");
        return checks;
    }
}
