using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Scripting;

namespace Handyman {
    // Draws ductwork on clients: galvanized sections with collars at every joint, and the thin control wires
    // while a duct tool is in hand. Nothing here has a collider or touches the world.
    public sealed class DuctView:MonoBehaviour {
        static DuctView live;
        static string wanted="";
        static float tool; // Time until which a duct tool counts as held.
        static Vector3i? picked;
        static readonly HashSet<string> wired=new HashSet<string>(); // Machines with a plant cable, by position.
        internal static bool Wired(Vector3i p){return wired.Contains(HandymanMod.Key(p));}
        internal static int Cables {get{return live==null?0:live.cables.Count;}}
        internal static int Shown {get{return live==null?0:live.made.Count;}}
        readonly Dictionary<string,GameObject> made=new Dictionary<string,GameObject>();
        readonly List<GameObject> wires=new List<GameObject>();
        readonly Dictionary<string,IWireNode> cables=new Dictionary<string,IWireNode>();
        readonly HashSet<string> rough=new HashSet<string>(); // Cables drawn before both machines had loaded.
        GameObject leaks; // Every opening nearby, as one mesh.
        string holes="";
        int leaking;
        LineRenderer aim;
        bool shown;
        float retry,look;

        internal static void Clear(){wired.Clear();wanted="";picked=null;tool=0;if(live!=null){Destroy(live.gameObject);live=null;}}
        internal static void Set(string text){
            wanted=text??"";
            wired.Clear();
            foreach(var l in wanted.Split('\n'))if(l.StartsWith("P",StringComparison.Ordinal))wired.Add(l.Substring(l.IndexOf('|')+1));
            if(GameManager.IsDedicatedServer && !GridModels.ForceVisuals)return;
            if(live==null){
                var go=new GameObject("HandymanDucts");
                live=go.AddComponent<DuctView>();
            }
            try{live.Build();}catch(Exception e){Debug.LogWarning("[Handyman] Ducts could not be drawn. "+e);}
        }
        internal static bool Any(Func<string,bool> test){return wanted.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries).Any(test);}
        // The tool reports in while it is held.
        internal static void Holding(Vector3i? from){tool=Time.time+.3f;picked=from;if(live==null)Set(wanted);}
        static Vector3 Mid(Vector3i c){return new Vector3(c.x+.5f,c.y+.5f,c.z+.5f);}
        static Vector3i At(string key){var c=DuctRoute.Read(key);return c.Count==0?Vector3i.zero:new Vector3i(c[0].X,c[0].Y,c[0].Z);}

