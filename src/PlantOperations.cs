using System;
using System.Linq;
using HarmonyLib;

namespace Handyman {
    public static class PlantOperations {
        public static void Register(UtilityBook book,World world,Vector3i pos,PlatformUserIdentifierAbs actor,string name) {
            var tile=world.GetTileEntity(pos) as TileEntityPowerSource;
            if(tile==null || actor==null || tile.GetOwner()==null || !tile.IsOwner(actor))
                throw new InvalidOperationException("Only the owner of the industrial generator can register it.");
            if(world.GetBlock(pos).type!=HandymanMod.GeneratorBlock)throw new InvalidOperationException("Industrial generator required.");
            book.RegisterUnit(actor.CombinedString,name,pos.x,pos.y,pos.z);
        }
        static PowerGenerator Resolve(PlantUnit unit){
            var p=new Vector3i(unit.X,unit.Y,unit.Z);
            var g=PowerManager.Instance.GetPowerItemByWorldPos(p) as PowerGenerator;
            if(g==null || g.BlockID!=HandymanMod.GeneratorBlock)return null;
            var tile=g.TileEntity as TileEntityPowerSource;
            if(tile!=null && (tile.GetOwner()==null || tile.GetOwner().CombinedString!=unit.Owner))return null;
            return g;
        }
        static int Available(PowerGenerator g){
            if(g==null || !g.IsOn || g.CurrentFuel==0 || g.Children.Count>=9)return 0;
            return Math.Max(0,g.MaxOutput-g.LastPowerUsed);
        }
        public static string Plan(UtilityBook book,string actor,string name,string[] loads){
            var banks=book.Plant(actor,name).Select(Resolve).ToArray();
            return PlanPreview.Describe(banks.Select(Available).ToArray(),loads,banks.Select(g=>g==null?0:Math.Max(0,9-g.Children.Count)).ToArray());
        }
        public static string Bank(UtilityBook book,string actor,string name,int number){
            var units=book.Plant(actor,name).ToArray();
            if(number<1 || number>units.Length)throw new InvalidOperationException("No bank at that index. Check /hm plant <name>.");
            var unit=units[number-1];
            var g=Resolve(unit);
            string prefix="B"+number+" at "+unit.X+","+unit.Y+","+unit.Z;
            if(g==null)return prefix+" unavailable.";
            return prefix+" | "+(g.IsOn?"on":"off")+" | fuel "+g.CurrentFuel+" | "+g.LastPowerUsed+"/"+g.MaxOutput+" W | "+g.Children.Count+"/9 wires | "+Available(g)+" W for new direct loads.";
        }
        public static string Summary(UtilityBook book,string actor,string name) {
            int banks=0,running=0,unavailable=0,empty=0;
            long rated=0,draw=0,online=0,fuel=0;
            foreach(var unit in book.Plant(actor,name)){
                banks++;
                var g=Resolve(unit);
                if(g==null){unavailable++;continue;}
                rated+=g.MaxOutput;
                fuel+=g.CurrentFuel;
                if(g.CurrentFuel==0)empty++;
                if(!g.IsOn)continue;
                running++;online+=g.MaxOutput;draw+=g.LastPowerUsed;
            }
            if(banks==0)throw new InvalidOperationException("No matching plant. Check /hm plants.");
            return name+" | "+running+"/"+banks+" running | "+draw+" W drawn, "+online+" W switched on, "+rated+" W installed | fuel "+fuel+" | "+empty+" empty, "+unavailable+" missing. Independent lines.";
        }
    }

    [HarmonyPatch(typeof(BlockPowerSource),"OnBlockRemoved")]
    static class BankGone {
        static void Prefix(Vector3i __2,BlockValue __3){
            var b=HandymanMod.Book;
            if(b!=null && __3.type==HandymanMod.GeneratorBlock && !__3.ischild && b.DestroyUnit(__2.x,__2.y,__2.z))
                HandymanMod.Flush();
        }
    }
}
