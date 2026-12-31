using System;
using System.IO;
using System.Linq;
using Handyman;

static class TransferCases {
    static int checks;
    static void Check(bool ok,string msg){checks++;if(!ok)throw new Exception("Transfer: "+msg);}
    static TransferView V(int sun,int cell,int engine,double charge,int load,int grid=5000){
        return new TransferView{Sun=sun,Cell=cell,Engine=engine,Charge=charge,Load=load,GridUp=grid>0,GridFree=grid};
    }
    public static int Run(string path){
        checks=0;
        var s=new TransferSwitch();
        // The true-to-life order: sun, batteries to the reserve, grid, engines.
        Check(!TransferMath.Want(s,V(600,0,0,-1,500)),"sun carries the house");
        Check(!TransferMath.Want(s,V(0,1000,3000,.21,500)),"batteries above the reserve carry it");
        Check(TransferMath.Want(s,V(0,1000,3000,.20,500)),"at the reserve it buys, engine or not");
        Check(!TransferMath.Want(s,V(600,1000,0,.05,500)),"sun alone still counts with flat batteries");
        Check(TransferMath.Want(s,V(300,0,3000,-1,500)),"half a sun is not enough");
        Check(TransferMath.Want(s,V(0,400,3000,.9,500)),"too big a load for the batteries buys");
        Check(!TransferMath.Want(s,V(0,1000,0,.05,500,0)),"no grid: the reserve is there to be used");
        Check(!TransferMath.Want(s,V(0,0,3000,-1,500,0)),"no grid: engines");
        Check(!TransferMath.Want(s,V(0,400,3000,.9,500,100)),"a grid too small for the house is no help");
        Check(!TransferMath.Want(s,V(0,400,300,.9,2000,100)),"too much for both sides stays home");
        s.OnGrid=true;Check(TransferMath.Want(s,V(0,400,300,.9,2000,100)),"or stays on the grid");s.OnGrid=false;
        s.OffGrid=true;
        Check(!TransferMath.Want(s,V(0,1000,3000,.05,500)) && !TransferMath.Want(s,V(0,0,3000,0,500)),"off-grid first uses engines before buying");
        Check(TransferMath.Want(s,V(0,0,0,0,500)),"off-grid first still buys when everything is empty");
        s.OffGrid=false;s.OnGrid=true;
        Check(TransferMath.Want(s,V(0,1000,0,.3,500)) && !TransferMath.Want(s,V(0,1000,0,.5,500)),"comes back 30 points above the reserve");
        Check(TransferMath.Want(s,V(500,0,0,-1,500)) && !TransferMath.Want(s,V(600,0,0,-1,500)),"sun needs a margin to come back");
        Check(TransferMath.Want(s,V(0,0,0,-1,500,0)) && !TransferMath.Want(s,V(0,0,1,-1,500,0)),"with nothing anywhere it stays put");
        foreach(int m in new[]{1,2})for(int i=0;i<2;i++){s.Mode=m;s.OnGrid=i==1;Check(TransferMath.Want(s,V(0,0,0,-1,1,0))==(m==2) && TransferMath.Want(s,V(9,9,9,1,1))==(m==2),"by hand it goes where it is told");}
        s.Mode=0;
        s.OnGrid=true;
        Check(TransferMath.Wait(s,V(0,0,3000,-1,500,0),false,0)==TransferMath.Start,"an engine needs time to start");
        Check(TransferMath.Wait(s,V(0,900,3000,.5,500,0),false,0)==0,"batteries take over at once");
        Check(TransferMath.Wait(s,V(900,0,0,-1,500),false,5)==TransferMath.Dwell-5,"planned moves are spaced out");
        s.OnGrid=false;Check(TransferMath.Wait(s,V(0,0,0,0,500),true,0)==0,"a dead home gets the grid at once");
        var o=V(100,200,300,.5,1);o.Share(250);
        Check(o.Sun==0 && o.Cell==50 && o.Engine==300,"others spend sun first, then batteries");
        o.Share(9999);Check(!o.Some,"nothing goes below zero");
        Check(TransferMath.Next(0,-1)==0 && TransferMath.Next(80,1)==80 && TransferMath.Next(20,1)==30 && TransferMath.Back(80)==95,"reserve steps");

        // Many days of random homes. The rules must never leave a house dark while some side could carry it, never
        // dig into the reserve while the grid is up, and never chatter.
        var r=new Random(7);
        for(int home=0;home<300;home++){
            var t=new TransferSwitch{Reserve=r.Next(0,9)*10,OffGrid=r.Next(4)==0};
            int peak=r.Next(0,2500),bank=r.Next(3)==0?0:r.Next(300,3000),engine=r.Next(2)==0?0:3000,load=r.Next(50,1500),outage=r.Next(0,3)==0?r.Next(2000,6000):-1;
            double size=bank*4000.0,left=size*r.NextDouble();
            float moved=-99,since=-1;int moves=0,dark=0;
            for(int now=0;now<14400;now++){ // Two days of 7200 s, one step a second.
                double day=now%7200/7200.0;
                int sun=day>.25 && day<.75?peak:0;
                bool up=!(outage>=0 && now>outage && now<outage+1500);
                var v=new TransferView{Sun=sun,Cell=left>0?bank:0,Engine=engine,Charge=bank>0?left/size:-1,Load=load,GridUp=up,GridFree=up?6000:0};
                bool want=TransferMath.Want(t,v);
                if(want!=t.OnGrid){
                    if(since<0)since=now;
                    float wait=TransferMath.Wait(t,v,want,now-moved);
                    if(!(wait>0 && (wait!=TransferMath.Start || now-since<wait))){t.OnGrid=want;moved=now;since=-1;moves++;}
                }else since=-1;
                bool lit=t.OnGrid?up:v.Any;
                dark=lit || !up && !v.Any?0:dark+1;
                Check(dark<=TransferMath.Dwell+TransferMath.Start,"dark for "+dark+" s with power to be had");
                int spare=sun-(t.OnGrid?0:load);
                double before=left;
                if(bank>0)left=Math.Max(0,Math.Min(size,left+(spare>0?Math.Min(spare,bank)*.8:Math.Max(spare,-bank))));
                if(up && !t.OffGrid && v.Charge*100<t.Reserve-2 && now-moved>TransferMath.Dwell)Check(left>=before,"the reserve is left alone while the grid is up");
            }
            Check(moves<60,"home "+home+" moved "+moves+" times in two days");
        }

        // The book.
        var b=new UtilityBook();
        var one=b.PlaceTransfer(1,2,3,"me");
        Check(b.FitWire(one,"5,5,5",false)==false && b.FitWire(one,"6,6,6",true) && one.Home=="5,5,5" && one.Grid=="6,6,6","a metered wire is the grid");
        try{b.FitWire(one,"5,5,5",false);Check(false,"same wire twice");}catch(InvalidOperationException){checks++;}
        var two=b.PlaceTransfer(4,2,3,"me");
        Check(b.FitWire(two,"6,6,6",true) && !b.FitWire(two,"5,5,5",false) && two.Home=="5,5,5","either order");
        var three=b.PlaceTransfer(7,2,3,"me");
        Check(!b.FitWire(three,"8,8,8",false) && b.FitWire(three,"9,9,9",false) && three.Grid=="9,9,9","two supplies of your own fill both sides");
        // Breaker settings survive while the line rests on the other side, on both suppliers.
        b.LimitLine("5,5,5","1,2,3",500);b.LimitLine("6,6,6","1,2,3",1000);
        Check(b.BreakerAt("5,5,5","1,2,3").Limit==500 && b.BreakerAt("6,6,6","1,2,3").Limit==1000 && b.Breakers.All(b.Parked),"each side keeps its breaker");
        b.LimitLine("5,5,5","3,3,3",500);b.LimitLine("6,6,6","3,3,3",1000);
        Check(b.Breakers.Count==3 && b.BreakerAt("5,5,5","3,3,3")==null,"ordinary lines still have one feeder");
        // What today cost.
        b.Found("sup","North");b.Placed("6,6,6","sup");b.Deposit("me",1000);b.Accept("me",b.Offer("sup",null,"6,6,6",10).Number);
        var c=b.Get("me",1);
        Check(b.SpentToday(one,3,c)==0,"nothing yet");
        b.Deliver("6,6,6",500);Check(b.SpentToday(one,3,c)==5000,"counts from the start of the day");
        Check(b.SpentToday(one,4,c)==0,"midnight starts again");
        one.OnGrid=true;one.Reserve=40;one.Mode=2;one.OffGrid=true;
        b.Save(path);b=UtilityBook.Load(path);
        var l=b.TransferAt("1,2,3");
        Check(b.Transfers.Count==3 && l.OnGrid && l.Reserve==40 && l.Mode==2 && l.OffGrid && l.Home=="5,5,5" && l.Grid=="6,6,6" && b.BreakerAt("6,6,6","1,2,3").Limit==1000,"survives a restart");
        Check(b.RemoveTransfer(1,2,3) && b.TransferAt("1,2,3")==null && !b.RemoveTransfer(1,2,3),"removal");
        Console.WriteLine("Transfer: "+checks+" checks");
        return checks;
    }
}
