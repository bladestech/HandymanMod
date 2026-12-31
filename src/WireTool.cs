using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Handyman {
    // Lets the game's own wire tool join plant machines. The stock game refuses a wire into a power source,
    // so these wires are kept by the mod and the server decides what each one means. Runs on every client.
    static class WireTool {
        enum Kind {None,Source,Board}
        static Kind Of(TileEntityPowered t){
            if(t==null || t.GetChunk()==null)return Kind.None;
            var b=t.GetChunk().GetBlock(t.localChunkPos).Block;
            string name=b==null?null:HandymanMod.Worn(b.GetBlockName());
            return name=="hmSwitchboard"?Kind.Board:name=="hmIndustrialGenerator" || name=="hmGridSolar" || name=="hmGridBattery"?Kind.Source:Kind.None;
        }
        static bool Is(TileEntityPowered t,string name){
            var b=t==null || t.GetChunk()==null?null:t.GetChunk().GetBlock(t.localChunkPos).Block;
            return b!=null && HandymanMod.Worn(b.GetBlockName())==name;
        }
        static bool Joins(TileEntityPowered a,TileEntityPowered b){
            var x=Of(a);var y=Of(b);
            return x!=Kind.None && y!=Kind.None && !(x==Kind.Board && y==Kind.Board);
        }
        [HarmonyPatch(typeof(TileEntityPowerSource),"CanHaveParent")]
        internal static class Allow {
            static void Postfix(TileEntityPowerSource __instance,IPowered __0,ref bool __result){if(Joins(__instance,__0 as TileEntityPowered))__result=true;}
        }
        [HarmonyPatch(typeof(TileEntityPowered),"SetParentWithWireTool")]
        internal static class Connect {
            static bool Prefix(TileEntityPowered __instance,IPowered __0){
                var from=__0 as TileEntityPowered;
                if(!Joins(__instance,from) && !(from!=null && Is(__instance,"hmTransferSwitch")))return true;
                XUiC_Console.Send("wire",__instance.ToWorldPos(),"wire:"+HandymanMod.Key(from.ToWorldPos()));
                return false;
            }
        }
        [HarmonyPatch(typeof(TileEntityPowered),"RemoveParentWithWiringTool")]
        internal static class Disconnect {
            static bool Prefix(TileEntityPowered __instance){
                if(!Is(__instance,"hmTransferSwitch") && (Of(__instance)!=Kind.Source || !DuctView.Wired(__instance.ToWorldPos())))return true;
                XUiC_Console.Send("wire",__instance.ToWorldPos(),"unwire");
                return false;
            }
        }
        // The stock tool ignores every part of a large machine except its base block. Aim anywhere on ours instead.
        static Vector3i? Lower(ItemActionData data){
            var who=data.invData.holdingEntity as EntityPlayerLocal;
            var hit=who==null?null:who.HitInfo;
            var w=GameManager.Instance.World;
            if(hit==null || !hit.bHitValid || w==null)return null;
            var was=hit.hit.blockPos;
            var v=w.GetBlock(was);
            if(!v.ischild || !(v.Block is BlockPowered) || !v.Block.GetBlockName().StartsWith("hm",StringComparison.Ordinal))return null;
            hit.hit.blockPos=Prompt.Parent(was,v);
            return was;
        }
        static void Restore(ItemActionData data,Vector3i? was){
            if(was!=null)((EntityPlayerLocal)data.invData.holdingEntity).HitInfo.hit.blockPos=was.Value;
        }
        [HarmonyPatch(typeof(ItemActionConnectPower),"OnHoldingUpdate")]
        internal static class AimConnect {
            static void Prefix(ItemActionData __0,out Vector3i? __state){__state=Lower(__0);}
            static void Finalizer(ItemActionData __0,Vector3i? __state){Restore(__0,__state);}
        }
        [HarmonyPatch(typeof(ItemActionDisconnectPower),"OnHoldingUpdate")]
        internal static class AimDisconnect {
            static void Prefix(ItemActionData __0,out Vector3i? __state){__state=Lower(__0);}
            static void Finalizer(ItemActionData __0,Vector3i? __state){Restore(__0,__state);}
        }
        internal static readonly Type[] Patches={typeof(Allow),typeof(Connect),typeof(Disconnect),typeof(AimConnect),typeof(AimDisconnect)};
    }
}
