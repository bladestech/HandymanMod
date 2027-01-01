using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Handyman {
    // Dukes players have paid in, and the lines that stop when they run out. No game code, so the unit tests can check it.
    public sealed partial class UtilityBook {
        public static bool ShutOff=true; // The server's rule. Without it an unpaid agreement simply ends.
        const int Warn=11250; // Updates in half an hour.
        readonly HashSet<string> flipped=new HashSet<string>();
        // Meters whose supply has to be worked out again.
        public string[] TakeFlipped(){var a=flipped.ToArray();flipped.Clear();return a;}
        // True when nothing behind this meter may have power.
        public bool Closed(string meter){
            if(!ShutOff)return false;
            Site s;ServiceAgreement c;
            return sites.TryGetValue(meter,out s) && s.Off || open.TryGetValue(meter,out c) && c.Unpaid;
        }
        void Switch(string meter,bool off){
            Site s;
            if(!sites.TryGetValue(meter,out s) || s.Off==off)return;
            s.Off=off;flipped.Add(meter);
        }
        public void SwitchMeter(string actor,string meter,bool on){
            Require(Installer(meter)==actor,"Only the meter installer can do that.");
            Require(!open.ContainsKey(meter),"This line has an agreement. End it first.");
            Switch(meter,!on);
        }
        public int Deposit(string actor,int offered){
            Require(offered>0,"You are not carrying any Dukes.");
            var a=For(actor);
            a.Balance=checked(a.Balance+offered*Unit);a.Low=false;
            Resume();
            return offered;
        }
        public int Withdraw(string actor,int wanted,string from=null){
            var a=For(actor);var box=For(from??actor);
            Require(Owns(box.Player,actor),"Only the owner can take Dukes out.");
            int all=(int)Math.Min(20000,box.Balance/Unit),take=Math.Min(wanted,all); // One stack at a time.
            Require(a.Owed==0,"Your last Dukes are still on their way. Try again in a moment.");
            Require(take>0,"There are no whole Dukes to take out.");
            box.Balance-=take*Unit;
            // Kept until the player's game says they arrived, so a lost connection never eats them.
            int was=a.Slip;
            do a.Slip=slips.Next(1,9000000);while(a.Slip==was);
            a.Owed=take;
            return take;
        }
        static readonly Random slips=new Random();
        public bool Arrived(string actor,int slip){
            var a=For(actor);
            if(a.Owed==0 || a.Slip!=slip)return false;
            a.Owed=0;return true;
        }
        // Turns paid-up customers back on.
        public bool Resume(){
            bool any=false;
            foreach(var c in open.Values)if(c.Unpaid && people[c.CustomerId].Balance>=Math.Max(Unit,c.Due)){
                c.Unpaid=false;c.Due=0;flipped.Add(c.MeterId);any=true;
                Notify(c.CustomerId,"Your power is back on.");
            }
            return any;
        }
        void Unpaid(ServiceAgreement c,long charge){
            c.Unpaid=true;c.Due=charge;flipped.Add(c.MeterId);
            Notify(c.CustomerId,"You ran out of Dukes, so your power at "+c.MeterId+" is off. Add Dukes at the meter to turn it back on.");
            Notify(c.OwnerId,"The customer at "+c.MeterId+" ran out of Dukes. Their line is off until they pay.");
        }
        void WarnLow(Account a,long charge){
            if(a.Low || charge<=0 || a.Balance/charge>Warn)return;
            a.Low=true;
            long left=Math.Max(1,a.Balance/charge/375);
            Notify(a.Player,"Your power balance is running low, about "+left+(left==1?" minute":" minutes")+" at this load. Add Dukes at your meter.");
        }
        // Nobody has to fill in a form before their first wire.
        public string Company(string actor,string player){
            var a=For(actor);
            if(a.Company==null)Found(actor,Suggest(player));
            return a.Company;
        }
        public string Suggest(string player){
            string stem=Regex.Replace(player??"",@"[^A-Za-z0-9_-]","");
            if(stem.Length<2)stem="County";
            if(stem.Length>14)stem=stem.Substring(0,14);
            string name=stem+"-Power";
            for(int i=2;Taken(name);i++)name=stem+"-Power"+i;
            return name;
        }
        bool Taken(string name){return Accounts.Any(o=>String.Equals(o.Company,name,StringComparison.OrdinalIgnoreCase));}
        public void Rename(string actor,string name){
            var a=For(actor);
            string was=a.Company;
            if(was==name)return;
            a.Company=null;
            try{Found(actor,name);}catch(InvalidOperationException){a.Company=was;throw;}
        }
        // The first free name of the form Plant-1.
        public string NewPlant(string actor){for(int i=1;;i++)if(!Plant(actor,"Plant-"+i).Any())return "Plant-"+i;}

        // --- Wires between machines ------------------------------------------------------------------
        static string At(PlantUnit u){return Spot(u.X,u.Y,u.Z);}
        // Everything fed through this machine, nearest first.
        public List<PlantUnit> Behind(PlantUnit u){
            var list=new List<PlantUnit>{u};
            for(int i=0;i<list.Count;i++)foreach(var n in Units)
                if(n.Wire==At(list[i]) && n.Owner==u.Owner && !list.Contains(n))list.Add(n);
            list.RemoveAt(0);
            return list;
        }
        // Cutting a machine's wire also takes off the machines behind it.
        public int Cut(string actor,int x,int y,int z){
            var u=Units.FirstOrDefault(n=>n.At(x,y,z));
            Require(u!=null && u.Owner==actor,"That machine is not wired to a switchboard of yours.");
            var rest=Behind(u);
            foreach(var n in rest)UnregisterUnit(actor,n.X,n.Y,n.Z);
            UnregisterUnit(actor,x,y,z);
            return rest.Count+1;
        }
        // Taking a machine out of the list closes the gap, so the ones behind it keep working.
        public void Bridge(string actor,int x,int y,int z){
            var u=Units.FirstOrDefault(n=>n.At(x,y,z));
            Require(u!=null && u.Owner==actor,"No machine of yours is registered here.");
            foreach(var n in Units)if(n.Wire==At(u))n.Wire=u.Wire;
            UnregisterUnit(actor,x,y,z);
        }
    }
}
