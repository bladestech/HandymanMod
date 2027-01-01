using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Handyman {
    // A player can own many companies. The first is the player's own account. Each further one is an account of its own,
    // named after the player who founded it, with its own Dukes, plants, meters, customers and crew.
    // No game code, so the unit tests can check it.
    public sealed partial class UtilityBook {
        public const int CompanyLimit=100;
        internal static bool CompanyName(string s){return s!=null && s.Length>=2 && s.Length<=32 && Regex.IsMatch(s,@"\A[\p{L}\p{N}][\p{L}\p{M}\p{N} &'.,!+#_()-]*\z") && !s.Contains("  ") && !s.EndsWith(" ",StringComparison.Ordinal);}
        // The player behind a company.
        public string Person(string id){Account a;return id!=null && people.TryGetValue(id,out a) && a.Founder!=null?a.Founder:id;}
        public bool Owns(string owner,string actor){return owner!=null && actor!=null && (owner==actor || Person(owner)==actor);}
        // Two companies of the same player. Equipment may move between these, and only these.
        public bool Kin(string from,string to){return from!=null && to!=null && Person(from)==Person(to);}
        public Account[] Companies(string actor){
            var me=For(actor);
            var all=Accounts.Where(a=>(a.Player==actor || a.Founder==actor) && a.Company!=null).ToArray();
            return all.Length==0?new[]{me}:all;
        }
        // The company whose page this player has open.
        public string Seat(string actor){
            string id=For(actor).Active;Account a;
            return id!=null && Owns(id,actor) && people.TryGetValue(id,out a) && a.Company!=null?id:Companies(actor)[0].Player;
        }
        public void Sit(string actor,int number){
            Require(number>=0 && number<Accounts.Count && Owns(Accounts[number].Player,actor) && Accounts[number].Company!=null,"That is not your company.");
            For(actor).Active=Accounts[number].Player;
        }
        public string Start(string actor,string name){
            var me=For(actor);
            string id=actor;
            if(me.Company!=null){
                Require(Companies(actor).Length<CompanyLimit,"You already own "+CompanyLimit+" companies.");
                int n=2;
                while(people.ContainsKey(actor+"~"+n))n++;
                id=actor+"~"+n;
            }
            Nameable(name);
            var a=For(id);
            a.Company=name;
            if(id!=actor)a.Founder=actor;
            me.Active=id;
            return id;
        }
        void Nameable(string name){
            Require(CompanyName(name),"Use 2 to 32 letters, numbers, spaces or simple punctuation, and start with a letter or number.");
            Require(!Accounts.Any(o=>String.Equals(o.Company,name,StringComparison.OrdinalIgnoreCase)),"Company name taken.");
        }
        // Why a company cannot be closed yet, or null.
        public string Busy(string id){
            return Person(id)==id?"Your first company stays. You can rename it.":
                Units.Any(u=>u.Owner==id)?"Give its plants to another company first.":
                Sites.Any(s=>s.Owner==id)?"Give its meters to another company first, or pick them up.":
                open.Values.Any(c=>c.OwnerId==id)?"End its agreements first.":null;
        }
        // Past agreements still name the account, so it stays in the book without a name. Its Dukes go to the player's own balance.
        public string Close(string actor,int number){
            Require(number>=0 && number<Accounts.Count && Owns(Accounts[number].Player,actor) && Accounts[number].Company!=null,"That is not your company.");
            var a=Accounts[number];
            string busy=Busy(a.Player),name=a.Company;
            Require(busy==null,busy);
            foreach(var t in Accounts){
                if(t.Boss==a.Player){t.Boss=null;Notify(t.Player,name+" closed, so you are no longer on its crew.");}
                if(t.Asked==a.Player)t.Asked=null;
            }
            foreach(var m in Machines)if(m.Owner==a.Player)m.Owner=actor;
            foreach(var p in Projects)if(p.Owner==a.Player && !Projects.Any(o=>o.Owner==actor && o.Site==p.Site))p.Owner=actor;
            var me=For(actor);
            me.Balance=checked(me.Balance+a.Balance);a.Balance=0;a.Company=null;me.Active=null;
            return name;
        }
        // A machine or switchboard that is not part of a plant yet goes to another company.
        public void Assign(int x,int y,int z,string owner){
            string was=MachineOwner(x,y,z);
            if(was==owner)return;
            Require(was==null || Kin(was,owner),"That machine belongs to someone else.");
            Require(!Units.Any(u=>u.At(x,y,z)),"That machine is already part of a plant.");
            RecordOwner(x,y,z,owner);
        }
        // A meter belongs to the company whose plant feeds it, until somebody signs an agreement.
        public bool Follow(string meter,string owner){
            Site s;
            if(!sites.TryGetValue(meter,out s) || s.Owner==owner || open.ContainsKey(meter) || !Kin(s.Owner,owner))return false;
            s.Owner=owner;
            return true;
        }
        // Hands a whole plant to another company of the same player. The meters are those its lines feed.
        public void HandOver(string from,string name,string to,IEnumerable<string> meters){
            Require(from!=to,"It already belongs to that company.");
            Require(Person(from)==Person(to) && For(to).Company!=null,"That is not your company.");
            var all=Plant(from,name).ToArray();var fed=new HashSet<string>(meters);
            Require(all.Length>0,"Unknown plant.");
            Require(!Plant(to,name).Any(),For(to).Company+" already has a plant called "+all[0].Name+".");
            Require(!open.Values.Any(c=>c.OwnerId==from && fed.Contains(c.MeterId)),"Its customers signed with "+For(from).Company+". End those agreements first.");
            foreach(var u in all){
                u.Owner=to;RecordOwner(u.X,u.Y,u.Z,to);
                foreach(var p in Projects)if(p.Unit==At(u))p.Owner=to;
            }
            foreach(var m in fed)Follow(m,to);
        }
        void IndexCompanies(){
            foreach(var a in Accounts){
                if(a.Founder!=null)Require(people.ContainsKey(a.Founder) && people[a.Founder].Founder==null && a.Player.StartsWith(a.Founder+"~",StringComparison.Ordinal) && a.Owed==0 && a.Boss==null && a.Asked==null,"Invalid company owner.");
                if(a.Active!=null && !people.ContainsKey(a.Active))a.Active=null;
            }
        }
    }
}
