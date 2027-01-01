using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Handyman {
    // What room measuring needs to know about the world.
    interface IAir {
        bool Loaded(Vector3i p);
        bool Sky(Vector3i p);                         // Nothing above it at all.
        bool Sealed(Vector3i p,int face,Vector3i q);  // No air passes from p to its neighbour q.
        bool Crack(Vector3i p,Vector3i q);            // A joint between building shapes, too tight to matter.
    }
    // Finds the air around a vent and the openings that let it out.
    // Each opening counts once, where it is narrowest. A window is as big as the window, whatever eave, porch or yard
    // lies beyond it. Think of water: the room is the source, the open sky is the drain, and the gaps are the smallest
    // set of faces that would stop the flow.
    static class Rooms {
        internal sealed class Space {
            internal HashSet<Vector3i> Cells=new HashSet<Vector3i>();
            internal int Walls,Gaps,Tried; // Tried is how much was looked at in all.
            internal string Id,Fault;
            internal double Depth;
            internal Vector3i? Hole; // The gap nearest to the vent.
            internal readonly List<KeyValuePair<Vector3i,int>> Openings=new List<KeyValuePair<Vector3i,int>>(); // A cell of the room and the side the air leaves by.
        }
        internal static readonly Vector3i[] Steps={new Vector3i(0,1,0),new Vector3i(0,-1,0),new Vector3i(0,0,1),new Vector3i(-1,0,0),new Vector3i(0,0,-1),new Vector3i(1,0,0)};
        static readonly int[] level={2,3,4,5},Opposite={1,0,4,5,2,3};
        const int Look=ClimateMath.RoomLimit*2,Far=64,Hole=20,Tight=1,Sink=-1,Edge=-2;

        // --- Block names ---------------------------------------------------------------------------
        // The game lets water through many windows that still have their glass, and through plain joints.
        static readonly Regex pane=new Regex("window|glass",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static readonly Regex unglazed=new Regex("broken|empty|trim|hole|frame|open|debris|plant|thin",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static readonly Regex airy=new Regex("broken|empty|trim|hole|rail|bars|pole|grate|trellis|lattice|ladder|fence|catwalk|floorjoist|arrowslit|destroyed|frame|hedge|window|glass",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static string Shape(string name){return name.Substring(name.LastIndexOf(':')+1);}
        // A shape with a "Full" or "Filled" twin is the bare opening.
        internal static bool Glazed(string name,Func<string,bool> exists){
            string s=Shape(name);
            return pane.IsMatch(s) && !unglazed.IsMatch(s) && !exists(name+"Full") && !exists(name+"Filled");
        }
        internal static bool Joint(string name){return name.IndexOf(':')>=0 && !airy.IsMatch(Shape(name));}

        // --- Sight ---------------------------------------------------------------------------------
        sealed class Sight {
            readonly IAir air;
            readonly Dictionary<Vector3i,bool> open=new Dictionary<Vector3i,bool>();
            readonly Dictionary<Vector3i,bool>[] rays={null,null,new Dictionary<Vector3i,bool>(),new Dictionary<Vector3i,bool>(),new Dictionary<Vector3i,bool>(),new Dictionary<Vector3i,bool>()};
            readonly List<Vector3i> path=new List<Vector3i>();
            internal Sight(IAir a){air=a;}
            // Under the sky, and not just below a hole in a roof.
            internal bool Outside(Vector3i p){
                if(!air.Sky(p))return false;
                bool known;
                if(open.TryGetValue(p,out known))return known;
                foreach(int i in level){
                    var at=p;int k=0;
                    for(;k<3;k++){
                        var next=at+Steps[i];
                        if(!air.Loaded(next) || air.Sealed(at,i,next) || !air.Sky(next))break;
                        at=next;
                    }
                    if(k==3)return open[p]=true;
                }
                return open[p]=false;
            }
            bool Sees(Vector3i p,int i){
                var known=rays[i];bool seen=false;
                path.Clear();
                for(int k=0;k<Far;k++){
                    if(known.TryGetValue(p,out seen))break;
                    path.Add(p);
                    var next=p+Steps[i];
                    if(!air.Loaded(next) || air.Sealed(p,i,next))break;
                    if(Outside(next)){seen=true;break;}
                    p=next;
                }
                foreach(var c in path)known[c]=seen;
                return seen;
            }
            // In how many of the four directions a wall comes before the outdoors.
            internal int Shut(Vector3i p){int n=0;foreach(int i in level)if(!Sees(p,i))n++;return n;}
        }

        // --- Rooms ---------------------------------------------------------------------------------
        internal static Space Explore(IAir air,Vector3i start){
            var s=new Space();var sight=new Sight(air);
            if(!air.Loaded(start))return null;
            if(sight.Outside(start)){s.Fault="Outdoors. Put it in a room with a roof";return s;}
            var index=new Dictionary<Vector3i,int>{{start,0}};var cells=new List<Vector3i>{start};
            var from=new List<int>();var to=new List<int>();var face=new List<byte>();var walls=new List<int>();
            bool leaky=false;
            for(int j=0;j<cells.Count;j++){
                var p=cells[j];walls.Add(0);
                for(int i=0;i<6;i++){
                    var q=p+Steps[i];
                    if(q.y<1 || q.y>254){walls[j]++;continue;}
                    if(!air.Loaded(q))return null;
                    if(air.Sealed(p,i,q)){walls[j]++;continue;}
                    int k;
                    if(sight.Outside(q)){k=Sink;leaky=true;}
                    else if(!index.TryGetValue(q,out k)){
                        if(cells.Count>=Look){k=Edge;leaky=true;}
                        else{k=cells.Count;index.Add(q,k);cells.Add(q);}
                    }
                    if(k>=0 && k<j)continue; // Already noted from the other side.
                    from.Add(j);to.Add(k);face.Add((byte)i);
                }
            }
            s.Tried=cells.Count;
            bool[] outdoors=null;
            if(leaky){
                var weight=new int[from.Count];var sources=new List<int>();
                for(int e=0;e<weight.Length;e++){var p=cells[from[e]];weight[e]=air.Crack(p,p+Steps[face[e]])?Tight:Hole;}
                // Air with a wall on every side is surely indoors. The vent's own air counts unless it is plainly on a porch.
                for(int j=0;j<cells.Count;j++){
                    int shut=sight.Shut(cells[j]);
                    if(shut==4 && !air.Sky(cells[j]) || j==0 && shut>=2)sources.Add(j);
                }
                outdoors=Cut(cells.Count,from,to,weight,sources);
                if(outdoors[0]){s.Fault="Outdoors, under a roof without walls";return s;}
            }
            // The vent's own side of the cut.
            var inside=new bool[cells.Count];inside[0]=true;
            if(outdoors==null)for(int j=0;j<inside.Length;j++)inside[j]=true;
            else{
                var next=Links(cells.Count,from,to);var queue=new Queue<int>();queue.Enqueue(0);
                while(queue.Count>0)foreach(int k in next[queue.Dequeue()])if(!inside[k] && !outdoors[k]){inside[k]=true;queue.Enqueue(k);}
            }
            int size=inside.Count(x=>x);bool endless=false;
            for(int e=0;e<from.Count;e++){
                int a=from[e],b=to[e];
                if(inside[a]==(b>=0 && inside[b]))continue;
                if(b==Edge)endless=true;
                var p=cells[a];var q=p+Steps[face[e]];
                if(air.Crack(p,q)){s.Walls++;continue;}
                s.Gaps++;
                var hole=inside[a]?q:p;
                s.Openings.Add(new KeyValuePair<Vector3i,int>(inside[a]?p:q,inside[a]?face[e]:Opposite[face[e]]));
                if(s.Hole==null || Away(hole,start)<Away(s.Hole.Value,start))s.Hole=hole;
            }
            if(endless || size>ClimateMath.RoomLimit){
                return new Space{Tried=s.Tried,Fault="Too big or too open, over "+ClimateMath.RoomLimit.ToString("N0",System.Globalization.CultureInfo.InvariantCulture)+" m\u00b3. Close doors or look for a hole"};
            }
            for(int j=0;j<cells.Count;j++){
                if(inside[j]){s.Cells.Add(cells[j]);s.Walls+=walls[j];}
            }
            return s;
        }
        static long Away(Vector3i a,Vector3i b){long x=a.x-b.x,y=a.y-b.y,z=a.z-b.z;return x*x+y*y+z*z;}
        static List<int>[] Links(int n,List<int> from,List<int> to){
            var all=new List<int>[n];
            for(int i=0;i<n;i++)all[i]=new List<int>(6);
            for(int e=0;e<from.Count;e++)if(to[e]>=0){all[from[e]].Add(to[e]);all[to[e]].Add(from[e]);}
            return all;
        }
        // Dinic's maximum flow. True for every cell on the outdoor side of the smallest cut, and where several are equally
        // small, the one furthest from the sources, so a room reaches right up to its windows.
        internal static bool[] Cut(int n,List<int> from,List<int> to,int[] weight,List<int> sources){
            int S=n,T=n+1,m=from.Count+sources.Count,total=0;
            var head=new int[n+2];var next=new int[2*m];var end=new int[2*m];var left=new int[2*m];
            for(int i=0;i<head.Length;i++)head[i]=-1;
            Action<int,int,int,int> link=(a,b,there,back)=>{
                end[total]=b;left[total]=there;next[total]=head[a];head[a]=total++;
                end[total]=a;left[total]=back;next[total]=head[b];head[b]=total++;
            };
            for(int e=0;e<from.Count;e++)link(from[e],to[e]<0?T:to[e],weight[e],to[e]<0?0:weight[e]);
            foreach(int c in sources)link(S,c,Int32.MaxValue/4,0);
            var depth=new int[n+2];var now=new int[n+2];var queue=new int[n+2];var path=new List<int>();
            while(true){
                for(int i=0;i<depth.Length;i++)depth[i]=-1;
                int r=0,w=0;queue[w++]=S;depth[S]=0;
                while(r<w && depth[T]<0){
                    int u=queue[r++];
                    for(int x=head[u];x>=0;x=next[x])if(left[x]>0 && depth[end[x]]<0){depth[end[x]]=depth[u]+1;queue[w++]=end[x];}
                }
                if(depth[T]<0)break;
                Array.Copy(head,now,head.Length);
                while(true){
                    path.Clear();int u=S;bool stuck=false;
                    while(u!=T){
                        while(now[u]>=0 && !(left[now[u]]>0 && depth[end[now[u]]]==depth[u]+1))now[u]=next[now[u]];
                        if(now[u]>=0){path.Add(now[u]);u=end[now[u]];continue;}
                        if(path.Count==0){stuck=true;break;}
                        int x=path[path.Count-1];path.RemoveAt(path.Count-1);
                        u=end[x^1];now[u]=next[now[u]];
                    }
                    if(stuck)break;
                    int flow=Int32.MaxValue;
                    foreach(int x in path)flow=Math.Min(flow,left[x]);
                    foreach(int x in path){left[x]-=flow;left[x^1]+=flow;}
                }
            }
            var result=new bool[n+2];result[T]=true;
            int a0=0,b0=0;queue[b0++]=T;
            while(a0<b0){
                int u=queue[a0++];
                for(int x=head[u];x>=0;x=next[x])if(left[x^1]>0 && !result[end[x]]){result[end[x]]=true;queue[b0++]=end[x];}
            }
            return result;
        }
    }
}
