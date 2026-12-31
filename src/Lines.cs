using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Handyman {
    // The game shows wires only while a wire tool is in hand. Lines that touch a transmission pole
    // stay in view, hang in a curve and use heavier cable. All other wiring keeps its stock look.
    public static class Lines {
        const float StockDip=.25f,StockRadius=.01f,Radius=.024f;

        // A tight span on a short drop, and about two blocks of sag on the longest.
        public static float Sag(float length){return Mathf.Clamp(length*.022f,.06f,2.2f);}

        static bool Pole(World world,Vector3i at){
            var b=world.GetBlock(at).Block;
            return b!=null && HandymanMod.Worn(b.GetBlockName())=="hmTransmissionPole";
        }
        [HarmonyPatch(typeof(TileEntityPowered),"DrawWires")]
        internal static class Hang {
            static void Postfix(TileEntityPowered __instance,List<IWireNode> ___currentWireNodes){
                if(GameManager.IsDedicatedServer || ___currentWireNodes==null || ___currentWireNodes.Count==0)return;
                var world=GameManager.Instance.World;
                if(world==null)return;
                bool from=Pole(world,__instance.ToWorldPos());
                foreach(var node in ___currentWireNodes){
                    var end=node.GetEndPosition(); // The other machine's block position, set by the game.
                    bool line=from || Pole(world,new Vector3i(Mathf.RoundToInt(end.x),Mathf.RoundToInt(end.y),Mathf.RoundToInt(end.z)));
                    var wire=node as FastWireNode;
                    if(line){
                        float length=Vector3.Distance(node.GetStartPosition()+node.GetStartPositionOffset(),end+node.GetEndPositionOffset());
                        node.SetWireDip(Sag(length));
                        node.SetWireRadius(Radius);
                        node.BuildMesh();
                        node.SetWireCanHide(false);
                        node.SetVisible(true);
                    }else if(wire!=null && !wire.meshCollider.enabled){
                        // This cable carried a line until another one was cut and the list moved up.
                        node.SetWireDip(StockDip);
                        node.SetWireRadius(StockRadius);
                        node.BuildMesh();
                    }
                    // A line is only for looking at. It must not get in the way of building or aiming.
                    if(wire!=null)wire.meshCollider.enabled=!line;
                }
            }
        }
        // Cables are shared from a pool, and electric fences need the collider back.
        [HarmonyPatch(typeof(FastWireNode),"Reset")]
        internal static class Recycle {
            static void Postfix(FastWireNode __instance){if(__instance.meshCollider!=null)__instance.meshCollider.enabled=true;}
        }
    }
}
