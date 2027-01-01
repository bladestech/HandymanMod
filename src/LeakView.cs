using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Handyman {
    // Frames every opening a room loses air through, in red and through walls, while the Duct Tool is in hand.
    // The idea is EZdebug's, from EZvac.
    static class LeakView {
        const float Edge=.05f,Gap=.04f;
        static Material paint;
        // "Lx,y,z/face": the room's cell and the side the air leaves by, numbered as in Rooms.Steps.
        internal static string Write(Vector3i cell,int face){return "L"+HandymanMod.Key(cell)+"/"+face;}
        internal static bool Read(string line,out Vector3i cell,out int face){
            cell=Vector3i.zero;face=-1;
            int cut=line.IndexOf('/');
            if(cut<2 || !Int32.TryParse(line.Substring(cut+1),out face) || face<0 || face>5)return false;
            var at=DuctRoute.Read(line.Substring(1,cut-1));
            if(at.Count!=1)return false;
            cell=new Vector3i(at[0].X,at[0].Y,at[0].Z);
            return true;
        }
        internal static Material Paint(){
            if(paint!=null)return paint;
            var shader=Shader.Find("Hidden/Internal-Colored");
            paint=new Material(shader??GridModels.Thread().shader){name="hmLeak",renderQueue=4000};
            if(shader!=null){
                paint.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);paint.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);
                paint.SetInt("_Cull",0);paint.SetInt("_ZWrite",0);paint.SetInt("_ZTest",(int)CompareFunction.Always);
            }
            return paint;
        }
        internal static void Pulse(float time){Paint().color=new Color(1,1,1,.72f+.28f*Mathf.Sin(time*4));}
        // One mesh for all of them, in world coordinates. Null without any.
        internal static Mesh Make(IEnumerable<string> lines){
            var v=new List<Vector3>();var c=new List<Color>();var t=new List<int>();
            Color fill=new Color(1,.16f,.08f,.26f),edge=new Color(1,.27f,.14f,.95f);
            foreach(var l in lines){
                Vector3i cell;int face;
                if(!Read(l,out cell,out face))continue;
                Vector3 way=Rooms.Steps[face].ToVector3(),side=face<2?Vector3.right:Vector3.Cross(Vector3.up,way),up=face<2?Vector3.forward:Vector3.up;
                var mid=new Vector3(cell.x+.5f,cell.y+.5f,cell.z+.5f)+way*.5f;
                Action<float,float,float,float,Color> quad=(x0,y0,x1,y1,tint)=>{
                    int n=v.Count;
                    v.Add(mid+side*x0+up*y0);v.Add(mid+side*x1+up*y0);v.Add(mid+side*x1+up*y1);v.Add(mid+side*x0+up*y1);
                    for(int i=0;i<4;i++)c.Add(tint);
                    t.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});
                };
                float o=.5f-Gap,e=o-Edge;
                quad(-e,-e,e,e,fill);
                quad(-o,-o,o,-e,edge);quad(-o,e,o,o,edge);quad(-o,-e,-e,e,edge);quad(e,-e,o,e,edge);
            }
            if(v.Count==0)return null;
            var m=new Mesh{name="hmLeaks"};
            if(v.Count>65000)m.indexFormat=IndexFormat.UInt32;
            m.SetVertices(v);m.SetColors(c);m.SetTriangles(t,0);m.RecalculateBounds();
            return m;
        }
    }
}
