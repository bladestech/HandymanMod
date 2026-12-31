using System;
using Handyman;
using UnityEngine;
using TriggerKind=PowerTrigger.TriggerTypes;

public partial class Lab {
    void Alternate(PowerSource s,int n){
        var pos=new Vector3i(51+n,40,70);
        var meter=new PowerItem{Parent=s,RequiredPower=1,BlockID=(ushort)Block.GetBlockValue("hmServiceMeter").type,Position=pos};
        var light=new PowerItem{Parent=meter,RequiredPower=7};
        meter.Children.Add(light);s.Children.Add(meter);
        s.CurrentPower=500;s.MaxPower=500;s.MaxOutput=30;s.isOn=true;s.hasChangesLocal=true;
        for(int i=0;i<10;i++)s.Update();
        Debug.Log("[lab] alternate "+s+" draw="+s.LastPowerUsed+" on="+s.IsPowered+" usage="+HandymanMod.Total(pos));
        Check(HandymanMod.Total(pos)==70,"alternative supply "+s);
        s.IsOn=false;s.Update();
        Check(HandymanMod.Total(pos)==70,"alternative cutoff "+s);
    }
    void LoadChanges(UtilityBook book){
        var pos=new Vector3i(55,40,70);
        var g=new PowerGenerator{MaxPower=15000,CurrentPower=15000,OutputPerFuel=11250,MaxOutput=30,CurrentFuel=10,isOn=true,hasChangesLocal=true};
        var meter=new PowerItem{Parent=g,RequiredPower=1,BlockID=(ushort)Block.GetBlockValue("hmServiceMeter").type,Position=pos};
        var light=new PowerItem{Parent=meter,RequiredPower=7};
        g.Children.Add(meter);meter.Children.Add(light);
        long total=0;
        var rng=new System.Random(442);
        for(int i=0;i<800;i++){
            if(i%11==0){
                light.RequiredPower=(ushort)rng.Next(1,30);
                light.SendHasLocalChangesToRoot();
            }
            if(i%79==0)g.IsOn=!g.IsOn;
            g.Update();
            if(g.IsOn)total+=light.RequiredPower;
            if(HandymanMod.Total(pos)!=total)throw new Exception("Variable demand divergence at "+i);
        }
        Check(HandymanMod.Total(pos)==total,"800 variable load and outage ticks");
        g.IsOn=true;
        string key=HandymanMod.Key(pos);
        book.Placed(key,"testSeller");
        var deal=book.Offer("testSeller","testBuyer",key,2);
        book.Accept("testBuyer",deal.Number);
        MeterGate.Tick(book);
        g.MaxOutput=6;
        light.RequiredPower=7;
        g.hasChangesLocal=true;
        g.Update();
        long draw=HandymanMod.Total(pos)-total;
        Check(draw==5 && !light.IsPowered && g.LastPowerUsed==6,"overload consumes 5 W at unpowered 7 W load");
        Check(HandymanMod.Loss(pos)==5 && deal.TotalMicroCredits==0,"no billing for partial load");
        total+=draw;
        var small=new PowerItem{Parent=meter,RequiredPower=2};
        meter.Children.Insert(0,small);
        g.hasChangesLocal=true;
        for(int i=0;i<5;i++)g.Update();
        Check(small.IsPowered && !light.IsPowered && HandymanMod.Loss(pos)==20 && deal.TotalMicroCredits==20,"bill only powered sibling through cached updates");
        total+=25;
        book.Cancel("testBuyer",deal.Number);
        book.Removed(key);
        g.MaxOutput=30;
        var inner=new PowerItem{Parent=meter,RequiredPower=1,BlockID=meter.BlockID,Position=new Vector3i(56,40,70)};
        meter.Children.Clear();meter.Children.Add(inner);inner.Children.Add(light);light.Parent=inner;
        g.hasChangesLocal=true;g.Update();
        Check(HandymanMod.Total(inner.Position)==0 && HandymanMod.Total(pos)==total+8,"one billing boundary per path");
        meter.Children.Clear();
        var trigger=new PowerTrigger{Parent=meter,RequiredPower=1,TriggerType=PowerTrigger.TriggerTypes.Switch};
        meter.Children.Add(trigger);trigger.Children.Add(light);light.Parent=trigger;
        trigger.IsTriggered=true;
        g.hasChangesLocal=true;g.Update();
        long on=HandymanMod.Total(pos);
        trigger.IsTriggered=false;
        g.Update();
        long off=HandymanMod.Total(pos);
        Debug.Log("[lab] switch on="+(on-total-8)+" off="+(off-on));
        Check(on-total-8==8 && off-on==1,"switch accounting");
        var second=new PowerTrigger{Parent=trigger,RequiredPower=1,TriggerType=PowerTrigger.TriggerTypes.Switch};
        trigger.Children.Clear();trigger.Children.Add(second);
        second.Children.Add(light);light.Parent=second;
        for(int mask=0;mask<4;mask++){
            trigger.IsTriggered=(mask&1)!=0;
            second.IsTriggered=(mask&2)!=0;
            long start=HandymanMod.Total(pos);
            g.hasChangesLocal=true;
            for(int tick=0;tick<4;tick++)g.Update();
            int demand=mask==3?9:mask==1?2:1;
            Debug.Log("[lab] switches "+mask+" draw="+g.LastPowerUsed+" metered="+(HandymanMod.Total(pos)-start));
            Check(HandymanMod.Total(pos)-start==4*demand && g.LastPowerUsed==1+demand,"series switches "+mask);
        }
        ChargeBattery(g,meter,false);
        ChargeBattery(g,meter,true);
    }
    void ChargeBattery(PowerGenerator g,PowerItem meter,bool batteryFirst){
        var pos=meter.Position;
        var bank=new PowerBatteryBank{BlockID=(ushort)Block.GetBlockValue("batterybank").type};
        bank.SetValuesFromBlock();
        var cell=new ItemStack(ItemClass.GetItem("carBattery"),1);
        cell.itemValue.UseTimes=8;
        bank.Stacks=new[]{cell};
        bank.Parent=meter;bank.isOn=true;
        meter.Children.Clear();meter.Children.Add(bank);
        long baseline=HandymanMod.Total(pos);
        g.MaxOutput=5;g.hasChangesLocal=true;g.Update();bank.Update();
        Check(cell.itemValue.UseTimes==8 && HandymanMod.Total(pos)==baseline,"insufficient charging input");
        g.MaxOutput=6;g.hasChangesLocal=true;
        for(int tick=1;tick<=12;tick++){
            if(batteryFirst)bank.Update();
            g.Update();
            if(!batteryFirst)bank.Update();
            int restored=8-(int)cell.itemValue.UseTimes;
            Debug.Log("[lab] charging "+tick+" restored="+restored+" metered="+(HandymanMod.Total(pos)-baseline));
            Check(Math.Abs(restored-Math.Min(tick,8))<=1 && HandymanMod.Total(pos)-baseline==5*Math.Min(tick,8),"battery tick "+tick);
        }
        Check(cell.itemValue.UseTimes==0 && bank.LastInputAmount==0 && g.LastPowerUsed==1 && HandymanMod.Loss(pos)==20,"charging stopped, battery first "+batteryFirst);
    }
    void FuelRange(){
        int cases=0;
        foreach(ushort load in new ushort[]{8,499,1000,3000})
        foreach(ushort buffer in new ushort[]{0,3750,3751,15000})
        foreach(ushort fuel in new ushort[]{1,2,4}){
            var gen=new PowerGenerator{MaxPower=15000,CurrentPower=buffer,OutputPerFuel=11250,
                MaxOutput=3000,CurrentFuel=fuel,isOn=true,hasChangesLocal=true};
            var light=new PowerItem{Parent=gen,RequiredPower=load};
            gen.Children.Add(light);
            gen.Update();
            long expected=PlantOperations.RemainingUpdates(gen);
            int count=0;
            while(gen.IsOn && count<8000){
                gen.Update();
                if(gen.IsOn)count++;
            }
            if(expected!=count || gen.IsOn || !Reports.Trace(light).Contains("fuel empty"))
                throw new Exception("Fuel estimate "+load+"/"+buffer+"/"+fuel+" expected "+expected+" actual "+count);
            cases++;
        }
        Check(cases==48,"48 fuel cutoff forecasts");
    }
    static PowerTrigger Control(TriggerKind kind, bool active,PowerItem parent){
        PowerTrigger t=kind==TriggerKind.TimerRelay ? new PowerTimerRelay() : new PowerTrigger();
        t.TriggerType=kind;t.Parent=parent;t.RequiredPower=1;
        // The real timer recomputes its state from world time on power receipt.
        if(t is PowerTimerRelay && !active)((PowerTimerRelay)t).EndTime=0;
        t.isActive=active;t.isTriggered=active;
        parent.Children.Add(t);
        return t;
    }
    static bool Sensor(TriggerKind t){
        return t==TriggerKind.Motion || t==TriggerKind.PressurePlate || t==TriggerKind.TripWire;
    }
    void TriggerPairs(){
        var pos=new Vector3i(58,40,70);
        int cases=0;
        foreach(TriggerKind a in Enum.GetValues(typeof(TriggerKind)))
        foreach(TriggerKind b in Enum.GetValues(typeof(TriggerKind)))
        for(int mask=0;mask<4;mask++){
            bool first=(mask&1)!=0,second=(mask&2)!=0;
            var g=new PowerGenerator{MaxPower=15000,CurrentPower=15000,OutputPerFuel=11250,
                MaxOutput=30,CurrentFuel=10,isOn=true,hasChangesLocal=true};
            var m=new PowerItem{Parent=g,RequiredPower=1,BlockID=(ushort)Block.GetBlockValue("hmServiceMeter").type,Position=pos};
            g.Children.Add(m);
            var last=Control(b,second,Control(a,first,m));
            last.Children.Add(new PowerItem{Parent=last,RequiredPower=7});
            long start=HandymanMod.Total(pos);
            for(int i=0;i<4;i++)g.Update();
            bool pair=Sensor(a) && Sensor(b);
            int expected=1+((pair||first)?1:0)+((pair?(first||second):(first&&second))?7:0);
            long metered=HandymanMod.Total(pos)-start;
            if(g.LastPowerUsed!=1+expected || metered!=4*expected || HandymanMod.Loss(pos)!=0)
                throw new Exception("Trigger pair "+a+" "+b+" "+mask+" expected "+expected+" draw="+g.LastPowerUsed+" metered="+metered);
            cases++;
        }
        Check(cases==100,"100 mixed trigger cases");
    }
    void BatteryDrain(bool refresh){
        var pos=new Vector3i(refresh?60:59,40,70);
        var bank=new PowerBatteryBank{BlockID=(ushort)Block.GetBlockValue("batterybank").type};
        bank.SetValuesFromBlock();
        var cell=new ItemStack(ItemClass.GetItem("carBattery"),1);
        int capacity=cell.itemValue.MaxUseTimes;
        Check(capacity>=2 && bank.OutputPerCharge==90,"real battery capacity");
        cell.itemValue.UseTimes=capacity-2;
        bank.Stacks=new[]{cell};bank.CurrentPower=0;bank.MaxOutput=30;
        bank.isOn=true;bank.hasChangesLocal=true;
        var meter=new PowerItem{Parent=bank,RequiredPower=1,BlockID=(ushort)Block.GetBlockValue("hmServiceMeter").type,Position=pos};
        bank.Children.Add(meter);
        var load=new PowerItem{Parent=meter,RequiredPower=7};
        meter.Children.Add(load);
        long delivered=0;
        for(int tick=1;tick<=30;tick++){
            if(refresh && tick==23)bank.hasChangesLocal=true;
            bank.Update();
            if(load.IsPowered)delivered+=7;
            if(tick==1 || (tick>=22 && tick<=24))Debug.Log("[lab] drain "+tick+" refresh="+refresh+" buffer="+bank.CurrentPower+" watts="+bank.LastPowerUsed+" meter="+HandymanMod.Total(pos)+" loss="+HandymanMod.Loss(pos)+" light="+load.IsPowered);
            if(HandymanMod.Total(pos)-HandymanMod.Loss(pos)!=delivered)
                throw new Exception("Bill and powered light diverged on discharge "+tick);
        }
        Check(delivered==(refresh?154:161) && !load.IsPowered && bank.CurrentPower==0 && bank.LastPowerUsed==0,
            "battery cutoff tracks light, refresh "+refresh);
    }
    void Dynamic(PowerGenerator g,UtilityBook book,long total){
        FuelRange();
        TriggerPairs();
        BatteryDrain(false);
        BatteryDrain(true);
        w.SetBlock(new Vector3i(1708,45,1810),BlockValue.Air,true,true);
        Check(book.Units.Count==1,"bank destruction removes plant registration");
        Alternate(new PowerSolarPanel{HasLight=true,lightUpdateTime=Time.time+1000},1);
        var bank=new PowerBatteryBank{BlockID=(ushort)Block.GetBlockValue("batterybank").type};
        bank.SetValuesFromBlock();
        Check(bank.OutputPerCharge==90,"stock battery refill");
        Alternate(bank,2);
        LoadChanges(book);
        var meter=Node(1);
        var light=Node(2);
        // Same generator, unmetered sibling. Charge only power that crosses the meter.
        var other=new PowerItem{Parent=g,RequiredPower=43};
        g.Children.Add(other);
        g.hasChangesLocal=true;
        for(int i=0;i<5;i++)g.Update();
        total+=35;
        Check(HandymanMod.Total(P(1))==total && g.LastPowerUsed==51,"separate sibling");
        g.Children.Remove(other);
        PowerManager.Instance.RemoveParent(light);
        for(int i=0;i<5;i++)g.Update();
        Check(HandymanMod.Total(P(1))==total && g.LastPowerUsed==1,"no downstream load");
        PowerManager.Instance.SetParent(light,meter);
        for(int i=0;i<10;i++)g.Update();
        total+=70;
        Check(HandymanMod.Total(P(1))==total && g.LastPowerUsed==8,"rewire");
        var before=book.For("testBuyer").Balance;
        var active=book.Contracts.FindLast(c=>c.MeterId==HandymanMod.Key(P(1)));
        w.SetBlock(P(1),BlockValue.Air,true,true);
        for(int i=0;i<10;i++)g.Update();
        Check(!light.IsPowered && g.LastPowerUsed==0,"meter removed");
        Check(HandymanMod.Total(P(1))==total && book.For("testBuyer").Balance==before,"no stale charges");
        Check(active.Status==ServiceAgreementStatus.Cancelled,"service ends on removal");
        var unique=new Platform.Local.UserIdentifierLocal("Pilot");
        var block=Block.GetBlockValue("hmServiceMeter");
        var chunk=(Chunk)w.GetChunkFromWorldPos(P(1));
        block.Block.OnBlockAdded(w,chunk,P(1),block,unique);
        Check(book.Sites.Count==1 && book.Sites[0].Owner==unique.CombinedString,"installer identity callback");
        SharedSupply(book);
    }

