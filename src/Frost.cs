using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Handyman {
    // Client side. Frosts grass, shrubs and trees in the forest as the ground turns white.
    // Each plant texture gets a copy on the graphics card with frost painted over it. Transparency stays as it was.
    static class Frost {
        const int Grass=MeshDescription.MESH_GRASS;
        sealed class Coat {internal Material On;internal string Slot;internal Texture Stock;internal RenderTexture Painted;internal Color Tint;internal bool Tinted;internal float Low,High;}
        static List<Coat> coats;
        static Coat grass;
        static Material brush;
        static float glow;
        static float shown;
        static bool off;
        // Oaks grow in the desert too. Each one standing in the forest wears a twin of its material instead.
        // Twins are never destroyed, because the game reuses tree objects anywhere. Without frost they look like the original.
        static readonly Dictionary<Material,Material> twins=new Dictionary<Material,Material>();
        static readonly Dictionary<Material,Material> parents=new Dictionary<Material,Material>();
        internal static bool Made(Material m){return parents.ContainsKey(m);} // Frosted copies are shared by every such tree.
        static readonly HashSet<int> mixed=new HashSet<int>();
        static readonly Dictionary<int,Vector3i> dressed=new Dictionary<int,Vector3i>();
        internal static int Plants {get{return coats==null?0:coats.Count;}}
        internal static float Shown {get{return shown;}}

        // Called about once a second with how white the ground is.
        internal static void Set(float cover){
            if(off)return;
            try{
                float want=Mathf.Round(Mathf.SmoothStep(0,1,cover)*12)/12;
                if(want<=0 && shown<=0)return;
                if(coats==null && !Prepare())return;
                if(want!=shown || coats.Any(c=>!c.Painted.IsCreated()) || !grass.Painted.IsCreated()){
                    foreach(var c in coats)Paint(c,want);
                    Paint(grass,want);
                    shown=want;
                }
                Meadows(want>0);
                Woods();
                if(want<=0)Drop();
            }catch(Exception e){off=true;Debug.LogWarning("[Handyman] Plants stay green in the snow. "+e);try{Drop();}catch(Exception){}}
        }
        internal static void Reset(){
            try{if(coats!=null){Meadows(false);Drop();}}catch(Exception){}
            shown=0;off=false;
        }
        static bool Prepare(){
            var world=GameManager.Instance.World;
            var shader=Shader.Find("Hidden/Internal-Colored");
            if(world==null || world.Biomes==null || shader==null || SystemInfo.graphicsMemorySize<3000){off=true;return false;}
            brush=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
            brush.SetInt("_Cull",0);brush.SetInt("_ZWrite",0);brush.SetInt("_ZTest",(int)UnityEngine.Rendering.CompareFunction.Always);
            Func<string,HashSet<int>> grows=n=>{
                var s=new HashSet<int>();
                var parts=new Queue<BiomeDefinition>();parts.Enqueue(world.Biomes.GetBiome(n));
                while(parts.Count>0){
                    var b=parts.Dequeue();
                    if(b==null)continue;
                    foreach(var d in b.m_DecoBlocks.Concat(b.m_DistantDecoBlocks))foreach(var v in d.blockValues)s.Add(v.type);
                    foreach(var part in b.subbiomes)parts.Enqueue(part);
                }
                return s;
            };
            // Plants that also grow in dry lands keep their look, because every one of them shares the same material.
            var here=grows("pine_forest");
            var both=new HashSet<int>();
            foreach(var dry in new[]{"desert","burnt_forest","wasteland"}){var there=grows(dry);both.UnionWith(here.Intersect(there));here.ExceptWith(there);}
            mixed.Clear();dressed.Clear();
            coats=new List<Coat>();
            var done=new HashSet<Material>();
            foreach(int type in here.Concat(both)){
                var shape=Block.list[type]==null?null:Block.list[type].shape as BlockShapeModelEntity;
                var prefab=shape==null?null:shape.getPrefab();
                if(prefab==null)continue;
                foreach(var r in prefab.GetComponentsInChildren<Renderer>(true))foreach(var own in r.sharedMaterials){
                    var m=own;
                    if(m==null || both.Contains(type) && m.shader.name!="Game/SpeedTree8")continue;
                    if(both.Contains(type)){
                        mixed.Add(type);
                        if(done.Contains(own))continue; // Already frosted as a forest tree.
                        Material twin;
                        if(!twins.TryGetValue(own,out twin) || twin==null){twins[own]=twin=new Material(own){name=own.name};parents[twin]=own;}
                        m=twin;
                    }
                    if(!done.Add(m))continue;
                    string slot=m.shader.name=="Game/SpeedTree8"?"_MainTex":m.shader.name=="Game/EntityTintMaskSSS"?"_Albedo":null;
                    if(slot==null || m.GetTexture(slot)==null)continue;
                    var c=new Coat{On=m,Slot=slot,Stock=m.GetTexture(slot),Low=.04f,High=slot=="_MainTex"?.42f:.36f,Tinted=slot=="_Albedo" && m.HasProperty("_TintColor")};
                    if(c.Tinted)c.Tint=m.GetColor("_TintColor");
                    c.Painted=coats.Where(o=>o.Stock==c.Stock).Select(o=>o.Painted).FirstOrDefault()??Canvas(c.Stock,1024);
                    coats.Add(c);
                    m.SetTexture(slot,c.Painted);
                }
            }
            var turf=MeshDescription.meshes[Grass].material;
            grass=new Coat{On=new Material(turf){name="hmFrostGrass"},Slot="_Albedo",Stock=turf.GetTexture("_Albedo"),Low=.02f,High=.20f};
            glow=turf.HasProperty("_Translucency")?turf.GetFloat("_Translucency"):0;
            grass.Painted=Canvas(grass.Stock,2048);
            grass.On.SetTexture("_Albedo",grass.Painted);
            shown=-1;
            Debug.Log("[Handyman] Winter plants ready, "+coats.Count+" materials");
            return true;
        }
        static RenderTexture Canvas(Texture like,int most){
            int w=Math.Min(most,like.width),h=Math.Min(most,like.height);
            var t=new RenderTexture(w,h,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){useMipMap=true,autoGenerateMips=false,filterMode=FilterMode.Trilinear,wrapMode=like.wrapMode,anisoLevel=Math.Max(2,like.anisoLevel),name="hmFrost"};
            t.Create();
            return t;
        }
        static void Paint(Coat c,float amount){
            if(c.Tinted)c.On.SetColor("_TintColor",Color.Lerp(c.Tint,new Color(.40f,.44f,.44f,c.Tint.a),amount*.6f));
            // Light shines through grass so strongly that pale blades would glow.
            if(c==grass && c.On.HasProperty("_Translucency"))c.On.SetFloat("_Translucency",Mathf.Lerp(glow,glow*.3f,amount));
            var before=RenderTexture.active;
            Graphics.Blit(c.Stock,c.Painted);
            RenderTexture.active=c.Painted;
            GL.PushMatrix();GL.LoadOrtho();
            // Take some green out, then lay white over it in clumps. Both leave the alpha channel alone.
            Pass(UnityEngine.Rendering.BlendMode.Zero,UnityEngine.Rendering.BlendMode.SrcColor);
            GL.Begin(GL.QUADS);GL.Color(new Color(1,1-.28f*amount,1,1));
            GL.Vertex3(0,0,0);GL.Vertex3(0,1,0);GL.Vertex3(1,1,0);GL.Vertex3(1,0,0);GL.End();
            Pass(UnityEngine.Rendering.BlendMode.One,UnityEngine.Rendering.BlendMode.OneMinusSrcColor);
            const int n=72;
            GL.Begin(GL.QUADS);
            for(int i=0;i<n;i++)for(int j=0;j<n;j++){
                Dab(i,j,n,c,amount);Dab(i,j+1,n,c,amount);Dab(i+1,j+1,n,c,amount);Dab(i+1,j,n,c,amount);
            }
            GL.End();GL.PopMatrix();
            RenderTexture.active=before;
            c.Painted.GenerateMips();
        }
        static void Pass(UnityEngine.Rendering.BlendMode from,UnityEngine.Rendering.BlendMode to){
            brush.SetInt("_SrcBlend",(int)from);brush.SetInt("_DstBlend",(int)to);brush.SetPass(0);
        }
        static void Dab(int i,int j,int n,Coat c,float amount){
            uint h=(uint)(i%n*374761393+j%n*668265263);h=(h^(h>>13))*1274126177;h^=h>>16;
            float w=Mathf.Clamp01(amount*Mathf.Lerp(c.Low,c.High,(h&1023)/1023f));
            GL.Color(new Color(w*.94f,w*.97f,w,0));GL.Vertex3(i/(float)n,j/(float)n,0);
        }
        // Grass is one mesh for each map section, so forest sections get the frosted copy and the rest keep theirs.
        static void Meadows(bool white){
            var world=GameManager.Instance==null?null:GameManager.Instance.World;
            if(world==null || world.m_ChunkManager==null || grass==null)return;
            var turf=MeshDescription.meshes[Grass].material;
            // Sections waiting to be used again must not hold on to a copy that is about to go.
            var sections=white?(IEnumerable<ChunkGameObject>)world.m_ChunkManager.GetUsedChunkGameObjects():world.m_ChunkManager.GetUsedChunkGameObjects().Concat(world.m_ChunkManager.GetFreeChunkGameObjects());
            foreach(var g in sections){
                if(g==null || g.layers==null || white && g.chunk==null)continue;
                bool forest=false;int known=0; // Look the biome up only for sections that have grass.
                foreach(var layer in g.layers){
                    var all=layer==null || layer.m_MeshRenderer==null || layer.m_MeshRenderer.Length<=Grass?null:layer.m_MeshRenderer[Grass];
                    if(all==null)continue;
                    var now=all.sharedMaterial;
                    if(now!=turf && now!=grass.On)continue;
                    if(white && known==0){
                        known=1;
                        var b=world.GetBiome(g.chunk.X*16+8,g.chunk.Z*16+8);
                        forest=b!=null && b.m_sBiomeName=="pine_forest";
                    }
                    var want=white && forest?grass.On:turf;
                    if(now!=want)all.sharedMaterial=want;
                }
            }
        }
        static void Woods(){
            var world=GameManager.Instance.World;var all=DecoManager.Instance;
            if(all==null || mixed.Count==0)return;
            foreach(var part in all.visibleDecoChunks){
                if(part==null || part.decosPerSmallChunks==null)continue;
                foreach(var list in part.decosPerSmallChunks.Values)foreach(var tree in list){
                    if(tree==null || tree.go==null || !mixed.Contains(tree.bv.type))continue;
                    Vector3i was;int id=tree.go.GetInstanceID();
                    if(dressed.TryGetValue(id,out was) && was==tree.pos)continue;
                    dressed[id]=tree.pos;
                    var b=world.GetBiome(tree.pos.x,tree.pos.z);
                    bool forest=b!=null && b.m_sBiomeName=="pine_forest";
                    foreach(var r in tree.go.GetComponentsInChildren<Renderer>(true)){
                        var mats=r.sharedMaterials;bool changed=false;
                        for(int i=0;i<mats.Length;i++){
                            Material other;
                            if(mats[i]!=null && (forest?twins:parents).TryGetValue(mats[i],out other) && other!=null){mats[i]=other;changed=true;}
                        }
                        if(changed)r.sharedMaterials=mats;
                    }
                }
            }
        }
        static void Drop(){
            dressed.Clear();
            if(coats!=null)foreach(var c in coats){
                if(c.On!=null){c.On.SetTexture(c.Slot,c.Stock);if(c.Tinted)c.On.SetColor("_TintColor",c.Tint);}
                if(c.Painted!=null){c.Painted.Release();UnityEngine.Object.Destroy(c.Painted);}
            }
            if(grass!=null){grass.Painted.Release();UnityEngine.Object.Destroy(grass.Painted);UnityEngine.Object.Destroy(grass.On);}
            if(brush!=null)UnityEngine.Object.Destroy(brush);
            coats=null;grass=null;brush=null;shown=0;
        }
    }
}
