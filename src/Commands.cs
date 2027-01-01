using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using HarmonyLib;
using UnityEngine;

namespace Handyman {
    [HarmonyPatch(typeof(Block),"OnBlockAdded")]
    static class Install {
        static void Postfix(Vector3i __2,BlockValue __3,PlatformUserIdentifierAbs __4){
            var b=HandymanMod.Book;
            Climate.Placed(__2,__3,__4);
            Cold.Placed(__2,__3,__4);
            if(b!=null && HandymanMod.Worn(__3.type)==HandymanMod.MeterBlock && !__3.ischild){
                b.Placed(HandymanMod.Key(__2),__4==null?null:b.Placer(__4.CombinedString));
                HandymanMod.Flush();
            }
            if(b!=null && HandymanMod.Worn(__3.type)==HandymanMod.PanelBlock && !__3.ischild){
                b.RecordOwner(__2.x,__2.y,__2.z,__4==null?null:__4.CombinedString);
                HandymanMod.Changed=true;
            }
            if(b!=null && HandymanMod.Worn(__3.type)==HandymanMod.TransferBlock && !__3.ischild){
                b.PlaceTransfer(__2.x,__2.y,__2.z,__4==null?null:__4.CombinedString);
                HandymanMod.Changed=true;
            }
        }
    }
    [HarmonyPatch(typeof(BlockPowered),"OnBlockRemoved")]
    static class Remove {
        static void Prefix(Vector3i __2,BlockValue __3){
            var b=HandymanMod.Book;
            if(b!=null && HandymanMod.Worn(__3.type)==HandymanMod.MeterBlock && !__3.ischild){
                b.Removed(HandymanMod.Key(__2));
                HandymanMod.Flush();
            }
            if(b!=null && HandymanMod.Worn(__3.type)==HandymanMod.TransferBlock && !__3.ischild && b.RemoveTransfer(__2.x,__2.y,__2.z))HandymanMod.Changed=true;
            if(b!=null && HandymanMod.Worn(__3.type)==HandymanMod.PanelBlock && !__3.ischild){
                string at=HandymanMod.Key(__2);
                b.ForgetOwner(__2.x,__2.y,__2.z);
                b.DropBreakers(l=>l.Panel==at);
                HandymanMod.Changed=true;
            }
        }
    }

    internal static class Commands {
        static void Reply(ClientInfo who,string text) {
            who.SendPackage(NetPackageManager.GetPackage<NetPackageChat>().Setup(EChatType.Global,-1,"Handyman | "+text,null,EMessageSender.Server,GeneratedTextManager.BbCodeSupportMode.NotSupported));
        }

