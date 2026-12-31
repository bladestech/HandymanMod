using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Scripting;

namespace Handyman {
    // What spoils and how fast. The server settles containers. Each player's own game settles their backpack.
    static class Food {
        static Block source;
        static bool on;
        static readonly Dictionary<int,double> life=new Dictionary<int,double>(); // Hours at 70 degrees, by item type.
        static int flesh;
        // The switch is with the other rules on the thermostat, the shelf lives are on the fridge. Servers send both to every client.
        static void Look(){
            var b=Block.GetBlockByName("hmThermostat",false);
            if(b!=null && b==source)return;
            source=b;on=false;life.Clear();flesh=0;
            string text;DynamicProperties list;
            if(b==null || !b.Properties.Values.TryGetValue("HmSpoil",out text))return;
            on=text=="true";
            var fridge=Block.GetBlockByName("hmFridge",false);
            if(fridge==null || !fridge.Properties.Classes.TryGetValue("HmShelfLife",out list)){on=false;return;}
            foreach(var k in list.Values){
                double days;
                var item=ItemClass.GetItemClass(k.Key,true);
                if(item==null)continue; // Another mod may have taken this food out.
                if(Double.TryParse(k.Value,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out days) && days>0 && days<=1000)life[item.Id]=days*24;
                else Debug.LogWarning("[Handyman] HmShelfLife "+k.Key+" must be a number of days up to 1000. It will not spoil.");
            }
            var rot=ItemClass.GetItemClass("foodRottingFlesh",true);
            flesh=rot==null?0:rot.Id;
        }
        internal static bool On {get{Look();return on;}}
        internal static double Life(int type){Look();double h;return life.TryGetValue(type,out h)?h:0;}
        internal static bool Any(ItemStackGrid g){
            Look();
            for(int i=0;i<g.Length;i++){var s=g.GetItem(i);if(s!=null && !s.IsEmpty() && life.ContainsKey(s.itemValue.type))return true;}
            return false;
        }
        // Ages everything in here by this many hours at 70 degrees. Returns what went bad.
        internal static Dictionary<int,int> Age(ItemStackGrid g,double hours,Func<double> chance,int skip=-1){
            var gone=new Dictionary<int,int>();
            Look();
            if(!on || hours<=0)return gone;
            for(int i=0;i<g.Length;i++){
                var s=g.GetItem(i);double h;
                if(i==skip || s==null || s.IsEmpty() || !life.TryGetValue(s.itemValue.type,out h))continue;
                int type=s.itemValue.type,lost=FoodMath.Lost(s.count,hours,1,h,chance());
                if(lost<=0)continue;
                lost=-g.ChangeCount(i,-lost);
                int n;gone.TryGetValue(type,out n);gone[type]=n+lost;
            }
            int scraps=FoodMath.Scraps(gone.Values.Sum(),chance());
            if(scraps>0 && flesh>0)g.AddItem(new ItemStack(new ItemValue(flesh,false),scraps),-1); // With no room left, it is simply gone.
            return gone;
        }
        internal static string List(Dictionary<int,int> gone){
            var all=gone.OrderByDescending(k=>k.Value).Select(k=>k.Value+" "+ItemClass.GetForId(k.Key).GetLocalizedItemName()).ToArray();
            return String.Join(", ",all.Take(3).ToArray())+(all.Length>3?" and more":"");
        }

        // --- The player's own pack ---------------------------------------------------------------------
        static double last=Double.NaN;
        static float due;
        internal static void Reset(){last=Double.NaN;due=0;source=null;}
        internal static void Hurry(){due=0;} // For the tour, which has no time to wait.
        internal static void Carry(){
            if(GameManager.IsDedicatedServer || Time.time<due)return;
            due=Time.time+20;
            var w=GameManager.Instance==null?null:GameManager.Instance.World;
            var me=w==null?null:w.GetPrimaryPlayer();
            if(me==null || me.IsDead() || !On){last=Double.NaN;return;}
            double now=w.worldTime/1000.0,hours=now-last;
            last=now;
            if(!(hours>0 && hours<1))return; // Just joined, or an admin moved the clock.
            var random=w.GetGameRandom();
            Func<double> chance=()=>random.RandomDouble;
            var gone=Age(me.bag.ItemGrid,hours,chance);
            foreach(var k in Age(me.inventory.ItemGrid,hours,chance,me.inventory.SelectedSlot)){int n;gone.TryGetValue(k.Key,out n);gone[k.Key]=n+k.Value;}
            if(gone.Count>0)GameManager.ShowTooltip(me,"Spoiled in your pack: "+List(gone),false,false,0);
        }
        // Says on the item's card how long it keeps.
        [HarmonyPatch(typeof(XUiC_ItemInfoWindow),"GetBindingValueInternal")]
        internal static class Card {
            static void Postfix(XUiC_ItemInfoWindow __instance,ref string __0,string __1){
                if(__1!="itemdescription" || !On || String.IsNullOrEmpty(__0))return;
                var s=__instance.itemStack;
                double h=s==null || s.IsEmpty()?0:Life(s.itemValue.type);
                if(h>0)__0+="\nHalf of it spoils in about "+FoodMath.Span(h*Math.Log(2))+". A fridge keeps it eight times longer, and a freezer stops it.";
            }
        }
    }

