using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace Handyman {
    public sealed class HandymanMod : IModApi {
        internal static MeterStore Store;
        internal static UtilityBook Book;
        internal static bool Changed;
        // Nothing may be billed that cannot be saved. Sold lines go off and closed ones stay closed until the last
        // good save can be read and written again, which is tried by itself.
        internal static void Pause(Exception error){
            MeterGate.Hold(Book);
            Book=null;
            Store=null;
            retry=Time.realtimeSinceStartup+wait;wait=Math.Min(600,wait*3);
            Debug.LogError("[Handyman] Accounting suspended. Sold lines are off until the save works again. Check the disk. "+error);
        }
        static float retry,wait=5;
        static bool kept; // A saved book exists, so finding none means the disk is not ready.
        internal static bool Recover(){
            try{
                if(kept && !File.Exists(ledger) && !File.Exists(ledger+".bak"))throw new FileNotFoundException("The saved book is missing.");
                var store=MeterStore.Load(save);var book=UtilityBook.Load(ledger);
                store.Save(save);book.Save(ledger);
                Store=store;Book=book;
                Breakers.Reset();Transfer.Reset();Climate.Reset();Cold.Reset();PlantPool.Invalidate();
                Changed=false;Reconcile();MeterGate.Release();
                retry=0;
                Debug.Log("[Handyman] Accounting is back, from the last good save.");
                return true;
            }catch(Exception e){
                Book=null;Store=null;
                retry=Time.realtimeSinceStartup+wait;wait=Math.Min(600,wait*3);
                Debug.LogWarning("[Handyman] Accounting is still suspended. "+e.Message);
                return false;
            }
        }
        internal static int MeterBlock,GeneratorBlock,SwitchBlock,SolarBlock,BatteryBlock,PanelBlock,TransferBlock;
        // Stock sources keep their stock behavior. Only Handyman equipment can join a plant.
        // Factory-new gear is a block of its own that works as its worn twin. Every rule asks for the twin.
        const string New="New";
        static readonly Dictionary<int,int> twins=new Dictionary<int,int>();
        internal static string Worn(string name){
            return name!=null && name.StartsWith("hm",StringComparison.Ordinal) && name.EndsWith(New,StringComparison.Ordinal)?name.Substring(0,name.Length-New.Length):name;
        }
        internal static int Worn(int type){int w;return twins.TryGetValue(type,out w)?w:type;}
        static void Twins(){
            twins.Clear();
            foreach(var b in Block.list){
                string name=b==null?null:b.GetBlockName(),worn=Worn(name);
                if(worn==name)continue;
                var twin=Block.GetBlockByName(worn,false);
                if(twin!=null)twins[b.blockID]=twin.blockID;
            }
        }
        internal static bool PlantBlock(int type){type=Worn(type);return type>0 && (type==GeneratorBlock || type==SwitchBlock || type==SolarBlock || type==BatteryBlock);}
        static string save,ledger;
        static float due,watch;
        static bool patched,warned;
        public void InitMod(Mod mod) {
            // Block models load before the world starts, on clients as well as servers.
            GridModels.Folder=Path.Combine(mod.Path,"Models");
            Sounds.Folder=Path.Combine(mod.Path,"Sounds");
            // Registered before any hook is applied, so a hook that fails can never keep the accounts from starting.
            ModEvents.GameStartDone.RegisterHandler(Start);
            ModEvents.ChatMessage.RegisterHandler(Commands.Chat);
            ModEvents.WorldShuttingDown.RegisterHandler(Stop);
            ModEvents.GameShutdown.RegisterHandler(Forget);
            ModEvents.GameUpdate.RegisterHandler(Update);
            var client=new Harmony("handyman.models");
            foreach(var t in Everywhere)if(!GameManager.IsDedicatedServer || !Drawn.Contains(t))Try(client,t);
        }
        // Only for a player's screen. The dedicated server download leaves out some of the methods these hook.
        static readonly Type[] Drawn=new[]{typeof(Storms.Frame),typeof(Storms.Fog),typeof(Storms.Light),typeof(Storms.Quiet),typeof(SeasonHud.Show),typeof(Ground.Table)};
        // One missing method costs one feature, not the mod.
        static void Try(Harmony h,Type t){
            try{h.CreateClassProcessor(t).Patch();}
            catch(Exception e){Debug.LogError("[Handyman] Could not hook "+t.FullName+". The rest of the mod carries on. "+e);}
        }
        // Patched on every client before a world loads. The server's own patches come later and must not repeat these.
        internal static readonly Type[] Everywhere=new[]{typeof(GridModels).GetNestedType("Load",System.Reflection.BindingFlags.NonPublic),typeof(GridModels.Keep),typeof(GridMotion.SourcePlaced),typeof(GridMotion.MeterPlaced),typeof(Sounds.Load),typeof(Air.Weather),typeof(Food.Card),typeof(Ground.Table),typeof(Storms.Frame),typeof(Storms.Fog),typeof(Storms.Light),typeof(Storms.Quiet),typeof(SeasonHud.Show),typeof(Lines.Hang),typeof(Lines.Recycle)}.Concat(WireTool.Patches).Concat(SkillPages.Patches).ToArray();
        static void Start(ref ModEvents.SGameStartDoneData data) {
            if(!SingletonMonoBehaviour<ConnectionManager>.Instance.IsServer) return;
            try {
                Twins();
                MeterBlock=Block.GetBlockValue("hmServiceMeter").type;
                GeneratorBlock=Block.GetBlockValue("hmIndustrialGenerator").type;
                SwitchBlock=Block.GetBlockValue("hmSwitchboard").type;
                SolarBlock=Block.GetBlockValue("hmGridSolar").type;
                BatteryBlock=Block.GetBlockValue("hmGridBattery").type;
                PanelBlock=Block.GetBlockValue("hmBreakerPanel").type;
                TransferBlock=Block.GetBlockValue("hmTransferSwitch").type;
                if(TransferBlock<=0 || PanelBlock<=0 || MeterBlock<=0 || GeneratorBlock<=0 || SwitchBlock<=0 || SolarBlock<=0 || BatteryBlock<=0)throw new Exception("Missing Handyman blocks");
                PlantPool.Reset();
                retry=0;wait=5;
                save=Path.Combine(GameIO.GetSaveGameDir(),"Handyman","meters.bin");
                Store=MeterStore.Load(save);
                ledger=Path.Combine(Path.GetDirectoryName(save),"companies.xml");
                Book=UtilityBook.Load(ledger);
                kept=File.Exists(ledger) || File.Exists(ledger+".bak");
                Breakers.Reset();
                Transfer.Reset();
                Climate.Reset();
                Cold.Reset();
                Outdoors.Reset();
                MeterGate.Reset();
                Hazards.Reset();
                if(!patched) {
                    var server=new Harmony("handyman.electricity");
                    foreach(var t in AccessTools.GetTypesFromAssembly(typeof(HandymanMod).Assembly))if(!Everywhere.Contains(t))server.CreateClassProcessor(t).Patch();
                    patched=true;
                }
                Changed=false;
                Reconcile();
                if(Book.Old)PlantOperations.Neaten(Book);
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
                if(node!=null && HandymanMod.Worn(node.BlockID)==MeterBlock)continue;
                if(node==null && Book.OpenAt(s.Meter)==null && !Transfer.Gone(Spot(s.Meter),MeterBlock))continue; // Placed, but not wired yet.
                Book.Removed(s.Meter);
                missing++;
            }
            foreach(var u in Book.Units.ToArray()){
                var node=pm.GetPowerItemByWorldPos(new Vector3i(u.X,u.Y,u.Z));
                if(node!=null && PlantBlock(node.BlockID))continue;
                Book.DestroyUnit(u.X,u.Y,u.Z);
                missing++;
            }
            foreach(var m in Book.Machines.ToArray()){
                var node=pm.GetPowerItemByWorldPos(new Vector3i(m.X,m.Y,m.Z));
                if((node==null?Transfer.Gone(new Vector3i(m.X,m.Y,m.Z),PanelBlock):!(PlantBlock(node.BlockID) || HandymanMod.Worn(node.BlockID)==PanelBlock)) && Book.ForgetOwner(m.X,m.Y,m.Z))Changed=true;
            }
            if(Transfer.Prune(Book))Changed=true;
            if(Breakers.Prune(Book))Changed=true;
            if(missing>0){
                Changed=true;
                Debug.LogWarning("[Handyman] Cleared "+missing+" registrations missing from saved circuits.");
            }
        }
        internal static Vector3i Spot(string key){
            var parts=key.Split(',');
            int x,y,z;
            if(parts.Length!=3 || !int.TryParse(parts[0],out x) || !int.TryParse(parts[1],out y) || !int.TryParse(parts[2],out z))
                throw new InvalidDataException("Invalid meter position.");
            return new Vector3i(x,y,z);
        }
        internal static PowerItem MeterNode(string key){return PowerManager.Instance==null?null:PowerManager.Instance.GetPowerItemByWorldPos(Spot(key));}
        internal static void Flush(){
            try {
                if(Store!=null)Store.Save(save);
                if(Book!=null){Book.Save(ledger);kept=true;wait=5;}
                Changed=false;
            }
            catch(Exception e){Pause(e);}
        }
        static void Forget(ref ModEvents.SGameShutdownData data){Fresh();}
        // Nothing about one world may follow a player into the next.
        static void Fresh(){GridMotion.Latest.Clear();Air.Reset();Food.Reset();DuctView.Clear();Ground.Reset();if(!GameManager.IsDedicatedServer)Storms.Forget();SeasonHud.Shown=SeasonHud.None;Gauges.Reset();XUiC_Console.Leave();Panel.Forget();}
        static void Stop(ref ModEvents.SWorldShuttingDownData data){ Flush();Book=null;Store=null;retry=0;MeterGate.Release();Fresh(); }
        static void Update(ref ModEvents.SGameUpdateData data){
            Food.Carry();
            if(Store==null){
                if(retry>0 && Time.realtimeSinceStartup>=retry)Recover();
                return;
            }
            Gauges.Tick();
            Climate.Tick();
            Cold.Tick();
            Outdoors.Tick();
            if(Book!=null)try{MeterGate.Tick(Book);Hazards.Tick();Transfer.Tick();}
            catch(Exception e){if(!warned){warned=true;Debug.LogWarning("[Handyman] A shut-off, storm or transfer step failed. "+e);}}
            if(Book!=null && Time.realtimeSinceStartup>=watch){
                watch=Time.realtimeSinceStartup+2;
                try{
                    if(Transfer.Prune(Book))Changed=true;
                    if(Breakers.Prune(Book))Changed=true;
                    if(Book.Resume())Changed=true;
                    if(Outdoors.Announce(Book))Changed=true;
                    if(PlantOperations.WatchFuel(Book))Changed=true;
                    if(PlantOperations.Follow(Book))Changed=true;
                    Panel.Repay(Book,Commands.Online());
                    if(Commands.DeliverNotices(Book,Commands.Online()))Changed=true;
                }catch(Exception e){
                    // Notices are a convenience. A fault here must not stop metering.
                    watch=Time.realtimeSinceStartup+60;
                    Debug.LogWarning("[Handyman] Notices delayed. "+e);
                }
            }
            if(Time.realtimeSinceStartup<due)return;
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
            int watts,net;
            string why=Measure(meter,out watts,out net);
            if(why!=null)return why;
            string text=watts+" W drawn, "+net+" W delivered";
            if(rate>0)text+=" | "+UtilityBook.Credits(net*rate*1000)+" Dukes per 1000 updates at this load";
            return text;
        }
        // Null means the numbers are live. Otherwise the reason there are none.
        internal static string Measure(PowerItem meter,out int watts,out int net){
            watts=net=0;
            if(meter==null || HandymanMod.Worn(meter.BlockID)!=HandymanMod.MeterBlock)return "Meter unavailable";
            PowerItem root=meter;
            int depth=0;
            while(root.Parent!=null){
                if(++depth>65535)return "Circuit too deep";
                root=root.Parent;
                if(HandymanMod.Worn(root.BlockID)==HandymanMod.MeterBlock)return "Nested meter, upstream meter counts this line";
            }
            var source=root as PowerSource;
            if(source==null || !source.IsOn || !meter.IsPowered)return "Supply off";
            List<Branch> branches;
            if(!Supplying(source) || !cache.TryGetValue(source,out branches))return "No metered draw";
            foreach(var b in branches){
                if(b.meter!=meter || b.watts>source.LastPowerUsed)continue;
                watts=b.watts;
                net=b.watts-b.loss;
                return null;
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
            if(PlantPool.IsBoard(__instance))PlantPool.Prepare((PowerGenerator)__instance);
            Breakers.Tick(__instance);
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
        // First, because the wall panel's own prefix replaces the stock method and spends power.
        [HarmonyPriority(Priority.First)]
        static void Prefix(PowerItem __instance,ushort __0,out Before __state){
            PlantPool.Reached(__instance);
            __state=new Before{power=__0,loss=SourceTick.Lost};
        }
        static void Postfix(PowerItem __instance,ushort __0,Before __state){
            var list=SourceTick.Measuring;
            if(list==null)return;
            if(__state.power<__instance.RequiredPower && !__instance.IsPowered)
                SourceTick.Lost+=Math.Max(0,__state.power-__0);
            if(HandymanMod.Worn(__instance.BlockID)!=HandymanMod.MeterBlock)return;
            // One billed service boundary per path. Ignore additional downstream meters.
            for(var parent=__instance.Parent;parent!=null;parent=parent.Parent)
                if(HandymanMod.Worn(parent.BlockID)==HandymanMod.MeterBlock)return;
            int draw=__state.power-__0-__instance.RequiredPower;
            if(draw>0)list.Add(new SourceTick.Branch{
                meter=__instance,id=HandymanMod.Key(__instance.Position),
                watts=draw,loss=Math.Min(draw,SourceTick.Lost-__state.loss)
            });
        }
    }
}
