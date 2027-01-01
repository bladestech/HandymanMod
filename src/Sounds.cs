using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Audio;
using HarmonyLib;
using UnityEngine;

namespace Handyman {
    // Plays our own loose WAV files through the game's sound manager, so volume, falloff, pausing and
    // the dedicated server rule all stay stock. Config/sounds.xml names the clips "hm:FILE".
    // A block opts in with HmSound "NAME,VOLUME", using NAME_start, NAME_loop and NAME_stop.
    public static class Sounds {
        internal const string Tag="HmSound_";
        internal static string Folder; // Path.Combine(mod.Path,"Sounds"), set beside GridModels.Folder.
        static readonly HashSet<string> broken=new HashSet<string>();

        // Clips are read on first use. A dedicated server never gets this far.
        [HarmonyPatch(typeof(Manager),"LoadAudio")]
        internal static class Load {
            static void Prefix(ref string _clipName){
                if(_clipName==null || !_clipName.StartsWith("hm:",StringComparison.Ordinal))return;
                AudioClip clip;
                if(Manager.audioClipAssetCache.TryGetValue(_clipName,out clip) && clip!=null)return;
                Manager.audioClipAssetCache.Remove(_clipName);
                if(!broken.Contains(_clipName)){
                    try{
                        Manager.audioClipAssetCache[_clipName]=Read(_clipName.Substring(3));
                        return;
                    }catch(Exception e){
                        broken.Add(_clipName);
                        Debug.LogError("[Handyman] Sound "+_clipName+" unavailable, staying silent. "+e.Message);
                    }
                }
                _clipName="none"; // The game's own word for no clip.
            }
        }
        static readonly Dictionary<string,AudioClip> kept=new Dictionary<string,AudioClip>();
        internal static AudioClip Read(string name){
            AudioClip had;
            if(kept.TryGetValue(name,out had) && had!=null)return had;
            int rate;
            var data=Wav.Read(File.ReadAllBytes(Path.Combine(Folder,name+".wav")),out rate);
            var clip=AudioClip.Create("hm:"+name,data.Length,1,rate,false);
            if(!clip.SetData(data,0))throw new InvalidDataException("Unity refused the samples.");
            return kept[name]=clip;
        }

        // Call from GridModels.Compose on the inactive clone, before its dedicated server return.
        // The stock prefab asset keeps its AudioPlayer, so stock generators sound as before.
        internal static void Attach(Transform root,DynamicProperties props){
            string text;
            if(!props.Values.TryGetValue("HmSound",out text))return;
            foreach(var p in root.GetComponentsInChildren<AudioPlayer>(true))UnityEngine.Object.DestroyImmediate(p);
            if(GameManager.IsDedicatedServer)return;
            new GameObject(Tag+text).transform.SetParent(root,false); // Names survive cloning.
            root.gameObject.AddComponent<MachineSound>();
        }

        // The stock server broadcast would play the small generator's start and stop over ours.
        static void Hush(PowerItem item,ref string sound){
            var block=item.BlockID<Block.list.Length?Block.list[item.BlockID]:null;
            if(block!=null && block.Properties.Values.ContainsKey("HmSound"))sound="";
        }
        [HarmonyPatch(typeof(PowerGenerator),"get_OnSound")]
        static class On {static void Postfix(PowerGenerator __instance,ref string __result){Hush(__instance,ref __result);}}
        [HarmonyPatch(typeof(PowerGenerator),"get_OffSound")]
        static class Off {static void Postfix(PowerGenerator __instance,ref string __result){Hush(__instance,ref __result);}}
    }

    // Follows the Activated child: start-up, then the loop, then the run-down.
    public sealed class MachineSound:MonoBehaviour {
        const float Settle=.5f,Overlap=.4f,Blend=.25f,Fade=.15f;
        Transform active;
        string id;
        float volume=1,born,blend,left,retry;
        bool running;
        GridMotion motion;
        Handle start,loop;
        Vector3 at; // World position the loop was started with. Stopping needs the same one.

