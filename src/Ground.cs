using System;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace Handyman {
    // Client side. The game paints the ground from a table of texture layers, each with one weight for every biome.
    // This adds a snow layer for the forest alone. Its noise decides where snow lies first, so patches appear, grow and join.
    static class Ground {
        const float Edge=5; // How crisp the rim of a patch is.
        static float shown;
        static MicroSplatProceduralTextureConfig.Layer snow;
        static Vector4[] stock; // Every other layer's own weights, in order after ours.
        internal static float Shown {get{return shown;}}
        internal static bool Ready {get{var t=VoxelMeshTerrain.msProcData;return t!=null && snow!=null && t.layers.Contains(snow);}}
        // Before any ground material is made, because each one remembers how many layers there are.
        [HarmonyPatch(typeof(VoxelMeshTerrain),"InitMicroSplat")]
        internal static class Table {
            static void Postfix(){
                try{Add();}catch(Exception e){Debug.LogWarning("[Handyman] Forest snow is off. "+e);}
            }
        }
        static void Add(){
            var t=VoxelMeshTerrain.msProcData;
            if(t==null || t.layers==null || t.layers.Count>=31 || Ready)return;
            // The snow biome's own flat ground. Steep rock stays bare, as it does there.
            var like=t.layers.LastOrDefault(l=>l.biomeWeights==new Vector4(1,0,0,0));
            if(like==null || !t.layers.Any(l=>l.biomeWeights==new Vector4(0,1,0,0))){Debug.LogWarning("[Handyman] The game's ground table has changed. Forest snow is off.");return;}
            snow=like.Copy();
            snow.weight=1;snow.heightActive=false;snow.biomeWeights=snow.biomeWeights2=Vector4.zero;
            snow.noiseActive=true;snow.noiseFrequency=17;snow.noiseOffset=5;snow.noiseRange=new Vector2(-Edge,0);
            stock=t.layers.Select(l=>l.biomeWeights).ToArray();
            t.layers.Insert(0,snow); // Earlier layers cover later ones.
            shown=0;
            VoxelMeshTerrain.msProcCurveTex=t.GetCurveTexture();
            VoxelMeshTerrain.msProcParamTex=t.GetParamTexture();
        }
        internal static void Set(float cover){
            cover=Mathf.Clamp01(cover);
            if(GameManager.IsDedicatedServer)return;
            if(Ready)Frost.Set(cover);
            if(cover==shown || Mathf.Abs(cover-shown)<.01f && cover>0 && cover<1 || !Ready)return;
            float bare=Mathf.Lerp(.85f,.28f,cover*2); // Noise above this is white. Patches are full grown halfway.
            snow.noiseRange=new Vector2(-bare*Edge,(1-bare)*Edge);
            snow.biomeWeights=new Vector4(0,cover>0?1:0,0,0);
            // From then on the patches stay, and the ground between them fades to white until nothing is left bare.
            var layers=VoxelMeshTerrain.msProcData.layers;
            float fill=Mathf.SmoothStep(0,1,(cover-.5f)*2);
            for(int i=0;i<stock.Length && i+1<layers.Count;i++){
                var w=stock[i];
                w.y=stock[i].y*(1-fill)+(layers[i+1].textureIndex==snow.textureIndex?stock[i].x*fill:0); // Forest column, then snow column.
                layers[i+1].biomeWeights=w;
            }
            VoxelMeshTerrain.msProcData.GetParamTexture(); // Rewrites the texture every ground material already uses.
            shown=cover;
        }
        internal static void Reset(){Frost.Reset();Set(0);}
    }
}
