using System;
using System.Collections.Generic;
using System.Linq;
using Handyman;

// Machines wired through each other, and duct links made in any order.
static class LinkCases {
    static int checks;
    static void Check(bool ok,string what){if(!ok)throw new Exception("Links: "+what);checks++;}
    static bool Refused(Action a){try{a();return false;}catch(InvalidOperationException){return true;}}

    // --- Wires between plant machines ---

    // Three banks along x. Machine 2 runs through machine 1, and machine 3 runs through machine 2.
    static UtilityBook Plant(){
        var b=new UtilityBook();
        b.Found("A","Volt");
        b.RegisterUnit("A","North",1,0,0);
        b.RegisterUnit("A","North",2,0,0);
        b.RegisterUnit("A","North",3,0,0);
        b.Units[1].Wire="1,0,0";
        b.Units[2].Wire="2,0,0";
        return b;
    }

    static void Wires_CutTakesTheMachineAndEverythingBehindIt(){
        var b=Plant();
        Check(b.Cut("A",2,0,0)==2 && b.Units.Count==1 && b.Units[0].At(1,0,0),"cutting the middle takes it and the one behind it");
        var c=Plant();
        Check(c.Cut("A",1,0,0)==3 && c.Units.Count==0,"cutting the first takes all three");
        Check(Refused(()=>Plant().Cut("B",1,0,0)),"someone else cutting a machine is refused");
    }

    static void Wires_BridgeReconnectsTheOneBehind(){
        var b=Plant();
        b.Bridge("A",2,0,0);
        Check(b.Units.Count==2,"bridging removes only the one machine");
        Check(b.Units.Any(u=>u.At(3,0,0) && u.Wire=="1,0,0"),"the machine behind now runs through the one before");
        var c=Plant();
        c.Bridge("A",1,0,0);
        Check(c.Units.Count==2 && c.Units.Any(u=>u.At(2,0,0) && u.Wire==null),"bridging the first sends the next straight to the switchboard");
    }

    static void Wires_DestroyRemovesThoseBehindAndTellsTheOwner(){
        var b=Plant();
        Check(b.DestroyUnit(2,0,0) && b.Units.Count==1 && b.Units[0].At(1,0,0),"destroying removes the machines behind it");
        var notes=b.TakeNotices("A");
        Check(notes.Length==1 && notes[0].Contains("1 machine wired through it lost the connection"),"the owner is told once what lost its connection");
    }

    // A grounded wire chain reaches the switchboard without going round in a circle.
    static bool Grounded(List<PlantUnit> units,PlantUnit u){
        var at=u;
        for(int i=0;at!=null;i++){
            if(i>units.Count)return false;
            if(at.Wire==null)return true;
            at=units.FirstOrDefault(n=>n.X+","+n.Y+","+n.Z==at.Wire);
            if(at==null)return false;
        }
        return true;
    }

    static void Wires_BadWiresAreClearedOnLoad(string path){
        var b=Plant();
        b.Units[0].Wire="2,0,0";
        b.Units[1].Wire="1,0,0";
        b.Units[2].Wire="9,9,9";
        b.Save(path);
        var l=UtilityBook.Load(path);
        Check(l.Units.Count==3,"a book with bad wires still loads");
        Check(l.Units[2].Wire==null,"a wire to nothing is cleared");
        Check(l.Units.All(u=>Grounded(l.Units,u)),"no wire loops after loading");

        var self=Plant();
        self.Units[0].Wire="1,0,0";
        self.Units[1].Wire="junk";
        self.Save(path);
        var s=UtilityBook.Load(path);
        Check(s.Units[0].Wire==null && s.Units[1].Wire==null,"a wire to itself and a wire that is not a position are cleared");
        foreach(string f in new[]{path,path+".bak",path+".new"})if(System.IO.File.Exists(f))System.IO.File.Delete(f);
    }

    // --- Duct links in any order ---