    void SharedSupply(UtilityBook book){
        const string seller="sharedSupplier";
        book.Found(seller,"SharedGrid");book.For(seller).Balance=1000*UtilityBook.Unit;
        var source=new PowerGenerator{MaxPower=15000,CurrentPower=15000,OutputPerFuel=11250,
            MaxOutput=16,CurrentFuel=10,isOn=true};
        var meters=new PowerItem[2];
        var buyers=new[]{"northUser","southUser"};
        var rates=new[]{3,11};
        var draw=new long[2];var loss=new long[2];
        for(int i=0;i<2;i++){
            var m=new PowerItem{Parent=source,RequiredPower=1,BlockID=(ushort)HandymanMod.MeterBlock,Position=new Vector3i(71+i,40,70)};
            m.Children.Add(new PowerItem{Parent=m,RequiredPower=7});
            meters[i]=m;source.Children.Add(m);
            string key=HandymanMod.Key(m.Position);
            book.Placed(key,seller);
            book.For(buyers[i]).Balance=1000*UtilityBook.Unit;
            book.Accept(buyers[i],book.Offer(seller,buyers[i],key,rates[i]).Number);
        }
        // Expected downstream draw by customer, excluding the meter's own watt.
        int[,] expected={{7,7},{7,4},{4,7},{7,0},{7,7}};
        for(int phase=0;phase<5;phase++){
            if(phase==1)source.MaxOutput=13;
            if(phase==2)source.Children.Reverse();
            if(phase==3){source.Children.Remove(meters[1]);meters[1].Parent=null;}
            if(phase==4){meters[1].Parent=source;source.Children.Add(meters[1]);source.MaxOutput=16;}
            source.hasChangesLocal=true;
            for(int tick=0;tick<6;tick++){
                source.Update();
                long earned=0;
                for(int i=0;i<2;i++){
                    int watts=expected[phase,i];
                    draw[i]+=watts;
                    if(watts<7)loss[i]+=watts;
                    long due=(draw[i]-loss[i])*rates[i];
                    earned+=due;
                    var p=meters[i].Position;
                    if(HandymanMod.Total(p)!=draw[i] || HandymanMod.Loss(p)!=loss[i] ||
                        book.For(buyers[i]).Balance!=1000*UtilityBook.Unit-due ||
                        (watts>0 && meters[i].Children[0].IsPowered!=(watts==7)))
                        throw new Exception("Shared line mismatch "+phase+"/"+tick+"/"+i);
                }
                if(book.For(seller).Balance!=1000*UtilityBook.Unit+earned)throw new Exception("Shared revenue mismatch");
            }
        }
        Check(draw[0]==192 && draw[1]==150 && loss[0]==24 && loss[1]==24,"two customers isolated through overload, reversal and reconnect");
    }
}