        // The one of this player's companies that made an agreement, otherwise the player.
        static string Side(UtilityBook b,string actor,string number){
            int n=Number(number);
            return n<=b.Contracts.Count && b.Owns(b.Contracts[n-1].OwnerId,actor)?b.Contracts[n-1].OwnerId:actor;
        }
        static int Number(string s){
            int n;
            if(!int.TryParse(s,out n)||n<1)throw new InvalidOperationException("Use a positive whole number.");
            return n;
        }
        static Vector3i Near(Participant who,bool bank=false){
            var w=GameManager.Instance.World;
            var center=who.Position();
            int x=Mathf.FloorToInt(center.x), y=Mathf.FloorToInt(center.y),z=Mathf.FloorToInt(center.z);
            float best=16;
            Vector3i result=Vector3i.zero;
            for(int i=x-4;i<=x+4;i++)for(int j=Math.Max(0,y-4);j<=Math.Min(255,y+4);j++)for(int k=z-4;k<=z+4;k++){
                float d=(new Vector3(i+.5f,j+.5f,k+.5f)-center).sqrMagnitude;
                if(d>best)continue;
                var p=new Vector3i(i,j,k);
                var found=w.GetBlock(p);
                if(bank?!HandymanMod.PlantBlock(found.type):HandymanMod.Worn(found.type)!=HandymanMod.MeterBlock)continue;
                // Solar banks span several blocks. Their circuit sits at the parent.
                result=found.ischild?found.Block.multiBlockPos.GetParentPos(p,found):p;best=d;
            }
            if(best>=16)throw new InvalidOperationException(bank?"Stand beside a Handyman switchboard, generator, battery or solar array.":"Stand within four blocks of a service meter.");
            return result;
        }
        static string Details(UtilityBook b,ServiceAgreement c){
            return "#"+c.Number+" "+b.For(c.OwnerId).Company+" at "+c.MeterId+" "+c.Status+" | "+UtilityBook.Priced(c.MicroCreditsPerWattTick)+(c.NewRate==0?"":", asks "+UtilityBook.Priced(c.NewRate))+" | "+c.TotalDeliveredWattTicks+" W-updates | paid "+UtilityBook.Credits(c.TotalMicroCredits)+(c.LimitMicroCredits>0?" of "+UtilityBook.Credits(c.LimitMicroCredits):"")+(c.EndReason==null?"":" | "+c.EndReason);
        }
        internal static ModEvents.EModEventResult Chat(ref ModEvents.SChatMessageData data) {
            string msg=(data.Message??"").Trim();
            if(msg=="!hm" || msg.StartsWith("!hm ",StringComparison.Ordinal))msg="/"+msg.Substring(1);
            if(msg!="/hm" && !msg.StartsWith("/hm ",StringComparison.Ordinal))return ModEvents.EModEventResult.Continue;
            var who=data.ClientInfo;
            const ModEvents.EModEventResult stop=ModEvents.EModEventResult.StopHandlersAndVanilla;
            var local=who==null && !GameManager.IsDedicatedServer && GameManager.Instance.World!=null?GameManager.Instance.World.GetPrimaryPlayer():null;
            if(local!=null && local.entityId==data.SenderEntityId){Execute(new Host(local),msg);return stop;}
            if(who==null || !who.loginDone || who.InternalId==null || who.entityId!=data.SenderEntityId)return stop;
            Execute(new Connected(who),msg);
            return stop;
        }
        internal abstract class Participant {
            public abstract int Number {get;}
            public abstract PlatformUserIdentifierAbs Id {get;}
            public abstract Vector3 Position();
            public abstract Participant Find(int n);
            public virtual bool Ready {get{return true;}}
            public abstract void Send(string message);
            public virtual void Show(string page){Send("Open a switchboard or meter to see its screen.");}
            public virtual string Name {get{return "Player "+Number;}}
            public virtual void Toast(string message){Send(message);} // On screen rather than in chat.
            public virtual void Give(Dictionary<string,string> payout){}
        }
        // The player hosting the game from their own client has no network connection to it.
        internal sealed class Host:Participant {
            readonly EntityPlayerLocal player;
            internal Host(EntityPlayerLocal p){player=p;}
            public override int Number {get{return player.entityId;}}
            public override PlatformUserIdentifierAbs Id {get{return Platform.PlatformManager.InternalLocalUserIdentifier;}}
            public override Vector3 Position(){return player.position;}
            public override string Name {get{return player.EntityName;}}
            public override Participant Find(int n){return n==Number?this:Lookup(n);}
            public override void Send(string text){GameManager.ShowTooltip(player,"Handyman | "+text,false,false,0);}
            public override void Give(Dictionary<string,string> d){XUiC_Console.Receive(false,"note",Vector3i.zero,d);}
            public override void Show(string page){XUiC_Console.Receive(true,page,Vector3i.zero,Panel.Page(HandymanMod.Book,this,page,Vector3i.zero,0,null,false));}
        }
        internal static Participant Lookup(int n){
            var local=GameManager.Instance.World==null?null:GameManager.Instance.World.GetPrimaryPlayer();
            if(local!=null && local.entityId==n)return new Host(local);
            var target=SingletonMonoBehaviour<ConnectionManager>.Instance.Clients.ForEntityId(n);
            return target==null || !target.loginDone || target.InternalId==null?null:new Connected(target);
        }
        internal static Participant For(ClientInfo who){return who==null || !who.loginDone || who.InternalId==null?null:new Connected(who);}
        internal sealed class Connected:Participant {
            readonly ClientInfo who;
            public Connected(ClientInfo client){who=client;}
            public override void Give(Dictionary<string,string> d){who.SendPackage(NetPackageManager.GetPackage<NetPackageHmPanel>().Setup(false,"note",Vector3i.zero,d));}
            public override int Number {get{return who.entityId;}}
            public override PlatformUserIdentifierAbs Id {get{return who.InternalId;}}
            public override Vector3 Position(){
                var player=GameManager.Instance.World.GetEntity(Number);
                if(player==null)throw new InvalidOperationException("Wait for your character to spawn.");
                return player.position;
            }
            public override Participant Find(int n){
                return Lookup(n);
            }
            public override bool Ready {get{return GameManager.Instance.World.GetEntity(Number)!=null;}}
            public override void Send(string text){ Reply(who,text); }
            public override void Toast(string text){who.SendPackage(NetPackageManager.GetPackage<NetPackageHmPanel>().Setup(false,"note",Vector3i.zero,new Dictionary<string,string>{{"said",text}}));}
            public override string Name {get{return who.playerName;}}
            public override void Show(string page){who.SendPackage(NetPackageManager.GetPackage<NetPackageHmPanel>().Setup(true,page,Vector3i.zero,Panel.Page(HandymanMod.Book,this,page,Vector3i.zero,0,null,false)));}
        }
        internal static IEnumerable<Participant> Online(){
            foreach(var client in SingletonMonoBehaviour<ConnectionManager>.Instance.Clients.List)
                if(client.loginDone && client.InternalId!=null)yield return new Connected(client);
            var local=GameManager.IsDedicatedServer || GameManager.Instance.World==null?null:GameManager.Instance.World.GetPrimaryPlayer();
            if(local!=null)yield return new Host(local);
        }
        internal static bool DeliverNotices(UtilityBook book,IEnumerable<Participant> players){
            bool any=false;
            foreach(var p in players){
                if(!p.Ready)continue;
                foreach(var text in book.TakeNotices(p.Id.CombinedString)){p.Send(text);any=true;} // Chat keeps a record.
            }
            return any;
        }
        internal static void Execute(Participant who,string msg){
            try{
                var b=HandymanMod.Book;
                if(b==null){who.Send("Accounts offline. Check server log.");return;}
                string actor=who.Id.CombinedString;
                var args=msg.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
                string op=args.Length>1?args[1].ToLowerInvariant():"panel";
                if(op=="panel"){who.Show("company");return;}
                string result;
                if(op=="company" && args.Length>=3){
                    string title=String.Join(" ",args.Skip(2).ToArray()),seat=b.Seat(actor);
                    if(b.For(seat).Company==null)b.Found(seat,title);else b.Rename(seat,title);
                    result="Your company is now "+title+".";
                }else if(op=="newcompany" && args.Length>=3){
                    string title=String.Join(" ",args.Skip(2).ToArray());
                    b.Start(actor,title);
                    result=title+" is open for business.";
                }else if(op=="companies"){
                    result=String.Join(" | ",b.Companies(actor).Take(12).Select(a=>(a.Company??"Personal")+", "+UtilityBook.Credits(a.Balance)+" Dukes").ToArray());
                }else if(op=="account"){
                    var a=b.For(actor);
                    result="Your player number is "+who.Number+". "+(a.Company??"Personal")+" | "+UtilityBook.Credits(a.Balance)+" Dukes paid in.";
                }else if(op=="bind" && args.Length==3){
                    var p=Near(who,true);
                    PlantOperations.Found(b,Crew.Seat(b,Crew.At(b,p),actor),who.Name);
                    PlantOperations.Register(b,GameManager.Instance.World,p,who.Id,args[2]);
                    HandymanMod.Flush();
                    result="Registered "+HandymanMod.Key(p)+" at "+args[2]+".";
                }else if(op=="unbind"){
                    var p=Near(who,true);
                    b.Bridge(Crew.Seat(b,Crew.At(b,p),actor),p.x,p.y,p.z);
                    HandymanMod.Flush();
                    result="Unregistered "+HandymanMod.Key(p)+".";
                }else if(op=="plants"){
                    var names=b.Units.Where(u=>b.Works(u.Owner,actor)).Select(u=>u.Name).Distinct().Take(10).ToArray();
                    result=names.Length==0?"Stand by your industrial generator and use /hm bind <plant>.":"Your plants | "+String.Join(", ",names)+". Use /hm plant <name>.";
                }else if(op=="bank" && args.Length==4){
                    result=PlantOperations.Bank(b,Crew.Named(b,actor,args[2]),args[2],Number(args[3]));
                }else if(op=="plan" && args.Length>=4){
                    result=PlantOperations.Plan(b,Crew.Named(b,actor,args[2]),args[2],args.Skip(3).ToArray());
                }else if(op=="plant" && args.Length==3){
                    result=PlantOperations.Summary(b,Crew.Named(b,actor,args[2]),args[2]);
                }else if(op=="inspect"){
                    var world=GameManager.Instance.World;
                    result=StationWork.Inspect(b,b.Boss(actor)??b.Seat(actor),world,who.Position());
                    HandymanMod.Flush();
                }else if(op=="commission"){
                    result=StationWork.Commission(b,b.Boss(actor)??b.Seat(actor),Near(who,true));
                    HandymanMod.Flush();
                }else if(op=="site"){
                    result=StationWork.Status(b,b.Boss(actor)??b.Seat(actor),args.Length==3?Number(args[2]):1);
                }else if(op=="survey"){
                    var world=GameManager.Instance.World;
                    result=Reports.Survey(world,who.Position());
                }else if(op=="trace"){
                    result=Reports.Trace(PowerManager.Instance.GetPowerItemByWorldPos(Near(who)));
                }else if(op=="meter"){
                    var p=Near(who);
                    var node=PowerManager.Instance.GetPowerItemByWorldPos(p);
                    result=HandymanMod.Key(p)+" | "+SourceTick.Reading(node)+" | "+HandymanMod.Total(p)+" W-updates drawn, "+HandymanMod.Loss(p)+" unbilled from partial loads.";
                }else if(op=="usage" && args.Length==3){
                    var c=b.Get(Side(b,actor,args[2]),Number(args[2]));
                    if(c.Status==ServiceAgreementStatus.Cancelled)throw new InvalidOperationException("Agreement closed. Use /hm show for past charges.");
                    result="#"+c.Number+" "+c.Status+" | "+SourceTick.Reading(HandymanMod.MeterNode(c.MeterId),c.MicroCreditsPerWattTick);
                }else if(op=="offer" && args.Length==4){
                    var target=who.Find(Number(args[2]));
                    if(target==null || target.Id==null)throw new InvalidOperationException("Customer must be online. Ask for their /hm account number.");
                    string spot=HandymanMod.Key(Near(who)),seller=b.Owns(b.Installer(spot),actor)?b.Installer(spot):actor;
                    b.Company(seller,who.Name);
                    var c=b.Offer(seller,target.Id.CombinedString,spot,UtilityBook.Rate(Number(args[3])));
                    HandymanMod.Flush();
                    if(HandymanMod.Book==null)throw new InvalidOperationException("Server save failed. Accounting suspended.");
                    target.Send(Details(b,c)+". /hm usage "+c.Number+", /hm accept "+c.Number+" [limit] or /hm cancel "+c.Number);
                    result="Offered "+Details(b,c);
                }else if((op=="price" || op=="agree") && args.Length==4){
                    int id=Number(args[2]),rate=UtilityBook.Rate(Number(args[3]));
                    string side=Side(b,actor,args[2]);
                    if(op=="price")b.Reprice(side,id,rate);else b.Answer(actor,id,rate,true);
                    result=Details(b,b.Get(side,id));
                }else if(op=="statement"){
                    result=b.Statement(b.Seat(actor));
                }else if(op=="list" && args.Length<=3){
                    result=b.Page(b.Seat(actor),args.Length==3?Number(args[2]):1);
                }else if((op=="accept" || op=="cancel" || op=="show") && (args.Length==3 || (op=="accept" && args.Length==4))){
                    int id=Number(args[2]);
                    if(op=="accept")b.Accept(actor,id,args.Length==4?(int?)Number(args[3]):null);
                    string side=Side(b,actor,args[2]);
                    if(op=="cancel")b.Cancel(side,id);
                    result=Details(b,b.Get(side,id));
                }else{
                    who.Send("/hm account | statement | company <name> | newcompany <name> | companies | offer <player number> <Dukes per kWh> | price or agree <number> <Dukes per kWh> | list | show, usage, accept or cancel <number>. Payments are in Dukes. The screens do all of this too.");
                    who.Send("/hm plants | bind <name> | unbind | plant <name> | bank <name> <number> | plan <name> <loads>");
                    result="/hm survey | inspect | commission | site | meter | trace";
                }
                if(op=="accept" || op=="cancel" || op=="company" || op=="newcompany" || op=="price" || op=="agree")HandymanMod.Flush();
                if(HandymanMod.Book==null)who.Send("Server save failed. Accounting suspended.");
                else who.Send(result);
            }catch(InvalidOperationException e){who.Send(e.Message);}
            catch(ArgumentException e){who.Send(e.Message);}
            catch(Exception e){Debug.LogError("[Handyman] Command error "+e);who.Send("Command failed. Check the server log.");}
            return;
        }
    }
}
