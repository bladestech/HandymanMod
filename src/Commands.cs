using System;
using System.Linq;
using System.Globalization;
using HarmonyLib;
using UnityEngine;

namespace Handyman {
    [HarmonyPatch(typeof(Block),"OnBlockAdded")]
    static class Install {
        static void Postfix(Vector3i __2,BlockValue __3,PlatformUserIdentifierAbs __4){
            var b=HandymanMod.Book;
            if(b!=null && __3.type==HandymanMod.MeterBlock && !__3.ischild){
                b.Placed(HandymanMod.Key(__2),__4==null?null:__4.CombinedString);
                HandymanMod.Flush();
            }
        }
    }
    [HarmonyPatch(typeof(BlockPowered),"OnBlockRemoved")]
    static class Remove {
        static void Prefix(Vector3i __2,BlockValue __3){
            var b=HandymanMod.Book;
            if(b!=null && __3.type==HandymanMod.MeterBlock && !__3.ischild){
                b.Removed(HandymanMod.Key(__2));
                HandymanMod.Flush();
            }
        }
    }

    internal static class Commands {
        static void Reply(ClientInfo who,string text) {
            who.SendPackage(NetPackageManager.GetPackage<NetPackageChat>().Setup(EChatType.Global,-1,"Handyman | "+text,null,EMessageSender.Server,GeneratedTextManager.BbCodeSupportMode.NotSupported));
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
                if(w.GetBlock(p).type==(bank?HandymanMod.GeneratorBlock:HandymanMod.MeterBlock)){result=p;best=d;}
            }
            if(best>=16)throw new InvalidOperationException(bank?"Stand beside an industrial bank.":"Stand within four blocks of a service meter.");
            return result;
        }
        static string Details(UtilityBook b,ServiceAgreement c){
            return "#"+c.Number+" "+b.For(c.OwnerId).Company+" at "+c.MeterId+" "+c.Status+" | "+c.MicroCreditsPerWattTick+" credits per million W-updates | "+c.TotalDeliveredWattTicks+" W-updates | paid "+UtilityBook.Credits(c.TotalMicroCredits)+(c.LimitMicroCredits>0?" of "+UtilityBook.Credits(c.LimitMicroCredits):"")+(c.EndReason==null?"":" | "+c.EndReason);
        }
        internal static ModEvents.EModEventResult Chat(ref ModEvents.SChatMessageData data) {
            string msg=(data.Message??"").Trim();
            if(msg=="!hm" || msg.StartsWith("!hm ",StringComparison.Ordinal))msg="/"+msg.Substring(1);
            if(msg!="/hm" && !msg.StartsWith("/hm ",StringComparison.Ordinal))return ModEvents.EModEventResult.Continue;
            var who=data.ClientInfo;
            const ModEvents.EModEventResult stop=ModEvents.EModEventResult.StopHandlersAndVanilla;
            if(who==null || !who.loginDone || who.InternalId==null || who.entityId!=data.SenderEntityId)return stop;
            Execute(new Connected(who),msg);
            return stop;
        }
        internal abstract class Participant {
            public abstract int Number {get;}
            public abstract PlatformUserIdentifierAbs Id {get;}
            public abstract Vector3 Position();
            public abstract Participant Find(int n);
            public abstract void Send(string message);
        }
        sealed class Connected:Participant {
            readonly ClientInfo who;
            public Connected(ClientInfo client){who=client;}
            public override int Number {get{return who.entityId;}}
            public override PlatformUserIdentifierAbs Id {get{return who.InternalId;}}
            public override Vector3 Position(){
                var player=GameManager.Instance.World.GetEntity(Number);
                if(player==null)throw new InvalidOperationException("Wait for your character to spawn.");
                return player.position;
            }
            public override Participant Find(int n){
                var target=SingletonMonoBehaviour<ConnectionManager>.Instance.Clients.ForEntityId(n);
                if(target==null || !target.loginDone || target.InternalId==null)return null;
                return new Connected(target);
            }
            public override void Send(string text){ Reply(who,text); }
        }
        internal static void Execute(Participant who,string msg){
            try{
                var b=HandymanMod.Book;
                if(b==null){who.Send("Accounts offline. Check server log.");return;}
                string actor=who.Id.CombinedString;
                var args=msg.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
                string op=args.Length>1?args[1].ToLowerInvariant():"help";
                string result;
                if(op=="company" && args.Length==3){
                    b.Found(actor,args[2]);result="Registered "+args[2]+".";
                }else if(op=="account"){
                    var a=b.For(actor);
                    result="Your player number is "+who.Number+". "+(a.Company??"Personal")+" | "+UtilityBook.Credits(a.Balance)+" test credits.";
                }else if(op=="bind" && args.Length==3){
                    var p=Near(who,true);
                    PlantOperations.Register(b,GameManager.Instance.World,p,who.Id,args[2]);
                    HandymanMod.Flush();
                    result="Registered "+HandymanMod.Key(p)+" at "+args[2]+".";
                }else if(op=="unbind"){
                    var p=Near(who,true);
                    b.UnregisterUnit(actor,p.x,p.y,p.z);
                    HandymanMod.Flush();
                    result="Unregistered "+HandymanMod.Key(p)+".";
                }else if(op=="plants"){
                    var names=b.Units.Where(u=>u.Owner==actor).Select(u=>u.Name).Distinct().Take(10).ToArray();
                    result=names.Length==0?"Stand by your industrial generator and use /hm bind <plant>.":"Your plants | "+String.Join(", ",names)+". Use /hm plant <name>.";
                }else if(op=="bank" && args.Length==4){
                    result=PlantOperations.Bank(b,actor,args[2],Number(args[3]));
                }else if(op=="plan" && args.Length>=4){
                    result=PlantOperations.Plan(b,actor,args[2],args.Skip(3).ToArray());
                }else if(op=="plant" && args.Length==3){
                    result=PlantOperations.Summary(b,actor,args[2]);
                }else if(op=="inspect"){
                    var world=GameManager.Instance.World;
                    result=StationWork.Inspect(b,actor,world,who.Position());
                    HandymanMod.Flush();
                }else if(op=="commission"){
                    result=StationWork.Commission(b,actor,Near(who,true));
                    HandymanMod.Flush();
                }else if(op=="site"){
                    result=StationWork.Status(b,actor,args.Length==3?Number(args[2]):1);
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
                    var c=b.Get(actor,Number(args[2]));
                    if(c.Status==ServiceAgreementStatus.Cancelled)throw new InvalidOperationException("Agreement closed. Use /hm show for past charges.");
                    result="#"+c.Number+" "+c.Status+" | "+SourceTick.Reading(HandymanMod.MeterNode(c.MeterId),c.MicroCreditsPerWattTick);
                }else if(op=="offer" && args.Length==4){
                    var target=who.Find(Number(args[2]));
                    if(target==null || target.Id==null)throw new InvalidOperationException("Customer must be online. Ask for their /hm account number.");
                    var c=b.Offer(actor,target.Id.CombinedString,HandymanMod.Key(Near(who)),Number(args[3]));
                    HandymanMod.Flush();
                    if(HandymanMod.Book==null)throw new InvalidOperationException("Server save failed. Accounting suspended.");
                    target.Send(Details(b,c)+". Test credits only. /hm usage "+c.Number+", /hm accept "+c.Number+" [limit] or /hm cancel "+c.Number);
                    result="Offered "+Details(b,c);
                }else if(op=="statement"){
                    result=b.Statement(actor);
                }else if(op=="list" && args.Length<=3){
                    result=b.Page(actor,args.Length==3?Number(args[2]):1);
                }else if((op=="accept" || op=="cancel" || op=="show") && (args.Length==3 || (op=="accept" && args.Length==4))){
                    int id=Number(args[2]);
                    if(op=="accept")b.Accept(actor,id,args.Length==4?(int?)Number(args[3]):null);
                    if(op=="cancel")b.Cancel(actor,id);
                    result=Details(b,b.Get(actor,id));
                }else{
                    who.Send("/hm account | statement | company <name> | offer <player number> <rate 1-100> | list | show, usage, accept or cancel <number>. Test credits only.");
                    who.Send("/hm plants | bind <name> | unbind | plant <name> | bank <name> <number> | plan <name> <loads>");
                    result="/hm survey | inspect | commission | site | meter | trace";
                }
                if(op=="accept" || op=="cancel" || op=="company")HandymanMod.Flush();
                if(HandymanMod.Book==null)who.Send("Server save failed. Accounting suspended.");
                else who.Send(result);
            }catch(InvalidOperationException e){who.Send(e.Message);}
            catch(ArgumentException e){who.Send(e.Message);}
            catch(Exception e){Debug.LogError("[Handyman] Command error "+e);who.Send("Command failed. Check the server log.");}
            return;
        }
    }
}
