using System;
using System.Linq;
using Handyman;

static class PoolCases {
    public static int Run(){
        int checks=0;
        var rng=new Random(90);
        for(int n=0;n<2000;n++){
            var cap=Enumerable.Range(0,rng.Next(0,8)).Select(i=>rng.Next(4)==0?0:rng.Next(1,3001)).ToArray();
            int want=rng.Next(-5,12000);
            var got=PoolMath.Share(cap,want);
            if(got.Sum()!=Math.Min(Math.Max(0,want),cap.Sum()))throw new Exception("Share total "+n);
            for(int i=0;i<cap.Length;i++)if(got[i]<0 || got[i]>cap[i])throw new Exception("Share bound "+n);
        }
        checks++;
        if(!PoolMath.Share(new[]{3000,3000},1000).SequenceEqual(new[]{500,500}))throw new Exception("Equal engines share");
        checks++;
        int cost=PoolMath.ChargeCost(360);
        if(cost!=450 || PoolMath.ChargeCost(90)!=113)throw new Exception("Charge cost "+cost);
        checks++;
        // Whatever the input pattern, stored energy never exceeds 80% of what went in.
        int stored=0;long paid=0,steps=0;
        for(int i=0;i<5000;i++){
            int input=rng.Next(0,1201);
            paid+=input;steps+=PoolMath.Steps(ref stored,input,cost,1000);
            if(steps*360>paid*0.8 || paid!=steps*cost+stored)throw new Exception("Battery made energy");
        }
        checks++;
        stored=449;
        if(PoolMath.Steps(ref stored,1000,cost,2)!=2 || stored!=549)throw new Exception("Step room");
        checks++;
        return checks;
    }
}
