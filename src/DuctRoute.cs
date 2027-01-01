using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Handyman {
    public struct Cell:IEquatable<Cell> {
        public readonly int X,Y,Z;
        public Cell(int x,int y,int z){X=x;Y=y;Z=z;}
        public bool Equals(Cell o){return X==o.X && Y==o.Y && Z==o.Z;}
        public override bool Equals(object o){return o is Cell && Equals((Cell)o);}
        public override int GetHashCode(){return X*73856093^Y*19349663^Z*83492791;}
        public Cell Step(int way){return new Cell(X+DuctRoute.Ways[way,0],Y+DuctRoute.Ways[way,1],Z+DuctRoute.Ways[way,2]);}
        public override string ToString(){return X.ToString(CultureInfo.InvariantCulture)+","+Y.ToString(CultureInfo.InvariantCulture)+","+Z.ToString(CultureInfo.InvariantCulture);}
    }
    // Lays a duct the way an installer would: out of sight in walls and floors, with straight runs and few bends.
    // It crosses a room only when the hidden way is several times longer, and then it keeps to the ceiling and the walls.
    // The caller prices each cubic metre. No game code, so the unit tests can check it.
    public static class DuctRoute {
        public static readonly int[,] Ways={{0,1,0},{0,-1,0},{0,0,1},{0,0,-1},{1,0,0},{-1,0,0}};
        const double Bend=2.5;
        const int Margin=6,Limit=90000;
        public const int Rules=1; // Goes up when routes are chosen differently, so ducts laid before are laid again.
        // What a metre costs. One metre in full view under a ceiling is worth a detour of about four hidden ones.
        public const double Hidden=1,Soil=5,Partly=9,Machine=30; // Partly is glass, stairs, railings and other blocks a duct would show through.
        public static double Open(bool sky,bool ceiling,bool wall,bool floor){
            if(sky)return wall || floor?5:9;
            if(ceiling)return wall?3.5:4.5;
            return wall || floor?6.5:9;
        }
        struct Node {internal Cell At;internal int Way;internal double Cost,Score;}
        sealed class Heap {
            readonly List<Node> n=new List<Node>();
            internal int Count {get{return n.Count;}}
            internal void Push(Node x){
                n.Add(x);int i=n.Count-1;
                while(i>0){int p=(i-1)/2;if(n[p].Score<=n[i].Score)break;var t=n[p];n[p]=n[i];n[i]=t;i=p;}
            }
            internal Node Pop(){
                var top=n[0];n[0]=n[n.Count-1];n.RemoveAt(n.Count-1);
                for(int i=0;;){
                    int a=2*i+1,s=i;
                    if(a<n.Count && n[a].Score<n[s].Score)s=a;
                    if(a+1<n.Count && n[a+1].Score<n[s].Score)s=a+1;
                    if(s==i)return top;
                    var t=n[s];n[s]=n[i];n[i]=t;i=s;
                }
            }
        }
        // Every cell from start to end. "first" fixes the way out of the machine, or -1 for any. A negative price blocks a cell.
        public static List<Cell> Find(Cell from,Cell to,int first,Func<Cell,double> price){
            if(from.Equals(to))return new List<Cell>{from};
            bool spent;
            var prices=new Dictionary<Cell,double>();
            var path=Search(from,to,first,price,prices,1,out spent);
            // Long runs in the open cost too much to perfect. Head for the goal instead and take the first good way.
            return path!=null || !spent?path:Search(from,to,first,price,prices,4,out spent);
        }
        static List<Cell> Search(Cell from,Cell to,int first,Func<Cell,double> price,Dictionary<Cell,double> prices,double pull,out bool gaveUp){
            gaveUp=false;
            int x0=Math.Min(from.X,to.X)-Margin,x1=Math.Max(from.X,to.X)+Margin,y0=Math.Min(from.Y,to.Y)-Margin,y1=Math.Max(from.Y,to.Y)+Margin,z0=Math.Min(from.Z,to.Z)-Margin,z1=Math.Max(from.Z,to.Z)+Margin;
            var best=new Dictionary<Cell,double[]>();
            var back=new Dictionary<Cell,int[]>();
            var open=new Heap();
            open.Push(new Node{At=from,Way=-1,Score=pull*Far(from,to)});
            for(int spent=0;open.Count>0 && spent<Limit;spent++){
                var n=open.Pop();
                double[] seen;
                if(n.Way>=0 && best.TryGetValue(n.At,out seen) && n.Cost>seen[n.Way]+1e-9)continue;
                if(n.At.Equals(to))return Trace(from,n,back);
                for(int w=0;w<6;w++){
                    if(n.Way<0 && first>=0 && w!=first)continue;
                    if(n.Way>=0 && (w^1)==n.Way)continue; // Never straight back.
                    var q=n.At.Step(w);
                    if(q.Equals(from) || q.X<x0 || q.X>x1 || q.Y<y0 || q.Y>y1 || q.Z<z0 || q.Z>z1)continue;
                    double p;
                    if(q.Equals(to))p=1;
                    else if(!prices.TryGetValue(q,out p))prices.Add(q,p=price(q));
                    if(p<0)continue;
                    double cost=n.Cost+Math.Max(1,p)+(n.Way>=0 && n.Way!=w?Bend:0);
                    if(!best.TryGetValue(q,out seen)){best.Add(q,seen=new[]{1e18,1e18,1e18,1e18,1e18,1e18});back.Add(q,new int[6]);}
                    if(cost>=seen[w]-1e-9)continue;
                    seen[w]=cost;back[q][w]=n.Way;
                    open.Push(new Node{At=q,Way=w,Cost=cost,Score=cost+pull*Far(q,to)});
                }
            }
            gaveUp=open.Count>0;
            return null;
        }
        static double Far(Cell a,Cell b){return Math.Abs(a.X-b.X)+Math.Abs(a.Y-b.Y)+Math.Abs(a.Z-b.Z);}
        static List<Cell> Trace(Cell from,Node end,Dictionary<Cell,int[]> back){
            var path=new List<Cell>{end.At};
            var at=end.At;int way=end.Way;
            while(way>=0){
                int before=at.Equals(from)?-1:back[at][way];
                at=at.Step(way^1);path.Add(at);
                if(at.Equals(from))break;
                way=before;
            }
            path.Reverse();
            return path;
        }
        // The ends and every bend. That is all a client needs to draw it.
        public static List<Cell> Corners(List<Cell> path){
            var c=new List<Cell>();
            for(int i=0;i<path.Count;i++){
                if(i>0 && i<path.Count-1){
                    var a=path[i-1];var b=path[i];var d=path[i+1];
                    if(b.X-a.X==d.X-b.X && b.Y-a.Y==d.Y-b.Y && b.Z-a.Z==d.Z-b.Z)continue;
                }
                c.Add(path[i]);
            }
            return c;
        }
        // Every cell again, from the corners alone.
        public static List<Cell> Cells(List<Cell> corners){
            var all=new List<Cell>();
            for(int i=0;i<corners.Count;i++){
                if(i==0){all.Add(corners[0]);continue;}
                var a=corners[i-1];var b=corners[i];
                int dx=Math.Sign(b.X-a.X),dy=Math.Sign(b.Y-a.Y),dz=Math.Sign(b.Z-a.Z),guard=0;
                while(!a.Equals(b) && guard++<200){a=new Cell(a.X+dx,a.Y+dy,a.Z+dz);all.Add(a);}
            }
            return all;
        }
        public static string Write(List<Cell> corners){return String.Join(";",corners.Select(c=>c.ToString()).ToArray());}
        public static List<Cell> Read(string text){
            var list=new List<Cell>();
            if(String.IsNullOrEmpty(text))return list;
            foreach(var part in text.Split(';')){
                var n=part.Split(',');int x,y,z;
                if(n.Length!=3 || !Int32.TryParse(n[0],NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out x) || !Int32.TryParse(n[1],NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out y) || !Int32.TryParse(n[2],NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out z))return new List<Cell>();
                list.Add(new Cell(x,y,z));
            }
            return list;
        }
    }
}
