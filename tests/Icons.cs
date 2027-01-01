using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Handyman;
using UnityEngine;

// Photographs every item for its inventory icon. Run with -Graphics, then art/icons.py.
public class IconsLab:IModApi {
    static readonly string[] blocks={"hmIndustrialGenerator","hmGridSolar","hmGridBattery","hmSwitchboard","hmServiceMeter","hmBreakerPanel","hmTransferSwitch","hmTransmissionPole","hmBulkheadLight","hmHighBayLight","hmYardLight","hmThermostat","hmVent","hmAirConditioner","hmHeatPump","hmFurnace","hmFridge","hmFreezer","hmOutlet"};
    const BindingFlags Any=BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
    float next;bool ready;string dir;
    public void InitMod(Mod m){
        if(GamePrefs.GetString(EnumGamePrefs.GameName)!="HandymanAlphaLab")return;
        dir=m.Path;
        ModEvents.GameStartDone.RegisterHandler(Start);
        ModEvents.GameUpdate.RegisterHandler(Update);
    }
    void Start(ref ModEvents.SGameStartDoneData d){next=Time.realtimeSinceStartup+2;ready=true;}
    void Update(ref ModEvents.SGameUpdateData d){
        if(!ready || Time.realtimeSinceStartup<next)return;
        ready=false;
        try{
            typeof(GridModels).GetField("ForceVisuals",Any).SetValue(null,true);
            ((System.Collections.IDictionary)typeof(GridModels).GetField("cache",Any).GetValue(null)).Clear();
            QualitySettings.globalTextureMipmapLimit=0;QualitySettings.anisotropicFiltering=AnisotropicFiltering.ForceEnable;QualitySettings.shadowDistance=40;QualitySettings.shadowResolution=ShadowResolution.VeryHigh;
            Lights();
            float x=0;
            foreach(var n in blocks.Concat(blocks.Select(b=>b+"New")).Concat(new[]{"hmSmartThermostat"}))Shot(((BlockShapeModelEntity)Block.GetBlockValue(n).Block.shape).getPrefab(),n,x+=60);
            // Items have no model in the world, so theirs load from the build folder.
            typeof(GridModels).GetField("Folder",Any).SetValue(null,File.ReadAllText(Path.Combine(dir,"icons.txt")).Trim());
            var get=typeof(GridModels).GetMethod("Get",Any);
            var props=Block.GetBlockValue("hmServiceMeter").Block.Properties;
            foreach(var i in new[]{new[]{"GC1","hmGridCell"},new[]{"LT1","hmLineTool"},new[]{"DT1","hmDuctTool"}})Shot((Transform)get.Invoke(null,new object[]{i[0],props}),i[1],x+=60);
            if(File.Exists(Path.Combine(File.ReadAllText(Path.Combine(dir,"icons.txt")).Trim(),"LG1.glb")))Logo(n=>(Transform)get.Invoke(null,new object[]{n,props}),x+60);
            int shown=0;
            foreach(var i in ItemClass.list){
                if(i==null || !i.GetItemName().StartsWith("hm",StringComparison.Ordinal))continue;
                if((i.CreativeMode!=EnumCreativeMode.All && i.CreativeMode!=EnumCreativeMode.Player) || i.GetLocalizedItemName()==i.GetItemName())throw new Exception(i.GetItemName()+" is hidden or unnamed in the creative menu: "+i.CreativeMode+", "+i.GetLocalizedItemName());
                shown++;
            }
            if(shown!=42)throw new Exception("Expected 42 things in the creative menu, found "+shown);
            Debug.Log("[lab] ok "+shown+" things in the creative menu");
            Debug.Log("[lab] PASS");
        }catch(Exception e){Debug.Log("[lab] FAIL "+e);}
        Application.Quit();
    }
    static void Lights(){
        foreach(var l in new[]{new{a=new Vector3(48,205,0),i=1.0f,c=new Color(1,.97f,.90f)},new{a=new Vector3(20,150,0),i=.32f,c=new Color(.80f,.88f,1)},new{a=new Vector3(-15,20,0),i=.2f,c=Color.white}}){
            var s=new GameObject("light").AddComponent<Light>();
            s.type=LightType.Directional;s.intensity=l.i;s.color=l.c;s.cullingMask=1<<31;s.transform.rotation=Quaternion.Euler(l.a);
            if(l.i>.9f)s.shadows=LightShadows.Soft;
        }
        RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;RenderSettings.ambientLight=new Color(.38f,.40f,.43f);
        var sky=new Cubemap(16,TextureFormat.RGBA32,true);
        for(int f=0;f<6;f++)for(int j=0;j<16;j++)for(int i=0;i<16;i++){float up=f==2?1:f==3?-1:(7.5f-j)/8f;sky.SetPixel((CubemapFace)f,i,j,Color.Lerp(new Color(.34f,.32f,.30f),new Color(.56f,.60f,.66f),up*.5f+.5f));}
        sky.Apply(true);
        RenderSettings.defaultReflectionMode=UnityEngine.Rendering.DefaultReflectionMode.Custom;RenderSettings.customReflection=sky;
    }
    // The logo is photographed too: the H alone for icons, then the whole name.
    void Logo(Func<string,Transform> get,float x){
        foreach(var l in UnityEngine.Object.FindObjectsOfType<Light>())if(l.type==LightType.Directional && l.cullingMask==1<<31){
            bool key=l.shadows!=LightShadows.None;
            l.transform.rotation=Quaternion.Euler(key?new Vector3(42,212,0):new Vector3(10,130,0));l.intensity=key?1.15f:.38f;
        }
        foreach(bool whole in new[]{false,true}){
            var go=new GameObject("logo").transform;go.position=new Vector3(x-=200,1500,0);
            foreach(var n in whole?new[]{"LG1","LG2"}:new[]{"LG1"}){
                var part=UnityEngine.Object.Instantiate(get(n),go);part.localPosition=Vector3.zero;part.gameObject.SetActive(true);
            }
            foreach(var t in go.GetComponentsInChildren<Transform>(true)){t.gameObject.layer=31;t.gameObject.SetActive(true);}
            var box=new Bounds();bool any=false;
            foreach(var r in go.GetComponentsInChildren<MeshRenderer>()){if(any)box.Encapsulate(r.bounds);else box=r.bounds;any=true;}
            Debug.Log("[lab] logo bounds "+box);
            var way=(whole?new Vector3(.10f,.10f,1):new Vector3(.26f,.17f,1)).normalized;
            var cam=new GameObject("cam").AddComponent<Camera>();
            cam.cullingMask=1<<31;cam.clearFlags=CameraClearFlags.SolidColor;cam.nearClipPlane=.1f;cam.farClipPlane=80;cam.allowHDR=false;
            cam.orthographic=true;cam.orthographicSize=whole?.66f:.62f;
            cam.transform.position=box.center+way*20;cam.transform.rotation=Quaternion.LookRotation(-way);
            int h=whole?1024:2048,w=whole?6144:2048;
            // The plain letters are taken without cast shadows as well. Across six metres those leave a hard edge.
            foreach(bool soft in whole?new[]{false,true}:new[]{false})foreach(bool white in new[]{false,true}){
                foreach(var l in UnityEngine.Object.FindObjectsOfType<Light>())if(l.cullingMask==1<<31 && l.intensity>1)l.shadows=soft?LightShadows.None:LightShadows.Soft;
                cam.backgroundColor=white?Color.white:Color.black;
                var rt=new RenderTexture(w,h,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=8};
                cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;
                var tex=new Texture2D(w,h,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,w,h),0,0);tex.Apply();
                File.WriteAllBytes(Path.Combine(dir,(whole?soft?"logo_flat":"logo_name":"logo_mark")+(white?"_white":"_black")+".png"),ImageConversion.EncodeToPNG(tex));
            }
            cam.gameObject.SetActive(false);go.gameObject.SetActive(false);
        }
    }
    void Shot(Transform prefab,string id,float x){
        string n=id.EndsWith("New",StringComparison.Ordinal)?id.Substring(0,id.Length-3):id;
        var go=UnityEngine.Object.Instantiate(prefab);
        go.position=new Vector3(x,900,0);
        foreach(var r in go.GetComponentsInChildren<ParticleSystem>(true))r.gameObject.SetActive(false);
        foreach(var l in go.GetComponentsInChildren<LightLOD>(true)){
            foreach(var t in l.RefIlluminatedMaterials)t.GetComponent<Renderer>().material.SetColor("_EmissionColor",new Color(1,.86f,.62f)*.8f);
            l.enabled=false;l.GetComponent<Light>().enabled=false;
        }
        foreach(var g in go.GetComponentsInChildren<LODGroup>())g.ForceLOD(0);
        foreach(var t in go.GetComponentsInChildren<Transform>(true))t.gameObject.layer=31;
        if(n=="hmSmartThermostat"){ // Its display draws itself, so give it a room to show.
            var m=go.GetComponent<GridMotion>();var type=typeof(GridMotion);var at=new Vector3i(1,1,1);
            type.GetField("Lab",Any).SetValue(null,true);type.GetField("At",Any).SetValue(m,at);type.GetField("Placed",Any).SetValue(m,true);
            ((Dictionary<Vector3i,GridReading>)type.GetField("Latest",Any).GetValue(null))[at]=new GridReading{A=.475f,B=.525f,Lamps=1};
            type.GetMethod("Step",Any).Invoke(m,new object[]{.02f});
        }
        var parts=go.GetComponentsInChildren<MeshRenderer>().ToArray();
        // Tall poles are shown by their working end. A whole one would be a thin line at this size.
        var way=n=="hmHighBayLight"?new Vector3(-.6f,-.5f,1):n=="hmTransmissionPole"?new Vector3(-.55f,.12f,1):n=="hmSmartThermostat"?new Vector3(-.28f,.14f,1):n=="hmBreakerPanel" || n=="hmTransferSwitch" || n=="hmServiceMeter"?new Vector3(-.5f,.2f,1):new Vector3(-.6f,.5f,1);
        var cam=new GameObject("cam").AddComponent<Camera>();
        cam.cullingMask=1<<31;cam.clearFlags=CameraClearFlags.SolidColor;cam.orthographic=true;cam.nearClipPlane=.1f;cam.farClipPlane=60;cam.allowHDR=false;
        cam.transform.rotation=Quaternion.LookRotation(-way.normalized);
        var inv=Quaternion.Inverse(cam.transform.rotation);
        Vector3 lo=Vector3.one*1e9f,hi=-lo;
        foreach(var r in parts)foreach(var v in r.GetComponent<MeshFilter>().sharedMesh.vertices){
            var w=r.transform.TransformPoint(v);
            if(n=="hmTransmissionPole" && w.y<go.position.y+4.2f || n=="hmYardLight" && w.y<go.position.y+1.9f)continue;
            var p=inv*(w-go.position);lo=Vector3.Min(lo,p);hi=Vector3.Max(hi,p);
        }
        var mid=(lo+hi)/2;
        cam.transform.position=go.position+cam.transform.rotation*mid+way.normalized*30;
        cam.orthographicSize=Mathf.Max(hi.x-lo.x,hi.y-lo.y)/2*1.04f;
        // Photographed on black and on white. The difference between the two gives clean transparency.
        foreach(bool white in new[]{false,true}){
            cam.backgroundColor=white?Color.white:Color.black;
            var rt=new RenderTexture(1280,1280,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB){antiAliasing=8};
            cam.targetTexture=rt;cam.Render();RenderTexture.active=rt;
            var tex=new Texture2D(1280,1280,TextureFormat.RGB24,false);
            tex.ReadPixels(new Rect(0,0,1280,1280),0,0);tex.Apply();
            File.WriteAllBytes(Path.Combine(dir,id+(white?"_w":"_b")+".png"),ImageConversion.EncodeToPNG(tex));
        }
        cam.gameObject.SetActive(false);go.gameObject.SetActive(false);
        Debug.Log("[lab] icon "+id);
    }
}
