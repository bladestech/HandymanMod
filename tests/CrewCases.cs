using System;
using System.IO;
using System.Linq;
using Handyman;

// Joining and leaving a company's crew, who owns what they build, and what stays with the owner.
static class CrewCases {
    static int checks;
    static void Check(bool ok,string what){if(!ok)throw new Exception("Crew: "+what);checks++;}
    static void Refuse(Action op,string what){
        try{op();}catch(InvalidOperationException){checks++;return;}
        throw new Exception("Crew: allowed but should be refused: "+what);
    }
    public static int Run(string path){
        checks=0;
        var b=new UtilityBook();
        Refuse(()=>b.Invite("O","F"),"inviting without a company");
        b.Found("O","North");b.Found("X","South");
        Refuse(()=>b.Invite("O","O"),"inviting yourself");
        Refuse(()=>b.Join("F"),"joining without an invitation");
        Refuse(()=>b.Leave("F"),"leaving nothing");
        b.Invite("O","F");
        Refuse(()=>b.Invite("O","F"),"inviting twice");
        Check(b.Placer("F")=="F" && !b.Works("O","F") && !b.Mates("O","F"),"an invitation alone gives nothing");
        b.Placed("0,0,0","F");
        b.Decline("F");
        Refuse(()=>b.Join("F"),"joining after declining");
        b.Invite("O","F");
        b.Dismiss("O","F");
        Refuse(()=>b.Join("F"),"joining after the invitation was taken back");
        b.Invite("X","F");int read=b.Asker("F");b.Invite("O","F");
        Refuse(()=>b.Join("F",read),"joining a company that asked after the screen was read");
        Refuse(()=>b.Decline("F",read),"declining an invitation that has changed");
        Check(b.For("F").Asked=="O" && b.Asker("Y")==-1,"and the new invitation still stands");
        Check(b.Join("F",b.Asker("F"))=="North","the last invitation counts");
        Check(b.Works("O","F") && b.Works("O","O") && !b.Works("X","F") && !b.Works("F","O") && !b.Works(null,"F") && !b.Works("O",null),"who works for whom");
        Refuse(()=>b.Invite("X","F"),"hiring someone else's crew");
        Refuse(()=>b.Invite("O","F"),"hiring the same player twice");
        Refuse(()=>b.Dismiss("X","F"),"another company dismissing them");
        b.Found("F","East");
        Refuse(()=>b.Invite("F","O"),"two companies on each other's crew");
        b.Invite("O","G");b.Join("G");
        Check(b.Mates("F","G") && b.Mates("O","G") && b.Mates("G","O") && !b.Mates("F","X") && !b.Mates("X","Y"),"colleagues share wall equipment");
        Check(b.Crew("O").Length==2 && b.Crew("X").Length==0,"the crew list");

        // What the crew builds is the company's. What they had before is not.
        Check(b.Installer("0,0,0")=="F","earlier work stays theirs");
        b.Placed("1,2,3",b.Placer("F"));
        Check(b.Installer("1,2,3")=="O","a meter belongs to the company");
        b.RecordOwner(5,5,5,b.Placer("G"));
        b.RegisterUnit("O","Main",5,5,5);
        Check(b.MachineOwner(5,5,5)=="O" && b.Plant("O","Main").Count()==1,"a machine joins the company's plant");

        // Money and prices stay with the owner.
        Refuse(()=>b.Offer("F",null,"1,2,3",20),"crew selling power");
        b.For("O").Balance=9*UtilityBook.Unit;
        Refuse(()=>b.Withdraw("F",1),"crew taking the owner's Dukes");
        Check(b.For("O").Balance==9*UtilityBook.Unit,"the owner's Dukes are untouched");
        var c=b.Offer("O","C","1,2,3",20);
        Refuse(()=>b.Cancel("F",c.Number),"crew ending an agreement");

        // It all survives a save, and a broken link costs only the job.
        b.Invite("O","H");
        b.Save(path);
        var r=UtilityBook.Load(path);
        Check(r.Boss("F")=="O" && r.Boss("G")=="O" && r.For("H").Asked=="O" && r.Installer("1,2,3")=="O","saved and loaded");
        r.For("F").Boss="nobody";r.For("G").Boss="G";r.For("H").Asked="C";
        r.Save(path);
        r=UtilityBook.Load(path);
        Check(r.Boss("F")==null && r.Boss("G")==null && r.For("H").Asked==null,"broken links are dropped");
        File.WriteAllText(path,File.ReadAllText(path).Replace("<Boss>","<Bozz>").Replace("</Boss>","</Bozz>"));
        Check(UtilityBook.Load(path).For("O").Company=="North","a book without crews loads");

        Check(b.Leave("F")=="O" && b.Placer("F")=="F" && !b.Works("O","F"),"leaving ends it");
        Check(b.Installer("1,2,3")=="O","what they built stays with the company");
        b.TakeNotices("G");b.Dismiss("O","G");
        Check(!b.Works("O","G") && b.TakeNotices("G").Any(),"dismissed and told");
        return checks;
    }
}
