using System;
using System.Collections.Generic;
using System.Linq;

namespace Handyman {
    // Turns separate runs into one network: a shared stretch is drawn once, as a trunk sized for the vents behind it,
    // and every other run starts where it leaves the trunk. No game code, so the unit tests can check it.
    public sealed class DuctNet {
        public sealed class Line {
            public string Key;public List<Cell> Cells;public Cell Vent;
            public int Torn; // The broken metre, counted from 1. Zero is whole.
        }
        public sealed class Part {
            public List<Cell> Cells;    // The whole stretch. Only From to To is drawn.
            public int From,To;
            public bool Joins;          // Runs into a trunk at To.
            public int[] Level;         // Size of each metre, 0 to 3.
            public bool Branch;         // Leaves a trunk at From.
            public bool Unit;           // Starts at a machine.
            public bool Boot;           // Ends in the box behind a vent.
            public Cell Vent;
        }
        struct Edge:IEquatable<Edge> {
            readonly Cell a,b;
            internal Edge(Cell p,Cell q){bool swap=p.X!=q.X?p.X>q.X:p.Y!=q.Y?p.Y>q.Y:p.Z>q.Z;a=swap?q:p;b=swap?p:q;}
            public bool Equals(Edge o){return a.Equals(o.a) && b.Equals(o.b);}
            public override bool Equals(object o){return o is Edge && Equals((Edge)o);}
            public override int GetHashCode(){return a.GetHashCode()*31+b.GetHashCode();}
        }
        public static int Size(int vents){return vents<2?0:vents<3?1:vents<5?2:3;}
        public static Dictionary<string,List<Part>> Plan(IEnumerable<Line> all){
            // Longest first, so the trunk is the run that goes farthest.
            var lines=all.Where(l=>l.Cells.Count>0).OrderByDescending(l=>l.Cells.Count).ThenBy(l=>l.Key,StringComparer.Ordinal).ToArray();
            var starts=lines.ToLookup(l=>l.Cells[0]);
            var ends=new HashSet<Cell>(lines.Select(l=>l.Cells[l.Cells.Count-1]));
            var flow=new Dictionary<Edge,int>();
            foreach(var l in lines){
                // A run carries air for its own vent and for every vent that carries on from there.
                var seen=new HashSet<Line>{l};var todo=new Queue<Line>();todo.Enqueue(l);
                while(todo.Count>0){var at=todo.Dequeue();foreach(var next in starts[at.Cells[at.Cells.Count-1]])if(seen.Add(next))todo.Enqueue(next);}
                for(int i=0;i+1<l.Cells.Count;i++){var e=new Edge(l.Cells[i],l.Cells[i+1]);int n;flow.TryGetValue(e,out n);flow[e]=n+seen.Count;}
            }
            var drawn=new HashSet<Edge>();
            var plan=new Dictionary<string,List<Part>>();
            foreach(var l in lines){
                var parts=new List<Part>();
                bool unit=!ends.Contains(l.Cells[0]) || l.Cells.Count==1;
                if(l.Torn<=0 || l.Torn>l.Cells.Count)Cut(parts,l.Cells,flow,drawn,unit,true,l.Vent);
                else{
                    var head=l.Cells.Take(l.Torn-1).ToList();var tail=l.Cells.Skip(l.Torn).ToList();
                    if(head.Count>1)Cut(parts,head,flow,drawn,unit,false,l.Vent);
                    if(tail.Count>0)Cut(parts,tail,flow,drawn,false,true,l.Vent);
                }
                plan[l.Key]=parts;
            }
            return plan;
        }
        // Every stretch nobody has drawn yet, and the box at the end.
        static void Cut(List<Part> parts,List<Cell> cells,Dictionary<Edge,int> flow,HashSet<Edge> drawn,bool unit,bool boot,Cell vent){
            int last=cells.Count-1;
            var level=new int[last];var mine=new bool[last];
            for(int i=0;i<last;i++){
                var e=new Edge(cells[i],cells[i+1]);
                level[i]=Size(flow[e]);mine[i]=drawn.Add(e);
            }
            bool ended=false;
            for(int i=0;i<last;i++){
                if(!mine[i])continue;
                int j=i;
                while(j+1<last && mine[j+1])j++;
                ended=j+1==last;
                parts.Add(new Part{Cells=cells,From=i,To=j+1,Level=level,Branch=i>0,Unit=unit && i==0,Boot=boot && ended,Joins=!ended,Vent=vent});
                i=j;
            }
            if(boot && !ended)parts.Add(new Part{Cells=cells,From=last,To=last,Level=level,Boot=true,Vent=vent});
        }
    }
}
