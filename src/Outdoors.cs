using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Scripting;

namespace Handyman {
    // Server side of the seasons. The game sends the finished temperature to every player and picks rain or snow from it.
    static class Outdoors {
        static bool on;
        static int length=7;
        static readonly Dictionary<string,double> eased=new Dictionary<string,double>();
        static double settled=-1;
        internal static bool On {get{return on && HandymanMod.Book!=null;}}
        internal static int Length {get{return length;}}
        internal static void Reset(){
            eased.Clear();settled=-1;on=false;length=7;
            var b=Block.GetBlockByName("hmThermostat",false);
            if(b==null)return;
            string text;int n;
            on=b.Properties.Values.TryGetValue("HmSeasons",out text) && text=="true";
            if(b.Properties.Values.TryGetValue("HmSeasonDays",out text)){
                if(Int32.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out n) && n>=1 && n<=100)length=n;
                else Debug.LogWarning("[Handyman] HmSeasonDays must be 1 to 100. Using 7.");
            }
        }
        // Days since the world began, moved along when an admin picks a season.
        internal static double Days {get{
            var w=GameManager.Instance.World;
            double d=w==null?0:(double)w.worldTime/24000;
            return d+(HandymanMod.Book==null?0:HandymanMod.Book.SeasonShift);
        }}
        internal static int Season {get{return On?Seasons.Index(Seasons.Year(Days,length)):SeasonHud.None;}}
        internal static string Now {get{return On?Seasons.Say(Days,length):"";}}
        internal static void Pick(int season){
            var b=HandymanMod.Book;
            double year=4.0*length,at=Days%year;
            b.SeasonShift+=(season*length+Math.Floor(length/2.0)-Math.Floor(at)+year)%year;
            eased.Clear();settled=-1; // A new date is not elapsed weather.
            HandymanMod.Changed=true;
        }
        static string Name(WeatherManager.BiomeWeather w){return w.biomeDefinition==null?null:w.biomeDefinition.m_sBiomeName;}
        static string Group(WeatherManager.BiomeWeather w){return w.biomeDefinition.currentWeatherGroup==null?null:w.biomeDefinition.currentWeatherGroup.name;}
        // Tells each player once when a season is about to change, and again when it does.
        internal static bool Announce(UtilityBook b){
            if(!On)return false;
            bool any=false;
            foreach(var p in Commands.Online()){
                if(!p.Ready)continue;
                var a=b.For(p.Id.CombinedString);
                string key,text=Seasons.Notice(Days,length,a.Season,out key);
                if(text==null)continue;
                a.Season=key;any=true;p.Toast(text);
            }
            return any;
        }
        // Snow on the forest floor builds up and melts with the weather.
        internal static double Cover {get{
            var n=HandymanMod.Book==null?null:HandymanMod.Book.Norms.FirstOrDefault(x=>x.Biome=="pine_forest");
            return !On || n==null?0:n.Snow;
        }}
        internal static void Tick(){
            if(!On || WeatherManager.Instance==null)return;
            double now=Days,hours=settled<0?0:Math.Max(0,Math.Min(6,(now-settled)*24));
            settled=now;
            var w=WeatherManager.Instance.biomeWeather.FirstOrDefault(x=>Name(x)=="pine_forest");
            if(w==null || WeatherManager.inWeatherGracePeriod)return;
            var b=HandymanMod.Book;
            var n=b.Norms.FirstOrDefault(x=>x.Biome=="pine_forest");
            double t=w.parameterFinals[(int)BiomeDefinition.Probabilities.ProbType.Temperature];
            if(n==null)b.Norms.Add(n=new UtilityBook.Norm{Biome="pine_forest",Heat=t});
            double was=n.Snow;
            n.Snow=Seasons.Settle(n.Snow,t,w.parameterFinals[(int)BiomeDefinition.Probabilities.ProbType.Precipitation],hours);
            if(n.Snow!=was)HandymanMod.Changed=true;
        }

        [HarmonyPatch(typeof(WeatherManager.BiomeWeather),"CalcGlobalTemperature")]
        static class Temperature {
            static void Postfix(WeatherManager.BiomeWeather __instance,float __0,float __1,ref float __2){
                string biome=Name(__instance);
                if(!On || biome==null)return;
                double t=Seasons.Temperature(biome,Group(__instance),Days,length,__0,__1),was;
                if(Double.IsNaN(t)){eased.Remove(biome);return;}
                // A front moves in over half a minute rather than at once.
                if(eased.TryGetValue(biome,out was))t=was+(t-was)*(1-Math.Exp(-Time.deltaTime/15));
                eased[biome]=t=Seasons.Bound(biome,__0,t);
                __2=(float)t;
            }
        }
        [HarmonyPatch(typeof(WeatherManager.BiomeWeather),"SetWeather",new[]{typeof(int),typeof(float)})]
        static class Forecast {
            static void Prefix(WeatherManager.BiomeWeather __instance,ref float __1){
                if(On && WeatherManager.forceSimRandom<0)__1=(float)Seasons.Forecast(Name(__instance),Seasons.Year(Days,length),__1);
            }
        }
    }

    // Client side. Names the season after the temperature at the top of the screen. It joins the game's own text, so
    // it follows that text wherever another mod puts it.
    static class SeasonHud {
        internal const int None=4;
        internal static int Shown=None;
        static readonly string[] colours={"F2C14E","E08A3C","A8D8F0","9CCB6B"};
        internal static string Join(string heat,int season){
            if(season<0 || season>=None)return heat;
            string name="["+colours[season]+"]"+Seasons.Names[season]; // The game closes the last colour itself.
            return String.IsNullOrEmpty(heat)?name:heat+"[-]     "+name;
        }
        [HarmonyPatch(typeof(XUiC_CompassWindow),"GetBindingValueInternal")]
        internal static class Show {
            static void Postfix(ref string __0,string __1){if(__1=="outsidetemp")__0=Join(__0,Shown);}
        }
    }

    [Preserve]
    public class ConsoleCmdHmSeason:ConsoleCmdAbstract {
        public override string[] getCommands(){return new[]{"hmseason"};}
        public override string getDescription(){return "Shows the season, or changes it: hmseason summer|autumn|winter|spring";}
        public override string getHelp(){return "hmseason shows the season. hmseason winter moves the calendar to the middle of winter.";}
        public override void Execute(List<string> args,CommandSenderInfo sender){
            var console=SingletonMonoBehaviour<SdtdConsole>.Instance;
            if(!Outdoors.On){console.Output("Seasons are off, or this is not the server.");return;}
            if(args.Count>0){
                int i=Array.FindIndex(Seasons.Names,n=>n.Equals(args[0],StringComparison.OrdinalIgnoreCase));
                if(args[0].Equals("fall",StringComparison.OrdinalIgnoreCase))i=1;
                if(i<0){console.Output("Use summer, autumn, winter or spring.");return;}
                Outdoors.Pick(i);
            }
            console.Output(Outdoors.Now);
        }
    }
}
