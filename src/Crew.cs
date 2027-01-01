using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Handyman {
    // Who may work a company's equipment: its owner, its crew, and the server's admins.
    internal static class Crew {
        internal static int AdminLevel=1; // The highest permission level that counts as an admin. Below zero turns it off.
        internal static void Reset(){
            var b=Block.GetBlockByName("hmThermostat",false);
            string text;
            int n;
            AdminLevel=b!=null && b.Properties.Values.TryGetValue("HmAdminLevel",out text) && Int32.TryParse(text,out n)?n:1;
        }
        internal static Func<string,bool> Lookup=Ask; // The server test stands in for the admin list here.
        internal static bool Admin(string actor){return Lookup(actor);}
        static bool Ask(string actor){
            if(actor==null || AdminLevel<0 || GameManager.Instance==null || GameManager.Instance.World==null)return false;
            var id=PlatformUserIdentifierAbs.FromCombinedString(actor,false);
            if(id==null)return false;
            // Whoever hosts a game from their own client runs it.
            if(!GameManager.IsDedicatedServer && id.Equals(Platform.PlatformManager.InternalLocalUserIdentifier))return true;
            var tools=GameManager.Instance.adminTools;
            var client=SingletonMonoBehaviour<ConnectionManager>.Instance.Clients.ForUserId(id);
            // The connection knows every id a player has, so an admin listed by their Steam id counts too.
            return tools!=null && client!=null && client.loginDone && tools.Users.GetUserPermissionLevel(client)<=AdminLevel;
        }
        internal static bool Runs(UtilityBook b,string owner,string actor){return owner!=null && (b.Works(owner,actor) || Admin(actor));}
        // The name to act under: the owner's when this player may work for them, otherwise their own.
        internal static string Seat(UtilityBook b,string owner,string actor){return Runs(b,owner,actor)?owner:actor;}
        // Prices and agreements belong to the owner. Of everyone else, only an admin may touch them.
        internal static string Seller(string owner,string actor){return owner!=null && (HandymanMod.Book!=null && HandymanMod.Book.Owns(owner,actor) || Admin(actor))?owner:actor;}
        internal static string At(UtilityBook b,Vector3i p){return b.MachineOwner(p.x,p.y,p.z);}
        // A plant by name: your own first, then your employer's.
        internal static string Named(UtilityBook b,string actor,string plant){
            var mine=b.Companies(actor).FirstOrDefault(c=>b.Plant(c.Player,plant).Any());
            return mine!=null?mine.Player:b.Placer(actor);
        }
        internal static string Name(string id){
            if(HandymanMod.Book!=null)id=HandymanMod.Book.Person(id);
            foreach(var p in Commands.Online())if(p.Id.CombinedString==id)return p.Name;
            var all=GameManager.Instance.GetPersistentPlayerList();
            var who=PlatformUserIdentifierAbs.FromCombinedString(id,false);
            var data=all==null || who==null?null:all.GetPlayerData(who);
            string name=data==null || data.PlayerName==null?null:data.PlayerName.DisplayName;
            return String.IsNullOrEmpty(name)?"Offline player":name;
        }

        internal static string Act(UtilityBook b,Commands.Participant who,string op,string arg){
            string actor=who.Id.CombinedString;
            int n;
            if(op=="invite"){
                if(!Int32.TryParse(arg,out n))throw new InvalidOperationException("Nobody else is online.");
                var target=who.Find(n);
                if(target==null || target.Id==null)throw new InvalidOperationException("That player went offline.");
                string seat=b.Seat(actor);
                b.Company(seat,who.Name);
                b.Invite(seat,target.Id.CombinedString);
                return "Invitation sent to "+target.Name+".";
            }
            if((op=="join" || op=="decline") && (!Int32.TryParse(arg,out n) || n<0))throw new InvalidOperationException("You have no invitation.");
            if(op=="join"){
                string company=b.Join(actor,Int32.Parse(arg));
                b.Notify(b.Boss(actor),who.Name+" joined your crew.");
                return "You are on the crew of "+company+" now.";
            }
            if(op=="decline"){b.Decline(actor,Int32.Parse(arg));return "Invitation declined.";}
            if(op=="leave"){
                b.Notify(b.Leave(actor),who.Name+" left your crew.");
                return "You left the crew. What you build now is yours.";
            }
            if(op=="dismiss"){
                if(!Int32.TryParse(arg,out n) || n<0 || n>=b.Accounts.Count)throw new InvalidOperationException("Unknown player.");
                string id=b.Accounts[n].Player;
                b.Dismiss(b.Seat(actor),id);
                return Name(id)+" is off your crew.";
            }
            throw new InvalidOperationException("Unknown button.");
        }
        internal static List<string[]> Show(UtilityBook b,string actor,Dictionary<string,string> d){
            var me=b.For(actor);string seat=b.Seat(actor);
            d["title"]=b.Companies(actor).Length>1?"CREW OF "+b.For(seat).Company.ToUpperInvariant():"COMPANY CREW";
            if(me.Boss!=null){
                d["crew_head"]="YOU WORK FOR "+b.For(me.Boss).Company.ToUpperInvariant();
                d["crew_text"]="Plant machines and meters you place belong to that company. You can wire, switch and refuel all of its equipment. Prices, agreements and Dukes stay with its owner.";
                d["crewNo_on"]="true";d["crewNo_btn"]="LEAVE CREW";d["crewNo_do"]="!leave";
            }else if(me.Asked!=null){
                d["crew_head"]=b.For(me.Asked).Company.ToUpperInvariant()+" WANTS YOU";
                d["crew_text"]="If you join, plant machines and meters you place from now on belong to that company, even after you leave. What you already built stays yours.";
                d["crewYes_on"]="true";d["crewYes_btn"]="JOIN";d["crewYes_do"]="!join:"+b.Asker(actor);
                d["crewNo_on"]="true";d["crewNo_btn"]="DECLINE";d["crewNo_do"]="decline:"+b.Asker(actor);
            }else{
                d["crew_head"]="BUILD TOGETHER";
                d["crew_text"]="Your crew can build, wire, switch and refuel everything your company owns. Prices, agreements and Dukes stay with you.";
            }
            int i=0;
            foreach(var p in Commands.Online()){
                string id=p.Id.CombinedString;
                if(id==actor || b.Boss(id)!=null || b.For(id).Asked==seat || i>=16)continue;
                d["p"+i]=p.Name;d["p"+i+"_id"]=p.Number.ToString();i++;
            }
            d["people"]=i.ToString();
            if(i>0)d["invite_on"]="true";
            var on=new HashSet<string>(Commands.Online().Select(p=>p.Id.CombinedString));
            var list=new List<string[]>();
            for(int k=0;k<b.Accounts.Count;k++){
                var a=b.Accounts[k];
                bool crew=a.Boss==seat;
                if(!crew && a.Asked!=seat)continue;
                list.Add(new[]{Name(a.Player),crew?on.Contains(a.Player)?"On your crew, online":"On your crew, offline":"Invited, no answer yet",
                    !crew?"248,185,73":on.Contains(a.Player)?"121,206,110":"130,130,124",crew?"REMOVE":"CANCEL",(crew?"!":"")+"dismiss:"+k,"hm_crew"});
            }
            int hired=b.Crew(seat).Length;
            d["list"]=hired+(hired==1?" crew member":" crew members");
            d["next"]=me.Boss==null && me.Asked!=null?"Join only if you trust its owner.":
                i>0?"Pick a player and press INVITE. They have to say yes first.":
                "Nobody to invite right now. Players must be online and not on another crew.";
            return list;
        }
    }
}
