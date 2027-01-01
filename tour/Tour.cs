using System;
using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;

// Walks a player straight from the main menu into the show plant. Not part of the released mod.
public class Tour:IModApi {
    string dir;
    Vector3i o;
    bool entered,arrived;
    public void InitMod(Mod m){
        dir=m.Path;
        if(!File.Exists(Path.Combine(dir,"site.txt")) || GameManager.IsDedicatedServer)return;
        var p=File.ReadAllLines(Path.Combine(dir,"site.txt"))[0].Split(',').Select(Int32.Parse).ToArray();
        o=new Vector3i(p[0],p[1],p[2]);
        ModEvents.MainMenuOpened.RegisterHandler(Menu);
        ModEvents.PlayerSpawnedInWorld.RegisterHandler(Spawned);
    }
    void Menu(ref ModEvents.SMainMenuOpenedData d){
        if(entered)return; // Leaving the plant returns to the normal menu.
        entered=true;
        ThreadManager.StartCoroutine(Enter());
    }
    IEnumerator Enter(){
        yield return new WaitForSecondsRealtime(3);
        Debug.Log("[tour] discord prompt open "+LocalPlayerUI.PlayerUIs.Any(u=>u!=null && u.windowManager!=null && (u.windowManager.IsWindowOpen(XUiC_DiscordInfo.ID) || u.windowManager.IsWindowOpen(XUiC_DiscordLogin.ID)))+", off "+GamePrefs.GetBool(EnumGamePrefs.DiscordDisabled));
        GamePrefs.Set(EnumGamePrefs.GameWorld,"Navezgane");
        GamePrefs.Set(EnumGamePrefs.GameName,"HandymanPowerPlant");
        GamePrefs.Set(EnumGamePrefs.GameMode,"GameModeSurvival");
        GamePrefs.Set(EnumGamePrefs.BuildCreate,true);
        GamePrefs.Set(EnumGamePrefs.ServerEnabled,false);
        Debug.Log("[tour] entering "+SingletonMonoBehaviour<ConnectionManager>.Instance.StartServers("",true));
        // The game waits on its Spawn button here. You are moved to the plant right after, so press it.
        for(int i=0;i<600 && !arrived;i++){
            yield return new WaitForSecondsRealtime(.5f);
            // There is no player yet, so look for the window in every open interface.
            var ui=LocalPlayerUI.PlayerUIs.FirstOrDefault(u=>u!=null && u.xui!=null && u.windowManager!=null && XUiC_SpawnSelectionWindow.IsOpenInUI(u));
            if(ui==null)continue;
            var window=XUiC_SpawnSelectionWindow.GetWindow(ui);
            if(window==null)continue;
            window.SpawnButtonPressed(SpawnMethod.NewRandomSpawn,-1);
            Debug.Log("[tour] spawn pressed");
        }
    }
    void Spawned(ref ModEvents.SPlayerSpawnedInWorldData d){
        if(arrived || GamePrefs.GetString(EnumGamePrefs.GameName)!="HandymanPowerPlant")return;
        arrived=true;
        ThreadManager.StartCoroutine(Arrive());
    }
    Vector3 At(float x,float y,float z){return new Vector3(o.x+x+.5f,o.y+1+y,o.z+z+.5f);}
    IEnumerator Arrive(){
        var me=GameManager.Instance.World.GetPrimaryPlayer();
        // A quiet site to look around in. This applies to the show plant only.
        GamePrefs.Set(EnumGamePrefs.MaxSpawnedZombies,0);
        GameStats.Set(EnumGameStats.IsSpawnEnemies,false);
        string seen=Path.Combine(dir,"seen");
        if(!File.Exists(seen)){
            // Start on the road, looking up at the gate. Wait for the first spawn to finish, then drop in from just above the road.
            // Arriving before the road has loaded sinks the player into it, so check the height and try again.
            yield return new WaitForSecondsRealtime(6);
            var gate=At(14,1.5f,-14);float road=o.y+1;int held=0;
            for(int i=0;i<40 && held<4;i++){
                var p=me.GetPosition();
                bool there=Mathf.Abs(p.x-gate.x)<4 && Mathf.Abs(p.z-gate.z)<4 && p.y>road-.1f && p.y<road+.5f && !me.IsStuck;
                if(there)held++;
                else{held=0;me.TeleportToPosition(gate,false,Vector3.zero);yield return new WaitForSecondsRealtime(2);}
                yield return new WaitForSecondsRealtime(1);
            }
            Debug.Log("[tour] at the gate "+(held>=4));
            if(held>=4)File.WriteAllText(seen,"");
        }
        Debug.Log("[tour] creative "+GameStats.GetBool(EnumGameStats.IsCreativeMenuEnabled)+" flying "+GameStats.GetBool(EnumGameStats.IsFlyingEnabled)+" enemies "+GameStats.GetBool(EnumGameStats.IsSpawnEnemies)+" up to "+GamePrefs.GetInt(EnumGamePrefs.MaxSpawnedZombies));
        Debug.Log("[tour] arrived, player owns the plant "+(Platform.PlatformManager.InternalLocalUserIdentifier.CombinedString==File.ReadAllText(Path.Combine(dir,"owner.txt")).Trim()));
        yield return new WaitForSecondsRealtime(2);
        // The site was built on a server with nobody watching, and the game can leave parts of it undrawn. Draw it all once.
        int drawn=0;
        for(int x=-8;x<=56;x+=16)for(int z=-56;z<=72;z+=16){
            var c=GameManager.Instance.World.GetChunkFromWorldPos(o+new Vector3i(x,0,z)) as Chunk;
            if(c!=null){c.NeedsRegeneration=true;drawn++;}
        }
        Debug.Log("[tour] redrew "+drawn+" sections");
        GameManager.ShowTooltip(me,"Welcome to NorthGrid. Follow the road in and press E on the switchboard.",false,false,0);
        if(!File.Exists(Path.Combine(dir,"photo")))yield break;
        yield return new WaitForSecondsRealtime(1);
        yield return Shoot("0_arrival");
        yield return Photos(me);
    }
    IEnumerator Photos(EntityPlayerLocal me){
        me.IsGodMode.Value=true;me.IsFlyMode.Value=true;me.IsNoCollisionMode.Value=true;
        yield return new WaitForSecondsRealtime(20);
        var w=GameManager.Instance.World;
        var shots=new[]{
            new{n="1_overview",a=At(52,24,-22),b=At(16,0,22),t=0},
            new{n="2_road",a=At(14,1.6f,-26),b=At(15,3,6),t=0},
            new{n="3_hall",a=At(12,1.7f,8),b=At(17,1.2f,20),t=0},
            new{n="4_switchboard",a=At(14,1.6f,17),b=At(14,1,20),t=0},
            new{n="5_generators",a=At(18,1.8f,17),b=At(24,.6f,11),t=0},
            new{n="6_solar",a=At(36,8,25),b=At(14,0,44),t=0},
            new{n="7_battery",a=At(31,1.7f,8),b=At(36,1,13),t=0},
            new{n="8_meter",a=At(18.6f,1.4f,-5.6f),b=At(19,1.1f,-4),t=0},
            new{n="4b_dials",a=At(14,1.75f,18.6f),b=At(14,1.65f,20),t=0},
            new{n="5b_panel",a=At(21.6f,1.7f,13),b=At(24,1.4f,13),t=0},
            new{n="8b_dial",a=At(19,1.2f,-5.1f),b=At(19,1.2f,-4),t=0},
            new{n="8c_breakers",a=At(6.1f,2.3f,17.4f),b=At(5,2,18),t=0},
            new{n="8d_pole",a=At(28,1.7f,-29),b=At(20.5f,5.6f,-13),t=0},
            new{n="8e_pole_top",a=At(17.5f,7,-13),b=At(21,6.6f,-18),t=0},
            new{n="h1_units",a=At(24,2.2f,-29.5f),b=At(26,.7f,-34),t=-1},
            new{n="h2_pump_close",a=At(26,1.5f,-32.2f),b=At(27,1,-34),t=-1},
            new{n="h3_ac_close",a=At(23,1.6f,-32.4f),b=At(24,.5f,-34),t=-1},
            new{n="h4_cabin",a=At(24,1.7f,-42),b=At(26.5f,1.6f,-37),t=-1},
            new{n="d1_duct_out",a=At(24.5f,2.6f,-30.5f),b=At(27,3.4f,-35),t=-1},
            new{n="d2_duct_in",a=At(28.6f,2.2f,-38),b=At(26,3.6f,-43),t=-1},
            new{n="d3_duct_close",a=At(26.6f,3,-40.6f),b=At(27,4,-42.4f),t=-1},
            new{n="h5_thermostat",a=At(25.2f,1.6f,-38.3f),b=At(25,1.5f,-36.6f),t=-1},
            new{n="h6_furnace",a=At(26.6f,1.7f,-39.6f),b=At(28,.9f,-42),t=-1},
            new{n="9_night",a=At(44,14,-18),b=At(18,0,14),t=22500},
            new{n="10_night_hall",a=At(12,1.7f,4),b=At(17,1.5f,20),t=22500}};
        string only=File.ReadAllText(Path.Combine(dir,"photo")).Trim();
        if(only=="site"){yield return Site(me);Debug.Log("[tour] PASS");Application.Quit();yield break;}
        w.SetTime(9000);
        foreach(var s in shots){
            if(only!="" && !System.Text.RegularExpressions.Regex.IsMatch(s.n,only))continue;
            if(s.t<0 && WeatherManager.forceTemperature<0){WeatherManager.forceTemperature=12;foreach(var c in Handyman.HandymanMod.Book.Climate)if(c.Kind=="thermostat")c.Target=88;yield return new WaitForSecondsRealtime(25);} // Hard frost starts the heating.
            if(s.t>0){WeatherManager.forceTemperature=-100;foreach(var c in Handyman.HandymanMod.Book.Climate)if(c.Kind=="thermostat")c.Target=70;}
            if(s.t>0 && w.IsDaytime())w.SetTime((ulong)s.t);
            var way=Quaternion.LookRotation(s.b-s.a).eulerAngles;
            float pitch=way.x>180?way.x-360:way.x;
            for(int i=0;i<30;i++){me.SetPosition(s.a-Vector3.up*1.62f,true);me.SetRotation(new Vector3(-pitch,way.y,0));yield return null;}
            yield return new WaitForSecondsRealtime(3.5f);
            yield return Shoot(s.n);
            foreach(var q in UnityEngine.Object.FindObjectsOfType<AudioSource>())if(q.isPlaying && q.clip!=null && System.Text.RegularExpressions.Regex.IsMatch(q.clip.name,"diesel|aircon|heatpump|furnace"))
                Debug.Log("[tour] heard at "+s.n+": "+q.clip.name+" volume "+q.volume.ToString("0.00")+" distance "+Vector3.Distance(q.transform.position,me.cameraTransform.position).ToString("0.0"));
        }
        if(only=="" || System.Text.RegularExpressions.Regex.IsMatch("d9_tool",only))yield return Tool(me);
        foreach(var u in new[]{new{n="11_ui_plant",page="plant",at=new Vector3i(14,1,20)},new{n="12_ui_meter",page="meter",at=new Vector3i(19,2,-4)},new{n="16_ui_climate",page="climate",at=new Vector3i(25,2,-37)},new{n="14_ui_breakers",page="lines",at=new Vector3i(14,1,20)},new{n="13_ui_company",page="company",at=Vector3i.zero}}){
            if(only!="" && !System.Text.RegularExpressions.Regex.IsMatch(u.n,only))continue;
            for(int i=0;i<10;i++){me.SetPosition(At(u.at.x,0,u.at.z-2),true);yield return null;}
            Handyman.XUiC_Console.Open(me,u.page,u.page=="company"?Vector3i.zero:o+u.at);
            yield return new WaitForSecondsRealtime(4);
            yield return Shoot(u.n);
            LocalPlayerUI.GetUIForPlayer(me).windowManager.Close("hmConsole");
            yield return new WaitForSecondsRealtime(1);
        }
        if(only=="skills"){yield return Skills(me);Debug.Log("[tour] PASS");Application.Quit();yield break;}
        if(only=="switch"){yield return Switch(me);Debug.Log("[tour] PASS");Application.Quit();yield break;}
        if(only=="kitchen"){yield return Kitchen(me);Debug.Log("[tour] PASS");Application.Quit();yield break;}
        if(only=="finish"){yield return Finishes(me);Debug.Log("[tour] PASS");Application.Quit();yield break;}
        if(only=="again"){yield return Again(me);Debug.Log("[tour] PASS");Application.Quit();yield break;}
        if(only=="wires"){yield return Wires(me);Debug.Log("[tour] PASS");Application.Quit();yield break;}
        if(only=="corner")yield return Corner(me);
        if(only=="leaks"){yield return Leaks(me);Debug.Log("[tour] PASS");Application.Quit();yield break;}
        if(only=="storm"){yield return Storm(me);Debug.Log("[tour] PASS");Application.Quit();yield break;}
        if(only.Contains("snow")){yield return Winter(me);Debug.Log("[tour] PASS");Application.Quit();yield break;}
        if(only=="" || System.Text.RegularExpressions.Regex.IsMatch("w_weather",only))yield return Weather(me);
        // One of everything on the belt and in the bag, to check the icons.
        var all=new[]{"hmIndustrialGenerator","hmGridSolar","hmGridBattery","hmSwitchboard","hmBreakerPanel","hmServiceMeter","hmTransmissionPole","hmBulkheadLight","hmHighBayLight","hmYardLight","hmGridCell","hmLineTool","hmDuctTool","hmThermostat","hmVent","hmAirConditioner","hmHeatPump","hmFurnace"};
        foreach(var n in all)me.bag.AddItem(new ItemStack(ItemClass.GetItem(n),1));
        yield return new WaitForSecondsRealtime(1);
        LocalPlayerUI.GetUIForPlayer(me).windowManager.Open("backpack",true);
        yield return new WaitForSecondsRealtime(3);
        yield return Shoot("15_icons");
        int lines=0,stock=0;
        foreach(var cable in WireManager.Instance.activeWires){if(!cable.GetGameObject().activeSelf)continue;if(cable.GetWireDip()!=.25f)lines++;else stock++;}
        Debug.Log("[tour] lines in view "+lines+", stock wires in view "+stock);
        Debug.Log("[tour] PASS");
        Application.Quit();
    }
    // Stands an unprotected player in the cabin in hard frost and desert heat, with climate control off and then on.
    IEnumerator Weather(EntityPlayerLocal me){
        GameManager.Instance.World.SetTime(58000); // Day three. The stock game ignores temperature until 22:00 on day one.
        me.IsGodMode.Value=false;me.IsFlyMode.Value=false;me.IsNoCollisionMode.Value=false;
        foreach(var n in new[]{"god","buffNewbieCoat"})me.Buffs.RemoveBuff(n);
        var book=Handyman.HandymanMod.Book;
        var vent=book.Climate.First(c=>c.Kind=="vent");
        var dials=book.Climate.Where(c=>c.Kind=="thermostat").ToArray();
        var inside=At(25.5f,0,-39.5f);
        foreach(float sky in new[]{12f,105f}){
            string part=sky<70?"cold":"hot";
            WeatherManager.forceTemperature=sky;
            foreach(var t in dials){t.Mode=3;t.Target=70;}
            me.Buffs.RemoveBuff("hmComfort");
            me.SetPosition(inside,true);me.SetRotation(new Vector3(0,180,0));
            yield return new WaitForSecondsRealtime(4);
            vent.Heat=Handyman.ClimateMath.Sheltered(sky);
            for(int i=0;i<60;i++){
                yield return new WaitForSecondsRealtime(1);
                vent.Heat=Handyman.ClimateMath.Sheltered(sky);
                if(i>4 && Mathf.Abs(me.Buffs.GetCustomVar("_coretemp")-(float)vent.Heat)<3)break;
            }
            yield return new WaitForSecondsRealtime(2);
            Feels(me,part+" off",vent.Heat);
            yield return Shoot("w_"+part+"_off");
            foreach(var t in dials)t.Mode=0;
            float began=Time.realtimeSinceStartup;
            while(!Handyman.ClimateMath.Pleasant(vent.Heat) && Time.realtimeSinceStartup-began<240)yield return new WaitForSecondsRealtime(1);
            Debug.Log("[tour] room pleasant after "+(Time.realtimeSinceStartup-began).ToString("0")+" s");
            while(!me.Buffs.HasBuff("hmComfort") && Time.realtimeSinceStartup-began<330)yield return new WaitForSecondsRealtime(1);
            yield return new WaitForSecondsRealtime(3);
            Feels(me,part+" on",vent.Heat);
            foreach(var q in UnityEngine.Object.FindObjectsOfType<AudioSource>())if(q.isPlaying && q.clip!=null && System.Text.RegularExpressions.Regex.IsMatch(q.clip.name,"aircon|heatpump|furnace"))Debug.Log("[tour] heard: "+q.clip.name);
            yield return Shoot("w_"+part+"_on");
        }
        WeatherManager.forceTemperature=-100;
    }
    static string V(Vector4 v){return v.x.ToString("0.##")+"/"+v.y.ToString("0.##")+"/"+v.z.ToString("0.##")+"/"+v.w.ToString("0.##");}
    // Forest snow: does winter rain fall as snow by itself, and can the ground turn white?
    IEnumerator Winter(EntityPlayerLocal me){
        var w=GameManager.Instance.World;
        w.SetTime(57000);WeatherManager.forceTemperature=-100;
        var c=VoxelMeshTerrain.msProcData;
        for(int i=0;i<c.layers.Count;i++){var l=c.layers[i];Debug.Log("[tour] layer "+i+" tex "+l.textureIndex+" weight "+l.weight.ToString("0.##")+" biomes "+V(l.biomeWeights)+" | "+V(l.biomeWeights2)+" noise "+l.noiseActive+" "+l.noiseFrequency+" offset "+l.noiseOffset+" range "+l.noiseRange+" height "+l.heightActive+" slope "+l.slopeActive);}
        // The show plant stands in the desert. Find the nearest forest.
        var from=me.GetBlockPosition();var at=from;
        for(int r=100;r<4000 && at==from;r+=50)for(int i=0;i<16 && at==from;i++){
            int x=from.x+(int)(Mathf.Cos(i*Mathf.PI/8)*r),z=from.z+(int)(Mathf.Sin(i*Mathf.PI/8)*r);
            Func<int,int,bool> green=(a,b)=>{var q=w.ChunkCache.ChunkProvider.GetBiomeProvider().GetBiomeAt(a,b);return q!=null && q.m_sBiomeName=="pine_forest";};
            if(green(x,z) && green(x+90,z) && green(x-90,z) && green(x,z+90) && green(x,z-90))at=new Vector3i(x,200,z);
        }
        Vector3i lo,hi;
        if(w.GetWorldExtent(out lo,out hi) && lo.x<-1100 && lo.z<-600){at=new Vector3i(-909,200,-465);for(int i=0;i<25;i++){me.SetPosition(at.ToVector3(),true);yield return new WaitForSecondsRealtime(1);}} // A dry spot with every kind of plant.
        int land=w.GetTerrainHeight(at.x,at.z);
        var eye=new Vector3(at.x,land+9,at.z);
        Debug.Log("[tour] forest at "+at+" ground "+land);
        if(File.ReadAllText(Path.Combine(dir,"photo")).Contains("plants")){Plants(eye);yield break;}
        Debug.Log("[tour] biome here "+w.GetBiome(at.x,at.z).m_sBiomeName);
        yield return Stand(me,eye,eye+new Vector3(30,-8,30));
        yield return Shoot("s1_before");
        SingletonMonoBehaviour<SdtdConsole>.Instance.ExecuteSync("hmseason winter",null).ForEach(l=>Debug.Log("[tour] "+l));
        WeatherManager.Instance.ForceWeather("rainheavy",600);
        yield return new WaitForSecondsRealtime(35);
        foreach(var b in WeatherManager.Instance.biomeWeather)Debug.Log("[tour] "+b.biomeDefinition.m_sBiomeName+" "+b.parameterFinals[0].ToString("0.0")+"F rain "+b.rainParam.value.ToString("0.00")+" snow "+b.snowFallParam.value.ToString("0.00"));
        yield return Shoot("s2_winter");
        WeatherManager.Instance.ForceWeather("default",600);yield return new WaitForSecondsRealtime(22);
        for(int k=0;k<5;k++){
            Handyman.HandymanMod.Book.Norms.First(n=>n.Biome=="pine_forest").Snow=new[]{.2,.45,.65,.85,1}[k];
            yield return new WaitForSecondsRealtime(3);
            Debug.Log("[tour] ground white "+Handyman.Ground.Shown.ToString("0.00")+" frost "+Handyman.Frost.Shown.ToString("0.00")+" on "+Handyman.Frost.Plants+" materials");
            yield return Shoot("s3_cover"+k);
        }
        eye.y=land+1.7f;
        yield return Stand(me,eye,eye+new Vector3(10,-1.5f,10));
        yield return Shoot("s4_floor");
        SingletonMonoBehaviour<SdtdConsole>.Instance.ExecuteSync("hmseason summer",null).ForEach(l=>Debug.Log("[tour] "+l));
        Handyman.HandymanMod.Book.Norms.First(n=>n.Biome=="pine_forest").Snow=.3;w.SetTime(w.worldTime+1000);
        yield return new WaitForSecondsRealtime(20);w.SetTime(w.worldTime+5000);yield return new WaitForSecondsRealtime(5);
        Debug.Log("[tour] summer white "+Handyman.Ground.Shown.ToString("0.00")+" frost "+Handyman.Frost.Shown.ToString("0.00")+" temperature "+WeatherManager.Instance.GetCurrentTemperatureValue().ToString("0.0"));
        yield return Shoot("s5_summer");
    }
    IEnumerator Frames(string name){
        int n=Time.frameCount;float t=Time.realtimeSinceStartup;
        yield return new WaitForSecondsRealtime(4);
        Debug.Log("[tour] "+name+" "+((Time.frameCount-n)/(Time.realtimeSinceStartup-t)).ToString("0")+" frames a second, rain "+Handyman.Storms.Rain.ToString("0.00")+" snow "+Handyman.Storms.Snow.ToString("0.00")+" inside "+Handyman.Storms.Inside.ToString("0.00")+" fog "+SkyManager.GetFogDensity().ToString("0.00"));
    }
    // Every frame for a few seconds at an even 30 a second, for a clip.
    IEnumerator Film(string name,int frames,Action<int> each){
        string folder=Path.Combine(dir,name);Directory.CreateDirectory(folder);
        Time.captureFramerate=30;
        for(int i=0;i<frames;i++){
            if(each!=null)each(i);
            yield return new WaitForEndOfFrame();
            var t=ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(folder,i.ToString("000")+".jpg"),ImageConversion.EncodeToJPG(t,88));
            UnityEngine.Object.Destroy(t);
        }
        Time.captureFramerate=0;
        Debug.Log("[tour] filmed "+name);
    }
    // Two broken windows and a hole in the roof of the cabin, seen with the Duct Tool and without it.
    IEnumerator Leaks(EntityPlayerLocal me){
        var w=GameManager.Instance.World;var b=Handyman.HandymanMod.Book;
        var vent=b.Climate.First(c=>c.Kind=="vent" && c.Path!=null);
        var at=new Vector3i(vent.X,vent.Y,vent.Z);
        yield return Stand(me,new Vector3(at.x+.5f,at.y-1,at.z+1.5f),new Vector3(at.x+.5f,at.y,at.z+4));
        var s=Handyman.Climate.Explore(w,at);
        int x0=s.Cells.Min(c=>c.x),x1=s.Cells.Max(c=>c.x),y0=s.Cells.Min(c=>c.y),y1=s.Cells.Max(c=>c.y),z0=s.Cells.Min(c=>c.z),z1=s.Cells.Max(c=>c.z);
        Debug.Log("[tour] cabin "+x0+".."+x1+" "+y0+".."+y1+" "+z0+".."+z1+", gaps "+s.Gaps);
        int mx=(x0+x1)/2,mz=(z0+z1)/2;
        var made=new[]{new Vector3i(x0-1,y0+1,mz),new Vector3i(x1+1,y0+1,mz),new Vector3i(mx,y1+1,mz)};var was=made.Select(p=>w.GetBlock(p)).ToArray();
        var glass=Block.GetBlockValue("woodShapes:window01Broken");glass.rotation=1;
        w.SetBlock(made[0],glass,true,true);w.SetBlock(made[1],glass,true,true);w.SetBlock(made[2],BlockValue.Air,true,true);
        yield return new WaitForSecondsRealtime(15);
        Debug.Log("[tour] cabin now has "+vent.Gaps+" gaps, "+Handyman.DuctView.Leaking+" drawn");
        me.inventory.SetItem(1,new ItemStack(ItemClass.GetItem("hmDuctTool"),1));me.inventory.SetHoldingItemIdx(0);yield return new WaitForSecondsRealtime(2);
        Vector3 inside=new Vector3(x1+.4f,y0+1.6f,z0+.6f),mid=new Vector3(mx,y0+1.9f,mz+.5f);
        Vector3 far=new Vector3(x0-6.5f,y0+3.2f,z1+6.5f);
        yield return Stand(me,inside,mid);yield return Shoot("l1_inside_plain");
        me.inventory.SetHoldingItemIdx(1);yield return new WaitForSecondsRealtime(2);yield return Shoot("l2_inside_tool");
        yield return Stand(me,far,new Vector3(mx+.5f,y0+1.5f,mz+.5f));yield return Shoot("l3_outside_tool");
        for(int i=0;i<3;i++)w.SetBlock(made[i],was[i],true,true);
        yield return new WaitForSecondsRealtime(15);
        Debug.Log("[tour] mended, "+vent.Gaps+" gaps, "+Handyman.DuctView.Leaking+" drawn");
        yield return Shoot("l4_mended");
        me.inventory.SetHoldingItemIdx(0);
    }
    // The same place in the game's own storm and in ours.
    IEnumerator Storm(EntityPlayerLocal me){
        var w=GameManager.Instance.World;var run=SingletonMonoBehaviour<SdtdConsole>.Instance;
        QualitySettings.vSyncCount=0;Application.targetFrameRate=-1;
        w.SetTime(57000);WeatherManager.forceTemperature=-100;
        var at=new Vector3i(-909,200,-465);
        for(int i=0;i<25;i++){me.SetPosition(at.ToVector3(),true);yield return new WaitForSecondsRealtime(1);}
        int land=w.GetTerrainHeight(at.x,at.z);var eye=new Vector3(at.x,land+2.6f,at.z);
        for(int x=-3;x<=3;x++)for(int z=-3;z<=3;z++)for(int y=0;y<=4;y++){var p=new Vector3i(at.x+x,land+y,at.z+z);if(w.GetBlock(p).Block.GetBlockName()=="concreteShapes:cube")w.SetBlock(p,BlockValue.Air,true,true);} // Left by an earlier run.
        yield return Stand(me,eye,eye+new Vector3(30,2,30));
        run.ExecuteSync("hmseason summer",null);yield return new WaitForSecondsRealtime(4);
        yield return Frames("calm");yield return Shoot("t0_calm");
        var m=WeatherManager.Instance;
        foreach(var q in new[]{0,2}){
            Handyman.Storms.Quality=q;
            m.ForceWeather("storm",900);yield return new WaitForSecondsRealtime(q==0?32:14);
            yield return Frames(q==0?"stock thunderstorm":"our thunderstorm");
            yield return Shoot(q==0?"t1_rain_stock":"t2_rain_a");
        }
        foreach(var p in new[]{m.rainParticleSys,m.snowData.rootParticleSys,m.snowData.nearParticleSys,m.snowData.topParticleSys,m.snowData.farParticleSys}.Concat(UnityEngine.Object.FindObjectsOfType<ParticleSystem>().Where(x=>x.name.StartsWith("hmStorm"))))Debug.Log("[tour] system "+Handyman.Storms.Describe(p));
        yield return new WaitForSecondsRealtime(3);yield return Shoot("t2_rain_b");
        yield return Film("rain",300,i=>{if(i==60)Handyman.Storms.Strike(me,300,52);if(i==190)Handyman.Storms.Strike(me,900,30);});
        Debug.Log("[tour] camera reach "+me.playerCamera.farClipPlane);
        foreach(float far in new[]{160f,500f,1000f}){
            Handyman.Storms.Strike(me,far,45);yield return null;yield return null;
            yield return Shoot("t3_bolt"+(int)far);yield return new WaitForSecondsRealtime(2);
        }
        foreach(var q in UnityEngine.Object.FindObjectsOfType<AudioSource>())if(q.isPlaying && q.clip!=null && q.clip.name.StartsWith("hm:"))Debug.Log("[tour] heard "+q.clip.name+" at "+q.volume.ToString("0.00"));
        // A plain shelter, open to the front.
        var stone=Block.GetBlockValue("concreteShapes:cube");var made=new System.Collections.Generic.List<Vector3i>();
        int fx=at.x,fz=at.z;
        for(int x=-3;x<=3;x++)for(int z=-3;z<=3;z++)for(int y=0;y<=4;y++)if(y==0 || y==4 || x==-3 || z==-3 || x==3 && z<2){var p=new Vector3i(fx+x,land+y,fz+z);w.SetBlock(p,stone,true,true);made.Add(p);}
        yield return new WaitForSecondsRealtime(4);
        var inside=new Vector3(fx-1,land+2.6f,fz-1);
        yield return Stand(me,inside,inside+new Vector3(10,0,12));yield return new WaitForSecondsRealtime(5);
        yield return Frames("under a roof");yield return Shoot("t4_roof_rain");
        foreach(var q in UnityEngine.Object.FindObjectsOfType<AudioSource>())if(q.isPlaying && q.clip!=null && q.clip.name.StartsWith("hm:"))Debug.Log("[tour] indoors "+q.clip.name+" at "+q.volume.ToString("0.00"));
        foreach(var q in new[]{0,2}){
            Handyman.Storms.Quality=q;
            if(q==0){run.ExecuteSync("hmseason winter",null);m.ForceWeather("storm",900);yield return new WaitForSecondsRealtime(36);}
            yield return new WaitForSecondsRealtime(q==0?0:14);
            if(q>0){yield return Frames("blizzard under a roof");yield return Shoot("t5_roof_snow");}
            {int hx=at.x-9,hz=at.z-9;var high=new Vector3(hx,w.GetTerrainHeight(hx,hz)+2.6f,hz);yield return Stand(me,high,high+new Vector3(-30,1,30));}yield return new WaitForSecondsRealtime(3);
            yield return Frames(q==0?"stock snowstorm":"our snowstorm");yield return Shoot(q==0?"t6_snow_stock":"t7_snow_a");
            if(q==0){yield return Stand(me,inside,inside+new Vector3(10,0,12));}
        }
        yield return new WaitForSecondsRealtime(7);yield return Shoot("t7_snow_b");
        yield return new WaitForSecondsRealtime(7);yield return Shoot("t7_snow_c");
        yield return Film("snow",300,null);
        foreach(var b in m.biomeWeather)if(b.biomeDefinition.m_sBiomeName=="pine_forest")Debug.Log("[tour] forest rain "+b.rainParam.value.ToString("0.00")+" snow "+b.snowFallParam.value.ToString("0.00"));
        m.ForceWeather("default",900);yield return new WaitForSecondsRealtime(25);
        Debug.Log("[tour] after the storm rain "+Handyman.Storms.Rain+" snow "+Handyman.Storms.Snow+" leftovers "+UnityEngine.Object.FindObjectsOfType<ParticleSystem>().Count(x=>x.name.StartsWith("hmStorm")));
        yield return Shoot("t8_after");
        foreach(var p in made)w.SetBlock(p,BlockValue.Air,true,true);
        yield return new WaitForSecondsRealtime(2);
    }
    // Uses the duct tool the way a player does: hold it, aim, click.
    IEnumerator Tool(EntityPlayerLocal me){
        me.inventory.SetItem(1,new ItemStack(ItemClass.GetItem("hmDuctTool"),1));
        me.inventory.SetHoldingItemIdx(1);
        yield return new WaitForSecondsRealtime(3);
        var b=Handyman.HandymanMod.Book;
        var vent=b.ClimateAt(o.x+24,o.y+4,o.z-43);
        Debug.Log("[tour] holding "+me.inventory.holdingItem.GetItemName()+", vent link "+vent.Link);
        var eye=At(26,1.7f,-39.5f);
        yield return Stand(me,eye,At(24,3.5f,-43.3f));
        me.inventory.Execute(0,false);yield return null;me.inventory.Execute(0,true);
        yield return new WaitForSecondsRealtime(1.5f);
        Debug.Log("[tour] after cutting, vent link "+(vent.Link??"none")+", ducts drawn "+Handyman.DuctView.Shown);
        yield return Stand(me,eye,At(28,.6f,-42));
        me.inventory.Execute(1,false);yield return null;me.inventory.Execute(1,true);
        yield return new WaitForSecondsRealtime(1);
        yield return Stand(me,eye,At(24,3.5f,-43.3f));
        yield return Shoot("d8_tool_aim");
        me.inventory.Execute(1,false);yield return null;me.inventory.Execute(1,true);
        yield return new WaitForSecondsRealtime(2);
        Debug.Log("[tour] after linking, vent link "+(vent.Link??"none")+", ducts drawn "+Handyman.DuctView.Shown);
        yield return Shoot("d9_tool_done");
        me.inventory.SetHoldingItemIdx(0);
        yield return new WaitForSecondsRealtime(1);
    }
    // What a player sees after pressing "show unlock" on one of our recipes: every tier, over all pages.
    IEnumerator Skills(EntityPlayerLocal me){
        me.inventory.SetHoldingItemIdx(0);yield return new WaitForSecondsRealtime(6);
        var ui=LocalPlayerUI.GetUIForPlayer(me);
        var by=Block.GetBlockByName("hmGridSolar",false).UnlockedBy;
        Debug.Log("[tour] solar array unlocked by "+(by==null?"nothing":string.Join(", ",by.Select(u=>u.UnlockType+" "+(u.Perk==null?"?":u.Perk.Name)+" "+u.GetLevel(me,"hmGridSolar")).ToArray())));
        XUiM_Recipes.CraftingProgression=true; // The show world has it off, which hides the crafting tab.
        XUiC_WindowSelector.OpenSelectorAndWindow(me,"skills");yield return new WaitForSecondsRealtime(2);
        ui.xui.GetChildByType<XUiC_SkillList>().SetSelectedByUnlockData(by[0]);
        yield return new WaitForSecondsRealtime(4);
        var list=ui.xui.GetChildByType<XUiC_SkillList>();
        var row=list.GetEntryForSkill(me.Progression.GetProgressionValue("craftingElectrician"));
        Debug.Log("[tour] electrician row "+(row!=null));
        list.XUiC_SkillEntry_OnPress(row,0);ui.xui.GetChildByType<XUiC_SkillWindowGroup>().XUiC_SkillEntry_OnPress(row,0);
        yield return new WaitForSecondsRealtime(2);
        var info=ui.xui.GetChildByType<XUiC_SkillCraftingInfoWindow>();var pager=info.GetChildByType<XUiC_Paging>();
        Debug.Log("[tour] skill page "+(info.CurrentSkill==null?"none":info.CurrentSkill.Name)+", pages "+pager.LastPageNumberNatural);
        for(int n=0;n<=Math.Min(3,pager.LastPageNumber);n++){if(n>0)pager.PageUp();yield return new WaitForSecondsRealtime(1.5f);yield return Shoot("v6_unlocks"+n);}
        // A stock skill keeps its own page.
        row=list.GetEntryForSkill(me.Progression.GetProgressionValue("craftingTraps"));list.XUiC_SkillEntry_OnPress(row,0);ui.xui.GetChildByType<XUiC_SkillWindowGroup>().XUiC_SkillEntry_OnPress(row,0);
        yield return new WaitForSecondsRealtime(2);yield return Shoot("v6_unlocks9");
        Debug.Log("[tour] crafting level "+me.Progression.GetProgressionValue("craftingElectrician").Level);
    }
    // The player's own wire tool on plant machines, the company's money, a torn duct and the unlock list.
    IEnumerator Use(EntityPlayerLocal me,int action,Vector3 eye,Vector3 aim){
        yield return Stand(me,eye,aim);
        me.inventory.Execute(action,false,me.playerInput);yield return null;me.inventory.Execute(action,true,me.playerInput);
        yield return new WaitForSecondsRealtime(1.5f);
        var hit=me.HitInfo;
        Debug.Log("[tour] used "+me.inventory.holdingItem.GetItemName()+" "+action+" on "+GameManager.Instance.World.GetBlock(hit.hit.blockPos).Block.GetBlockName()+" part "+GameManager.Instance.World.GetBlock(hit.hit.blockPos).ischild);
    }
    Vector3 V(float x,float y,float z){return new Vector3(o.x+x,o.y+y,o.z+z);}
    // The cabin's transfer switch: wired, thrown, read and placed by hand.
    // Place, destroy and replace machines, as a player did when the second one came out purple.
    IEnumerator Again(EntityPlayerLocal me){
        int errors=0;Application.LogCallback count=(text,trace,kind)=>{if(kind==LogType.Exception)errors++;};
        Application.logMessageReceived+=count;
        var w=GameManager.Instance.World;var spot=o+new Vector3i(24,1,-34);
        var names=new[]{"hmAirConditioner","hmHeatPump","hmIndustrialGenerator","hmBulkheadLight"};
        yield return Stand(me,At(20,4,-28),At(24,1,-34));
        Func<string> look=()=>{
            var data=((Chunk)w.GetChunkFromWorldPos(spot)).GetBlockEntity(spot);
            if(data==null || data.transform==null)return "no model";
            var all=data.transform.GetComponentsInChildren<Renderer>(true).SelectMany(r=>r.sharedMaterials).ToArray();
            return all.Length+" materials, missing "+all.Count(m=>m==null);
        };
        foreach(var n in names)for(int i=0;i<2;i++){
            w.SetBlockRPC(new BlockValueRef(spot),Block.GetBlockValue(n));
            yield return new WaitForSecondsRealtime(3);
            Debug.Log("[tour] "+n+" placed "+(i+1)+": "+look()+", errors "+errors);
            if(i==1)yield return Shoot("a_"+n);
            w.SetBlockRPC(new BlockValueRef(spot),BlockValue.Air);
            yield return new WaitForSecondsRealtime(14); // The pool drops idle models after ten seconds.
        }
        Application.logMessageReceived-=count;
        Debug.Log("[tour] again finished, errors "+errors);
    }
    // Every machine placed in both finishes, worn in front and factory-new behind it.
    IEnumerator Finishes(EntityPlayerLocal me){
        var w=GameManager.Instance.World;w.SetTime(11000);
        var names=new[]{"hmIndustrialGenerator","hmSwitchboard","hmGridBattery","hmFurnace","hmHeatPump","hmAirConditioner","hmFridge","hmFreezer","hmServiceMeter","hmBreakerPanel","hmTransferSwitch","hmThermostat","hmVent","hmOutlet","hmBulkheadLight","hmYardLight","hmHighBayLight","hmGridSolar","hmTransmissionPole"};
        yield return Stand(me,At(38,7,-29),At(38,0,-20));
        Func<Vector3i,string> look=p=>{
            var data=((Chunk)w.GetChunkFromWorldPos(p)).GetBlockEntity(p);
            if(data==null || data.transform==null)return "no model";
            return String.Join("/",data.transform.GetComponentsInChildren<MeshRenderer>(true).SelectMany(q=>q.sharedMaterials).Where(m=>m!=null && System.Text.RegularExpressions.Regex.IsMatch(m.name,"^hm[A-Z]+[0-9]+")).Select(m=>m.name).Distinct().ToArray());
        };
        int wrong=0;
        for(int from=0;from<names.Length;from+=6){
            var batch=names.Skip(from).Take(6).ToArray();
            for(int i=0;i<batch.Length;i++)for(int k=0;k<2;k++)w.SetBlockRPC(new BlockValueRef(o+new Vector3i(28+i*4,1,-23+k*4)),Block.GetBlockValue(batch[i]+(k==1?"New":"")));
            yield return new WaitForSecondsRealtime(5);
            for(int i=0;i<batch.Length;i++){
                string a=look(o+new Vector3i(28+i*4,1,-23)),b=look(o+new Vector3i(28+i*4,1,-19));
                bool ok=a!="" && !a.Contains("_new") && b==a+"_new";if(!ok)wrong++;
                Debug.Log("[tour] "+batch[i]+": worn "+a+", new "+b+(ok?"":" WRONG"));
            }
            yield return Shoot("f_"+from/6);
            for(int i=0;i<batch.Length;i++)for(int k=0;k<2;k++)w.SetBlockRPC(new BlockValueRef(o+new Vector3i(28+i*4,1,-23+k*4)),BlockValue.Air);
            yield return new WaitForSecondsRealtime(2);
        }
        Debug.Log("[tour] finishes wrong "+wrong);
    }
    // The cabin's kitchen the way its owner meets it: look, read the prompt, open the fridge, pick some food.
    IEnumerator Kitchen(EntityPlayerLocal me){
        var w=GameManager.Instance.World;w.SetTime(10000);var ui=LocalPlayerUI.GetUIForPlayer(me);
        Block.GetBlockByName("hmThermostat",false).Properties.Values["HmSpoil"]="true";Handyman.Food.Reset();
        Vector3i fridge=o+new Vector3i(23,1,-41),freezer=o+new Vector3i(23,1,-42),socket=o+new Vector3i(23,2,-40);
        foreach(var c in Handyman.HandymanMod.Book.Cold)if(c.Kind!="outlet"){c.Heat=c.Kind=="fridge"?39:3;c.On=true;}
        yield return Stand(me,At(27.6f,1.7f,-39.4f),At(23,.8f,-41));
        yield return Shoot("k1_kitchen");
        foreach(var p in new[]{fridge,freezer,socket}){var v=w.GetBlock(p);Debug.Log("[tour] prompt: "+v.Block.GetActivationText(w,v,p,me).Replace("\n"," | "));}
        Debug.Log("[tour] cords drawn "+Handyman.DuctView.Cables);
        yield return Stand(me,At(24.9f,1.65f,-40.8f),At(23,1.5f,-41));
        yield return Shoot("k2_fridge");
        yield return Stand(me,At(25.1f,1.5f,-39.4f),At(23,.8f,-40.3f));
        yield return Shoot("k3_outlet");
        yield return Stand(me,At(25,1.6f,-41.6f),At(23,.6f,-42));
        yield return Shoot("k4_freezer");
        foreach(var q in UnityEngine.Object.FindObjectsOfType<AudioSource>())if(q.isPlaying && q.clip!=null && q.clip.name.Contains("fridge"))Debug.Log("[tour] heard "+q.clip.name+" volume "+q.volume.ToString("0.00"));
        yield return Stand(me,At(24.9f,1.65f,-40.8f),At(23,1.5f,-41));
        var block=w.GetBlock(fridge);var names=block.Block.GetBlockActivationCommands(w,block,fridge,me).Where(c=>c.enabled).Select(c=>c.text).ToArray();
        Debug.Log("[tour] fridge offers "+String.Join(", ",names));
        Debug.Log("[tour] opened "+block.Block.OnBlockActivated(names.First(n=>n.EndsWith("Search")),w,fridge,block,me));
        yield return new WaitForSecondsRealtime(3);
        var stack=ui.xui.GetChildByType<XUiC_LootContainer>().GetChildrenByType<XUiC_ItemStack>().First(c=>!c.ItemStack.IsEmpty());
        ui.xui.GetChildByType<XUiC_ItemInfoWindow>().SetItemStack(stack,true);
        yield return new WaitForSecondsRealtime(2);
        yield return Shoot("k5_open");
        string text="";ui.xui.GetChildByType<XUiC_ItemInfoWindow>().GetBindingValueInternal(ref text,"itemdescription");
        Debug.Log("[tour] card: "+text.Replace("\n"," | "));
        ui.windowManager.Close(XUiC_LootWindowGroup.ID);
        yield return new WaitForSecondsRealtime(1);
        // Food in the pack ages too.
        me.bag.AddItem(new ItemStack(ItemClass.GetItem("foodRawMeat"),100));me.bag.AddItem(new ItemStack(ItemClass.GetItem("foodRawMeat"),100));
        for(int i=0;i<4;i++){Handyman.Food.Hurry();w.SetTime(w.worldTime+900);yield return new WaitForSecondsRealtime(1.5f);}
        int left=me.bag.GetItemCount(ItemClass.GetItem("foodRawMeat"),-1,-1,true);
        Debug.Log("[tour] raw meat in the pack after four hours: "+left+" of 200");
        yield return Shoot("k6_pack");
    }
    IEnumerator Switch(EntityPlayerLocal me){
        var b=Handyman.HandymanMod.Book;var at=o+new Vector3i(21,2,-43);string key=at.x+","+at.y+","+at.z;
        Func<Handyman.TransferSwitch> t=()=>b.TransferAt(key);
        Action<string> tell=when=>{var n=Handyman.Transfer.Node(t());Debug.Log("[tour] "+when+": home "+(t().Home!=null)+" grid "+(t().Grid!=null)+" on "+(t().OnGrid?"GRID":"HOME")+" lit "+n.IsPowered+" load "+Handyman.Transfer.Load(n)+" mode "+t().Mode);};
        tell("start");
        var menu=new System.Collections.Generic.List<ItemClass>();
        ItemClass.GetItemsAndBlocks(menu,-1,-1,null,null,false,EnumCreativeMode.Player,false,true,LocalPlayerUI.GetUIForPlayer(me).xui);
        Debug.Log("[tour] creative menu holds "+menu.Count+", ours "+menu.Count(i=>i.GetItemName().StartsWith("hm",StringComparison.Ordinal))+", switch "+menu.Any(i=>i.GetItemName()=="hmTransferSwitch"));
        yield return Stand(me,At(43,7,-25),At(33,1,-39));yield return Shoot("s1_cabin");
        Vector3 eye=V(19.6f,3.0f,-42.2f),box=V(21.75f,2.5f,-42.5f);
        yield return Stand(me,V(18.6f,3.0f,-43.2f),V(21.7f,2.5f,-41.9f));yield return Shoot("s2_wall");
        yield return Stand(me,V(20.6f,2.75f,-42.9f),box);yield return Shoot("s3_home");
        Handyman.XUiC_Console.Open(me,"transfer",at);yield return new WaitForSecondsRealtime(4);yield return Shoot("s4_screen");
        LocalPlayerUI.GetUIForPlayer(me).windowManager.Close("hmConsole");yield return new WaitForSecondsRealtime(1);
        Handyman.XUiC_Console.Send("transfer",at,"tmode:2");
        bool heard=false;
        for(int i=0;i<90;i++){foreach(var q in UnityEngine.Object.FindObjectsOfType<AudioSource>())if(q.isPlaying && q.clip!=null && q.clip.name.Contains("transfer"))heard=true;yield return null;}
        yield return new WaitForSecondsRealtime(2);tell("held on GRID, clunk heard "+heard);
        yield return Stand(me,V(20.6f,2.75f,-42.9f),box);yield return Shoot("s5_grid");
        Handyman.XUiC_Console.Send("transfer",at,"tmode:0");
        me.inventory.SetItem(1,new ItemStack(ItemClass.GetItem("meleeToolWireTool"),1));me.inventory.SetHoldingItemIdx(1);yield return new WaitForSecondsRealtime(3);
        yield return Use(me,0,eye,box);tell("cut once");
        yield return Use(me,0,eye,box);tell("cut twice");
        yield return Use(me,1,V(19.6f,3.0f,-40.2f),V(21.75f,2.5f,-40.5f));yield return Use(me,1,eye,box);tell("meter wired by hand");
        yield return Shoot("s6_wired");
        // A second one, hung on the wall by hand.
        me.inventory.SetItem(2,new ItemStack(Block.GetBlockValue("hmTransferSwitch").ToItemValue(),1));me.inventory.SetHoldingItemIdx(2);yield return new WaitForSecondsRealtime(3);
        int had=b.Transfers.Count;
        yield return Use(me,1,V(19.8f,3.0f,-43.2f),V(22.0f,2.5f,-43.5f));yield return new WaitForSecondsRealtime(1);
        var made=b.Transfers.Count>had?b.Transfers.Last():null;
        Debug.Log("[tour] placed by hand "+(made!=null)+", mine "+(made!=null && made.Owner==Platform.PlatformManager.InternalLocalUserIdentifier.CombinedString)+(made==null?"":" at "+(made.X-o.x)+","+(made.Y-o.y)+","+(made.Z-o.z)));
        string mine=Platform.PlatformManager.InternalLocalUserIdentifier.CombinedString;
        for(int i=0;i<2;i++){
            string n=i==0?"hmServiceMeter":"hmBreakerPanel";float z=i==0?-42.5f:-43.5f;var spot=o+new Vector3i(21,1,i==0?-43:-44);
            me.inventory.SetItem(3+i,new ItemStack(Block.GetBlockValue(n).ToItemValue(),1));me.inventory.SetHoldingItemIdx(3+i);yield return new WaitForSecondsRealtime(3);
            yield return Use(me,1,V(19.8f,2.6f,z+.2f),V(22.0f,1.5f,z));yield return new WaitForSecondsRealtime(4);
            string who=i==0?b.Installer(spot.x+","+spot.y+","+spot.z):b.MachineOwner(spot.x,spot.y,spot.z);
            Debug.Log("[tour] "+n+" by hand: there "+(GameManager.Instance.World.GetBlock(spot).Block.GetBlockName()==n)+", mine "+(who==mine));
        }
        yield return Stand(me,V(18.4f,3.0f,-44.6f),V(21.7f,2.2f,-42.6f));yield return Shoot("s7_placed");
        Debug.Log("[tour] five seconds later: switches "+b.Transfers.Count+", meter "+(Handyman.HandymanMod.MeterNode(at.x+","+at.y+","+(at.z+2))!=null)+", lit "+Handyman.Transfer.Node(t()).IsPowered);
    }
    IEnumerator Wires(EntityPlayerLocal me){
        var b=Handyman.HandymanMod.Book;string id=Platform.PlatformManager.InternalLocalUserIdentifier.CombinedString;
        Debug.Log("[tour] old world: version "+b.Version+", chained machines "+b.Units.Count(u=>u.Wire!=null)+" of "+b.Units.Count+", unpaid lines "+b.Contracts.Count(c=>c.Unpaid)+", cables "+Handyman.DuctView.Cables);
        foreach(var c in b.Contracts.Where(c=>c.CustomerId!=null).ToArray())b.Deposit(c.CustomerId,100000);
        yield return new WaitForSecondsRealtime(4);
        Debug.Log("[tour] after paying, unpaid lines "+b.Contracts.Count(c=>c.Unpaid));
        yield return Stand(me,At(14,3.2f,9),At(24,1,17));yield return Shoot("v1_hall");
        yield return Stand(me,At(33,5,26),At(14,1,44));yield return Shoot("v2_field");
        me.inventory.SetItem(1,new ItemStack(ItemClass.GetItem("meleeToolWireTool"),1));me.inventory.SetHoldingItemIdx(1);
        yield return new WaitForSecondsRealtime(3);
        var gen=new Vector3i(24,1,17);Func<Handyman.PlantUnit> unit=()=>b.Units.FirstOrDefault(u=>u.X==o.x+gen.x && u.Y==o.y+gen.y && u.Z==o.z+gen.z);
        Debug.Log("[tour] generator joined "+(unit()!=null)+" with "+b.Units.Count);
        yield return Use(me,0,At(21.5f,1.7f,17),At(24,1.1f,17));
        Debug.Log("[tour] cut: joined "+(unit()!=null)+" with "+b.Units.Count);
        yield return Use(me,1,At(21.5f,1.7f,17),At(24,1.1f,17));
        yield return Stand(me,At(15.5f,1.6f,17.5f),At(14,1.2f,20));yield return Shoot("v3_pulling");
        yield return Use(me,1,At(15.5f,1.6f,17.5f),At(14,1.2f,20));
        yield return new WaitForSecondsRealtime(1);
        Debug.Log("[tour] wired: joined "+(unit()!=null)+" with "+b.Units.Count+", cables "+Handyman.DuctView.Cables);
        yield return Shoot("v4_wired");
        // Real Dukes, in and out.
        var coin=ItemClass.GetItem("casinoCoin");Func<int> have=()=>me.bag.GetItemCount(coin,-1,-1,true)+me.inventory.GetItemCount(coin,false,-1,-1,true);
        me.bag.AddItem(new ItemStack(coin,1200));yield return null;
        long was=b.For(id).Balance/1000000;int pocket=have();
        Handyman.XUiC_Console.Send("company",Vector3i.zero,"pay:500,"+pocket);yield return new WaitForSecondsRealtime(1);
        Debug.Log("[tour] paid in: pocket "+pocket+" to "+have()+", balance "+was+" to "+b.For(id).Balance/1000000);
        Handyman.XUiC_Console.Send("company",Vector3i.zero,"take:200");yield return new WaitForSecondsRealtime(1);
        Debug.Log("[tour] took out: pocket "+have()+", balance "+b.For(id).Balance/1000000);
        // A torn duct in the cabin.
        var vent=b.Climate.First(c=>c.Kind=="vent" && c.Path!=null);
        var cells=Handyman.DuctRoute.Cells(Handyman.DuctRoute.Read(vent.Path));var mid=cells[Math.Max(1,cells.Count-4)];
        Handyman.Climate.Blast(new Vector3(mid.X+.5f,mid.Y+.5f,mid.Z+.5f),.6f);
        yield return new WaitForSecondsRealtime(2);
        Debug.Log("[tour] torn at "+vent.Break+" of "+cells.Count);
        yield return Stand(me,At(28.6f,2.2f,-38),At(26,3.6f,-43));yield return Shoot("v5_torn");
        me.inventory.SetItem(1,new ItemStack(ItemClass.GetItem("hmDuctTool"),1));yield return new WaitForSecondsRealtime(3);
        // Stand in front of the grille and look straight at its face.
        var wall=Handyman.Climate.Behind(GameManager.Instance.World,vent);var grille=new Vector3(vent.X+.5f,vent.Y+.5f,vent.Z+.5f);
        var face=new Vector3(vent.X-wall.x,0,vent.Z-wall.z);
        yield return Use(me,1,grille+face*1.8f-Vector3.up*.6f,grille-face*.4f);
        Debug.Log("[tour] repaired, break "+vent.Break);
        me.inventory.SetHoldingItemIdx(0);
        string key;Debug.Log("[tour] season says "+Handyman.Seasons.Notice(13.2,7,"x",out key));
        yield return Skills(me);
        bool stock=XUiM_Recipes.CraftingProgression;XUiM_Recipes.CraftingProgression=true;
        foreach(var n in new[]{"generatorbank","hmVent","hmFurnace","hmSwitchboard","hmGridSolar","hmGridBattery","hmGridCell"}){
            var r=CraftingManager.GetRecipe(n);var p=me.Progression.GetProgressionValue("craftingElectrician");
            int real=p.Level;string text="";
            foreach(int l in new[]{0,9,10,19,20,29,30,39,40,54,55}){p.Level=l;if(r.IsUnlocked(me)){text=l.ToString();break;}}
            p.Level=real;Debug.Log("[tour] "+n+" unlocks at "+text);
        }
        XUiM_Recipes.CraftingProgression=stock;
    }
    static string Look(Material m){
        if(m==null)return "none";
        var t=new System.Text.StringBuilder(m.name+" ["+m.shader.name+"] ");
        for(int i=0;i<m.shader.GetPropertyCount();i++){
            string n=m.shader.GetPropertyName(i);var k=m.shader.GetPropertyType(i);
            if(k==UnityEngine.Rendering.ShaderPropertyType.Texture){var x=m.GetTexture(n);if(x!=null)t.Append(n+"="+x.name+":"+x.GetType().Name+":"+x.width+"x"+x.height+":"+x.graphicsFormat+" ");}
            else if(k==UnityEngine.Rendering.ShaderPropertyType.Color)t.Append(n+"="+m.GetColor(n)+" ");
            else if(k!=UnityEngine.Rendering.ShaderPropertyType.Vector)t.Append(n+"="+m.GetFloat(n).ToString("0.##")+" ");
        }
        return t.ToString();
    }
    void Plants(Vector3 eye){
        for(int i=0;i<MeshDescription.meshes.Length;i++){var d=MeshDescription.meshes[i];Debug.Log("[tour] mesh "+i+" "+d.Name+" array "+d.bTextureArray+" | "+Look(d.material));}
        var grass=MeshDescription.meshes[3].material.mainTexture;
        var rt=RenderTexture.GetTemporary(1024,1024,0,RenderTextureFormat.ARGB32);
        Graphics.Blit(grass,rt);RenderTexture.active=rt;
        var copy=new Texture2D(1024,1024,TextureFormat.RGBA32,false);copy.ReadPixels(new Rect(0,0,1024,1024),0,0);copy.Apply();RenderTexture.active=null;
        File.WriteAllBytes(Path.Combine(dir,"grass_atlas.png"),copy.EncodeToPNG());
        var seen=new System.Collections.Generic.Dictionary<string,int>();
        var where=new System.Collections.Generic.Dictionary<string,string>();
        foreach(var r in UnityEngine.Object.FindObjectsOfType<Renderer>()){
            if(!r.enabled || (r.bounds.center+Origin.position-eye).sqrMagnitude>60*60)continue;
            foreach(var m in r.sharedMaterials){
                if(m==null)continue;
                string k=Look(m);int n;seen.TryGetValue(k,out n);seen[k]=n+1;
                if(n==0){string path=r.name;for(var t=r.transform.parent;t!=null && path.Length<120;t=t.parent)path=t.name+"/"+path;where[k]=path;}
            }
        }
        foreach(var k in seen.OrderByDescending(x=>x.Value))Debug.Log("[tour] x"+k.Value+" at "+where[k.Key]+" | "+k.Key);
    }
    IEnumerator Stand(EntityPlayerLocal me,Vector3 a,Vector3 b){
        var way=Quaternion.LookRotation(b-a).eulerAngles;
        float pitch=way.x>180?way.x-360:way.x;
        for(int i=0;i<30;i++){me.SetPosition(a-Vector3.up*1.62f,true);me.SetRotation(new Vector3(-pitch,way.y,0));yield return null;}
        yield return new WaitForSecondsRealtime(4);
    }
    static void Feels(EntityPlayerLocal me,string when,double room){
        Func<string,string> v=n=>n+" "+me.Buffs.GetCustomVar(n).ToString("0.0");
        Debug.Log("[tour] rules: survival "+World.TemperatureSurvival+" "+EntityStats.WeatherSurvivalEnabled+", grace "+WeatherManager.inWeatherGracePeriod);
        Debug.Log("[tour] feels "+when+": room "+room.ToString("0.0")+", "+v("_outsidetemp")+", "+v("_coretemp")+", "+v("_sheltered")+", "+v("_degreesabsorbed")+", buffs "+String.Join(" ",new[]{"buffElementCold","buffElementFreezing","buffElementHot","buffElementSweltering","hmComfort"}.Where(b=>me.Buffs.HasBuff(b)).ToArray()));
    }
    // Looks at a cabin corner that was once left undrawn, from inside and outside, before and after a redraw.
    IEnumerator Corner(EntityPlayerLocal me){
        var w=GameManager.Instance.World;
        for(int y=1;y<=5;y++)Debug.Log("[tour] corner y"+y+": "+String.Join(" ",Enumerable.Range(21,5).Select(x=>w.GetBlock(o+new Vector3i(x,y,-44)).Block.GetBlockName()).ToArray()));
        foreach(string when in new[]{"before","after"}){
            if(when=="after"){
                foreach(var at in new[]{new Vector3i(22,4,-44),new Vector3i(24,4,-44),new Vector3i(22,4,-38),new Vector3i(24,4,-38)}){
                    var c=(Chunk)w.GetChunkFromWorldPos(o+at);
                    Debug.Log("[tour] section "+(o+at)+" waiting "+c.NeedsRegeneration);
                    c.NeedsRegeneration=true;
                }
                yield return new WaitForSecondsRealtime(6);
            }
            foreach(var v in new[]{new{n="in",a=At(26.5f,1.6f,-38.5f),b=At(22,3.2f,-44)},new{n="out",a=At(17,4,-49),b=At(23,3,-43)}}){
                var way=Quaternion.LookRotation(v.b-v.a).eulerAngles;float pitch=way.x>180?way.x-360:way.x;
                for(int i=0;i<30;i++){me.SetPosition(v.a-Vector3.up*1.62f,true);me.SetRotation(new Vector3(-pitch,way.y,0));yield return null;}
                yield return new WaitForSecondsRealtime(3);
                yield return Shoot("corner_"+when+"_"+v.n);
            }
        }
    }
    // Clean pictures for the website: no hands and no interface, in good light.
    IEnumerator Site(EntityPlayerLocal me){
        var w=GameManager.Instance.World;var hud=LocalPlayerUI.GetUIForPlayer(me).windowManager;
        me.ShowHoldingItemLayer(false);hud.SetHUDEnabled(GUIWindowManager.HudEnabledStates.FullHide);
        WeatherManager.Instance.ForceWeather("default",600);
        foreach(var s in new[]{
            new{n="overview_day",a=At(54,20,-26),b=At(14,0,20),t=18800},
            new{n="solar",a=At(38,4.5f,27),b=At(14,0,44),t=18800},
            new{n="gate_day",a=At(10,2.2f,-27),b=At(17,3.4f,6),t=18800},
            new{n="generators",a=At(19.5f,1.5f,15.5f),b=At(24,.9f,11),t=12000},
            new{n="switchboard",a=At(11.6f,1.7f,17.2f),b=At(14.4f,1.1f,20),t=12000},
            new{n="batteries",a=At(31.5f,1.5f,9),b=At(36,1,13.5f),t=17500},
            new{n="units",a=At(23,1.9f,-30),b=At(26,.6f,-34),t=17000},
            new{n="furnace",a=At(25,1.6f,-39.2f),b=At(27.8f,1.9f,-42.4f),t=12000},
            new{n="pole",a=At(27,1.6f,-30),b=At(20.5f,6.2f,-12),t=20200},
            new{n="overview_dusk",a=At(54,20,-26),b=At(14,0,20),t=21500},
            new{n="gate_dusk",a=At(10,2.2f,-27),b=At(17,3.4f,6),t=21500},
            new{n="gate_night",a=At(10,2.2f,-27),b=At(17,3.4f,6),t=22600},
            new{n="overview_night",a=At(54,20,-26),b=At(14,0,20),t=22600}}){
            w.SetTime((ulong)s.t);
            yield return Stand(me,s.a,s.b);yield return new WaitForSecondsRealtime(2);
            int frames=Time.frameCount;float since=Time.realtimeSinceStartup;yield return new WaitForSecondsRealtime(3);
            Debug.Log("[tour] speed at "+s.n+" "+((Time.frameCount-frames)/(Time.realtimeSinceStartup-since)).ToString("0")+" frames a second");
            yield return Shoot("site_"+s.n);
        }
        // One camera while the forest goes from summer to deep snow.
        w.SetTime(57000);
        var at=new Vector3i(-909,200,-465);
        for(int i=0;i<25;i++){me.SetPosition(at.ToVector3(),true);yield return new WaitForSecondsRealtime(1);}
        int land=w.GetTerrainHeight(at.x,at.z);var eye=new Vector3(at.x,land+9,at.z);
        yield return Stand(me,eye,eye+new Vector3(30,-8,30));
        yield return Shoot("site_snow0");
        SingletonMonoBehaviour<SdtdConsole>.Instance.ExecuteSync("hmseason winter",null);
        ulong noon=w.worldTime/24000*24000+9000;
        for(int k=1;k<8;k++){
            w.SetTime(noon);
            Handyman.HandymanMod.Book.Norms.First(n=>n.Biome=="pine_forest").Snow=new[]{0,.1,.2,.32,.45,.62,.8,1}[k];
            yield return new WaitForSecondsRealtime(k==1?8:4);
            Debug.Log("[tour] site cover "+Handyman.Ground.Shown.ToString("0.00"));
            yield return Shoot("site_snow"+k);
        }
    }
    IEnumerator Shoot(string name){
        ScreenCapture.CaptureScreenshot(Path.Combine(dir,name+".png"));
        yield return new WaitForSecondsRealtime(1);
        Debug.Log("[tour] photo "+name);
    }
}
