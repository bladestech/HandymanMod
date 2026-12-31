using HarmonyLib;

namespace Handyman {
    // Stops power at a meter whose line is closed or unpaid. The server's rule HmShutOff turns this off.
    static class MeterGate {
        internal static bool Rule(string name){
            var b=Block.GetBlockByName("hmThermostat",false);
            string text;
            return b==null || !b.Properties.Values.TryGetValue(name,out text) || text!="false";
        }
        internal static void Reset(){UtilityBook.ShutOff=Rule("HmShutOff");}
        internal static void Tick(UtilityBook b){
            foreach(var key in b.TakeFlipped()){
                HandymanMod.Changed=true;
                var node=HandymanMod.MeterNode(key);
                if(node!=null)node.SendHasLocalChangesToRoot();
            }
        }
        [HarmonyPatch(typeof(PowerItem),"HandlePowerReceived")]
        static class Gate {
            static bool Prefix(PowerItem __instance){
                if(HandymanMod.Book==null || __instance.BlockID!=HandymanMod.MeterBlock || !HandymanMod.Book.Closed(HandymanMod.Key(__instance.Position)))return true;
                __instance.HandleDisconnect();
                return false;
            }
        }
    }
}
