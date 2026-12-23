using System;
using UnityEngine;

namespace Handyman {
    public static class Reports {
        // Use the POI record. No polling, block scans or forced loading in normal play.
        public static string Survey(World world, Vector3 position){
            var site=world.GetPOIAtPosition(position);
            if(site==null)return "Outside a mapped site. Build a generating station here or survey an existing utility.";
            string id=(site.name??"").Split('.')[0];
            bool company=id=="utility_electric_co_01" || id=="utility_electric_co_02";
            bool sub=id.StartsWith("utility_substation_",StringComparison.Ordinal) ||
                id=="site_utility_01" || id=="site_utility_02" || id=="site_utility_09";
            if(!company && !sub)return "No recognized electricity company or substation here.";
            var p=site.boundingBoxPosition;
            var size=site.boundingBoxSize;
            string label=company?"Electric company":"Substation";
            int west=p.x & ~15, east=(p.x+size.x-1) | 15, south=p.z & ~15, north=(p.z+size.z-1) | 15;
            return label+" | Quest resets can affect chunks X "+west+" to "+east+", Z "+south+" to "+north+
                ". Keep permanent service outside this rectangle.";
        }

        // Follow vanilla parent links, including in unloaded chunks. Report only
        // the first unpowered component after a working one along this path.
        public static string Trace(PowerItem meter){
            if(meter==null)return "Meter has no circuit. Connect the incoming line.";
            int links=0;
            double distance=0;
            PowerItem node=meter;
            PowerItem fault=null;
            while(node.Parent!=null){
                if(++links>65535)return "Circuit too deep to trace.";
                if(!node.IsPowered && node.Parent.IsPowered)fault=node;
                distance+=Vector3.Distance(node.Position.ToVector3(),node.Parent.Position.ToVector3());
                node=node.Parent;
            }
            var source=node as PowerSource;
            if(source==null)return "Incoming line ends without a source at "+HandymanMod.Key(node.Position)+".";
            string state;
            var generator=source as PowerGenerator;
            if(generator!=null && generator.CurrentFuel==0)state="Source off, fuel empty";
            else if(!source.IsOn)state="Source off";
            else if(generator!=null && generator.MaxOutput==0)state="No generator capacity, check engines";
            else if(fault!=null)state="First unpowered block "+HandymanMod.Key(fault.Position);
            else state=meter.IsPowered?"Supply on":"Supply unavailable";
            return state+" | "+links+" spans, "+Math.Round(distance)+" m | source load "+source.LastPowerUsed+" / "+source.MaxOutput+" W.";
        }
    }
}
