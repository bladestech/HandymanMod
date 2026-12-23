using System;

namespace Handyman {
    // At most nine feeders. A bit represents one unsplittable feeder. For each
    // bank, try every subset of the remaining feeders that fits. This requires
    // at most 6 * 3^9 transitions and never modifies a live circuit.
    public static class Dispatch {
        public static int[] Plan(int[] capacities,int[] loads,int[] priorities,int[] current,int[] freePorts=null){
            int n=loads.Length,m=capacities.Length;
            if(n>9 || m>6 || priorities.Length!=n || current.Length!=n)throw new ArgumentException("Unsupported planning dimensions.");
            int count=1<<n;
            if(freePorts!=null && freePorts.Length!=m)throw new ArgumentException("Expected one port count per bank.");
            int[] demand=new int[count],score=new int[count],ports=new int[count];
            for(int i=0;i<n;i++){
                if(loads[i]<1 || loads[i]>65535 || priorities[i]<0 || priorities[i]>2 || current[i]<-1 || current[i]>=m)
                    throw new ArgumentOutOfRangeException("loads");
                // Decimal digits encode counts of critical, standard and optional
                // circuits. Nine feeders cannot overflow into the next digit.
                int points=priorities[i]==0?100:priorities[i]==1?10:1;
                for(int set=0;set<(1<<i);set++){
                    ports[set|(1<<i)]=ports[set]+1;
                    demand[set|(1<<i)]=demand[set]+loads[i];
                    score[set|(1<<i)]=score[set]+points;
                }
            }
            int[,] choice=new int[m,count];
            int[] cost=new int[count];
            long[] imbalance=new long[count];
            for(int set=1;set<count;set++)cost[set]=int.MaxValue;
            for(int b=0;b<m;b++){
                int limit=capacities[b];
                int slots=freePorts==null?9:freePorts[b];
                if(limit<0 || limit>65535)throw new ArgumentOutOfRangeException("capacities");
                int[] moves=new int[count];
                for(int i=0;i<n;i++){
                    int delta=(current[i]==b?-1:current[i]==-1?1:0);
                    for(int set=0;set<(1<<i);set++)moves[set|(1<<i)]=moves[set]+delta;
                }
                // Descending order keeps all smaller subsets at the previous
                // bank's values until the current state is complete.
                for(int set=count-1;set>=0;set--){
                    int best=int.MaxValue,selected=0;
                    long balance=long.MaxValue;
                    for(int take=set;;take=(take-1)&set){
                        int prior=set^take;
                        if(ports[take]<=slots && demand[take]<=limit && cost[prior]!=int.MaxValue){
                            int candidate=cost[prior]+moves[take];
                            long spare=limit-demand[take];
                            long penalty=imbalance[prior]+spare*spare;
                            if(candidate<best || (candidate==best && penalty<balance)){
                                best=candidate;balance=penalty;selected=take;
                            }
                        }
                        if(take==0)break;
                    }
                    cost[set]=best;imbalance[set]=balance;choice[b,set]=selected;
                }
            }
            int served=0;
            for(int set=1;set<count;set++){
                if(cost[set]==int.MaxValue || score[set]<score[served])continue;
                if(score[set]>score[served] || cost[set]<cost[served] ||
                    (cost[set]==cost[served] && imbalance[set]<imbalance[served]))served=set;
            }
            int[] result=new int[n];
            for(int i=0;i<n;i++)result[i]=-1;
            for(int b=m-1;b>=0;b--){
                int take=choice[b,served];
                for(int i=0;i<n;i++)if((take&(1<<i))!=0)result[i]=b;
                served^=take;
            }
            return result;
        }
    }
}
