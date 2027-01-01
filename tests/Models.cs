using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Handyman;
using UnityEngine;

// Loads every original model through the game's own block shape and photographs it. Run with -Graphics.
public class ModelsLab : IModApi {
    static readonly string[] names={"hmIndustrialGenerator","hmGridSolar","hmGridBattery","hmSwitchboard","hmServiceMeter","hmBreakerPanel","hmTransferSwitch","hmTransmissionPole","hmBulkheadLight","hmHighBayLight","hmYardLight","hmThermostat","hmVent","hmAirConditioner","hmHeatPump","hmFurnace","hmFridge","hmFreezer","hmOutlet"};
    float next;bool ready;string dir;
    public void InitMod(Mod m){
        if(GamePrefs.GetString(EnumGamePrefs.GameName)!="HandymanAlphaLab")return;
        dir=m.Path;
        ModEvents.GameStartDone.RegisterHandler(Start);
        ModEvents.GameUpdate.RegisterHandler(Update);
    }
    // Worn machines, their factory-new twins and the smart thermostat.
    static readonly string[] all=names.Concat(names.Select(n=>n+"New")).Concat(new[]{"hmSmartThermostat"}).ToArray();
    static string tag="";
    static string Worn(string id){return id.EndsWith("New",StringComparison.Ordinal)?id.Substring(0,id.Length-3):id;}
    static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);Debug.Log("[lab] ok "+msg);}
    void Start(ref ModEvents.SGameStartDoneData d){next=Time.realtimeSinceStartup+2;ready=true;}
    static Transform Prefab(string name){return ((BlockShapeModelEntity)Block.GetBlockValue(name).Block.shape).getPrefab();}
    void Update(ref ModEvents.SGameUpdateData d){
        if(!ready || Time.realtimeSinceStartup<next)return;
        ready=false;
        try{
            if(!thrown)Pooled();
            if(!thrown)foreach(var n in all){
                var p=Prefab(n);
                Check(p.name.StartsWith("hm:") && p.GetComponent<BoxCollider>()!=null && p.CompareTag("T_Block"),n+" collider "+p.GetComponent<BoxCollider>().center+" size "+p.GetComponent<BoxCollider>().size);
                Check(p.GetComponentsInChildren<MeshRenderer>(true).Length==0,n+" stays light on a server");
            }
            if(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null){
                var flags=BindingFlags.NonPublic|BindingFlags.Static;
                typeof(GridModels).GetField("ForceVisuals",flags).SetValue(null,true);
                QualitySettings.globalTextureMipmapLimit=0;
                if(!thrown){((System.Collections.IDictionary)typeof(GridModels).GetField("cache",flags).GetValue(null)).Clear();Throw();thrown=true;ready=true;next=Time.realtimeSinceStartup+1;return;}
                Kept();
                Photos();
            }
            Debug.Log("[lab] PASS");
        }catch(Exception e){Debug.Log("[lab] FAIL "+e);}
        Application.Quit();
    }
    // A placed block does not ask its shape for a model. It takes whatever the game's pool holds under the model's name.
    static void Pooled(){
        var any=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
        var pool=(System.Collections.IDictionary)typeof(GameObjectPool).GetField("pool",any).GetValue(GameObjectPool.Instance);
        var wrong=new List<string>();
        foreach(var n in all){
            string key=((BlockShapeModelEntity)Block.GetBlockValue(n).Block.shape).modelName;
            var item=pool[key];
            var got=(GameObject)item.GetType().GetField("prefab",any).GetValue(item);
            bool want=n.EndsWith("New",StringComparison.Ordinal),has=got.name.EndsWith("_new",StringComparison.Ordinal);
            Debug.Log("[lab] placing "+n+" takes "+key+" and gets "+got.name);
            if(want!=has || got!=Prefab(n).gameObject)wrong.Add(n);
        }
        Check(wrong.Count==0,"every placed machine has its own finish"+(wrong.Count==0?"":", but not "+String.Join(", ",wrong.ToArray())));
    }
    // The game's pool destroys discarded models, and used to take the materials every other machine shares.
    static bool thrown;
    static Material[] shared;
    static void Throw(){
        shared=all.SelectMany(n=>Prefab(n).GetComponentsInChildren<Renderer>(true)).SelectMany(r=>r.sharedMaterials).Where(m=>m!=null).Distinct().ToArray();
        Check(shared.Length>40,"machines share "+shared.Length+" materials");
        var end=typeof(GameObjectPool).GetMethod("DestroyObject",BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance);
        foreach(var n in all)end.Invoke(GameObjectPool.Instance,new object[]{UnityEngine.Object.Instantiate(Prefab(n)).gameObject});
        // Proof that the pool really does this: a material of nobody's in particular must go.
        var box=GameObject.CreatePrimitive(PrimitiveType.Cube);
        lost=new Material(box.GetComponent<Renderer>().sharedMaterial){name="lost"};box.GetComponent<Renderer>().sharedMaterial=lost;
        end.Invoke(GameObjectPool.Instance,new object[]{box});
    }
    static Material lost;
    static void Kept(){
        Check(lost==null,"the game destroys materials with a discarded model");
        Check(shared.All(m=>m!=null),"a discarded machine leaves the shared materials alone");
        Check(all.All(n=>Prefab(n).GetComponentsInChildren<Renderer>(true).All(r=>r.sharedMaterials.Length>0 && r.sharedMaterials.All(m=>m!=null))),"the next machine placed keeps its look");
    }
    void Photos(){
        // A dedicated server runs at the lowest quality level, which discards the top texture mips.
        Debug.Log("[lab] mip limit "+QualitySettings.globalTextureMipmapLimit);
        QualitySettings.globalTextureMipmapLimit=0;QualitySettings.anisotropicFiltering=AnisotropicFiltering.ForceEnable;
        QualitySettings.shadowResolution=ShadowResolution.VeryHigh;QualitySettings.shadowDistance=30;
        foreach(var n in new[]{"Electrical/lightWallPrefab","Electrical/lightCeiling2PlayerPrefab","Lighting/lightStreetLamp01Prefab"}){
            var stock=DataLoader.LoadAsset<GameObject>("@:Entities/"+n+".prefab");
            if(stock!=null)foreach(var l in stock.GetComponentsInChildren<Light>(true)){
                var lod=l.GetComponent<LightLOD>();
                Debug.Log("[lab] stock light "+n+"/"+l.name+" "+l.type+" range "+l.range+" intensity "+l.intensity+" angle "+l.spotAngle+" colour "+l.color+(lod==null?"":" maxDistance "+lod.MaxDistance+" scale "+lod.DistanceScale+" master "+lod.lightIntensityMaster));
            }
        }
        var sun=new GameObject("sun").AddComponent<Light>();
        sun.type=LightType.Directional;sun.intensity=1.25f;sun.color=new Color(1,.95f,.86f);sun.shadows=LightShadows.Soft;sun.transform.rotation=Quaternion.Euler(42,212,0);sun.cullingMask=1<<31;
        RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;RenderSettings.ambientLight=new Color(.34f,.37f,.42f);
        // A soft sky so metal has something to reflect, as it does in the game.
        var sky=new Cubemap(32,TextureFormat.RGBA32,true);
        for(int f=0;f<6;f++)for(int j=0;j<32;j++)for(int i=0;i<32;i++){
            float up=f==2?1:f==3?-1:(15.5f-j)/16f;
            sky.SetPixel((CubemapFace)f,i,j,up>0?Color.Lerp(new Color(.80f,.82f,.84f),new Color(.36f,.48f,.64f),up):Color.Lerp(new Color(.46f,.43f,.38f),new Color(.20f,.18f,.15f),-up));
        }
        sky.Apply(true);
        RenderSettings.defaultReflectionMode=UnityEngine.Rendering.DefaultReflectionMode.Custom;RenderSettings.customReflection=sky;
        float x=0;
        Ducts(ref x);
        foreach(var id in all){
            string n=Worn(id);tag=n==id?"":"_new";
            var clock=System.Diagnostics.Stopwatch.StartNew();
            var p=Prefab(id);
            var go=UnityEngine.Object.Instantiate(p);
            Debug.Log("[lab] "+id+" built in "+clock.ElapsedMilliseconds+" ms, "+go.GetComponentsInChildren<MeshFilter>(true).Sum(f=>f.sharedMesh==null?0:f.sharedMesh.vertexCount)+" vertices, "+go.GetComponentsInChildren<MeshRenderer>(true).Length+" draws");
            go.position=new Vector3(x+=60,900,0);
            var active=go.Find("Activated");
            if(active!=null)active.gameObject.SetActive(true);
            foreach(var r in go.GetComponentsInChildren<ParticleSystem>(true)){Debug.Log("[lab] "+n+" particles "+r.name+" at "+go.InverseTransformPoint(r.transform.position));r.gameObject.SetActive(false);}
            var motion=go.GetComponent<GridMotion>();
            if(motion!=null)Pose(motion,n,x);
            if(n=="hmFurnace"){var fire=go.GetComponentsInChildren<MeshRenderer>(true).First(r=>r.sharedMaterial.name=="hmFlame");Debug.Log("[lab] flames use "+fire.sharedMaterial.shader.name);}
            foreach(var l in go.GetComponentsInChildren<LightLOD>(true)){
                foreach(var t in l.RefIlluminatedMaterials)t.GetComponent<Renderer>().material.SetColor("_EmissionColor",l.GetComponent<Light>().color*1.3f);
                l.enabled=false;l.GetComponent<Light>().enabled=true;l.GetComponent<Light>().cullingMask=1<<31;
            }
            foreach(var t in go.GetComponentsInChildren<Transform>(true))t.gameObject.layer=31;
            var b=go.GetComponentsInChildren<MeshRenderer>().Select(r=>r.bounds).Aggregate((a,c)=>{a.Encapsulate(c);return a;});
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.localScale=new Vector3(14,.1f,14);floor.transform.position=new Vector3(x,b.min.y-.06f,0);floor.layer=31;
            floor.GetComponent<Renderer>().material=new Material(Shader.Find("Standard")){color=new Color(.33f,.30f,.26f)};
            floor.GetComponent<Renderer>().material.SetFloat("_Glossiness",.05f);
            if(n=="hmHighBayLight")floor.SetActive(false);
            if(n=="hmIndustrialGenerator" || n=="hmGridBattery"){
                var old=UnityEngine.Object.Instantiate(Prefab(n=="hmGridBattery"?"batterybank":"generatorbank"));
                old.position=go.position+(n=="hmGridBattery"?new Vector3(1.1f,0,.5f):new Vector3(-.2f,0,1.5f));old.rotation=Quaternion.Euler(0,n=="hmGridBattery"?-60:180,0);
                foreach(var t in old.GetComponentsInChildren<Transform>(true))t.gameObject.layer=31;
                foreach(var g in old.GetComponentsInChildren<LODGroup>())g.ForceLOD(0);
            }
            if(n=="hmSwitchboard" || n=="hmIndustrialGenerator" || n=="hmGridBattery")Shot(new Bounds(b.center+new Vector3(b.extents.x*-.25f,b.extents.y*.35f,b.extents.z),Vector3.one*.62f),n+"_close",new Vector3(-.45f,.22f,1));
            if(n=="hmSwitchboard")Shot(new Bounds(new Vector3(x,900+.05f,.4f),Vector3.one*.40f),n+"_bus",new Vector3(-.25f,.12f,1));
            if(n=="hmAirConditioner")Shot(new Bounds(new Vector3(x+.43f*-1,900-.1f,.2f),Vector3.one*.42f),n+"_side",new Vector3(-1,.25f,.75f));
            if(n=="hmSwitchboard")Shot(new Bounds(new Vector3(x,900+.78f,.42f),Vector3.one*.40f),n+"_dials",new Vector3(-.25f,.08f,1));
            if(n=="hmIndustrialGenerator")Shot(new Bounds(new Vector3(x-1.09f,900+.80f,.4f),Vector3.one*.24f),n+"_dials",new Vector3(-.25f,.08f,1));
            if(n=="hmTransferSwitch")Shot(new Bounds(new Vector3(x,900.0f,-.3f),Vector3.one*.40f),n+"_close",new Vector3(-.55f,.22f,1));
            if(n=="hmSmartThermostat")Shot(new Bounds(new Vector3(x,900,-.42f),Vector3.one*.17f),n+"_close",new Vector3(-.3f,.15f,1));
            if(n=="hmBreakerPanel")Shot(new Bounds(new Vector3(x,900.02f,-.35f),Vector3.one*.36f),n+"_close",new Vector3(-.5f,.25f,1));
            if(n=="hmTransmissionPole")Shot(new Bounds(new Vector3(x,900+5.9f,0),Vector3.one*1.5f),n+"_close",new Vector3(-.6f,.15f,1));
            if(n=="hmServiceMeter")Shot(new Bounds(new Vector3(x,900.05f,-.35f),Vector3.one*.17f),n+"_dials",new Vector3(-.3f,.18f,1));
            // Household units at arm's length, where paint, screws and bare metal have to hold up.
            if(n=="hmAirConditioner"){Shot(new Bounds(b.center+new Vector3(-b.extents.x*.55f,b.extents.y*.35f,b.extents.z*.6f),Vector3.one*.34f),n+"_close",new Vector3(-.75f,.45f,1));Shot(new Bounds(b.center+new Vector3(0,b.extents.y*.8f,0),Vector3.one*.42f),n+"_top",new Vector3(-.3f,1.1f,.8f));}
            if(n=="hmFridge"){Shot(new Bounds(new Vector3(x-.238f,901.06f,.39f),Vector3.one*.26f),n+"_close",new Vector3(-.35f,.15f,1));Shot(b,n+"_back",new Vector3(-.6f,.3f,-1));}
            if(n=="hmFreezer")Shot(new Bounds(new Vector3(x-.2f,899.95f,.32f),Vector3.one*.36f),n+"_close",new Vector3(-.4f,.3f,1));
            if(n=="hmHeatPump")Shot(new Bounds(b.center+new Vector3(0,b.extents.y*.45f,b.extents.z),Vector3.one*.46f),n+"_close",new Vector3(-.45f,.15f,1));
            if(n=="hmFurnace"){Shot(new Bounds(b.center+new Vector3(0,-b.extents.y*.3f,b.extents.z),Vector3.one*.34f),n+"_close",new Vector3(-.4f,.2f,1));Shot(new Bounds(b.center+new Vector3(0,b.extents.y*.55f,b.extents.z*.6f),Vector3.one*.42f),n+"_top",new Vector3(.6f,.35f,1));}
            Shot(b,n,n=="hmHighBayLight"?new Vector3(.7f,-.55f,1):new Vector3(-.62f,.48f,1));
        }
    }
    // Every kind of turn along both axes, a trunk with branches under a ceiling, and a vent with its duct behind it.
    void Ducts(ref float x){
        tag="";
        for(int turn=0;turn<2;turn++){
            int o=(int)(x+=60);
            Func<int,int,int,string> c=(a,y,z)=>turn==0?(o+a)+","+(900+y)+","+z:(o+z)+","+(900+y)+","+-a;
            Net(null,"D"+c(0,0,0)+";"+c(0,2,0)+";"+c(3,2,0)+";"+c(3,1,0)+";"+c(3,1,2)+";"+c(3,3,2)+";"+c(1,3,2)+";"+c(1,3,0)+"|"+c(1,3,-1));
            Shot(Around(),"duct_turns"+turn,new Vector3(-.7f,.35f,-1));
            Shot(new Bounds(DuctMesh.Mid(DuctRoute.Read(c(3,2,0))[0])+Vector3.down*.4f,Vector3.one*.8f),"duct_elbow"+turn,new Vector3(-.6f,.5f,-1));
        }
        int n=(int)(x+=60);
        Func<int,int,string> k=(a,z)=>(n+a)+",902,"+z;
        string start=n+",900,0;"+n+",902,0;";
        Net(q=>1,"D"+start+k(9,0)+";"+k(9,2)+"|"+k(9,3),"D"+start+k(3,0)+";"+k(3,3)+"|"+k(3,4),"D"+start+k(6,0)+";"+k(6,-3)+"|"+k(6,-4),"D"+k(3,3)+";"+k(0,3)+"|"+k(-1,3));
        Shot(Around(),"duct_network",new Vector3(-.5f,.5f,-1));
        Shot(new Bounds(DuctMesh.Mid(DuctRoute.Read(k(3,0))[0]),Vector3.one*1.1f),"duct_branch",new Vector3(-.5f,-.35f,-1));
        x+=60;
        var vent=UnityEngine.Object.Instantiate(Prefab("hmVent"));vent.position=new Vector3((int)x+.5f,900.5f,.5f);
        foreach(var t in vent.GetComponentsInChildren<Transform>(true))t.gameObject.layer=31;
        var b=vent.GetComponentsInChildren<MeshRenderer>().Select(r=>r.bounds).Aggregate((p,q)=>{p.Encapsulate(q);return p;});
        // The wall is on the far side of its cell and the grille faces the other way.
        string far=(int)x+",";
        Net(null,"D"+far+"898,-1;"+far+"900,-1|"+far+"900,0");
        float depth=Around().max.z;
        Debug.Log("[lab] duct reaches "+depth.ToString("0.000")+" m into the vent");
        Check(depth>.004f && depth<.06f,"the duct ends inside the vent's backing");
        Shot(new Bounds(b.center,Vector3.one*.5f),"duct_vent",new Vector3(-.35f,.12f,1));
        Shot(new Bounds(b.center+new Vector3(0,-.4f,-.5f),Vector3.one),"duct_behind",new Vector3(-1,.3f,-.7f));
    }
    readonly List<MeshRenderer> ducts=new List<MeshRenderer>();
    Bounds Around(){return ducts.Select(r=>r.bounds).Aggregate((a,c)=>{a.Encapsulate(c);return a;});}
    void Net(Func<Cell,int> holds,params string[] lines){
        ducts.Clear();
        var plan=DuctNet.Plan(lines.Select(l=>{int cut=l.IndexOf('|');return new DuctNet.Line{Key=l,Cells=DuctRoute.Cells(DuctRoute.Read(l.Substring(1,cut-1))),Vent=DuctRoute.Read(l.Substring(cut+1))[0]};}));
        foreach(var part in plan.Values.SelectMany(p=>p)){
            var made=DuctMesh.Make(part,holds);
            var go=new GameObject("duct"){layer=31};go.transform.position=made.At;
            go.AddComponent<MeshFilter>().sharedMesh=made.Mesh;
            var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=GridModels.Duct();ducts.Add(r);
        }
    }
    // Give the instruments a plausible reading and let every movement settle.
    static void Pose(GridMotion m,string n,float x){
        var f=BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;var type=typeof(GridMotion);
        type.GetField("Lab",f).SetValue(null,true);
        var at=new Vector3i(1,1,(int)x);
        var latest=(System.Collections.Generic.Dictionary<Vector3i,GridReading>)type.GetField("Latest",f).GetValue(null);
        latest[at]=new GridReading{A=n=="hmFridge"?.57f:n=="hmFreezer"?.2f:.62f,B=.74f,C=.45f,Watts=900,Kwh=347.2f,Lamps=n=="hmFridge" || n=="hmFreezer"?3:n=="hmOutlet"?1:n=="hmSwitchboard"?1|2|8|64|128|256|2048|1<<19|1<<21:n=="hmBreakerPanel"?0x1F7|3<<9|1<<19:n=="hmTransferSwitch"?1|2:n=="hmGridBattery"?15:n=="hmServiceMeter"?1:1|2|4};
        type.GetField("At",f).SetValue(m,at);type.GetField("Placed",f).SetValue(m,true);
        var step=type.GetMethod("Step",f);
        for(int i=0;i<200;i++)step.Invoke(m,new object[]{.02f});
    }
    void Shot(Bounds b,string name,Vector3 way){
        var cam=new GameObject("cam").AddComponent<Camera>();
        cam.cullingMask=1<<31;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.44f,.49f,.54f);cam.fieldOfView=28;cam.nearClipPlane=.02f;cam.allowHDR=false;
        cam.transform.position=b.center+way.normalized*b.extents.magnitude*4.3f;
        cam.transform.LookAt(b.center);
        var rt=new RenderTexture(1000,780,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=4};
        cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;
        var tex=new Texture2D(1000,780,TextureFormat.RGB24,false);
        tex.ReadPixels(new Rect(0,0,1000,780),0,0);tex.Apply();
        File.WriteAllBytes(Path.Combine(dir,name+tag+".png"),ImageConversion.EncodeToPNG(tex));
        cam.gameObject.SetActive(false);
    }
}
