using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Handyman;

public class Survey : IModApi {
    World world;
    float next;
    static Vector3[] centers={new Vector3(-526,65,-453),new Vector3(-243,65,-37)};
    public void InitMod(Mod m) {
        if(GamePrefs.GetString(EnumGamePrefs.GameName)!="HandymanAlphaLab")return;
        ModEvents.GameStartDone.RegisterHandler(Start);
        ModEvents.GameUpdate.RegisterHandler(Update);
    }
    void Start(ref ModEvents.SGameStartDoneData data) {
        world=GameManager.Instance.World;
        foreach(var c in centers)world.m_ChunkManager.AddChunkObserver(c,false,5,-1);
        next=Time.realtimeSinceStartup+8;
    }
    void Update(ref ModEvents.SGameUpdateData data){
        if(world==null || Time.realtimeSinceStartup<next)return;
        next=Time.realtimeSinceStartup+3;
        try{
            foreach(var center in centers){
                var poi=world.GetPOIAtPosition(center);
                if(poi==null)throw new Exception("No POI at "+center);
                string report=Reports.Survey(world,center);
                if(!report.Contains("Quest resets"))throw new Exception(report);
                Debug.Log("[lab] report "+report);
                var pos=poi.boundingBoxPosition;
                var size=poi.boundingBoxSize;
                Debug.Log("[lab] site "+poi.name+" origin="+pos+" size="+size);
                var map=new Dictionary<string,int>();
                for(int x=pos.x;x<pos.x+size.x;x++)for(int z=pos.z;z<pos.z+size.z;z++){
                    if(world.GetChunkFromWorldPos(x,z)==null)return;
                    for(int y=pos.y;y<pos.y+size.y;y++){
                        var p=new Vector3i(x,y,z);
                        var bv=world.GetBlock(p);
                        if(bv.ischild||bv.isair)continue;
                        string name=bv.Block.GetBlockName();
                        int n;
                        map.TryGetValue(name,out n);map[name]=n+1;
                    }
                }
                Debug.Log("[lab] inventory "+String.Join(" ",map.OrderByDescending(x=>x.Value).Select(x=>x.Key+"="+x.Value).ToArray()));
            }
            Debug.Log("[lab] PASS");
        }catch(Exception e){Debug.Log("[lab] FAIL "+e);}
        world=null;
        Application.Quit();
    }
}
