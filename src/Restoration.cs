using System;
using System.Collections.Generic;
using System.Linq;

namespace Handyman {
    // Record a witnessed restart, independent of the quest block's short-lived state.
    public sealed class Restoration {
        public string Owner,Site;
        public int West,East,South,North;
        public string Unit;
        public bool InResetChunk(int x,int z){
            return (x>>4)>=(West>>4) && (x>>4)<=(East>>4) && (z>>4)>=(South>>4) && (z>>4)<=(North>>4);
        }
        // Banks and switchboards are three blocks long in either direction.
        public bool ClearOfReset(int x,int z){
            for(int i=-1;i<=1;i++)for(int k=-1;k<=1;k++)if(InResetChunk(x+i,z+k))return false;
            return true;
        }
        public bool IsExterior(int x,int z){
            long dx=Math.Max(0L,Math.Max((long)West-x,(long)x-East));
            long dz=Math.Max(0L,Math.Max((long)South-z,(long)z-North));
            return !InResetChunk(x,z) && dx<=100 && dz<=100 && dx*dx+dz*dz>0 && dx*dx+dz*dz<=10000;
        }
    }

    public sealed partial class UtilityBook {
        public List<Restoration> Projects=new List<Restoration>();
        public Restoration Inspect(string actor,string site,int x,int z,int width,int depth){
            Require(For(actor).Company!=null,"Create a company first.");
            Require(width>0 && depth>0,"Invalid site dimensions.");
            var old=Projects.FirstOrDefault(r=>r.Owner==actor && r.Site==site);
            if(old!=null)return old;
            var r1=new Restoration{Owner=actor,Site=site,West=x,South=z,East=checked(x+width-1),North=checked(z+depth-1)};
            Projects.Add(r1);
            return r1;
        }
        public Restoration Candidate(string actor,int x,int y,int z){
            string unit=x+","+y+","+z;
            Require(Units.Any(u=>u.Owner==actor && u.At(x,y,z)),"Register this bank with your company first.");
            var nearby=Projects.Where(r=>r.Owner==actor && r.IsExterior(x,z) && (r.Unit==null || r.Unit==unit)).ToArray();
            Require(nearby.Length>0,"Inspect a restarted utility generator first. Place the bank outside the reset chunks, within 100 m of the site.");
            Require(nearby.Length==1,"Multiple surveyed sites in range. Move closer to just one.");
            Require(!Projects.Any(r=>r.Unit==unit && r!=nearby[0]),"Bank already serves a site.");
            return nearby[0];
        }
        public Restoration Connect(string actor,int x,int y,int z){
            var project=Candidate(actor,x,y,z);
            project.Unit=x+","+y+","+z;
            return project;
        }
        public void ReleaseUnit(int x,int y,int z){
            string key=x+","+y+","+z;
            foreach(var r in Projects)if(r.Unit==key)r.Unit=null;
        }
    }
}
