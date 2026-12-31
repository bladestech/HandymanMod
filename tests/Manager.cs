using System;
using System.Reflection;
using Handyman;
using UnityEngine;

// Starts on a copy that the manager app installed, configured, switched off and on again. The game must agree with it.
public class ManagerLab : IModApi {
    static object Of(Type t,string name){
        var f=t.GetField(name,BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public);
        if(f==null)throw new Exception("no field "+t.Name+"."+name);
        return f.GetValue(null);
    }
    static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);Debug.Log("[lab] ok manager: "+msg);}
    public void InitMod(Mod m){if(GamePrefs.GetString(EnumGamePrefs.GameName)=="HandymanAlphaLab")ModEvents.GameStartDone.RegisterHandler(Start);}
    void Start(ref ModEvents.SGameStartDoneData data){
        try{
            Check(ModManager.ModLoaded("Handyman"),"the installed copy loads");
            Check(!ModManager.ModLoaded("Decoy"),"a switched off mod does not");
            var air=typeof(HandymanMod).Assembly.GetType("Handyman.Air",true);
            air.GetMethod("Rule",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null); // Reads the settings, as a player's game does.
            var outdoors=typeof(HandymanMod).Assembly.GetType("Handyman.Outdoors",true);
            Check(Convert.ToDouble(Of(air,"roof"))==22,"roof protection is 22");
            Check(!(bool)Of(air,"rests"),"the comfort bonus is off");
            Check((bool)Of(outdoors,"on"),"seasons are on");
            Check(Convert.ToInt32(Of(outdoors,"length"))==14,"seasons last 14 days");
            Debug.Log("[lab] PASS");Application.Quit(0);
        }catch(Exception e){Debug.LogError("[lab] FAIL "+e);Application.Quit(1);}
    }
}
