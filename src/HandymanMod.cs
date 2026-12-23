using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace Handyman {
    public sealed class HandymanMod : IModApi {
        internal static MeterStore Store;
        internal static UtilityBook Book;
        internal static bool Changed;
        internal static void Pause(Exception error){
            Book=null;
            Store=null;
            Debug.LogError("[Handyman] Accounting suspended. Check the save before restart. "+error);
        }
        internal static int MeterBlock,GeneratorBlock;
        static string save,ledger;
        static float due;
        static bool patched;
        public void InitMod(Mod mod) {
            ModEvents.GameStartDone.RegisterHandler(Start);
            ModEvents.ChatMessage.RegisterHandler(Commands.Chat);
            ModEvents.WorldShuttingDown.RegisterHandler(Stop);
            ModEvents.GameUpdate.RegisterHandler(Update);
        }
        static void Start(ref ModEvents.SGameStartDoneData data) {
            if(!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer) return;
            try {
                MeterBlock=Block.GetBlockValue("hmServiceMeter").type;
                GeneratorBlock=Block.GetBlockValue("hmIndustrialGenerator").type;
                if(MeterBlock<=0 || GeneratorBlock<=0)throw new Exception("Missing service meter block");
                save=Path.Combine(GameIO.GetSaveGameDir(),"Handyman","meters.bin");
                Store=MeterStore.Load(save);
                ledger=Path.Combine(Path.GetDirectoryName(save),"companies.xml");
                Book=UtilityBook.Load(ledger);
                if(!patched) {
                    new Harmony("handyman.electricity").PatchAll(typeof(HandymanMod).Assembly);
                    patched=true;
                }
                Changed=false;
                Reconcile();
                due=Time.realtimeSinceStartup+30;
                Debug.Log("[Handyman] Meters ready");
            } catch(Exception e) {Book=null;Store=null; Debug.LogError("[Handyman] Meters disabled "+e);}
        }
        // Vanilla can prune nodes from reset chunks before any block removal
        // callback is delivered. Only reconcile after a successful world load.
        internal static void Reconcile(){
            var pm=PowerManager.Instance;
            if(pm==null || pm.PowerItemDictionary==null)return;
            int missing=0;
            foreach(var s in Book.Sites.ToArray()){
                var node=MeterNode(s.Meter);
                if(node!=null && node.BlockID==MeterBlock)continue;
                Book.Removed(s.Meter);
                missing++;
            }
            foreach(var u in Book.Units.ToArray()){
                var node=pm.GetPowerItemByWorldPos(new Vector3i(u.X,u.Y,u.Z));
                if(node!=null && node.BlockID==GeneratorBlock)continue;
                Book.DestroyUnit(u.X,u.Y,u.Z);
                missing++;
            }
            if(missing>0){
                Changed=true;
                Debug.LogWarning("[Handyman] Cleared "+missing+" registrations missing from saved circuits.");
            }
        }
        internal static PowerItem MeterNode(string key){
            var parts=key.Split(',');
            int x,y,z;
            if(parts.Length!=3 || !int.TryParse(parts[0],out x) || !int.TryParse(parts[1],out y) || !int.TryParse(parts[2],out z))
                throw new InvalidDataException("Invalid meter position.");
            return PowerManager.Instance.GetPowerItemByWorldPos(new Vector3i(x,y,z));
        }
        internal static void Flush(){
            try {
                if(Store!=null)Store.Save(save);
                if(Book!=null)Book.Save(ledger);
                Changed=false;
            }
            catch(Exception e){Pause(e);}
        }
        static void Stop(ref ModEvents.SWorldShuttingDownData data){ Flush();Book=null;Store=null; }
        static void Update(ref ModEvents.SGameUpdateData data){
            if(Store==null || Time.realtimeSinceStartup<due)return;
            due=Time.realtimeSinceStartup+30;
            if(Changed)Flush();
        }
        public static string Key(Vector3i p){return p.x+","+p.y+","+p.z;}
        public static long Total(Vector3i pos){return Store.Read(Key(pos));}
        public static long Loss(Vector3i pos){return Store.Read("loss/"+Key(pos));}
    }

    // Vanilla only traverses the circuit when demand changes. Remember each branch's
    // last measured draw and count it exactly once per running source update.
    [HarmonyPatch(typeof(PowerSource),"Update")]
    static class SourceTick {
        internal sealed class Branch {
            internal PowerItem meter;
            internal int watts,loss;
            internal string id;
        }
        static readonly ConditionalWeakTable<PowerSource,List<Branch>> cache=new ConditionalWeakTable<PowerSource,List<Branch>>();
        [ThreadStatic] internal static List<Branch> Measuring;
        [ThreadStatic] internal static int Lost;
        // Read the same cached branch used by accounting, without advancing power.
        internal static string Reading(PowerItem meter,long rate=0){
            if(meter==null || meter.BlockID!=HandymanMod.MeterBlock)return "Meter unavailable";
            PowerItem root=meter;
            int depth=0;
            while(root.Parent!=null){
                if(++depth>65535)return "Circuit too deep";
                root=root.Parent;
                if(root.BlockID==HandymanMod.MeterBlock)return "Nested meter, upstream meter counts this line";
            }
            var source=root as PowerSource;
            if(source==null || !source.IsOn || !meter.IsPowered)return "Supply off";
            List<Branch> branches;
            if(!Supplying(source) || !cache.TryGetValue(source,out branches))return "No metered draw";
            foreach(var b in branches){
                if(b.meter!=meter || b.watts>source.LastPowerUsed)continue;
                int net=b.watts-b.loss;
                string text=b.watts+" W drawn, "+net+" W delivered";
                if(rate>0)text+=" | "+UtilityBook.Credits(net*rate*1000)+" credits per 1000 updates at this load";
                return text;
            }
            return "No metered draw";
        }
        static bool Supplying(PowerSource source){
            if(!source.IsOn || source.LastPowerUsed==0)return false;
            var panel=source as PowerSolarPanel;
            if(panel!=null && !panel.HasLight)return false;
            return !(source is PowerBatteryBank) || (source.Parent==null && source.IsPowered);
        }
        static void Prefix(PowerSource __instance) {
            Lost=0;
            Measuring=null;
            if(HandymanMod.Store==null || !__instance.hasChangesLocal)return;
            List<Branch> branches;
            if(cache.TryGetValue(__instance,out branches))branches.Clear();
            if(!(__instance is PowerGenerator || __instance is PowerSolarPanel || (__instance is PowerBatteryBank && __instance.Parent==null)))return;
            Measuring=cache.GetOrCreateValue(__instance);
        }
        static void Postfix(PowerSource __instance){
            Measuring=null;
            var store=HandymanMod.Store;
            List<Branch> branches;
            if(store==null || !Supplying(__instance) || !cache.TryGetValue(__instance,out branches))return;
            foreach(var b in branches){
                if(!b.meter.IsPowered || b.watts<=0 || b.watts>__instance.LastPowerUsed)continue;
                try{
                    store.Record(b.id,b.watts);
                    if(b.loss>0)store.Record("loss/"+b.id,b.loss);
                    if(HandymanMod.Book!=null)HandymanMod.Book.Deliver(b.id,b.watts-b.loss);
                    HandymanMod.Changed=true;
                }catch(Exception e){HandymanMod.Pause(e);break;}
            }
        }
        static void Finalizer(){Measuring=null;}
    }

    // These implementations all consume min(remaining, RequiredPower) before
    // distributing to children. A partial allocation leaves that load off.
    // A battery accepts partial charging, so its special implementation is excluded.
    [HarmonyPatch]
    static class BranchDraw {
        struct Before {
            internal int power,loss;
        }
        [HarmonyTargetMethods]
        static IEnumerable<System.Reflection.MethodBase> Methods(){
            foreach(var t in new[]{typeof(PowerItem),typeof(PowerConsumerToggle),typeof(PowerTrigger),typeof(PowerTimerRelay)})
                yield return AccessTools.DeclaredMethod(t,"HandlePowerReceived");
        }
        static void Prefix(ushort __0,out Before __state){
            __state=new Before{power=__0,loss=SourceTick.Lost};
        }
        static void Postfix(PowerItem __instance,ushort __0,Before __state){
            var list=SourceTick.Measuring;
            if(list==null)return;
            if(__state.power<__instance.RequiredPower && !__instance.IsPowered)
                SourceTick.Lost+=Math.Max(0,__state.power-__0);
            if(__instance.BlockID!=HandymanMod.MeterBlock)return;
            // One billed service boundary per path. Ignore additional downstream meters.
            for(var parent=__instance.Parent;parent!=null;parent=parent.Parent)
                if(parent.BlockID==HandymanMod.MeterBlock)return;
            int draw=__state.power-__0-__instance.RequiredPower;
            if(draw>0)list.Add(new SourceTick.Branch{
                meter=__instance,id=HandymanMod.Key(__instance.Position),
                watts=draw,loss=Math.Min(draw,SourceTick.Lost-__state.loss)
            });
        }
    }
}