    // Thermostat at 0, unit at 2, vents at 4, 6 and 8, all on one line.
    static ClimatePart[] Parts(UtilityBook b){
        return new[]{
            b.PlaceClimate(0,0,0,ClimateMath.Thermostat,"me"),
            b.PlaceClimate(2,0,0,ClimateMath.Aircon,"me"),
            b.PlaceClimate(4,0,0,ClimateMath.Vent,"me"),
            b.PlaceClimate(6,0,0,ClimateMath.Vent,"me"),
            b.PlaceClimate(8,0,0,ClimateMath.Vent,"me")};
    }

    static string PathBetween(ClimatePart a,ClimatePart b){return a.X+","+a.Y+","+a.Z+";"+b.X+","+b.Y+","+b.Z;}

    // What the game does for one link: match it, join it, then join any vent waiting on a thermostat to the unit that has just joined.
    static void Link(UtilityBook b,ClimatePart x,ClimatePart y){
        ClimatePart source,child;
        b.Match("me",x,y,out source,out child);
        b.Join(source,child,PathBetween(source,child),3,0);
        if(source.Kind==ClimateMath.Thermostat && child.Kind==ClimateMath.Aircon)
            foreach(var w in b.Waiting(source))b.Join(child,w,PathBetween(child,w),3,0);
    }

    static List<int[]> Orders(int n){
        var all=new List<int[]>();
        var a=new int[n];
        for(int i=0;i<n;i++)a[i]=i;
        Permute(a,0,all);
        return all;
    }
    static void Permute(int[] a,int k,List<int[]> all){
        if(k==a.Length){all.Add((int[])a.Clone());return;}
        for(int i=k;i<a.Length;i++){
            int t=a[k];a[k]=a[i];a[i]=t;
            Permute(a,k+1,all);
            t=a[k];a[k]=a[i];a[i]=t;
        }
    }

    // Every order of the links, each link clicked in either direction. The end state must be the same for all of them.
    static void AllOrders(string name,int[][] links,int[] vents){
        var failures=new List<string>();
        int cases=0;
        foreach(var order in Orders(links.Length))
            for(int mask=0;mask<(1<<links.Length);mask++){
                cases++;
                string what=name+" order "+string.Join(",",order.Select(i=>i.ToString()).ToArray())+" directions "+mask;
                try{
                    var b=new UtilityBook();
                    var p=Parts(b);
                    foreach(int li in order){
                        int x=links[li][0],y=links[li][1];
                        if(((mask>>li)&1)==1){int t=x;x=y;y=t;}
                        Link(b,p[x],p[y]);
                    }
                    Check(b.ThermostatFor(p[1])==p[0],what+": the unit follows its thermostat");
                    foreach(int v in vents){
                        Check(b.ThermostatFor(p[v])==p[0],what+": vent "+v+" follows the thermostat");
                        Check(b.Served(p[v]),what+": vent "+v+" is served");
                        Check(b.Feed(p[v])==p[1],what+": vent "+v+" is fed by the unit");
                    }
                } catch(Exception e) {
                    failures.Add(e.Message);
                }
            }
        if(failures.Count>0)throw new Exception(name+": "+failures.Count+" of "+cases+" orders wrong. First: "+failures[0]);
    }

    static void Links_ChainFromThermostatToVentsInAnyOrder(){
        // Thermostat-unit, unit-vent, vent-vent, vent-vent.
        AllOrders("chain",new[]{new[]{0,1},new[]{1,2},new[]{2,3},new[]{3,4}},new[]{2,3,4});
    }

    static void Links_VentsWaitOnThermostatUntilUnitArrives(){
        // Thermostat-vent first, so the vent waits on the thermostat until a unit is linked.
        AllOrders("waiting",new[]{new[]{0,2},new[]{0,1},new[]{2,3},new[]{3,4}},new[]{2,3,4});
    }

    static void Links_UnitAndThermostatVentBothOnOneVent(){
        AllOrders("both",new[]{new[]{0,2},new[]{1,2},new[]{2,3}},new[]{2,3});
    }