    // Runs the fridges and settles every container of food. Server only.
    static class Cold {
        const int Round=20; // Seconds to visit every loaded chunk once.
        internal static readonly Dictionary<int,string> Kinds=new Dictionary<int,string>();
        static double clock;
        static float due;
        static int turn;
        static bool faulty;
        internal static void Reset(){
            Kinds.Clear();clock=Double.NaN;due=0;turn=0;faulty=false;Food.Reset();
            foreach(var x in Block.list){
                string kind;
                if(x!=null && x.Properties.Values.TryGetValue("HmCold",out kind))Kinds[x.blockID]=kind;
            }
            if(Kinds.Values.Distinct().Count()!=FoodMath.Kinds.Length)throw new Exception("Missing kitchen equipment");
            // Turned off for a while, then on again: the food starts fresh.
            var b=HandymanMod.Book;
            if(b!=null && !Food.On){foreach(var p in b.Pantries.ToArray())b.Clear(p.X,p.Y,p.Z);foreach(var p in b.Cold)p.Aged=0;}
        }
        internal static Vector3i At(ColdPart p){return new Vector3i(p.X,p.Y,p.Z);}
        internal static void Placed(Vector3i p,BlockValue v,PlatformUserIdentifierAbs who){
            string kind;var b=HandymanMod.Book;
            if(v.ischild || b==null || !Kinds.TryGetValue(v.type,out kind))return;
            b.PlaceCold(p.x,p.y,p.z,kind,who==null?null:b.Placer(who.CombinedString),Around(GameManager.Instance.World,p));
            HandymanMod.Changed=true;
        }
        internal static void Gone(Vector3i p){
            var b=HandymanMod.Book;
            if(b!=null && b.RemoveCold(p.x,p.y,p.z))HandymanMod.Changed=true;
        }
        // The air around a block: its heated or cooled room, the building, or the weather.
        internal static double Around(World w,Vector3i p){
            var b=HandymanMod.Book;
            var vent=b==null?null:Climate.VentFor(b,p.ToVector3());
            if(vent!=null)return vent.Heat;
            double sky=Climate.Sky(w,p);
            return w.IsOpenSkyAbove(p.x,p.y+1,p.z)?sky:Climate.Shell(w,p,Climate.DepthAt(w,p),sky);
        }
        static PowerItem Node(ColdPart outlet){return PowerManager.Instance.GetPowerItemByWorldPos(At(outlet));}
        internal static bool Live(UtilityBook b,ColdPart p){
            var o=p.Is(FoodMath.Outlet)?p:b.OutletOf(p);
            var node=o==null?null:Node(o);
            return node!=null && node.IsPowered;
        }

