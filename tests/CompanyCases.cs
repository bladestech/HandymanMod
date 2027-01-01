using System;
using System.IO;
using System.Linq;
using Handyman;

// Several companies for one player.
static class CompanyCases {
    static int n;
    static void Is(bool ok,string what){n++;if(!ok)throw new Exception("companies: "+what);}
    static void No(Action a,string part){n++;try{a();}catch(InvalidOperationException e){if(!e.Message.Contains(part))throw new Exception("companies: wrong refusal: "+e.Message);return;}throw new Exception("companies: allowed, expected "+part);}
    public static int Run(string path){
        var b=new UtilityBook();
        const string me="Steam_1",pal="Steam_2",buyer="Steam_3",stranger="Steam_4";
        // The first one is the player's own account, as before.
        Is(b.Companies(me).Single().Player==me && b.Seat(me)==me,"a new player has one seat");
        Is(b.Start(me,"First Light & Power")==me && b.For(me).Company=="First Light & Power" && b.For(me).Founder==null,"first company is the player");
        string two=b.Start(me,"Ünïcode Energía"),three=b.Start(me,"3rd St. Co. #7");
        Is(two==me+"~2" && three==me+"~3" && b.Companies(me).Length==3 && b.Seat(me)==three,"further companies");
        foreach(var bad in new[]{"","x"," lead","trail ","a  b","[ff0000]Red","a\nb","<b>",new string('a',33),null})No(()=>b.Start(me,bad),"Use 2 to 32");
        No(()=>b.Start(me,"first light & POWER"),"taken");No(()=>b.Found(pal,"3RD ST. CO. #7"),"taken");
        b.Rename(two,"Second");Is(b.For(two).Company=="Second","rename one");b.Rename(three,"Third");
        Is(b.Owns(two,me) && !b.Owns(two,pal) && !b.Owns(me,two) && b.Person(two)==me && b.Works(two,me) && !b.Works(two,pal),"ownership");
        b.Sit(me,b.Accounts.IndexOf(b.For(two)));Is(b.Seat(me)==two,"switch");
        b.For(pal);No(()=>b.Sit(pal,b.Accounts.IndexOf(b.For(two))),"not your");No(()=>b.Close(pal,b.Accounts.IndexOf(b.For(two))),"not your");

        // Crew belong to one company, not to all of them.
        b.Invite(two,pal);No(()=>b.Invite(two,me),"already run");b.Join(pal);
        Is(b.Works(two,pal) && !b.Works(me,pal) && !b.Works(three,pal) && b.Placer(pal)==two && b.Mates(me,pal) && b.Mates(three,me) && !b.Mates(stranger,me),"crew");
        b.Found(pal,"PalCo");No(()=>b.Invite(pal,me),"on that player's crew");

        // Machines and meters follow the switchboard.
        b.RecordOwner(1,1,1,me);b.RecordOwner(2,1,1,me);b.RecordOwner(3,1,1,stranger);b.RecordOwner(4,1,1,two);
        b.Assign(1,1,1,two);b.Assign(2,1,1,two);b.RecordOwner(5,1,1,pal);No(()=>b.Assign(5,1,1,two),"someone else");No(()=>b.Assign(3,1,1,two),"someone else");
        b.RegisterUnit(two,"East",1,1,1);b.RegisterUnit(two,"East",2,1,1);
        Is(b.MachineOwner(1,1,1)==two,"machine");No(()=>b.Assign(1,1,1,three),"part of a plant");
        b.Placed("9,1,1",me);b.Placed("8,1,1",stranger);
        Is(b.Follow("9,1,1",two) && !b.Follow("9,1,1",two) && !b.Follow("8,1,1",two) && b.Installer("9,1,1")==two && b.Installer("8,1,1")==stranger,"meter follows");

        // Each keeps its own Dukes. Nobody sells to themselves.
        b.Deposit(buyer,100);b.Deposit(me,10);b.Deposit(three,5);
        No(()=>b.Offer(two,me,"9,1,1",10),"own this company");
        var open=b.Offer(two,null,"9,1,1",10);No(()=>b.Accept(me,open.Number),"own this company");b.Accept(buyer,open.Number);
        b.Deliver("9,1,1",1000);
        Is(b.For(two).Balance==10000 && b.For(me).Balance==10*UtilityBook.Unit && b.For(buyer).Balance==100*UtilityBook.Unit-10000,"income goes to the seller");
        Is(!b.Follow("9,1,1",three),"a sold line stays");No(()=>b.HandOver(two,"East",three,new[]{"9,1,1"}),"signed with");
        Is(b.TakeNotices(two).Length==0 && b.TakeNotices(me).Any(t=>t.Contains("signed up")),"news reaches the player");
        No(()=>b.Withdraw(buyer,1,three),"Only the owner");
        Is(b.Withdraw(me,3,three)==3 && b.For(three).Balance==2*UtilityBook.Unit && b.For(me).Owed==3 && b.For(three).Owed==0 && b.Arrived(me,b.For(me).Slip),"payout");

        // Saved and read back whole.
        b.Save(path);b=UtilityBook.Load(path);
        Is(b.Companies(me).Length==3 && b.Seat(me)==two && b.Works(two,pal) && b.Installer("9,1,1")==two && b.OpenAt("9,1,1").OwnerId==two,"saved");

        // Handing a plant over, and closing what is empty.
        No(()=>b.Close(me,b.Accounts.IndexOf(b.For(me))),"first company stays");No(()=>b.Close(me,b.Accounts.IndexOf(b.For(two))),"plants");
        b.Cancel(two,1);b.HandOver(two,"East",three,new[]{"9,1,1"});
        Is(b.Plant(three,"east").Count()==2 && !b.Plant(two,"East").Any() && b.MachineOwner(2,1,1)==three && b.Installer("9,1,1")==three,"handed over");
        No(()=>b.HandOver(three,"East",pal,new string[0]),"not your");
        long all=b.Accounts.Sum(a=>a.Balance),had=b.For(two).Balance;
        Is(b.Close(me,b.Accounts.IndexOf(b.For(two)))=="Second" && b.Accounts.Sum(a=>a.Balance)==all && b.For(me).Balance==10*UtilityBook.Unit+had,"closing keeps every Duke");
        Is(b.Companies(me).Length==2 && b.Boss(pal)==null && b.Seat(me)==me && b.MachineOwner(4,1,1)==me,"closed");
        Is(b.Start(me,"Second")==me+"~4","the name is free, the old account is not reused");
        b.Save(path);b=UtilityBook.Load(path);Is(b.Contracts[0].OwnerId==two && b.Companies(me).Length==3,"closed company still loads");

        // Nobody can claim somebody else's company by editing a book.
        string text=File.ReadAllText(path);
        File.WriteAllText(path,text.Replace("<Founder>"+me+"</Founder>","<Founder>"+pal+"</Founder>"));
        n++;try{UtilityBook.Load(path);throw new Exception("companies: loaded a stolen company");}catch(InvalidOperationException){}
        // A book from before this version.
        var old=new UtilityBook();old.Found(me,"Old-Power");old.Deposit(me,7);old.RecordOwner(1,1,1,me);old.RegisterUnit(me,"Plant-1",1,1,1);old.Placed("9,1,1",me);old.Save(path);
        text=File.ReadAllText(path);Is(!text.Contains("Founder") && !text.Contains("Active"),"one company writes what the last version wrote");
        old=UtilityBook.Load(path);Is(old.Companies(me).Single().Company=="Old-Power" && old.For(me).Balance==7*UtilityBook.Unit && old.Companies(me).Length==1,"old book");
        // As many as anyone could want.
        var big=new UtilityBook();for(int i=0;i<UtilityBook.CompanyLimit;i++)big.Start(me,"Company "+i);
        No(()=>big.Start(me,"One more"),"already own 100");Is(big.Companies(me).Length==100,"hundred");
        return n;
    }
}