    static void Links_ThermostatToVentWithoutUnitIsAllowed(){
        var b=new UtilityBook();
        var p=Parts(b);
        Check(!Refused(()=>Link(b,p[0],p[2])),"a thermostat may link to a vent before any unit exists");
        Check(b.ThermostatFor(p[2])==p[0] && !b.Served(p[2]),"that vent waits, with no air yet");
    }

    static void Links_BreakStopsTheVentAndEverythingDownstream(){
        var b=new UtilityBook();
        var p=Parts(b);
        Link(b,p[0],p[1]);
        Link(b,p[1],p[2]);
        Link(b,p[2],p[3]);
        Link(b,p[3],p[4]);
        var hit=b.Break(c=>c.Equals(new Cell(3,0,0)));
        Check(hit.Count==1 && hit[0]==p[2],"only the duct with that cell breaks");
        Check(!b.Served(p[2]) && !b.Served(p[3]) && !b.Served(p[4]),"a broken duct and everything downstream lose air");
        p[2].Break=0;
        Check(b.Served(p[2]) && b.Served(p[3]) && b.Served(p[4]),"a repaired duct (break set back to zero) restores air");
    }

    static void Links_TurningARunKeepsTheBreakPosition(){
        var b=new UtilityBook();
        var p=Parts(b);
        // Vent 3 is joined to vent 2 first, so vent 2 heads the run with nothing feeding it yet.
        Link(b,p[2],p[3]);
        Check(p[3].Link==Key(p[2]) && p[3].Path=="4,0,0;6,0,0","setup: vent 3 hangs off vent 2");
        b.Break(c=>c.Equals(new Cell(5,0,0)));
        Check(p[3].Break==2,"setup: the duct between them breaks in the middle");
        // The unit now feeds the far end, so the run turns round.
        Link(b,p[1],p[3]);
        Check(p[2].Link==Key(p[3]),"the near vent now hangs off the far vent");
        Check(p[2].Path=="6,0,0;4,0,0","the duct is reversed");
        Check(p[2].Break==2,"the break keeps its place along the duct, counted from the new source");
        Check(p[3].Break==0 && p[3].Path=="2,0,0;6,0,0","the far vent is fed directly, not broken");
        Link(b,p[0],p[1]);
        Check(!b.Served(p[2]) && b.Served(p[3]),"the turned vent loses air at the break, the far one keeps it");
        p[2].Break=0;
        Check(b.Served(p[2]),"repairing the turned duct restores air");
    }

    static void Links_ThermostatChainsNeverLoop(){
        var b=new UtilityBook();
        var p=Parts(b);
        Link(b,p[2],p[3]);
        Check(Refused(()=>{ClimatePart s,c;b.Match("me",p[3],p[2],out s,out c);}),"a duct cannot feed back into itself");
    }

    static string Key(ClimatePart p){return p.X+","+p.Y+","+p.Z;}

    public static int Run(string path){
        checks=0;
        var failures=new List<string>();
        Action[] cases={
            Wires_CutTakesTheMachineAndEverythingBehindIt,
            Wires_BridgeReconnectsTheOneBehind,
            Wires_DestroyRemovesThoseBehindAndTellsTheOwner,
            Links_ChainFromThermostatToVentsInAnyOrder,
            Links_VentsWaitOnThermostatUntilUnitArrives,
            Links_UnitAndThermostatVentBothOnOneVent,
            Links_ThermostatToVentWithoutUnitIsAllowed,
            Links_BreakStopsTheVentAndEverythingDownstream,
            Links_TurningARunKeepsTheBreakPosition,
            Links_ThermostatChainsNeverLoop
        };
        foreach(var c in cases){
            try{c();}catch(Exception e){failures.Add(e.Message);}
        }
        try{Wires_BadWiresAreClearedOnLoad(path+".wires");}catch(Exception e){failures.Add(e.Message);}
        if(failures.Count>0)throw new Exception("LinkCases failed ("+failures.Count+"):\n"+string.Join("\n",failures.ToArray()));
        return checks;
    }
}
