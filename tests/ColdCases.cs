using System;
using System.IO;
using System.Linq;
using Handyman;

// Fridges, freezers, outlets and how food ages.
static class ColdCases {
    static int n;
    static void Check(bool ok,string what){n++;if(!ok)throw new Exception("Cold: "+what);}
    static ColdPart Box(string kind,double heat,double air){return new ColdPart{Kind=kind,Owner="a",Heat=heat,Air=air};}
    static double HoursTo(ColdPart p,bool on,Func<double,bool> there){double h=0;while(!there(p.Heat) && h<500){FoodMath.Step(p,on,.1);h+=.1;}return h;}
    public static int Run(string scratch){
        n=0;
        Check(Math.Abs(FoodMath.Rate(70)-1)<1e-9,"a room is the measure");
        for(double t=-40;t<120;t++)Check(FoodMath.Rate(t)<=FoodMath.Rate(t+1) && FoodMath.Rate(t)>=0 && FoodMath.Rate(t)<=4,"colder is never worse at "+t);
        Check(FoodMath.Rate(37)>.1 && FoodMath.Rate(37)<.14 && FoodMath.Rate(0)==0 && FoodMath.Rate(58)<.5,"a fridge slows, a freezer stops, a cellar helps");
        foreach(var kind in new[]{FoodMath.Fridge,FoodMath.Freezer}){
            double goal=FoodMath.Target(kind);
            var p=Box(kind,70,70);
            double cool=HoursTo(p,true,t=>t<=goal+1);
            Check(cool>1 && cool<16,kind+" cools in "+cool);
            int ran=0;
            for(int i=0;i<2400;i++){FoodMath.Step(p,true,.1);if(p.On)ran++;Check(Math.Abs(p.Heat-goal)<4,kind+" holds "+p.Heat);}
            Check(ran>100 && ran<1900,kind+" rests between runs, "+ran);
            double warm=HoursTo(p,false,t=>t>FoodMath.Safe(kind));
            Check(kind==FoodMath.Fridge?warm>3 && warm<5:warm>7 && warm<20,kind+" stays safe for "+warm);
            HoursTo(p,false,t=>t>69);Check(p.Heat<=70,kind+" never passes the room");
            var hot=Box(kind,70,110);for(int i=0;i<600;i++)FoodMath.Step(hot,true,.1);
            Check(hot.Heat<=FoodMath.Safe(kind),kind+" copes with desert heat, "+hot.Heat);
            var yard=Box(kind,20,-20);for(int i=0;i<600;i++)FoodMath.Step(yard,true,.1);
            Check(yard.Heat<goal && yard.Heat>=-20.1,kind+" gets as cold as the weather");
            var once=Box(kind,goal,70);var many=Box(kind,goal,70);
            FoodMath.Step(once,false,10);for(int i=0;i<100;i++)FoodMath.Step(many,false,.1);
            Check(Math.Abs(once.Heat-many.Heat)<.01,kind+" one long step equals many short ones");
        }
        // Losses.
        var r=new Random(4);
        Check(FoodMath.Lost(100,0,1,72,0)==0 && FoodMath.Lost(0,9,1,72,0)==0 && FoodMath.Lost(50,99,0,72,0)==0 && FoodMath.Lost(50,99,1,0,0)==0,"nothing to lose");
        Check(FoodMath.Lost(5,100000,4,1,.5)==5,"never more than there is");
        foreach(int size in new[]{1,3,40,125}){
            double kept=0;const int tries=4000;
            for(int k=0;k<tries;k++){int c=size;for(int h=0;h<72;h++)c-=FoodMath.Lost(c,1,1,72,r.NextDouble());kept+=c;}
            Check(Math.Abs(kept/tries/size-Math.Exp(-1))<.03,"a stack of "+size+" is fair, "+kept/tries/size);
        }
        double scraps=0;for(int i=0;i<4000;i++)scraps+=FoodMath.Scraps(3,r.NextDouble());
        Check(Math.Abs(scraps/4000-.75)<.04,"a little flesh");
        // Plugs.
        var b=new UtilityBook();
        var fridge=b.PlaceCold(0,10,0,FoodMath.Fridge,"a",70);
        Check(fridge.Plug==null,"no outlet yet");
        b.PlaceCold(3,10,0,FoodMath.Outlet,"b",70);Check(fridge.Plug==null,"a stranger's outlet is not used");
        b.PlaceCold(0,10,5,FoodMath.Outlet,"a",70);Check(fridge.Plug==null,"out of reach");
        var near=b.PlaceCold(2,10,0,FoodMath.Outlet,"a",70);Check(b.OutletOf(fridge)==near,"plugs itself in");
        for(int i=0;i<4;i++)b.PlaceCold(1,10,i,FoodMath.Freezer,"a",70);
        Check(b.PluggedInto(near).Count()==FoodMath.Plugs,"four sockets");
        Check(b.OutletOf(b.ColdAt(1,10,3)).Z==5,"the rest use the next outlet");
        b.RemoveCold(2,10,0);
        Check(fridge.Plug==null && b.Cold.Where(p=>p.Plug!=null).All(p=>b.OutletOf(p)!=null),"a removed outlet lets go");
        Check(b.PlaceCold(9,9,9,FoodMath.Fridge,null,70)==null,"nobody's fridge is not kept");
        // Time.
        Check(b.Since(5,5,5,100)==0 && Math.Abs(b.Since(5,5,5,103)-3)<1e-9 && b.Since(5,5,5,90)==0 && b.Since(5,5,5,9000)==FoodMath.Longest,"time between looks");
        b.Jump(500);Check(Math.Abs(b.Since(5,5,5,9501)-1)<1e-9,"moving the clock ages nothing");
        string path=Path.Combine(scratch,"cold.xml");
        fridge.Heat=41;b.Save(path);
        var back=UtilityBook.Load(path);
        Check(back.Cold.Count==b.Cold.Count && back.ColdAt(0,10,0).Heat==41 && back.Pantries.Count==1 && Math.Abs(back.Since(5,5,5,9503)-2)<1e-9,"saved and read back");
        Check(back.Clear(5,5,5) && !back.Clear(5,5,5),"a removed box is forgotten");
        return n;
    }
}
