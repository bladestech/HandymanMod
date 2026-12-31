using System.Linq;
using HarmonyLib;

namespace Handyman {
    // Stops power at a meter whose line is closed or unpaid. The server's rule HmShutOff turns this off.
    static class MeterGate {
        internal static bool Rule(string name){
            var b=Block.GetBlockByName("hmThermostat",false);
            string text;
            return b==null || !b.Properties.Values.TryGetValue(name,out text) || text!="false";
        }
        internal static void Reset(){UtilityBook.ShutOff=Rule("HmShutOff");held=null;Crew.Reset();}
        static UtilityBook held; // The book as it was when accounting stopped.
        internal static void Hold(UtilityBook b){
            if(b==null)return;
            held=b;Stir();
        }
        internal static void Release(){Stir();held=null;}
        // Every sold line has to be worked out again.
        static void Stir(){
            if(held==null)return;
            foreach(var c in held.Contracts.Where(c=>c.Status==ServiceAgreementStatus.Accepted)){
                var node=HandymanMod.MeterNode(c.MeterId);
                if(node!=null)node.SendHasLocalChangesToRoot();
            }
        }
        // Without a book nothing can be billed, so sold lines are off and closed ones stay closed.
        internal static bool Shut(string key){
            if(HandymanMod.Book!=null)return HandymanMod.Book.Closed(key);
            if(held==null || !UtilityBook.ShutOff)return false;
            var c=held.OpenAt(key);
            return held.Closed(key) || c!=null && c.Status==ServiceAgreementStatus.Accepted;
        }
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
                if(HandymanMod.Worn(__instance.BlockID)!=HandymanMod.MeterBlock || !Shut(HandymanMod.Key(__instance.Position)))return true;
                __instance.HandleDisconnect();
                return false;
            }
        }
    }
}
