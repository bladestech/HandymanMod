using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Handyman {
    public static class PlanPreview {
        // Explicit wattages are additional circuits. Existing power draw remains reserved.
        public static string Describe(int[] capacities,string[] circuits,int[] ports=null){
            if(capacities.Length==0 || capacities.Length>6)throw new InvalidOperationException("Choose a plant with one to six banks.");
            if(circuits.Length==0 || circuits.Length>9)throw new InvalidOperationException("Specify one to nine loads, for example /hm plan East 100! 200 70?");
            var watts=new int[circuits.Length];
            var priorities=new int[circuits.Length];
            for(int i=0;i<circuits.Length;i++){
                string token=circuits[i];
                priorities[i]=token.EndsWith("!")?0:token.EndsWith("?")?2:1;
                if(priorities[i]!=1)token=token.Substring(0,token.Length-1);
                int n;
                if(!int.TryParse(token,NumberStyles.None,CultureInfo.InvariantCulture,out n) || n<1 || n>65535)
                    throw new InvalidOperationException("Loads must be 1-65535 W. Add ! for critical or ? for optional.");
                watts[i]=n;
            }
            int[] targets=Dispatch.Plan(capacities,watts,priorities,Enumerable.Repeat(-1,watts.Length).ToArray(),ports);
            var lines=new List<string>();
            for(int i=0;i<circuits.Length;i++)
                lines.Add(circuits[i]+" -> "+(targets[i]<0?"no fit":"B"+(targets[i]+1)));
            return "Preview only | "+String.Join(", ",lines.ToArray())+". Use /hm bank <plant> <number> for coordinates.";
        }
    }
}
