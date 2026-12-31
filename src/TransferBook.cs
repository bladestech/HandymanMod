using System;
using System.Collections.Generic;
using System.Linq;

namespace Handyman {
    // One automatic transfer switch. The game's power tree only knows the live input. The other one is kept here.
    public class TransferSwitch {
        public int X,Y,Z;
        public string Owner,Home,Grid; // Positions the two input wires come from, or null.
        public bool OnGrid;            // Which input is live.
        public int Mode;               // 0 automatic, 1 home, 2 grid.
        public int Reserve=20;         // Percent of battery kept back for a grid failure.
        public bool OffGrid;           // Run generators before buying from the grid.
        public int Day,Deal;           // What the grid has cost today is counted from Since, on this agreement.
        public long Since;
        public bool At(int x,int y,int z){return X==x && Y==y && Z==z;}
        internal string Live {get{return OnGrid?Grid:Home;}}
        internal string Parked {get{return OnGrid?Home:Grid;}}
    }
    // What each side could give this house right now, in watts.
    public struct TransferView {
        public bool GridUp;
        public int GridFree,Sun,Cell,Engine,Load;
        public double Charge; // 0 to 1, or below 0 when the home has no batteries.
        // Takes off what the rest of the home's circuit uses, in the order a plant spends it.
        public void Share(int others){
            int o=Math.Max(0,others),n;
            n=Math.Min(o,Sun);Sun-=n;o-=n;
            n=Math.Min(o,Cell);Cell-=n;o-=n;
            Engine-=Math.Min(o,Engine);
        }
        public int Need {get{return Math.Max(1,Load);}}
        public bool Quiet {get{return Sun+Cell>=Need;}} // Carries the house without an engine.
        public bool Any {get{return Sun+Cell+Engine>=Need;}}
        public bool Some {get{return Sun+Cell+Engine>0;}}
    }
    public static class TransferMath {
        public const int Recover=30,Dwell=20,Start=5; // Percent above the reserve, seconds between planned moves, seconds for an engine to start.
        public static int Next(int reserve,int step){return Math.Max(0,Math.Min(80,reserve+step*10));}
        public static int Back(int reserve){return Math.Min(95,reserve+Recover);}
        // True when the house should be on the grid. Sun, batteries down to the reserve, grid, then engines.
        public static bool Want(TransferSwitch s,TransferView v){
            if(s.Mode!=0)return s.Mode==2;
            if(!v.GridUp)return s.OnGrid && !v.Some;
            // A grid too small for the house is no help. A load too big for either side stays where it is.
            if(v.GridFree<v.Need)return !v.Any && s.OnGrid || !v.Some;
            double charge=v.Charge*100;
            bool bank=v.Charge>=0;
            if(!s.OnGrid){
                if(v.Sun>=v.Need || v.Quiet && (!bank || charge>s.Reserve))return false;
                return !(s.OffGrid && v.Any);
            }
            // Coming back asks for a margin, so clouds and a nearly empty battery do not make it chatter.
            if(v.Sun>=v.Need*1.15)return false;
            if(bank && v.Quiet && charge>=Back(s.Reserve))return false;
            return !(s.OffGrid && v.Sun+v.Engine>=v.Need);
        }
        // Seconds to wait before a wanted move. Dead houses move at once, after the engine has had time to start.
        public static float Wait(TransferSwitch s,TransferView v,bool toGrid,float sinceMove){
            if(s.Mode!=0)return 0;
            bool dead=s.OnGrid?!v.GridUp:!v.Any;
            if(!dead)return Math.Max(0,Dwell-sinceMove);
            return toGrid || v.Quiet?0:Start;
        }
    }
    public sealed partial class UtilityBook {
        public List<TransferSwitch> Transfers=new List<TransferSwitch>();
        readonly Dictionary<string,TransferSwitch> transfers=new Dictionary<string,TransferSwitch>();
        void IndexTransfers(){
            foreach(var t in Transfers){
                Require(!String.IsNullOrWhiteSpace(t.Owner) && !transfers.ContainsKey(Spot(t.X,t.Y,t.Z)) && t.Mode>=0 && t.Mode<=2 && t.Reserve>=0 && t.Reserve<=80
                    && (t.Home==null || Position(t.Home)) && (t.Grid==null || Position(t.Grid)),"Invalid transfer switch.");
                transfers.Add(Spot(t.X,t.Y,t.Z),t);
            }
        }
        public TransferSwitch TransferAt(string key){TransferSwitch t;return key!=null && transfers.TryGetValue(key,out t)?t:null;}
        public TransferSwitch PlaceTransfer(int x,int y,int z,string owner){
            RemoveTransfer(x,y,z);
            if(String.IsNullOrWhiteSpace(owner))return null;
            var t=new TransferSwitch{X=x,Y=y,Z=z,Owner=owner};
            Transfers.Add(t);transfers.Add(Spot(x,y,z),t);
            return t;
        }
        public bool RemoveTransfer(int x,int y,int z){
            TransferSwitch t;
            if(!transfers.TryGetValue(Spot(x,y,z),out t))return false;
            transfers.Remove(Spot(x,y,z));
            return Transfers.Remove(t);
        }
        // Puts a new wire on the side it belongs to. A second wire of the same kind takes the free side.
        // Returns true for the grid side.
        public bool FitWire(TransferSwitch t,string from,bool metered){
            Require(t.Home!=from && t.Grid!=from,"Already connected.");
            bool grid=metered || t.Home!=null && t.Grid==null;
            if(grid)t.Grid=from;else t.Home=from;
            return grid;
        }
        // Dukes spent through this switch since midnight.
        public long SpentToday(TransferSwitch t,int day,ServiceAgreement c){
            int deal=c==null?0:c.Number;
            if(t.Day!=day || t.Deal!=deal){t.Day=day;t.Deal=deal;t.Since=c==null?0:c.TotalMicroCredits;}
            return c==null?0:Math.Max(0,c.TotalMicroCredits-t.Since);
        }
        // Breaker settings stay with a line while a transfer switch rests on its other supply.
        public bool Parked(Breaker b){
            var t=TransferAt(b.Line);
            return t!=null && (t.Home==b.Panel || t.Grid==b.Panel);
        }
    }
}