        void Awake(){
            active=transform.Find("Activated");motion=GetComponent<GridMotion>();
            foreach(Transform t in transform){
                if(!t.name.StartsWith(Sounds.Tag,StringComparison.Ordinal))continue;
                var part=t.name.Substring(Sounds.Tag.Length).Split(',');
                id="hm_"+part[0].Trim();
                if(part.Length>1)volume=Single.Parse(part[1],CultureInfo.InvariantCulture);
            }
        }
        void OnEnable(){born=Time.time;running=false;retry=0;}
        void OnDisable(){Cut();}
        void Update(){
            if(active==null || id==null || GameManager.Instance==null || GameManager.Instance.IsPaused())return;
            bool on=active.gameObject.activeSelf && (motion==null || motion.Working);
            if(on!=running){
                running=on;
                // A machine found already running when its chunk loads goes straight to the loop.
                bool seen=Time.time-born>Settle;
                if(on){
                    Cut();
                    if(seen)start=Play("_start");
                }else{
                    left=Fade;
                    if(seen)Play("_stop");
                }
            }
            if(running)Run();
            else if(left>0){
                left-=Time.deltaTime;
                float v=Mathf.Clamp01(left/Fade);
                if(loop!=null)loop.SetVolume(v);
                if(start!=null)start.SetVolume(v*(loop==null?1:1-blend));
                if(left<=0)Cut();
            }
        }
        void Run(){
            if(start!=null){
                var s=start.nearSource;
                if(s==null || !s.isPlaying){
                    start=null;
                    if(loop!=null)loop.SetVolume(1);
                }else{
                    int rest=s.clip.samples-s.timeSamples;
                    if(loop==null){
                        if(rest>s.clip.frequency*Overlap)return;
                        Loop();
                        if(loop==null)return;
                        // The start file ends with the end of the loop, so both now play the same samples.
                        var l=loop.nearSource;
                        l.timeSamples=Mathf.Clamp(l.clip.samples-rest,0,l.clip.samples-1);
                        blend=0;
                    }
                    blend=Mathf.Clamp01(blend+Time.deltaTime/Blend);
                    loop.SetVolume(blend);
                    start.SetVolume(1-blend);
                    return;
                }
            }
            if(Time.time<retry)return;
            retry=Time.time+1;
            // The game silences distant loops after a respawn and has no caller that restarts them.
            if(loop!=null && !loop.IsPlaying())Cut();
            if(loop==null)Loop();
        }
        Handle Play(string part){
            at=transform.position+Origin.position;
            // No entity, no occlusion. Returns null without a local player or beyond the source's range.
            var h=Manager.Play(at,id+part,-1,true,volume);
            return h==null || h.nearSource==null?null:h;
        }
        void Loop(){loop=Play("_loop");}
        void Cut(){
            left=0;
            if(start!=null && start.nearSource!=null)start.nearSource.Stop(); // The game then cleans it up.
            start=null;
            if(loop==null)return;
            Manager.Stop(at,loop.name);
            // Moving the world origin can shift the game's key by a rounding error.
            if(loop.nearSource!=null){
                Manager.RemovePlayingAudioSource(loop.nearSource);
                Destroy(loop.nearSource.gameObject);
            }
            loop=null;
        }
    }

    // 16-bit mono PCM only, which is all art/sounds.py writes.
    public static class Wav {
        public static float[] Read(byte[] b,out int rate){
            rate=0;
            if(b.Length<44 || Word(b,0)!="RIFF" || Word(b,8)!="WAVE")throw new InvalidDataException("Not a WAV file.");
            for(int i=12;i+8<=b.Length;){
                string id=Word(b,i);
                int size=BitConverter.ToInt32(b,i+4),from=i+8;
                if(size<0 || size>b.Length-from)throw new InvalidDataException("Damaged WAV file.");
                if(id=="fmt "){
                    if(size<16 || BitConverter.ToInt16(b,from)!=1 || BitConverter.ToInt16(b,from+2)!=1 || BitConverter.ToInt16(b,from+14)!=16)
                        throw new InvalidDataException("Only 16-bit mono PCM is supported.");
                    rate=BitConverter.ToInt32(b,from+4);
                }else if(id=="data"){
                    if(rate<=0 || size<2)throw new InvalidDataException("Empty WAV file.");
                    var x=new float[size/2];
                    for(int n=0;n<x.Length;n++)x[n]=BitConverter.ToInt16(b,from+n*2)/32768f;
                    return x;
                }
                i=from+size+(size&1);
            }
            throw new InvalidDataException("WAV file without samples.");
        }
        static string Word(byte[] b,int at){return System.Text.Encoding.ASCII.GetString(b,at,4);}
    }
}
