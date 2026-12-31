using System;
using System.Collections.Generic;
using System.Linq;
using Handyman;

// How separate duct runs become one network with a trunk.
static class NetCases {
    static int checks;
    static void Check(bool ok,string what){if(!ok)throw new Exception("Duct network: "+what);checks++;}
    static DuctNet.Line Line(string key,string corners,int torn=0){
        var c=DuctRoute.Cells(DuctRoute.Read(corners));var e=c[c.Count-1];
        return new DuctNet.Line{Key=key,Cells=c,Torn=torn,Vent=new Cell(e.X,e.Y,e.Z+1)};
    }
    static string Edge(Cell a,Cell b){string x=a.ToString(),y=b.ToString();return String.CompareOrdinal(x,y)<0?x+"|"+y:y+"|"+x;}
    static void Once(Dictionary<string,List<DuctNet.Part>> plan,params DuctNet.Line[] lines){
        var drawn=new List<string>();
        foreach(var p in plan.Values.SelectMany(p=>p))for(int i=p.From;i<p.To;i++)drawn.Add(Edge(p.Cells[i],p.Cells[i+1]));
        var all=new HashSet<string>();
        foreach(var l in lines)for(int i=0;i+1<l.Cells.Count;i++)if(l.Torn==0 || i+1!=l.Torn && i+2!=l.Torn)all.Add(Edge(l.Cells[i],l.Cells[i+1]));
        Check(drawn.Count==drawn.Distinct().Count(),"nothing is drawn twice");
        Check(all.SetEquals(drawn),"nothing is left out, "+all.Count+" and "+drawn.Count);
    }
    public static int Run(){
        checks=0;
        // Three vents off one unit: a trunk along x with branches at 4 and 7.
        var a=Line("a","0,0,0;10,0,0;10,0,3");var b=Line("b","0,0,0;4,0,0;4,0,5");var c=Line("c","0,0,0;7,0,0;7,0,2");
        var plan=DuctNet.Plan(new[]{c,b,a});Once(plan,a,b,c);
        var trunk=plan["a"].Single();
        Check(trunk.From==0 && trunk.Unit && !trunk.Branch && trunk.Boot,"the longest run is the trunk");
        Check(trunk.Level[0]==2 && trunk.Level[3]==2 && trunk.Level[4]==1 && trunk.Level[6]==1 && trunk.Level[7]==0 && trunk.Level.Last()==0,"it narrows after every branch");
        Check(plan["b"].Single().From==4 && plan["b"].Single().Branch && !plan["b"].Single().Unit && plan["c"].Single().From==7,"branches start at the trunk");
        Check(String.Join(",",DuctNet.Plan(new[]{a,b,c})["b"].Single().Level)==String.Join(",",plan["b"].Single().Level),"the order of the list does not matter");
        // A vent carrying on from another one makes the first run bigger.
        var d=Line("d","0,0,0;5,0,0");var e=Line("e","5,0,0;5,0,6");
        plan=DuctNet.Plan(new[]{d,e});Once(plan,d,e);
        Check(plan["d"].Single().Level.All(n=>n==1) && plan["e"].Single().Level.All(n=>n==0) && !plan["e"].Single().Unit && plan["d"].Single().Unit,"air for the second vent goes through the first run");
        // One that first goes back the way it came leaves from there.
        var f=Line("f","5,0,0;2,0,0;2,0,9");
        plan=DuctNet.Plan(new[]{d,f});Once(plan,d,f);
        Check(plan["d"].Count==2 && plan["d"][0].Joins && plan["d"][0].To==2 && plan["d"][1].Boot && plan["d"][1].From==5,"a run that meets another joins it, and keeps its box");
        // Two vents on the same wall block, and a loop that a damaged book might hold.
        var g=Line("g","0,0,0;5,0,0");
        plan=DuctNet.Plan(new[]{d,g});Once(plan,d,g);Check(plan["g"].Single().From==5,"a run that is covered entirely keeps only its box");
        var h=Line("h","0,0,0;3,0,0");var i=Line("i","3,0,0;3,0,3;0,0,3;0,0,0");
        Once(DuctNet.Plan(new[]{h,i}),h,i);
        // Torn runs lose one metre and keep both ends.
        var t=Line("t","0,0,0;9,0,0",4);
        plan=DuctNet.Plan(new[]{t});Once(plan,t);
        Check(plan["t"].Count==2 && !plan["t"][0].Boot && plan["t"][1].Boot && !plan["t"][1].Unit,"a torn duct has two ends");
        foreach(int at in new[]{1,2,9,10,99})Check(DuctNet.Plan(new[]{Line("t","0,0,0;9,0,0",at)})["t"].Count>=1,"torn at "+at);
        Check(DuctNet.Plan(new DuctNet.Line[0]).Count==0 && DuctNet.Plan(new[]{Line("s","1,2,3")})["s"].Single().Cells.Count==1,"nothing, and a single cell");
        // Mending the shared metre mends every run that uses it.
        var book=new UtilityBook();
        foreach(int z in new[]{5,6})book.PlaceClimate(20,0,z,ClimateMath.Vent,"O");
        var unit=book.PlaceClimate(0,1,0,ClimateMath.Pump,"O");var near=book.PlaceClimate(9,1,0,ClimateMath.Pump,"O");var stray=book.PlaceClimate(20,0,7,ClimateMath.Vent,"O");
        book.Join(unit,book.Climate[0],"0,0,0;9,0,0",9,0);book.Join(unit,book.Climate[1],"0,0,0;5,0,0;5,0,4",9,0);
        Check(book.Break(q=>q.X==3).Count==2,"one blast tears both");book.Mend(book.Climate[0]);
        Check(book.Climate.All(p=>p.Break==0),"one repair mends both");
        // Ducts of another unit may cross the same metre. Repairing one leaves the other torn.
        book.Join(near,stray,"9,0,0;0,0,0",9,0);
        Check(book.Break(q=>q.X==3).Count==3,"one blast tears a crossing duct as well");book.Mend(book.Climate[0]);
        Check(book.Climate[0].Break==0 && book.Climate[1].Break==0 && stray.Break>0,"repairing one unit's duct leaves another unit's alone");
        book.Mend(stray);Check(stray.Break==0,"until it is repaired itself");
        book.Break(q=>q.X==8);book.Break(q=>q.Z==2);book.Mend(book.Climate[0]);
        Check(book.Climate[0].Break==0 && book.Climate[1].Break>0,"a tear somewhere else stays");
        return checks;
    }
}