        internal static void Tick(){
            var b=HandymanMod.Book;var w=GameManager.Instance.World;
            if(faulty || b==null || w==null || PowerManager.Instance==null || Time.time<due)return;
            due=Time.time+1;
            try{
                double now=w.worldTime/1000.0,hours=now-clock;
                if(Double.IsNaN(clock))hours=0;
                clock=now;
                if(hours<0 || hours>1){b.Jump(hours);hours=0;HandymanMod.Changed=true;}
                Prune(w,b);
                Step(w,b,hours);
                if(Food.On)Visit(w,b,now,turn);
                turn=(turn+1)%Round;
            }catch(Exception e){
                faulty=true;
                Debug.LogWarning("[Handyman] Fridges and spoiling stopped until the next start. No food will spoil. "+e);
            }
        }
        static void Prune(World w,UtilityBook b){
            foreach(var p in b.Cold.ToArray()){
                if(w.GetChunkFromWorldPos(At(p))==null)continue;
                string kind;
                if(!Kinds.TryGetValue(w.GetBlock(At(p)).type,out kind) || kind!=p.Kind)Gone(At(p));
            }
        }
        // Works for fridges out of sight too, because circuits run everywhere.
        internal static void Step(World w,UtilityBook b,double hours){
            foreach(var p in b.Cold){
                if(p.Is(FoodMath.Outlet))continue;
                if((turn+p.X+p.Z)%10==0 && w.GetChunkFromWorldPos(At(p))!=null && w.GetBiome(p.X,p.Z)!=null)p.Air=Around(w,At(p));
                bool live=Live(b,p);
                FoodMath.Step(p,live,hours);
                if(p.Heat<=FoodMath.Safe(p.Kind))p.Told=false;
                else if(!p.Told){
                    p.Told=true;
                    b.Notify(p.Owner,"Your "+(p.Is(FoodMath.Freezer)?"freezer":"fridge")+" near "+HandymanMod.Key(At(p))+" is getting warm. "+(b.OutletOf(p)==null?"It is not plugged in.":live?"It cannot keep up with the heat.":"Its outlet has no power."));
                }
                if(hours>0)HandymanMod.Changed=true;
            }
            foreach(var o in b.Cold.Where(p=>p.Is(FoodMath.Outlet))){
                var node=Node(o);
                if(node==null)continue;
                int watts=FoodMath.Idle+b.PluggedInto(o).Where(p=>p.On).Sum(p=>FoodMath.Watts(p.Kind));
                if(node.RequiredPower==watts)continue;
                node.RequiredPower=(ushort)watts;
                node.SendHasLocalChangesToRoot();
            }
        }
        // Looks into one part of the loaded chunks. Containers somebody has open wait until they are closed.
        internal static void Visit(World w,UtilityBook b,double now,int part){
            var random=w.GetGameRandom();
            foreach(var chunk in w.ChunkCache.GetChunkArrayCopySync()){
                if(chunk==null || Math.Abs(chunk.X*7+chunk.Z)%Round!=part)continue;
                foreach(var t in chunk.GetTileEntities().list.ToArray()){
                    var made=t as TileEntityComposite;
                    var store=made==null?null:made.GetFeature<TEFeatureStorage>();
                    if(store==null || store.ItemGrid==null || !(made.PlayerPlaced || store.ItemGrid.PlayerOwned))continue;
                    var p=made.ToWorldPos();
                    var box=b.ColdAt(p.x,p.y,p.z);
                    if(!Food.Any(store.ItemGrid)){if(box!=null)box.Aged=0;else b.Clear(p.x,p.y,p.z);continue;}
                    if(LockManager.Instance.IsLockedServer(store,0))continue;
                    double hours;
                    if(box!=null){hours=Math.Min(box.Aged,FoodMath.Longest*4);box.Aged=0;}
                    else{hours=b.Since(p.x,p.y,p.z,now);if(hours>0)hours*=FoodMath.Rate(Around(w,p));}
                    HandymanMod.Changed=true;
                    Food.Age(store.ItemGrid,hours,()=>random.RandomDouble);
                }
            }
        }
        // Lamps: 1 plugged into a live outlet, 2 compressor running, 4 too warm. B is the temperature, or the plugs in use.
        internal static GridReading Read(UtilityBook b,ColdPart p){
            var r=new GridReading();
            bool live=Live(b,p);
            if(p.Is(FoodMath.Outlet)){
                r.B=b.PluggedInto(p).Count();r.Lamps=live?1:0;
                var node=Node(p);r.Watts=live && node!=null?node.RequiredPower:0;
                return r;
            }
            r.A=(float)((p.Heat+20)/100);r.B=(float)p.Heat;
            r.Watts=live && p.On?FoodMath.Watts(p.Kind):0;
            r.Lamps=(live?1:0)|(live && p.On?2:0)|(p.Heat>FoodMath.Safe(p.Kind)?4:0);
            if(b.OutletOf(p)==null)r.C=1;
            return r;
        }
        internal static string Say(Vector3i at){
            GridReading r;
            if(!GridMotion.Latest.TryGetValue(at,out r))return "";
            return "\n"+Mathf.RoundToInt(r.B)+"°F, "+(r.C>0?"needs a wall outlet within "+FoodMath.Reach+" m":(r.Lamps&1)==0?"no power":(r.Lamps&2)!=0?"cooling, "+r.Watts+" W":"cold enough, resting");
        }
    }

    // An ordinary container that also has a thermometer and a plug.
    [Preserve]
    public class BlockColdStore:BlockCompositeTileEntity {
        public override string GetActivationText(WorldBase w,BlockValue v,Vector3i p,EntityAlive who){
            string text=base.GetActivationText(w,v,p,who);
            return String.IsNullOrEmpty(text)?text:text+Cold.Say(Prompt.Parent(p,v));
        }
        public override void OnBlockEntityTransformAfterActivated(WorldBase w,Vector3i p,BlockValue v,BlockEntityData e){
            base.OnBlockEntityTransformAfterActivated(w,p,v,e);
            GridMotion.Placement(p,e);
        }
        public override void OnBlockRemoved(WorldBase w,Chunk c,Vector3i p,BlockValue v){base.OnBlockRemoved(w,c,p,v);if(!v.ischild)Cold.Gone(p);}
    }
    // Wired like a light. Appliances within reach plug themselves in.
    [Preserve]
    public class BlockOutlet:BlockPowered {
        public override string GetActivationText(WorldBase w,BlockValue v,Vector3i p,EntityAlive who){
            GridReading r;
            string text=v.Block.GetLocalizedBlockName();
            if(!GridMotion.Latest.TryGetValue(p,out r))return text;
            return text+"\n"+Mathf.RoundToInt(r.B)+" of "+FoodMath.Plugs+" plugs in use, "+((r.Lamps&1)!=0?r.Watts+" W":"no power");
        }
        public override void OnBlockEntityTransformAfterActivated(WorldBase w,Vector3i p,BlockValue v,BlockEntityData e){
            base.OnBlockEntityTransformAfterActivated(w,p,v,e);
            GridMotion.Placement(p,e);
        }
        public override void OnBlockRemoved(WorldBase w,Chunk c,Vector3i p,BlockValue v){base.OnBlockRemoved(w,c,p,v);if(!v.ischild)Cold.Gone(p);}
    }
}