        void Build(){
            var lines=wanted.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries);
            // What a duct looks like depends on its neighbours, so each one is redrawn when its own part of the plan changes.
            var plan=DuctNet.Plan(lines.Where(l=>l[0]=='D' || l[0]=='B').Distinct().Select(Read));
            var keep=new HashSet<string>();
            foreach(var k in plan){
                if(k.Value.Count==0)continue;
                string name=k.Key+"#"+String.Join("/",k.Value.Select(p=>p.From+"-"+p.To+(p.Unit?"u":"")+(p.Joins?"j":"")+":"+String.Concat(p.Level.Select(n=>n.ToString()).ToArray())).ToArray());
                keep.Add(name);
                if(made.ContainsKey(name))continue;
                var go=new GameObject("Duct");
                go.transform.SetParent(transform,false);
                bool torn=k.Key[0]=='B';
                foreach(var part in k.Value)Piece(go,part,!torn?0:part.Boot?1:-1,name);
                made.Add(name,go);
            }
            foreach(var k in made.Keys.Where(k=>!keep.Contains(k)).ToArray()){Drop(made[k]);made.Remove(k);blind.Remove(k);}
            Leak(lines.Where(l=>l[0]=='L').ToArray());
            foreach(var w in wires)Drop(w);
            wires.Clear();
            Cable(lines.Where(l=>l[0]=='P').ToArray());
            foreach(var l in lines.Where(l=>l[0]=='W')){
                int cut=l.IndexOf('|');
                var line=Thread(new Color(.95f,.62f,.12f));
                var a=Mid(At(l.Substring(1,cut-1)));var b=Mid(At(l.Substring(cut+1)));
                line.positionCount=9;
                for(int i=0;i<9;i++){float t=i/8f;line.SetPosition(i,Vector3.Lerp(a,b,t)-Vector3.up*(.35f*4*t*(1-t)));}
                line.gameObject.SetActive(shown);
                wires.Add(line.gameObject);
            }
        }
        readonly Dictionary<string,Cell> blind=new Dictionary<string,Cell>(); // Ducts whose hangers wait for the world to load.
        static DuctNet.Line Read(string l){
            int cut=l.IndexOf('|'),slash=l.IndexOf('/'),torn=0,from=1;
            if(l[0]=='B'){Int32.TryParse(l.Substring(1,slash-1),out torn);from=slash+1;}
            var vent=DuctRoute.Read(l.Substring(cut+1));
            return new DuctNet.Line{Key=l,Cells=DuctRoute.Cells(DuctRoute.Read(l.Substring(from,cut-from))),Torn=torn,Vent=vent.Count>0?vent[0]:new Cell()};
        }
        // What a hanger could hold on to around this cell.
        static int Holds(Cell c){
            var w=GameManager.Instance.World;
            var at=new Vector3i(c.X,c.Y,c.Z);
            if(w==null || w.GetChunkFromWorldPos(at)==null)return -1;
            if(!w.GetBlock(at).isair)return 0; // Inside a wall or floor.
            var over=w.GetBlock(at+Vector3i.up);
            if(!over.isair && (over.rotatedWaterFlowMask&BlockFaceFlags.FromBlockFace(BlockFace.Bottom))!=0)return 1;
            var under=w.GetBlock(at+Vector3i.down);
            return !under.isair && (under.rotatedWaterFlowMask&BlockFaceFlags.FromBlockFace(BlockFace.Top))!=0?2:0;
        }
        // One stretch of duct. A torn end hangs down a little, pivoting on its far end.
        void Piece(GameObject parent,DuctNet.Part part,int torn,string name){
            var mesh=DuctMesh.Make(part,Holds);
            if(mesh.Blind!=null)blind[name]=mesh.Blind.Value;
            var go=new GameObject("Piece");
            go.transform.SetParent(parent.transform,false);
            go.transform.localPosition=mesh.At;
            go.AddComponent<MeshFilter>().sharedMesh=mesh.Mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial=GridModels.Duct();
            if(torn==0)return;
            Vector3 fixedEnd=torn<0?mesh.First:mesh.Last,loose=torn<0?mesh.Last:mesh.First,along=loose-fixedEnd;
            var level=new Vector3(along.x,0,along.z);
            if(level.magnitude<1.5f)return;
            var tilt=Quaternion.AngleAxis(Mathf.Min(6,Mathf.Rad2Deg*.25f/level.magnitude),Vector3.Cross(Vector3.up,level.normalized));
            go.transform.localRotation=tilt;
            go.transform.localPosition=fixedEnd+tilt*(mesh.At-fixedEnd);
        }
        // Cables between plant machines hang in view all the time, like the lines on poles.
        void Cable(string[] list){
            var keep=new HashSet<string>(list);
            foreach(var k in cables.Keys.Where(k=>!keep.Contains(k) || rough.Contains(k)).ToArray()){Return(cables[k]);cables.Remove(k);}
            rough.Clear();
            if(WireManager.Instance==null)return;
            foreach(var k in keep){
                if(cables.ContainsKey(k))continue;
                int cut=k.IndexOf('|');
                bool a,b;
                Vector3 from=Clamp(At(k.Substring(1,cut-1)),out a),to=Clamp(At(k.Substring(cut+1)),out b);
                if(!a || !b)rough.Add(k);
                var node=WireManager.Instance.GetWireNodeFromPool();
                node.SetStartPosition(from);node.SetStartPositionOffset(Vector3.zero);
                node.SetEndPosition(to);node.SetEndPositionOffset(Vector3.zero);
                float span=(to-from).magnitude;
                // An appliance cord is thin and hangs loose.
                bool cord=GameManager.Instance.World.GetBlock(At(k.Substring(1,cut-1))).Block is BlockOutlet;
                node.SetWireDip(cord?Mathf.Clamp(span*.14f,.05f,.3f):Lines.Sag(span));node.SetWireRadius(cord?.008f:.02f);
                node.BuildMesh();node.SetWireCanHide(false);node.SetVisible(true);node.TogglePulse(false);
                var wire=node as FastWireNode;
                if(wire!=null && wire.meshCollider!=null)wire.meshCollider.enabled=false;
                cables.Add(k,node);
            }
        }
        // Where the wire tool would attach to this machine.
        static Vector3 Clamp(Vector3i p,out bool known){
            var w=GameManager.Instance.World;
            var t=w==null?null:w.GetTileEntity(p) as TileEntityPowered;
            if(t==null && w!=null){
                // Appliances are containers, so their plug point comes straight from the model.
                var c=w.GetChunkFromWorldPos(p) as Chunk;var e=c==null?null:c.GetBlockEntity(p);
                var plug=e==null || e.transform==null?null:e.transform.Find("WireOffset");
                known=plug!=null;
                return known?plug.position+Origin.position:Mid(p);
            }
            known=t!=null && t.BlockTransform!=null; // The attachment point comes with the model. Until then the cable is drawn again.
            if(!known)return Mid(p);
            var at=t.GetWireOffset();
            // Its supply comes in at the conduit. Cords go into the face, just below and in front.
            if(w.GetBlock(p).Block is BlockOutlet)at+=Vector3.down*.25f-new Vector3(at.x,0,at.z).normalized*.045f;
            return Mid(p)+at;
        }
        static void Return(IWireNode n){if(n!=null && n.GetGameObject()!=null && WireManager.HasInstance)WireManager.Instance.ReturnToPool(n);}
        void Leak(string[] lines){
            string now=String.Join("\n",lines);
            if(now==holes)return;
            holes=now;leaking=lines.Length;
            Drop(leaks);leaks=null;
            var mesh=LeakView.Make(lines);
            if(mesh==null)return;
            leaks=new GameObject("Leaks");leaks.transform.SetParent(transform,false);
            leaks.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=leaks.AddComponent<MeshRenderer>();r.sharedMaterial=LeakView.Paint();
            r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;
            leaks.SetActive(shown);
        }
        internal static int Leaking {get{return live==null || live.leaks==null?0:live.leaking;}}
        void OnDestroy(){foreach(var n in cables.Values)Return(n);cables.Clear();}
        static void Drop(GameObject g){
            if(g==null)return;
            foreach(var f in g.GetComponentsInChildren<MeshFilter>())if(f.sharedMesh!=null)Destroy(f.sharedMesh);
            Destroy(g);
        }
        LineRenderer Thread(Color c){
            var go=new GameObject("Control");
            go.transform.SetParent(transform,false);
            var l=go.AddComponent<LineRenderer>();
            l.useWorldSpace=false;l.startWidth=l.endWidth=.025f;l.sharedMaterial=GridModels.Thread();
            l.startColor=l.endColor=c;l.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            return l;
        }
        void LateUpdate(){
            // The game moves its origin on long trips. Everything here is placed in world coordinates.
            if(transform.position!=-Origin.position)transform.position=-Origin.position;
            if(rough.Count>0 && Time.time>=retry){retry=Time.time+2;Cable(wanted.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries).Where(l=>l[0]=='P').ToArray());}
            if(blind.Count>0 && Time.time>=look){
                look=Time.time+2;
                var seen=blind.Where(k=>Holds(k.Value)>=0).Select(k=>k.Key).ToArray();
                foreach(var k in seen){blind.Remove(k);GameObject g;if(made.TryGetValue(k,out g)){Drop(g);made.Remove(k);}}
                if(seen.Length>0)Build();
            }
            bool held=Time.time<tool;
            if(held!=shown){
                shown=held;foreach(var w in wires)if(w!=null)w.SetActive(held);
                if(leaks!=null){
                    leaks.SetActive(held);
                    var who=held && GameManager.Instance.World!=null?GameManager.Instance.World.GetPrimaryPlayer():null;
                    if(who!=null)GameManager.ShowTooltip(who,leaking==1?"One opening nearby lets air out. It glows red.":leaking+" openings nearby let air out. They glow red.",false,false,0);
                }
            }
            if(held && leaks!=null)LeakView.Pulse(Time.time);
            bool pulling=held && picked!=null;
            if(aim==null){if(!pulling)return;aim=Thread(Color.white);aim.positionCount=2;}
            if(aim.gameObject.activeSelf!=pulling)aim.gameObject.SetActive(pulling);
            if(!pulling)return;
            var me=GameManager.Instance.World==null?null:GameManager.Instance.World.GetPrimaryPlayer();
            if(me==null)return;
            var from=Mid(picked.Value);
            var hit=me.HitInfo;
            var to=hit!=null && hit.bHitValid && hit.hit.distanceSq<36?hit.hit.pos:me.position+Vector3.up*1.3f+me.GetForwardVector()*.8f;
            bool near=(to-from).sqrMagnitude<=ClimateMath.Reach*ClimateMath.Reach;
            aim.startColor=aim.endColor=near?new Color(.45f,.85f,.42f):new Color(.9f,.25f,.2f);
            aim.SetPosition(0,from);aim.SetPosition(1,to);
        }
    }

    // One stretch of duct as a single mesh: straight sections with a collar at every joint, curved elbows,
    // reducers where the trunk narrows, take-offs where a branch leaves, hangers, and the boxes at both ends.
    sealed class DuctMesh {
        internal Mesh Mesh;
        internal Vector3 At,First,Last;
        internal Cell? Blind; // A place that had not loaded, so its hangers are missing.
        internal const float Lift=.28f; // Hangs ducts under the ceiling.
        const float Section=1.2f,Strip=.14f; // The texture holds one panel, and a strip for collars along the bottom.
        // What sticks out of the wall into the vent. Its black backing starts 4 mm out and ends at 64 mm, so the duct stops inside that.
        const float Stop=.47f;
        static readonly float[] wide={.21f,.25f,.29f,.33f},high={.15f,.16f,.17f,.18f}; // Half sizes.
        readonly List<Vector3> pos=new List<Vector3>(),nor=new List<Vector3>();
        readonly List<Vector2> uv=new List<Vector2>();
        readonly List<int> tri=new List<int>();
        internal static Vector3 Mid(Cell c){return new Vector3(c.X+.5f,c.Y+.5f+Lift,c.Z+.5f);}
        static Vector3 Abs(Vector3 v){return new Vector3(Mathf.Abs(v.x),Mathf.Abs(v.y),Mathf.Abs(v.z));}

        // "holds" tells what a hanger can use in a cell: 1 a ceiling, 2 a floor, 0 nothing, -1 not loaded.
        internal static DuctMesh Make(DuctNet.Part part,Func<Cell,int> holds){
            var c=part.Cells;int end=part.To,all=c.Count-1;
            var m=new DuctMesh{At=Mid(c[part.From]),First=Mid(c[part.From]),Last=Mid(c[end])};
            var p=c.Select(q=>Mid(q)-m.At).ToArray();
            var d=new Vector3[all];var r=new Vector3[all];var u=new Vector3[all];
            for(int i=0;i<all;i++)d[i]=(p[i+1]-p[i]).normalized;
            for(int i=0;i<all;i++){
                if(Mathf.Abs(d[i].y)<.5f){u[i]=Vector3.up;r[i]=Vector3.Cross(Vector3.up,d[i]);continue;}
                // An upright run turns its wide side the way the level run beside it has it, so the two fit.
                u[i]=Vector3.forward;
                for(int k=1;k<all;k++){
                    if(i-k>=0 && Mathf.Abs(d[i-k].y)<.5f){u[i]=d[i-k];break;}
                    if(i+k<all && Mathf.Abs(d[i+k].y)<.5f){u[i]=d[i+k];break;}
                }
                r[i]=Vector3.Cross(Vector3.up,u[i]);
            }
            Vector3 a=p[part.From];
            if(part.From<end){
                int f=part.From,l=part.Level[f];
                // A low box on the roof of the unit. The tallest one ends 9 cm below the middle of the duct.
                if(part.Unit)m.Box(p[f]+Vector3.up*.045f,new Vector3(Mathf.Max(.25f,wide[l]+.03f),.14f,Mathf.Max(.25f,wide[l]+.03f)),false);
                if(part.Branch){
                    // The take-off flares where it leaves the trunk.
                    m.Tube(a,a+d[f]*.36f,r[f]*wide[l]*1.3f,u[f]*high[l]*.97f,r[f]*wide[l],u[f]*high[l],false);
                    a+=d[f]*.36f;
                }
                int hung=0;
                for(int j=f+1;j<end;j++){
                    int l1=part.Level[j-1],l2=part.Level[j];
                    if(d[j-1]==d[j]){
                        if(l1!=l2){
                            var b=p[j]+d[j]*.3f;var e=b+d[j]*.3f;
                            m.Run(a,b,d[j],r[j],u[j],l1);
                            m.Tube(b,e,r[j]*wide[l1],u[j]*high[l1],r[j]*wide[l2],u[j]*high[l2],false);
                            a=e;hung++;
                        }else if(++hung>=2 && Mathf.Abs(d[j].y)<.5f && m.Hang(c[j],p[j],d[j],r[j],l1,holds))hung=0;
                        continue;
                    }
                    Vector3 s1=Abs(r[j-1])*wide[l1]+Abs(u[j-1])*high[l1],s2=Abs(r[j])*wide[l2]+Abs(u[j])*high[l2],across=Vector3.Cross(d[j-1],d[j]);
                    float q1=Vector3.Dot(s1,Abs(d[j])),q2=Vector3.Dot(s2,Abs(d[j-1])),h1=Vector3.Dot(s1,Abs(across)),h2=Vector3.Dot(s2,Abs(across)),radius=Mathf.Max(q1,q2)+.06f;
                    m.Run(a,p[j]-d[j-1]*radius,d[j-1],r[j-1],u[j-1],l1);
                    m.Elbow(p[j],d[j-1],d[j],across,radius,q1,q2,h1,h2);
                    a=p[j]+d[j]*radius;hung=1;
                }
            }
            var way=new Vector3(part.Vent.X-c[end].X,part.Vent.Y-c[end].Y,part.Vent.Z-c[end].Z);
            bool wall=Mathf.Abs(way.y)<.5f;
            if(!part.Boot){if(part.From<end)m.Run(a,p[end]+d[end-1]*(part.Joins?0:.3f),d[end-1],r[end-1],u[end-1],part.Level[end-1]);}
            else{
                // The box behind the vent takes the duct from any side. A short neck goes on through the wall.
                float half=Mathf.Max(.24f,(end>0?wide[part.Level[end-1]]:wide[0])+.02f),top=.185f,low=wall?Lift+.17f:.185f;
                if(part.From<end){var last=d[end-1];m.Run(a,p[end]-last*((Mathf.Abs(last.y)<.5f?half:last.y>0?low:top)-.01f),last,r[end-1],u[end-1],part.Level[end-1]);}
                m.Box(p[end]+Vector3.up*(top-low)/2,new Vector3(half,(top+low)/2,half),false);
                if(Mathf.Abs(way.sqrMagnitude-1)<.01f){
                    var from=p[end]+(wall?Vector3.down*Lift:Vector3.zero);var grille=p[end]+way+Vector3.down*Lift;
                    m.Run(from+way*(wall?half-.01f:way.y>0?top-.01f:low-.01f),grille-way*Stop,way,wall?Vector3.Cross(Vector3.up,way):Vector3.right,wall?Vector3.up:Vector3.forward,0);
                }
            }
            m.Mesh=new Mesh{name="hmDuct"};
            if(m.pos.Count>65535)m.Mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
            m.Mesh.SetVertices(m.pos);m.Mesh.SetNormals(m.nor);m.Mesh.SetUVs(0,m.uv);m.Mesh.SetTriangles(m.tri,0);
            m.Mesh.RecalculateTangents();m.Mesh.RecalculateBounds();
            return m;
        }
        void Run(Vector3 a,Vector3 b,Vector3 d,Vector3 r,Vector3 u,int level){
            float length=Vector3.Dot(b-a,d);
            if(length<.02f)return;
            Vector3 w=r*wide[level],h=u*high[level];
            int n=Mathf.Max(1,Mathf.RoundToInt(length/Section));
            for(int i=0;i<n;i++){
                Tube(a+d*(length*i/n),a+d*(length*(i+1)/n),w,h,w,h,false);
                if(i>0)Collar(a+d*(length*i/n),d,w,h);
            }
            if(length<.1f)return;
            Collar(a+d*.02f,d,w,h);Collar(b-d*.02f,d,w,h);
        }
        void Collar(Vector3 c,Vector3 d,Vector3 w,Vector3 h){
            const float o=.018f,half=.016f;
            Vector3 a=c-d*half,b=c+d*half;
            w+=w.normalized*o;h+=h.normalized*o;
            Tube(a,b,w,h,w,h,true);
            Cap(a,-d,w,h);Cap(b,d,w,h);
        }
        // Four sides from a to b, which may differ in size.
        void Tube(Vector3 a,Vector3 b,Vector3 w,Vector3 h,Vector3 w2,Vector3 h2,bool strip){
            foreach(int s in new[]{1,-1}){
                Side(a+w*s-h,a+w*s+h,b+w2*s+h2,b+w2*s-h2,w*s,strip);
                Side(a+h*s-w,a+h*s+w,b+h2*s+w2,b+h2*s-w2,h*s,strip);
            }
        }
        void Side(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 face,bool strip){
            var n=Vector3.Cross(b-a,d-a).normalized;
            if(Vector3.Dot(n,face)<0)n=-n;
            Quad(a,b,c,d,n);
            if(strip)Last4();
        }
        void Cap(Vector3 c,Vector3 face,Vector3 w,Vector3 h){Quad(c-w-h,c+w-h,c+w+h,c-w+h,face);Last4();}
        // A quarter turn. Its size may change on the way, so any two ducts meet without a gap.
        void Elbow(Vector3 corner,Vector3 d1,Vector3 d2,Vector3 across,float radius,float q1,float q2,float h1,float h2){
            const int n=8;
            var hub=corner-d1*radius+d2*radius;
            for(int i=0;i<n;i++){
                float t=i/(float)n,s=(i+1)/(float)n;
                Vector3 o1=Out(t,d1,d2),o2=Out(s,d1,d2);
                float qa=Mathf.Lerp(q1,q2,t),qb=Mathf.Lerp(q1,q2,s);
                Vector3 ha=across*Mathf.Lerp(h1,h2,t),hb=across*Mathf.Lerp(h1,h2,s);
                Vector3 oa=hub+o1*(radius+qa),ob=hub+o2*(radius+qb),ia=hub+o1*(radius-qa),ib=hub+o2*(radius-qb);
                Quad(oa-ha,oa+ha,ob+hb,ob-hb,(o1+o2).normalized);Bow(o1,o2,t,s);
                Quad(ia-ha,ia+ha,ib+hb,ib-hb,-(o1+o2).normalized);Bow(-o1,-o2,t,s);
                Quad(ia+ha,oa+ha,ob+hb,ib+hb,across);Bow(across,across,t,s);
                Quad(ia-ha,oa-ha,ob-hb,ib-hb,-across);Bow(-across,-across,t,s);
            }
        }
        static Vector3 Out(float t,Vector3 d1,Vector3 d2){float a=t*Mathf.PI/2;return d1*Mathf.Sin(a)-d2*Mathf.Cos(a);}
        // Rounds the shading of the last quad and spreads one panel over the whole bend.
        void Bow(Vector3 n1,Vector3 n2,float t,float s){
            int k=nor.Count-4;
            nor[k]=nor[k+1]=n1;nor[k+2]=nor[k+3]=n2;
            uv[k]=new Vector2(t,Strip);uv[k+1]=new Vector2(t,1);uv[k+2]=new Vector2(s,1);uv[k+3]=new Vector2(s,Strip);
        }
        // Two straps and a bar from the ceiling, or a stand on the floor.
        bool Hang(Cell cell,Vector3 at,Vector3 d,Vector3 r,int level,Func<Cell,int> holds){
            int on=holds==null?0:holds(cell);
            if(on<0 && Blind==null)Blind=cell;
            if(on<=0)return false;
            float w=wide[level]+.012f,h=high[level]+.012f,top=on==1?.5f-Lift:h,low=on==1?-h:-.5f-Lift;
            Vector3 flat=Abs(r),along=Abs(d);
            foreach(int s in new[]{1,-1})Box(at+r*(w*s)+Vector3.up*(top+low)/2,flat*.006f+along*.018f+Vector3.up*(top-low)/2,true);
            Box(at+Vector3.down*h,flat*(w+.02f)+along*.018f+Vector3.up*.009f,true);
            if(on==2)Box(at+Vector3.up*h,flat*w+along*.018f+Vector3.up*.004f,true);
            return true;
        }
        void Box(Vector3 c,Vector3 half,bool strip){
            Vector3 x=Vector3.right*half.x,y=Vector3.up*half.y,z=Vector3.forward*half.z;
            foreach(var f in new[]{new[]{x,y,z},new[]{y,z,x},new[]{z,x,y}})foreach(int s in new[]{1,-1}){
                var m=c+f[0]*s;
                Quad(m-f[1]-f[2],m+f[1]-f[2],m+f[1]+f[2],m-f[1]+f[2],f[0].normalized*s);
                if(strip)Last4();
            }
        }
        void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 n){
            int i=pos.Count;
            pos.Add(a);pos.Add(b);pos.Add(c);pos.Add(d);
            for(int k=0;k<4;k++)nor.Add(n);
            uv.Add(new Vector2(0,Strip));uv.Add(new Vector2(0,1));uv.Add(new Vector2(1,1));uv.Add(new Vector2(1,Strip));
            // Unity shows the side its corners run clockwise around.
            bool turn=Vector3.Dot(Vector3.Cross(b-a,c-a),n)<0;
            tri.Add(i);tri.Add(turn?i+2:i+1);tri.Add(turn?i+1:i+2);tri.Add(i);tri.Add(turn?i+3:i+2);tri.Add(turn?i+2:i+3);
        }
        void Last4(){for(int k=uv.Count-4;k<uv.Count;k++)uv[k]=new Vector2(uv[k].x,(uv[k].y-Strip)/(1-Strip)*Strip*.9f+.005f);}
    }

    // Action1 picks and links, Action0 cuts, like the game's own wire tool.
    [Preserve]
    public class ItemActionHmDuct:ItemAction {
        bool cut;
        static Vector3i? picked;
        static Vector3i asked;
        static float waiting; // One question at a time, so a late answer never moves the wrong pick.
        public override void ReadFrom(DynamicProperties p){base.ReadFrom(p);string t;cut=p.Values.TryGetValue("Cut",out t) && t=="true";}
        static string Kind(World w,ref Vector3i at){
            var v=w.GetBlock(at);
            if(v.isair || v.Block==null)return null;
            at=Prompt.Parent(at,v);
            string kind;
            return w.GetBlock(at).Block.Properties.Values.TryGetValue("HmClimate",out kind)?kind:null;
        }
        static bool Torn(Vector3i vent){string end="|"+HandymanMod.Key(vent);return DuctView.Any(l=>l[0]=='B' && l.EndsWith(end,StringComparison.Ordinal));}
        static void Say(EntityPlayerLocal me,string text){GameManager.ShowTooltip(me,text,false,false,0);}
        public override void ExecuteAction(ItemActionData data,bool released){
            var me=data.invData.holdingEntity as EntityPlayerLocal;
            if(!released || me==null || Time.time-data.lastUseTime<.3f)return;
            data.lastUseTime=Time.time;
            var hit=me.HitInfo;
            var at=hit==null?Vector3i.zero:hit.hit.blockPos;
            string kind=hit!=null && hit.bHitValid && hit.hit.distanceSq<36?Kind(GameManager.Instance.World,ref at):null;
            if(kind==null){
                if(picked!=null){picked=null;Say(me,"Let go.");}
                else Say(me,cut?"Aim at climate equipment to remove its links.":"Click the unit, the thermostat and each vent, in any order.");
                return;
            }
            if(cut){picked=null;XUiC_Console.Send("duct",at,"cut");return;}
            bool vent=kind==ClimateMath.Vent;
            if(picked==null || picked.Value==at){
                picked=at;
                if(vent && Torn(at)){XUiC_Console.Send("duct",at,"fix");return;}
                // The break may be further up the run. Only the server knows how the vents are chained, and it says nothing if all is well.
                if(vent && DuctView.Any(l=>l[0]=='B'))XUiC_Console.Send("duct",at,"fix");
                Say(me,(kind==ClimateMath.Thermostat?"Thermostat":vent?"Vent":"Unit")+" picked. Now click what it connects to.");
                return;
            }
            if(Time.time<waiting)return;
            waiting=Time.time+2;
            asked=at;
            XUiC_Console.Send("duct",at,"link:"+HandymanMod.Key(picked.Value));
        }
        // The server's answer.
        internal static void Answer(Dictionary<string,string> d){
            var me=GameManager.Instance.World==null?null:GameManager.Instance.World.GetPrimaryPlayer();
            string said,ok;
            bool linking=waiting>0;
            waiting=0;
            if(me==null || !d.TryGetValue("said",out said))return;
            if(d.TryGetValue("ok",out ok) && ok=="true" && picked!=null && linking)picked=asked;
            if(said!="")Say(me,said);
        }
        public override void OnHoldingUpdate(ItemActionData data){if(!cut && data.invData.holdingEntity is EntityPlayerLocal)DuctView.Holding(picked);}
        public override void StopHolding(ItemActionData data){base.StopHolding(data);if(data.invData.holdingEntity is EntityPlayerLocal)picked=null;}
        public override bool IsActionRunning(ItemActionData data){return false;}
        public override ItemActionData CreateModifierData(ItemInventoryData inv,int index){return new ItemActionData(inv,index);}
    }
}
