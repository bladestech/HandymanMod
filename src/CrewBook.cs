using System;
using System.Collections.Generic;
using System.Linq;

namespace Handyman {
    // Who works for which company. No game code, so the unit tests can check it.
    public sealed partial class UtilityBook {
        // The company owner this player works for, or null.
        public string Boss(string id){Account a;return id!=null && people.TryGetValue(id,out a)?a.Boss:null;}
        // Plant machines and meters go to the company while their builder is on its crew.
        public string Placer(string id){return Boss(id)??id;}
        public bool Works(string owner,string actor){return Owns(owner,actor) || owner!=null && actor!=null && Boss(actor)==owner;}
        // Two people in the same company, the owner included.
        public bool Mates(string a,string b){
            if(a==null || b==null)return false;
            a=Person(a);b=Person(b);
            string x=Person(Boss(a)),y=Person(Boss(b));
            return a==b || x==b || y==a || x!=null && Boss(a)==Boss(b);
        }
        public Account[] Crew(string owner){return Accounts.Where(a=>a.Boss==owner).ToArray();}
        // Nobody joins without saying yes, because it decides who owns what they build.
        public void Invite(string actor,string target){
            Require(For(actor).Company!=null,"Create a company first.");
            Require(target!=Person(actor),"You already run this company.");
            var t=For(target);
            Require(t.Boss!=actor,"That player is already on your crew.");
            Require(t.Boss==null,"That player already works for another company.");
            Require(Person(Boss(Person(actor)))!=target,"You are on that player's crew.");
            Require(t.Asked!=actor,"That player already has your invitation.");
            t.Asked=actor;
            Notify(target,For(actor).Company+" invites you to join its crew. Type /hm and press CREW to answer.");
        }
        // The invitation the player read is the one they answer, even if another company asked meanwhile.
        void Same(Account a,int from){Require(from<0 || a.Asked==null || Accounts.IndexOf(For(a.Asked))==from,"That invitation has changed. Read the new one first.");}
        public int Asker(string actor){var a=For(actor);return a.Asked==null?-1:Accounts.IndexOf(For(a.Asked));}
        public string Join(string actor,int from=-1){
            var a=For(actor);
            Same(a,from);
            string boss=a.Asked;
            Require(boss!=null && For(boss).Company!=null,"You have no invitation.");
            Require(a.Boss==null,"Leave your current crew first.");
            Require(Person(Boss(Person(boss)))!=actor,"That player is on your crew.");
            a.Boss=boss;a.Asked=null;
            return For(boss).Company;
        }
        public void Decline(string actor,int from=-1){
            Same(For(actor),from);
            Require(For(actor).Asked!=null,"You have no invitation.");
            For(actor).Asked=null;
        }
        public string Leave(string actor){
            var a=For(actor);
            Require(a.Boss!=null,"You are not on a crew.");
            string was=a.Boss;
            a.Boss=null;
            return was;
        }
        // Also takes back an invitation that was not answered.
        public void Dismiss(string actor,string target){
            var t=For(target);
            Require(t.Boss==actor || t.Asked==actor,"That player is not on your crew.");
            if(t.Boss==actor){t.Boss=null;Notify(target,"You are no longer on the crew of "+For(actor).Company+".");}
            if(t.Asked==actor)t.Asked=null;
        }
        // A damaged link only loses the job, never the book.
        void IndexCrew(){
            foreach(var a in Accounts){
                if(!Hires(a,a.Boss))a.Boss=null;
                if(!Hires(a,a.Asked))a.Asked=null;
            }
        }
        bool Hires(Account a,string boss){Account o;return boss!=null && Person(boss)!=a.Player && people.TryGetValue(boss,out o) && o.Company!=null;}
    }
}
