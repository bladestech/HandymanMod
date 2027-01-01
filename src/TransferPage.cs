using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Handyman {
    // What the transfer switch's screen, lamps and lever show.
    static partial class Transfer {
        const string Good="121,206,110",Warn="248,185,73",Bad="222,82,62",Idle="130,130,124",Dead="62,62,58",Teal="80,220,204";
        static string N(double v){return Math.Round(v).ToString("N0",CultureInfo.InvariantCulture);}
        static string Share(double v){return Math.Max(0,Math.Min(1,v)).ToString("0.###",CultureInfo.InvariantCulture);}
        // Lamps show which side has power to give. The lever shows which one is in use.
        internal static GridReading Read(PowerItem me){
            var r=new GridReading();
            var t=HandymanMod.Book.TransferAt(HandymanMod.Key(me.Position));
            if(t==null)return r;
            var v=Look(HandymanMod.Book,t,me);
            r.Watts=me.IsPowered?Load(me):0;r.A=r.Watts/3000f;
            r.Lamps=(v.Some?1:0)|(v.GridUp?2:0)|(Starting(me) || t.Mode!=0?4:0)|(t.OnGrid?1<<16:0);
            return r;
        }
        internal static string Act(UtilityBook b,Vector3i pos,string actor,string op,string arg){
            var t=Mine(b,pos,actor);
            string said;
            if(op=="tmode"){
                int m;
                if(!Int32.TryParse(arg,out m) || m<0 || m>2)throw new InvalidOperationException("That button is out of date. Try again.");
                t.Mode=m;said=m==0?"Automatic. The switch picks the supply.":(m==1?t.Home:t.Grid)==null?"Held on "+(m==1?"HOME":"GRID")+", which has no wire. Your house stays off until you press AUTO.":m==1?"Held on HOME until you change it.":"Held on GRID until you change it.";
            }else if(op=="treserve"){t.Reserve=TransferMath.Next(t.Reserve,arg=="-1"?-1:1);said="Keeps "+t.Reserve+"% of the batteries for a grid failure.";}
            else if(op=="torder"){t.OffGrid=!t.OffGrid;said=t.OffGrid?"Generators run before you buy from the grid.":"Generators run only when the grid is down.";}
            else{
                if(t.Home==null && t.Grid==null)throw new InvalidOperationException("Nothing is wired to it yet.");
                Swap(b,t);said="HOME and GRID have traded places.";
            }
            due=0;HandymanMod.Changed=true;
            return said;
        }
        static void Source(Dictionary<string,string> d,string key,int watts,bool there,string none){
            d[key]=there?N(watts)+" W":none;d[key+"_rgb"]=there && watts>0?"235,226,200":Idle;
        }
        internal static void Show(UtilityBook b,string actor,Vector3i pos,Func<string,string> name,Dictionary<string,string> d){
            d["title"]="TRANSFER SWITCH";
            var me=PowerManager.Instance.GetPowerItemByWorldPos(pos);
            var t=b.TransferAt(HandymanMod.Key(pos));
            if(t==null){d["next"]="This switch was not placed by a player, so nobody can run it. Pick it up and place it again.";return;}
            bool mine=Breakers.Friend(t.Owner,actor);
            if(!Is(me)){
                foreach(var k in new[]{"h_state","g_state"}){d[k]="NOT WIRED";d[k+"_rgb"]=Idle;}
                foreach(var k in new[]{"path_h_rgb","path_g_rgb","path_o_rgb","m0_rgb","m1_rgb","m2_rgb"})d[k]=Dead;
                d["house"]="0 W";d["house_state"]="NO POWER";d["house_state_rgb"]=Bad;d["blade_rgb"]="168,164,150";d["keep"]=t.Reserve+"%";d["order"]=t.OffGrid?"Generators, then grid":"Grid, then generators";
                d["next"]="Use the wire tool: run one wire here from your own switchboard and one from your service meter.";
                return;
            }
            if(mine)d["mine"]="true";
            Settle(t,me);
            var v=Look(b,t,me);
            var home=At(t.Home);var grid=At(t.Grid);
            bool lit=me.IsPowered,starting=Starting(me);
            // The home side.
            var root=home==null?null:Root(home);
            var raw=home!=null && Up(b,home,me)?Supply(root):new TransferView{Charge=-1};
            var f=root!=null && PlantPool.IsBoard(root)?PlantPool.Read((PowerGenerator)root):null;
            bool sun=f!=null?f.SunCount>0:root is PowerSolarPanel,cell=raw.Charge>=0,fuel=f!=null?f.FuelCount>0:root is PowerGenerator;
            Source(d,"h_sun",raw.Sun,sun,"None");Source(d,"h_cell",raw.Cell,cell,"None");Source(d,"h_gen",raw.Engine,fuel,"None");
            d["h_state"]=home==null?"NOT WIRED":v.Some?(t.OnGrid?"READY":"IN USE"):"NO POWER";
            d["h_state_rgb"]=home==null?Idle:!v.Some?Bad:t.OnGrid?"235,226,200":Good;
            d["h_fill"]=Share(raw.Charge);d["h_keep_fill"]=Share(cell?t.Reserve/100.0:0);
            d["h_note"]=home==null?"Wire your own switchboard or generator to it":cell?N(raw.Charge*100)+"% charged, keeps "+t.Reserve+"% for a grid failure":"No batteries on this side";
            // Times at the present load.
            var hold=Hold(t,me);int load=Math.Max(1,v.Load);
            if(lit || v.Load>1){
                if(hold.Stored>0 && !hold.SunAlone(load))d["h_cell_time"]=Panel.Span(hold.Lasts(hold.Stored,load));
                if(hold.Fuel>0 && !hold.SunAlone(load))d["h_gen_time"]=Panel.Span(hold.Lasts(hold.Fuel,load));
            }
            double kept=Math.Min(hold.Stored,t.Reserve/100.0*hold.Full);
            d["keep_note"]=t.Reserve==0?"Nothing is saved for a grid failure":kept<=0?"Saved for when the grid fails":hold.SunAlone(load)?"Untouched while the sun carries the house":"Lasts "+Panel.Span(hold.Lasts(kept,load))+" if the grid fails";
            double edge=Until(hold,t.Reserve/100.0),back=Until(hold,TransferMath.Back(t.Reserve)/100.0);
            // The grid side.
            var deal=Deal(b,t);
            d["g_state"]=grid==null?"NOT WIRED":v.GridUp?(t.OnGrid?"IN USE":"READY"):"NO POWER";
            d["g_state_rgb"]=grid==null?Idle:!v.GridUp?Bad:t.OnGrid?Good:"235,226,200";
            d["g_who"]=grid==null?"None":deal!=null?name(deal.OwnerId):Meter(grid)!=null?"No agreement":"Your own";
            d["g_rate"]=grid==null?"None":deal==null?"Free":Panel.Fine(deal.MicroCreditsPerWattTick*UtilityBook.PerKwh)+" Dukes/kWh";
            d["g_today"]=(Today(b,t)/(double)UtilityBook.Unit).ToString("N0",CultureInfo.InvariantCulture)+" Dukes";
            d["g_note"]=grid==null?"Wire your service meter to it":deal==null?"This side is not billed":deal.NewRate!=0?"New price waiting at your meter":"About "+Panel.Hourly(deal.MicroCreditsPerWattTick,load)+" Dukes an hour at this load";
            d["g_time"]=deal==null || !mine?"":Double.IsInfinity(Panel.Afford(b,deal))?"No limit":Panel.Span(Panel.Afford(b,deal)/load);
            // The path the power takes.
            bool viaHome=!t.OnGrid && lit,viaGrid=t.OnGrid && lit;
            d["path_h_rgb"]=viaHome?Teal:Dead;d["path_g_rgb"]=viaGrid?Teal:Dead;d["path_o_rgb"]=lit?Teal:Dead;
            d["blade_h_on"]=!t.OnGrid && me.Parent!=null?"true":"false";d["blade_g_on"]=t.OnGrid && me.Parent!=null?"true":"false";
            d["blade_rgb"]=lit?Teal:"168,164,150";
            d["house"]=lit?N(Load(me))+" W":"0 W";
            d["house_state"]=starting?"SWITCHING":lit?(t.OnGrid?"ON GRID":"ON HOME"):"NO POWER";
            d["house_state_rgb"]=starting?Warn:lit?Good:Bad;
            for(int i=0;i<3;i++){d["m"+i+"_rgb"]=t.Mode==i?Teal:Dead;if(mine)d["mode"+i+"_do"]="tmode:"+i;}
            d["keep"]=t.Reserve+"%";
            d["order"]=t.OffGrid?"Generators, then grid":"Grid, then generators";
            if(mine){d["keepBack_do"]="treserve:-1";d["keepNext_do"]="treserve:1";d["orderFlip_do"]="torder";d["swap_do"]="tswap";}
            d["next"]=!mine?"This switch belongs to "+name(t.Owner)+". You can look, but not touch.":
                home==null && grid==null?"Use the wire tool: run one wire here from your own switchboard and one from your service meter.":
                me.Children.Count==0?"Run a wire from this switch to your house, or to a breaker panel.":
                t.Mode!=0 && (t.Mode==1?home:grid)==null?"Held on "+(t.Mode==1?"HOME":"GRID")+", which has no wire. Press AUTO to use the other side.":
                home==null?"Run a wire here from your own switchboard to use your own power first.":
                grid==null?"Run a wire here from your service meter to have the grid as backup.":
                starting?"Waiting for the generator to get up to speed.":
                t.Mode!=0 && !lit?"Held on "+(t.Mode==1?"HOME":"GRID")+", which has no power to give. Press AUTO to use whichever side works.":
                t.Mode!=0?"Held on "+(t.Mode==1?"HOME":"GRID")+" by hand. Press AUTO to let the switch choose.":
                !v.Some && !v.GridUp?"Neither side has power to give.":
                !v.GridUp?"The grid is down, so your home runs on everything it has.":
                !t.OnGrid?(v.Sun>=v.Need?"Running on your own sun.":v.Quiet?"Running on your batteries. "+(edge>0?"About "+Panel.Span(edge)+" until it moves to the grid at "+t.Reserve+"%.":"It moves to the grid at "+t.Reserve+"%."):"Running on your generators."):
                raw.Charge>=0?"Buying from the grid. It moves back "+(back>0 && raw.Charge*100<TransferMath.Back(t.Reserve)?"in about "+Panel.Span(back)+", with the batteries at ":"when the batteries reach ")+TransferMath.Back(t.Reserve)+"%, or once the sun can carry the house.":
                "Buying from the grid until your own supply can carry the house.";
        }
    }
}
