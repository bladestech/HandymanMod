using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Handyman;
using UnityEngine;

// A company's crew and a server admin working somebody else's plant, through the same calls the screens and wire tool make.
public class Lab:IModApi {
    sealed class Fake:Commands.Participant {
        internal Vector3 at;internal PlatformUserIdentifierAbs id;internal string name;internal int n;internal Fake[] all;
        public override int Number {get{return n;}}
        public override string Name {get{return name;}}
        public override PlatformUserIdentifierAbs Id {get{return id;}}
        public override Vector3 Position(){return at;}
        public override Commands.Participant Find(int k){return all.FirstOrDefault(f=>f.n==k);}
        public override void Send(string text){}
        internal List<Dictionary<string,string>> given=new List<Dictionary<string,string>>();
        public override void Give(Dictionary<string,string> d){given.Add(d);}
    }
    const int Board=0,Engine=1,Meter=2,Second=3,Own=4,Wall=5;
    static readonly string[] blocks={"hmSwitchboard","hmIndustrialGenerator","hmServiceMeter","hmIndustrialGenerator","hmIndustrialGenerator","hmBreakerPanel"};
    static readonly Vector3i[] at={new Vector3i(1708,45,1800),new Vector3i(1714,45,1810),new Vector3i(1708,45,1792),new Vector3i(1722,45,1810),new Vector3i(1700,45,1810),new Vector3i(1708,45,1788)};
    static Fake Player(string id,string name,int n){return new Fake{id=new Platform.Local.UserIdentifierLocal(id),name=name,n=n};}
    readonly Fake owner=Player("PlantOwner","Owner",1),friend=Player("Friend","Friend",2),stranger=Player("Stranger","Stranger",3),admin=Player("Admin","Admin",4);
    World w;string marker;float next;
    static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);Debug.Log("[lab] ok "+msg);}
    static string Key(int i){return HandymanMod.Key(at[i]);}
    static UtilityBook Book {get{return HandymanMod.Book;}}
    static string Id(Fake f){return f.id.CombinedString;}
    public void InitMod(Mod m){
        if(GamePrefs.GetString(EnumGamePrefs.GameName)!="HandymanAlphaLab")return;
        marker=Path.Combine(m.Path,"built");
        foreach(var f in new[]{owner,friend,stranger,admin})f.all=new[]{owner,friend,stranger,admin};
        ModEvents.GameStartDone.RegisterHandler(Start);
        ModEvents.GameUpdate.RegisterHandler(Update);
    }
    void Start(ref ModEvents.SGameStartDoneData d){
        w=GameManager.Instance.World;
        Crew.Lookup=id=>id==Id(admin);
        w.m_ChunkManager.AddChunkObserver(new Vector3(1708,45,1802),false,6,-1);
        next=Time.realtimeSinceStartup+4;
    }
    void Update(ref ModEvents.SGameUpdateData d){
        if(w==null || Time.realtimeSinceStartup<next)return;
        next=Time.realtimeSinceStartup+1;
        if(at.Any(p=>w.GetChunkFromWorldPos(p)==null))return;
        try{
            if(!File.Exists(marker)){First();File.WriteAllText(marker,"1");}else if(File.ReadAllText(marker)=="1"){Again();Split();File.WriteAllText(marker,"2");}else SplitAgain();
            Debug.Log("[lab] PASS");
        }catch(Exception e){Debug.Log("[lab] FAIL "+e);}
        w=null;Application.Quit();
    }
    Dictionary<string,string> Press(Fake who,string page,int where,string act,bool ok=true){
        var p=where<0?Vector3i.zero:at[where];
        who.at=p.ToVector3();
        var d=Panel.Handle(Book,who,page,p,0,act);
        if((d["said_rgb"]=="121,206,110")!=ok)throw new Exception(who.name+" "+act+" answered "+d["said"]);
        Debug.Log("[lab] "+who.name+" "+act+" > "+d["said"]);
        return d;
    }
    // One player, three companies: who owns what, where the money goes, and what nobody else may do.
    void Split(){
        string me=Id(owner);
        foreach(int i in new[]{Board,Engine,Second,Meter})w.SetBlock(at[i],BlockValue.Air,true,true);
        foreach(var f in new[]{friend})if(Book.Boss(Id(f))!=null)Book.Leave(Id(f));
        Check(Book.Units.All(u=>u.Owner!=me),"the old plant is gone");
        Press(owner,"company",-1,"found:Hill Water & Light");
        string hill=Book.Seat(me);
        Press(owner,"company",-1,"found:Hill Water & Light",false);Press(owner,"company",-1,"found:[b]Loud",false);
        Press(owner,"company",-1,"found:Dust Town Electric");
        string dust=Book.Seat(me);
        Check(hill!=me && dust!=hill && dust!=me,"three companies");
        var page=See(owner,"company",-1);
        Check(page["firm"]=="Dust Town Electric" && page["firm_no"]=="3 of 3" && page["me"]=="Dust Town Electric","the company page shows the newest");
        Panel.Handle(Book,owner,"company",Vector3i.zero,0,page["firmBack_do"]);
        Check(See(owner,"company",-1)["firm"]=="Hill Water & Light","and steps through them");
        Press(stranger,"company",-1,"seat:"+Book.Accounts.IndexOf(Book.For(hill)),false);
        // Place everything first. Nothing knows its company until the switchboard is set up.
        foreach(int i in new[]{Board,Engine,Second,Meter})Place(i,owner);
        Press2(owner,Engine,"wire:"+Key(Board),false);
        ((TileEntityPowered)w.GetTileEntity(at[Meter])).SetParentWithWireTool((TileEntityPowered)w.GetTileEntity(at[Board]),-1);
        page=See(owner,"plant",Board);
        var names=Enumerable.Range(0,int.Parse(page["offices"])).Select(i=>page["q"+i]).ToArray();
        Check(names.Contains("Hill Water & Light") && names.Contains("Dust Town Electric") && names.Last()=="A new company" && names.Length==4,"a new switchboard asks: "+String.Join(", ",names));
        string pick=page["q"+Array.IndexOf(names,"Hill Water & Light")+"_id"];
        Press(stranger,"plant",Board,"start:Mill|"+pick,false);
        Press(owner,"plant",Board,"start:Mill|"+Book.Accounts.IndexOf(Book.For(Id(stranger))),false);
        Press(owner,"plant",Board,"start:Mill|"+pick);
        Check(OwnerOf(Board)==hill && Book.Installer(Key(Meter))==hill,"the switchboard and the meter on its line belong to the choice");
        Press2(owner,Engine,"wire:"+Key(Board),true);
        Check(OwnerOf(Engine)==hill && See(owner,"plant",Board).Values.Contains("add:"+Key(Second)),"a wired machine goes along, and one nearby is offered");
        Press(owner,"plant",Board,"add:"+Key(Second));
        Check(Book.Plant(hill,"Mill").Count()==3 && OwnerOf(Second)==hill,"the added one too");
        for(int i=0;i<3;i++){PlantPool.Invalidate();foreach(int k in new[]{Board,Engine,Second})((PowerSource)PowerManager.Instance.GetPowerItemByWorldPos(at[k])).Update();}
        Check(PlantPool.Budget((PowerGenerator)PowerManager.Instance.GetPowerItemByWorldPos(at[Board]))>0,"and the plant runs");
        // Crew for one company.
        Panel.Handle(Book,owner,"company",Vector3i.zero,0,"seat:"+Book.Accounts.IndexOf(Book.For(dust)));
        Press(owner,"crew",-1,"invite:2");Press(friend,"crew",-1,See(friend,"crew",-1)["crewYes_do"].TrimStart('!'));
        Check(Book.Boss(Id(friend))==dust,"hired by the company on the page");
        Press(friend,"plant",Board,"main",false);
        // Money.
        long first=Book.For(me).Balance;
        Press(owner,"company",-1,"pay:0,firm,40");
        Check(Book.For(dust).Balance==40*UtilityBook.Unit && Book.For(me).Balance==first,"paid into the company on the page");
        Press(owner,"meter",Meter,"pay:0,15");
        Check(Book.For(me).Balance==first+15*UtilityBook.Unit,"paying at a meter is for your own bills");
        var sell=See(owner,"meter",Meter);
        Check(sell.ContainsKey("sell_on") && !Enumerable.Range(0,int.Parse(sell["people"])).Any(i=>sell["p"+i]=="Owner"),"you are not your own customer");
        Press(owner,"meter",Meter,"offer:0,30");
        var c=Book.OpenAt(Key(Meter));
        Check(c.OwnerId==hill && !See(owner,"meter",Meter).ContainsKey("accept_on"),"sold by the company that owns the plant");
        Press(owner,"meter",Meter,"accept:"+c.Number+",0",false);
        Press(stranger,"meter",Meter,"pay:0,20");Press(stranger,"meter",Meter,"accept:"+c.Number+",0");
        Book.Deliver(Key(Meter),30000);
        Check(Book.For(hill).Balance==900000 && See(stranger,"meter",Meter)["owner"]=="Hill Water & Light","it earns, and the customer sees its name");
        // Handing over.
        string go="hand:|"+Book.Accounts.IndexOf(Book.For(dust));
        Press(owner,"plant",Board,go,false);
        Press(stranger,"plant",Board,go,false);Press(friend,"plant",Board,go,false);
        Press(owner,"meter",Meter,"end:"+c.Number);
        Check(See(owner,"hand",Board)["setup_do"]=="hand","the hand over page");
        Press(owner,"plant",Board,go);
        Check(OwnerOf(Board)==dust && OwnerOf(Second)==dust && Book.Installer(Key(Meter))==dust && Book.Units.All(u=>u.Owner!=hill),"the whole plant changed hands");
        Press(friend,"plant",Board,"main");Press(friend,"plant",Board,"main");
        // Closing.
        Panel.Handle(Book,owner,"company",Vector3i.zero,0,"seat:"+Book.Accounts.IndexOf(Book.For(dust)));
        Check(!See(owner,"company",-1).ContainsKey("close_on"),"a company with a plant cannot close");
        Panel.Handle(Book,owner,"company",Vector3i.zero,0,"seat:"+Book.Accounts.IndexOf(Book.For(hill)));
        string shut=See(owner,"company",-1)["close_do"].TrimStart('!');
        long had=Book.For(me).Balance;
        Press(stranger,"company",-1,shut,false);Press(owner,"company",-1,shut);
        Check(Book.For(me).Balance==had+900000 && Book.Companies(me).Length==2,"an empty one can, and its Dukes come back");
        Press(friend,"crew",-1,"leave");
        HandymanMod.Flush();
        Check(Saved().Companies(me).Length==2,"and it is all saved");
    }
    void SplitAgain(){
        string me=Id(owner),dust=Book.Companies(me).Last().Player;
        Check(Book.For(dust).Company=="Dust Town Electric" && OwnerOf(Board)==dust && OwnerOf(Engine)==dust && Book.Installer(Key(Meter))==dust,"after a restart the machines still belong to their company");
        Check(PlantOperations.Resolve(Book.Units.First(u=>u.Owner==dust))!=null,"and the plant finds them");
        Press(owner,"plant",Board,"main");Press(owner,"plant",Board,"main");
    }
    Dictionary<string,string> See(Fake who,string page,int where){return Panel.Page(Book,who,page,where<0?Vector3i.zero:at[where],0,null,true);}
    // Places a block the way the server does when this player builds it.
    void Place(int i,Fake who){
        w.SetBlock(at[i],Block.GetBlockValue(blocks[i]),true,true);
        var chunk=(Chunk)w.GetChunkFromWorldPos(at[i]);var v=w.GetBlock(at[i]);
        v.Block.OnBlockAdded(w,chunk,at[i],v,who.id);
        var te=(TileEntityPowered)w.GetTileEntity(at[i]);
        if(te==null){
            var kind=v.Block;
            te=kind is BlockPowerSource?((BlockPowerSource)kind).CreateTileEntity(chunk):((BlockPowered)kind).CreateTileEntity(chunk);
            te.localChunkPos=new Vector3i(at[i].x&15,at[i].y,at[i].z&15);te.IsPlayerPlaced=true;te.InitializePowerData();chunk.AddTileEntity(te);
        }
        var src=te as TileEntityPowerSource;
        if(src!=null)src.SetOwner(who.id);
        te.InitializePowerData();
        var g=PowerManager.Instance.GetPowerItemByWorldPos(at[i]) as PowerGenerator;
        if(g==null || PlantPool.IsBoard(g))return;
        g.SetSlots(Enumerable.Range(0,g.Stacks.Length).Select(n=>new ItemStack(new ItemValue(ItemClass.GetItem("smallEngine").type,6,6),1)).ToArray());
        g.CurrentFuel=g.MaxFuel;
    }
    static UtilityBook Saved(){return UtilityBook.Load((string)typeof(HandymanMod).GetField("ledger",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).GetValue(null));}
    static string OwnerOf(int i){return PlantOperations.OwnerOf((TileEntityPowerSource)GameManager.Instance.World.GetTileEntity(at[i]));}
    void First(){
        string me=Id(owner),mate=Id(friend);
        Place(Own,friend);
        Check(OwnerOf(Own)==mate,"a machine from before joining is the builder's own");
        Press(friend,"crew",-1,"join",false);
        Press(owner,"crew",-1,"invite:2");
        Check(See(friend,"crew",-1).ContainsKey("crewYes_do") && See(owner,"crew",-1)["r0_btn"]=="CANCEL","both sides see the invitation");
        // Another company asks while the first invitation is still on the screen.
        string read=See(friend,"crew",-1)["crewYes_do"].TrimStart('!');
        Press(owner,"crew",-1,"invite:3");Press(stranger,"crew",-1,See(stranger,"crew",-1)["crewNo_do"]);
        Press(stranger,"crew",-1,"invite:2");
        Press(friend,"crew",-1,read,false);
        Press(friend,"crew",-1,See(friend,"crew",-1)["crewNo_do"]);
        Press(owner,"crew",-1,"invite:2");
        Press(friend,"crew",-1,See(friend,"crew",-1)["crewYes_do"].TrimStart('!'));
        Check(See(owner,"crew",-1)["r0_btn"]=="REMOVE" && See(owner,"crew",-1)["list"].StartsWith("1 "),"the owner sees the crew");

        foreach(int i in new[]{Board,Engine,Meter,Second})Place(i,friend);
        Check(new[]{Board,Engine,Second}.All(i=>OwnerOf(i)==me && Book.MachineOwner(at[i].x,at[i].y,at[i].z)==me) && Book.Installer(Key(Meter))==me,"the crew's machines and meter belong to the company");

        Press2(stranger,Engine,"wire:"+Key(Board),false);
        Press2(friend,Engine,"wire:"+Key(Board),true);
        Check(Book.Units.Count==2 && Book.Units.All(u=>u.Owner==me),"the crew wires the company's plant");
        Press2(friend,Own,"wire:"+Key(Board),false);
        Check(!See(friend,"plant",Board).Values.Any(v=>v=="add:"+Key(Own)) && See(friend,"plant",Board).Values.Any(v=>v=="add:"+Key(Second)),"only the company's machines are offered");
        Press(friend,"plant",Board,"add:"+Key(Own),false);
        Press(friend,"plant",Board,"add:"+Key(Second));
        Press(friend,"plant",Board,"main");Press(friend,"plant",Board,"main");
        Check(See(friend,"plant",Board)["title"].EndsWith("(CREW)") && !See(stranger,"plant",Board).ContainsKey("mine"),"the crew gets the controls, strangers do not");
        Press(stranger,"plant",Board,"main",false);
        Press(stranger,"plant",Board,"drop:"+Key(Second),false);
        Press(friend,"plant",Board,"drop:"+Key(Second));

        // Prices stay with the owner. An admin may step in, and the money still goes to the company.
        ((TileEntityPowered)w.GetTileEntity(at[Meter])).SetParentWithWireTool((TileEntityPowered)w.GetTileEntity(at[Board]),-1);
        Press(friend,"lines",Board,"limit:"+Key(Meter)+",500");
        Press(stranger,"lines",Board,"limit:"+Key(Meter)+",100",false);
        Press(admin,"lines",Board,"limit:"+Key(Meter)+",1000");
        Press(friend,"meter",Meter,"gate:0");Press(friend,"meter",Meter,"gate:1");
        Press(friend,"meter",Meter,"offer:0,20",false);
        Check(!See(friend,"meter",Meter).ContainsKey("sell_on") && See(friend,"meter",Meter).ContainsKey("gate_on"),"the crew can switch a meter but not price it");
        Press(stranger,"meter",Meter,"gate:0",false);
        Press(admin,"meter",Meter,"offer:0,20");
        var c=Book.OpenAt(Key(Meter));
        Check(c.OwnerId==me && See(admin,"meter",Meter).ContainsKey("end_on") && See(admin,"meter",Meter).ContainsKey("accept_on"),"an admin sells for the company and can still sign up");
        Press(friend,"meter",Meter,"end:"+c.Number,false);
        Press(stranger,"meter",Meter,"end:"+c.Number,false);
        Press(admin,"meter",Meter,"end:"+c.Number);
        Check(Book.TakeNotices(me).Any(n=>n.Contains("admin")),"the owner hears about it");

        // Wall equipment is shared by the crew.
        Place(Wall,friend);
        Check(Breakers.May(Book,PowerManager.Instance.GetPowerItemByWorldPos(at[Wall]),me) && !Breakers.May(Book,PowerManager.Instance.GetPowerItemByWorldPos(at[Wall]),Id(stranger)),"colleagues share a wall panel");
        Press(admin,"plant",Board,"add:"+Key(Second));
        Press2(admin,Second,"unwire",true);
        // Dukes on their way to a player whose connection drops.
        Press(owner,"company",-1,"pay:0,50");
        var paid=Press(owner,"company",-1,"take:20");
        Check(paid["take"]=="-20" && paid["slip"]==Book.For(me).Slip.ToString() && Book.For(me).Owed==20,"a payout carries its number");
        Press(owner,"company",-1,"take:20",false);
        Panel.Repay(Book,new[]{owner});Check(owner.given.Count==0,"the first answer gets time to arrive");
        var sent=(Dictionary<string,float>)typeof(Panel).GetField("sent",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static).GetValue(null);
        sent[me]-=60;Panel.Repay(Book,new[]{owner});
        Check(owner.given.Count==1 && owner.given[0]["take"]=="-20" && owner.given[0]["slip"]==paid["slip"],"an unconfirmed payout is sent again under the same number");
        Panel.Handle(Book,owner,"note",Vector3i.zero,0,"got:"+paid["slip"]);sent[me]-=60;Panel.Repay(Book,new[]{owner});
        Check(Book.For(me).Owed==0 && owner.given.Count==1 && Book.For(me).Balance==30*UtilityBook.Unit,"and once confirmed it is done");
        // The page a client names must not decide whether money is saved.
        HandymanMod.Changed=false;Panel.Handle(Book,owner,"duct",Vector3i.zero,0,"pay:0,5");
        Check(!HandymanMod.Changed && Saved().For(me).Balance==35*UtilityBook.Unit,"money is saved at once from any page");
        Crew.AdminLevel=1;Crew.Reset();Check(Crew.AdminLevel==1,"the server's admin level is read");
        HandymanMod.Flush();
    }
    // The wire tool only reports whether the server agreed.
    void Press2(Fake who,int where,string act,bool ok){
        who.at=at[where].ToVector3();
        var d=Panel.Handle(Book,who,"wire",at[where],0,act);
        if((d["ok"]=="true")!=ok)throw new Exception(who.name+" "+act+" answered "+d["said"]);
        Debug.Log("[lab] "+who.name+" "+act+" > "+d["said"]);
    }
    void Again(){
        Check(Book.Works(Id(owner),Id(friend)) && Book.Units.All(u=>u.Owner==Id(owner)),"the crew survives a restart");
        Press(friend,"plant",Board,"main");
        Press(owner,"crew",-1,"dismiss:"+Book.Accounts.FindIndex(a=>a.Player==Id(friend)));
        Press(friend,"plant",Board,"main",false);
        Check(OwnerOf(Engine)==Id(owner),"what they built stays with the company");
        Press(admin,"plant",Board,"main");
    }
}
