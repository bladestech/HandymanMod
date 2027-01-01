using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Handyman {
    // Client side. Makes the game's own heavy rain and blizzards look and sound like storms. The weather itself is not changed.
    static class Storms {
        const string Key="HandymanStorms";
        static int quality=-1;
        internal static int Quality { // 0 off, 1 light, 2 full.
            get{if(quality<0)quality=PlayerPrefs.GetInt(Key,2);return quality;}
            set{quality=Mathf.Clamp(value,0,2);PlayerPrefs.SetInt(Key,quality);PlayerPrefs.Save();Clear();}
        }
        internal static float Rain,Snow,Inside; // How hard each storm is right now and how far indoors the player is, all 0 to 1.
        static float Wind {get{return (float)StormMath.Gust(Time.time);}}
        static Vector3 heading=Vector3.forward;
        static readonly List<ParticleSystem> made=new List<ParticleSystem>();
        static ParticleSystem sheet,flakes,drift;
        static float sheetRate,flakeRate,driftRate;
        static bool broken;
        static float strike=-1;
        static WeatherManager owner;

        [HarmonyPatch(typeof(WeatherManager),"ParticlesFrameUpdate")]
        internal static class Frame {
            static void Postfix(WeatherManager __instance,EntityPlayerLocal __0){
                if(broken || __0==null || GameManager.IsDedicatedServer)return;
                try{Step(__instance,__0);}
                catch(Exception e){broken=true;Clear();Debug.LogWarning("[Handyman] Storm effects are off. "+e);}
            }
        }
        // Added where the fog is drawn. The game eases its own density from the last frame's, so anything added there piles up.
        [HarmonyPatch(typeof(SkyManager),"UpdateFogShader")]
        internal static class Fog {
            static void Postfix(ref Vector4 ___fogParams){
                if(Rain+Snow<=0)return;
                float thick=Mathf.Min(1,SkyManager.GetFogDensity()+(float)StormMath.Haze(Rain,Snow,Time.time)*(1-.7f*Inside));
                ___fogParams.w=Mathf.Max(___fogParams.w,thick*thick);
            }
        }
        [HarmonyPatch(typeof(SkyManager),"SetWeatherLightScale")]
        internal static class Light {static void Prefix(ref float __0){__0*=1-.12f*Rain;}}
        // Our strikes have a visible bolt and thunder that arrives when it should, so the game's own stay out of the way.
        [HarmonyPatch(typeof(EnvironmentAudioManager),"TriggerThunder")]
        internal static class Quiet {static bool Prefix(){return broken || Quality==0 || Rain<.35f;}}

        static void Step(WeatherManager m,EntityPlayerLocal me){
            if(owner!=m){Clear();owner=m;}
            float rain=0,snow=0;
            if(Quality>0){
                var land=me.biomeStandingOn==null?WeatherManager.currentWeather:m.FindBiomeWeather(me.biomeStandingOn.m_BiomeType);
                if(land!=null){
                    rain=(float)StormMath.Downpour(WeatherManager.forceRain>=0?WeatherManager.forceRain:land.rainParam.value);
                    snow=(float)StormMath.Blizzard(WeatherManager.forceSnowfall>=0?WeatherManager.forceSnowfall:land.snowFallParam.value);
                }
            }
            float dt=Time.deltaTime;
            Rain=Mathf.MoveTowards(Rain,rain,dt/6);Snow=Mathf.MoveTowards(Snow,snow,dt/8);
            Inside=Mathf.MoveTowards(Inside,me.isIndoorsCurrent?1:0,dt/1.2f);
            if(Rain<=0 && Snow<=0){if(made.Count>0)Clear();StormSound.Stop();return;}
            // Storm wind swings slowly round the compass.
            float turn=Mathf.PerlinNoise(Time.time*.006f,3.7f)*720;
            heading=Quaternion.Euler(0,turn,0)*Vector3.forward;
            float gust=Wind;
            if(Rain>0)Downpour(m,gust);
            if(Snow>0)Blizzard(m,gust);
            StormSound.Step(Rain,Snow,gust,Inside);
            if(Rain>.3f)Lightning(me,dt);
        }
        static ParticleSystem Twin(ParticleSystem from,string name,bool splash=false){
            if(from==null)throw new Exception("The game's "+name+" particles are gone.");
            var go=UnityEngine.Object.Instantiate(from.gameObject,from.transform.parent,false);
            go.name="hmStorm"+name;
            if(!splash)foreach(Transform t in go.transform)UnityEngine.Object.Destroy(t.gameObject); // The rain's child is its splashes.
            var p=go.GetComponent<ParticleSystem>();
            go.SetActive(true);made.Add(p);return p;
        }
        static float fall;
        static void Blow(ParticleSystem p,Vector3 v,float wild,float down){
            var o=p.velocityOverLifetime;
            o.enabled=true;o.space=ParticleSystemSimulationSpace.World;
            o.x=new ParticleSystem.MinMaxCurve(v.x*(1-wild),v.x*(1+wild));o.y=new ParticleSystem.MinMaxCurve(-down*1.12f,-down*.9f);o.z=new ParticleSystem.MinMaxCurve(v.z*(1-wild),v.z*(1+wild));
        }
        static void Rate(ParticleSystem p,float r){var e=p.emission;e.rateOverTime=r;}
        static void Downpour(WeatherManager m,float gust){
            if(sheet==null){
                sheet=Twin(m.rainParticleSys,"Rain",true);sheetRate=m.rainEmissionMaxRate;
                var a=sheet.main;a.maxParticles*=3;
                var c=a.startColor.color;c.a=Mathf.Min(1,c.a*1.7f);a.startColor=c;
                var v=m.rainParticleSys.velocityOverLifetime;
                fall=v.enabled?Mathf.Abs(v.y.mode==ParticleSystemCurveMode.TwoConstants?(v.y.constantMin+v.y.constantMax)/2:v.y.constant*(v.y.mode==ParticleSystemCurveMode.Constant?1:v.y.curveMultiplier)):0;
                if(fall<8)fall=16;
            }
            // The wind leans the rain by a few degrees in a lull and up to about 18 in a gust. Drops differ, so it never lies in parallel lines.
            float lean=(float)StormMath.Lean(gust)*Rain;
            sheet.transform.position=m.particleFallPos-heading*(12*lean);
            Blow(sheet,heading*(fall*lean),.45f,fall);
            float share=(Quality>1?4.5f:1.6f)*(.7f+.5f*gust);
            Rate(sheet,sheetRate*Rain*share);
            Rate(m.rainParticleSys,sheetRate*Mathf.Clamp01(1-Rain*2)); // One kind of rain at a time.
        }
        static void Blizzard(WeatherManager m,float gust){
            var s=m.snowData;
            if(flakes==null){
                flakes=Twin(s.rootParticleSys,"Snow");flakeRate=s.rootEmissionMaxRate;
                var a=flakes.main;a.maxParticles*=10;a.startLifetime=new ParticleSystem.MinMaxCurve(3.5f,6);
                drift=Twin(s.nearParticleSys,"Drift");driftRate=s.nearEmissionMaxRate;
                a=drift.main;a.maxParticles*=4;a.startLifetime=new ParticleSystem.MinMaxCurve(2,3.5f);
            }
            flakes.transform.position=m.particleFallPos-heading*(4+9*gust);
            drift.transform.position=m.particleFallPos-heading*(3+4*gust)+Vector3.down*5;
            Blow(flakes,heading*(2.5f+7*gust)*Snow,.5f,3.2f);
            Blow(drift,heading*(2.5f+5.5f*gust)*Snow,.5f,2.4f);
            Rate(flakes,flakeRate*Snow*(Quality>1?6f:1.8f)*(.7f+.6f*gust));
            Rate(drift,driftRate*Snow*(Quality>1?4f:1.5f)*(.7f+.6f*gust));
            float rest=Mathf.Clamp01(1-Snow*2);
            Rate(s.rootParticleSys,s.rootEmissionMaxRate*rest);Rate(s.nearParticleSys,s.nearEmissionMaxRate*rest);
        }
        static void Lightning(EntityPlayerLocal me,float dt){
            if(strike<0)strike=(float)StormMath.Wait(Rain,UnityEngine.Random.value,UnityEngine.Random.value);
            strike-=dt;
            if(strike>0)return;
            strike=-1;
            Strike(me,(float)StormMath.Distance(UnityEngine.Random.value,UnityEngine.Random.value),UnityEngine.Random.value*360);
        }
        internal static void Strike(EntityPlayerLocal me,float metres,float bearing){
            var at=me.GetPosition()+Quaternion.Euler(0,bearing,0)*Vector3.forward*metres;
            at.y=GameManager.Instance.World.GetHeightAt(at.x,at.z);
            if(at.y<1)at.y=me.GetPosition().y-4;
            SkyManager.TriggerLightning(at);
            if(metres<1400){
                // Kept inside the camera's reach at the same size in the sky.
                var cam=me.playerCamera;var eye=cam!=null?cam.transform.position:me.GetPosition()-Origin.position;
                float reach=cam!=null?cam.farClipPlane*.6f:600,near=Mathf.Min(1,reach/metres);
                Bolt.Make(eye+(at-Origin.position-eye)*near,metres*near,Mathf.Clamp01(1.25f-metres/1800),near);
            }
            StormSound.Thunder(metres,bearing-me.rotation.y);
        }
        internal static void Clear(){
            foreach(var p in made)if(p!=null)UnityEngine.Object.Destroy(p.gameObject);
            made.Clear();sheet=flakes=drift=null;strike=-1;
            if(Quality==0)Rain=Snow=0;
        }
        internal static void Forget(){Clear();Rain=Snow=Inside=0;broken=false;StormSound.Stop();}
        internal static string Describe(ParticleSystem p){
            if(p==null)return "none";
            var m=p.main;var r=p.GetComponent<ParticleSystemRenderer>();var s=p.shape;var c=p.collision;var v=p.velocityOverLifetime;
            return p.name+" alive "+p.particleCount+"/"+m.maxParticles+" rate "+p.emission.rateOverTime.constant+" life "+m.startLifetime.constantMin+"-"+m.startLifetime.constantMax+" speed "+m.startSpeed.constantMin+"-"+m.startSpeed.constantMax+" size "+m.startSize.constantMin+"-"+m.startSize.constantMax+" gravity "+m.gravityModifier.constant+" color "+m.startColor.color+" space "+m.simulationSpace+" shape "+s.shapeType+" "+s.scale+" r"+s.radius+" mode "+r.renderMode+" len "+r.lengthScale+" vel "+r.velocityScale+" shader "+(r.sharedMaterial==null?"-":r.sharedMaterial.shader.name)+" collide "+c.enabled+" "+c.type+" blow "+v.enabled+" at "+p.transform.position+" kids "+p.transform.childCount;
        }
    }

    // One lightning bolt: a jagged channel with branches that flickers out in under half a second.
    sealed class Bolt:MonoBehaviour {
        static Material glow;
        readonly List<LineRenderer> lines=new List<LineRenderer>();
        readonly List<float> strength=new List<float>();
        float age;int seed;float fade;
        internal static void Make(Vector3 foot,float metres,float bright,float scale){
            if(glow==null)glow=new Material(Shader.Find("Sprites/Default")){name="hmBolt"};
            var b=new GameObject("hmBolt").AddComponent<Bolt>();
            b.seed=UnityEngine.Random.Range(0,999);b.fade=bright;
            float tall=Mathf.Clamp(metres/scale*.75f,170,620)*scale,wide=Mathf.Clamp(metres*.0042f,.3f,5);
            var top=foot+new Vector3(UnityEngine.Random.Range(-.25f,.25f)*tall,tall,UnityEngine.Random.Range(-.25f,.25f)*tall);
            var main=Path(top,foot,7,.16f);
            b.Draw(main,wide*5,.10f,wide*5);b.Draw(main,wide,1,wide*.7f);
            int arms=UnityEngine.Random.Range(4,8);
            for(int i=0;i<arms;i++){
                int k=UnityEngine.Random.Range(main.Count/8,main.Count*3/4);
                var from=main[k];float reach=(from.y-foot.y)*UnityEngine.Random.Range(.25f,.7f);
                var aim=from+Quaternion.Euler(0,UnityEngine.Random.value*360,0)*new Vector3(reach*UnityEngine.Random.Range(.4f,.9f),-reach,0);
                b.Draw(Path(from,aim,5,.2f),wide*.45f,.6f,0);
            }
        }
        static List<Vector3> Path(Vector3 a,Vector3 b,int splits,float rough){
            var p=new List<Vector3>{a,b};float off=Vector3.Distance(a,b)*rough;
            for(int s=0;s<splits;s++,off*=.53f){
                var q=new List<Vector3>();
                for(int i=0;i+1<p.Count;i++){q.Add(p[i]);q.Add((p[i]+p[i+1])/2+Vector3.Scale(UnityEngine.Random.insideUnitSphere,new Vector3(off,off*.35f,off)));}
                q.Add(p[p.Count-1]);p=q;
            }
            return p;
        }
        void Draw(List<Vector3> path,float wide,float bright,float end){
            var l=new GameObject("arm").AddComponent<LineRenderer>();
            l.transform.SetParent(transform,false);l.useWorldSpace=true;l.sharedMaterial=glow;
            l.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;l.receiveShadows=false;l.numCornerVertices=1;
            l.positionCount=path.Count;l.SetPositions(path.ToArray());l.startWidth=wide;l.endWidth=end;
            lines.Add(l);strength.Add(bright);
        }
        void Update(){
            age+=Time.deltaTime;
            if(age>.55f){Destroy(gameObject);return;}
            // A bright return stroke, then one or two weaker ones down the same channel.
            float v=age<.07f?1:Mathf.Max(Mathf.Exp(-(age-.07f)*13),age>.17f?.75f*Mathf.Exp(-(age-.17f)*14):0);
            v*=.8f+.2f*Mathf.PerlinNoise(age*60,seed);
            for(int i=0;i<lines.Count;i++)lines[i].startColor=lines[i].endColor=new Color(.86f,.90f,1,v*strength[i]*fade);
        }
    }

    // Wind, hard rain and thunder. Walls and a roof take the top off all of it.
    static class StormSound {
        sealed class Voice {internal AudioSource Source;internal AudioLowPassFilter Wall;}
        static readonly Dictionary<string,Voice> voices=new Dictionary<string,Voice>();
        static GameObject root;
        static int turn;
        static float Level {get{return GamePrefs.GetFloat(EnumGamePrefs.OptionsAmbientVolumeLevel);}}
        static Voice Get(string id,string clip,bool loop){
            Voice v;
            if(voices.TryGetValue(id,out v) && v.Source!=null)return v;
            if(root==null){root=new GameObject("hmStormSound");UnityEngine.Object.DontDestroyOnLoad(root);}
            var go=new GameObject(id);go.transform.SetParent(root.transform,false);
            v=new Voice{Source=go.AddComponent<AudioSource>()};v.Wall=go.AddComponent<AudioLowPassFilter>();
            v.Source.clip=Sounds.Read(clip);v.Source.loop=loop;v.Source.spatialBlend=0;v.Source.playOnAwake=false;v.Source.volume=0;
            return voices[id]=v;
        }
        static void Hold(string clip,float want,float open,float inside){
            var v=Get(clip,clip,true);
            v.Source.volume=Mathf.MoveTowards(v.Source.volume,want*(1-.5f*inside)*Level,Time.deltaTime*.5f);
            v.Wall.cutoffFrequency=Mathf.Lerp(open,620,inside);
            if(v.Source.volume>.001f){if(!v.Source.isPlaying)v.Source.Play();}else if(v.Source.isPlaying)v.Source.Stop();
        }
        internal static void Step(float rain,float snow,float gust,float inside){
            float wind=Mathf.Max(snow,.7f*rain);
            Hold("storm_wind",wind*(.28f+.62f*gust),1500+9000*gust,inside);
            Hold("storm_rain",rain*(.45f+.3f*gust),14000,inside);
        }
        internal static void Thunder(float metres,float side){
            bool near=metres<420;string clip=(near?"thunder_near":"thunder_far")+(UnityEngine.Random.value<.5f?1:2);
            var v=Get("thunder"+(turn=(turn+1)%4),clip,false);
            v.Source.Stop();v.Source.clip=Sounds.Read(clip);
            v.Source.volume=(float)StormMath.Loudness(metres)*(1-.35f*Storms.Inside)*Level;
            v.Source.pitch=UnityEngine.Random.Range(.9f,1.06f);v.Source.panStereo=Mathf.Sin(side*Mathf.Deg2Rad)*.5f;
            // Distance takes the crack out and leaves the rumble.
            v.Wall.cutoffFrequency=Mathf.Lerp(Mathf.Clamp(2600000/Mathf.Max(metres,120),900,20000),500,Storms.Inside);
            v.Source.PlayDelayed((float)StormMath.Delay(metres));
        }
        internal static void Stop(){if(root==null)return;UnityEngine.Object.Destroy(root);root=null;voices.Clear();}
    }

    public class ConsoleCmdHmWeatherEffects:ConsoleCmdAbstract {
        public override string[] getCommands(){return new[]{"hmweather"};}
        public override string getDescription(){return "How heavy Handyman draws storms on this computer: hmweather off, light or full";}
        public override bool IsExecuteOnClient{get{return true;}}
        public override bool AllowedInMainMenu{get{return true;}}
        public override int DefaultPermissionLevel{get{return 1000;}}
        public override void Execute(List<string> args,CommandSenderInfo sender){
            int q=args.Count==0?-1:Array.IndexOf(new[]{"off","light","full"},args[0].ToLowerInvariant());
            if(q>=0)Storms.Quality=q;
            SingletonMonoBehaviour<SdtdConsole>.Instance.Output(args.Count>0 && q<0?"Use hmweather off, light or full.":"Storms are "+new[]{"off","light","full"}[Storms.Quality]+".");
        }
    }
}
