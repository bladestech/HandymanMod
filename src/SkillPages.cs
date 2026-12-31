using System;
using HarmonyLib;

namespace Handyman {
    // The game's crafting skill page has a pager that is always hidden, because no stock skill needs more than five rows.
    // Electrician does with our tiers. Turn it on for lists that do not fit and leave every other page alone. Runs on every client.
    static class SkillPages {
        static int Rows(XUiC_SkillCraftingInfoWindow w){
            var skill=w==null?null:w.CurrentSkill;
            var kind=skill==null?null:skill.ProgressionClass;
            return kind==null || kind.DisplayDataList==null?0:kind.DisplayDataList.Count;
        }
        static bool Long(XUiC_SkillCraftingInfoWindow w){return w!=null && w.pager!=null && w.skillsPerPage>0 && Rows(w)>w.levelEntries.Count;}
        [HarmonyPatch(typeof(XUiC_SkillCraftingInfoWindow),"SkillChanged")]
        internal static class Count {
            static void Postfix(XUiC_SkillCraftingInfoWindow __instance){
                if(Long(__instance))__instance.pager.SetLastPageByElementsAndPageLength(Rows(__instance),__instance.skillsPerPage);
            }
        }
        [HarmonyPatch(typeof(XUiC_SkillCraftingInfoWindow),"GetBindingValueInternal")]
        internal static class Show {
            static void Postfix(XUiC_SkillCraftingInfoWindow __instance,ref string __0,string __1){
                if(__1=="showPaging" && Long(__instance))__0="true";
            }
        }
        // The last row makes room for the pager.
        [HarmonyPatch(typeof(XUiC_SkillCraftingInfoEntry),"GetBindingValueInternal")]
        internal static class Row {
            static void Postfix(XUiC_SkillCraftingInfoEntry __instance,ref string __0,string __1){
                if(__1!="nothiddenbypager")return;
                var w=__instance.GetParentByType<XUiC_SkillCraftingInfoWindow>();
                if(Long(w) && w.levelEntries.IndexOf(__instance)>=w.skillsPerPage)__0="false";
            }
        }
        internal static readonly Type[] Patches={typeof(Count),typeof(Show),typeof(Row)};
    }
}
