using System;

namespace Handyman {
    // Integer watt arithmetic for one plant update. No game types, so it is unit tested directly.
    public static class PoolMath {
        // Split demand across sources in proportion to what each can give right now.
        // Always allocates exactly min(demand, total capacity) and never exceeds a capacity.
        public static int[] Share(int[] capacity,int demand){
            var share=new int[capacity.Length];
            long total=0;
            foreach(int c in capacity){if(c<0)throw new ArgumentException("Negative capacity.");total+=c;}
            long want=Math.Min(Math.Max(0,demand),total),given=0,seen=0;
            for(int i=0;i<capacity.Length;i++){
                seen+=capacity[i];
                // Rounding the running total leaves no remainder to hand out.
                long upto=total==0?0:want*seen/total;
                share[i]=(int)(upto-given);
                given=upto;
            }
            return share;
        }
        // Vanilla returns 90 units for every 5 charged. A pooled plant would turn that into
        // free generation, so charging here costs more than it gives back.
        public static int ChargeCost(int outputPerCharge){
            return (outputPerCharge*5+3)/4;
        }
        // Adds input to a partly paid charge step. Returns whole steps and keeps the rest.
        public static int Steps(ref int stored,int input,int cost,int room){
            stored+=input;
            int steps=Math.Min(stored/cost,room);
            stored-=steps*cost;
            return steps;
        }
    }
}
