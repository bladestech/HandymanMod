using System;
using Handyman;
using UnityEngine;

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
    }
    void Dynamic(PowerGenerator g,UtilityBook book,long total){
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
    }
}
