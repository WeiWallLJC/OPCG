using System.Text.Json;
using Table = CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class Pack22Tests
{
    const string Duo="ST22-001",Izo="ST22-002",Elmy="ST22-004",Oden="ST22-005",Marco="ST22-012",
        Cabaji="ST25-002",Guild="ST25-003",Buggy="ST25-004",Mask="ST26-001",Chopper="ST26-002",Luffy="ST26-005",
        Small="ST01-003",Sanji="ST01-004",Pistol="ST01-015",Sables="ST03-015",BuggyLeader="OP16-041";

    static void Check(bool ok,string reason)
    {
        if(!ok)throw new InvalidOperationException("ST22/25/26: "+reason);
    }
    static void Pick(Table t,Piece u)=>t.Do("select",m=>m.Target==u.Uid);
    static void Attack(Table t,Piece from,Piece to)=>t.Do("attack",m=>m.Source==from.Uid && m.Target==to.Uid);
    static JsonElement View(Table t,int seat)=>JsonSerializer.SerializeToElement(
        new Referee(CardLibrary.Current.Value.Ready,t.S).Project(seat,0,false,t.Moves),Wire.Json);

    public static void Run()
    {
        Check(Pack22.Ids.All(CardLibrary.Current.Value.Ready.ContainsKey),"missing card definition");
        RevealThenDraw();
        SearchAndConceal();
        ReadyOden();
        SaveOden();
        MarcoChecks();
        PrintedCost();
        DrawThenDeploy();
        GuildProtection();
        BuggyCosts();
        MaskDiscount();
        RestEither();
        LeaderBase();
    }

    static void RevealThenDraw()
    {
        var t=new Table(Duo);
        t.Us.Hand=[Small,Elmy,Marco];
        var top=t.Us.Draw[^1];
        t.Do("activate",m=>m.Source==1);t.Do("decline");
        t.Do("activate",m=>m.Source==1);
        Check(t.Moves.Count(m=>m.Kind=="reveal")==2 && !t.Moves.Any(m=>m.Targets is [0]),
            "only Whitebeard cards can be revealed");
        t.Do("reveal",m=>m.Targets is [1]);
        Check(t.Us.ShownHand is [Elmy] && t.Us.Hand.Count==3,"reveal before draw");
        t.Do("effect");
        Check(t.Us.Hand.SequenceEqual([Small,Elmy,Marco,top]) && t.Moves is [{Kind:"effect"}],"no substitution after drawing");
        t.Do("effect");
        Check(t.Us.Draw[^1]==Elmy && t.Us.Hand.SequenceEqual([Small,Marco,top]) && t.Us.ShownHand==null &&
            t.Us.PublicTop && t.Us.KnownTop==1 && View(t,1).GetProperty("other").GetProperty("publicTop").GetString()==Elmy,
            "same revealed card goes to the top and remains public");
        Check(!t.Moves.Any(m=>m.Kind=="activate" && m.Source==1),"leader once per turn");
    }

    static void SearchAndConceal()
    {
        var t=new Table();
        t.Us.Draw.AddRange([Sanji,Elmy,Small,Marco,Izo]);
        t.Play(Izo);t.Do("effect");
        Check(t.Moves.Select(m=>m.Amount).Order().SequenceEqual([0,2,4]),"search five for Whitebeard except Izo");
        t.Do("search",m=>m.Amount==4);
        while(t.S.Look!=null)t.Do("bottom",m=>m.Amount==1);
        Check(t.Us.Hand is [Elmy] && t.Us.ShownHand is [Elmy],"picked card becomes public");
        t.S.Owner=t.S.Actor=1;
        t.Us.Draw.Add(Mask);
        Attack(t,t.Them.Leader,t.Us.Leader);
        t.Do("trashSelf");t.Do("effect");
        Check(t.Us.Trash is [Izo] && t.Moves.Length==2 && t.Moves.All(m=>m.Kind=="handBottom"),"mandatory bottom after draw");
        t.Do("handBottom",m=>m.Hand==1);
        Check(t.S.Phase=="block" && t.Us.Hand is [Elmy] && t.Us.ShownHand==null && t.Us.Draw[0]==Mask &&
            View(t,0).ToString().Contains(Mask) && !View(t,1).ToString().Contains(Mask) && !View(t,-1).ToString().Contains(Mask),
            "hidden hand-to-bottom move invalidates inferred hand knowledge");
    }

    static void ReadyOden()
    {
        var t=new Table();
        var oden=t.Spawn(t.Us,Oden,true);
        Check(!t.Moves.Any(m=>m.Kind=="activate" && m.Source==oden.Uid),"Oden cannot return himself");
        var other=t.Spawn(t.Us,Small);
        t.Do("activate",m=>m.Source==oden.Uid);t.Do("decline");
        t.Do("activate",m=>m.Source==oden.Uid);
        Check(t.Moves.Single(m=>m.Kind=="returnCost").Target==other.Uid,"another character is required");
        t.Do("returnCost",don:[3,6,9]);t.Do("readySelf");
        Check(!oden.Rested && t.Us.Hand is [Small] && t.Us.Active==7 && t.Us.Don!.Ids("rested").Order().SequenceEqual([3,6,9]) &&
            !t.Moves.Any(m=>m.Kind=="activate" && m.Source==oden.Uid),"pay three DON and return exactly one other character once per turn");
    }

    static void SaveOden()
    {
        var t=new Table();
        var oden=t.Spawn(t.Them,Oden);
        t.Them.Hand=[Elmy,Small,Sanji,Marco];
        for(int n=0;n<2;n++){
            t.Play(Sables);Pick(t,oden);
            Check(t.Moves.Count(m=>m.Kind=="saveDiscard")==(n==0?6:1),"distinct two-card payments");
            if(n==0)t.Do("saveDiscard",m=>m.Targets is [0,3]);else t.Do("saveDiscard");
            Check(t.Them.Board.Single()==oden && !oden.Reacted && t.S.Phase=="main","Oden replacement is repeatable");
        }
        Check(t.Them.Hand.Count==0 && t.Them.Trash.Count==4 && t.Them.HandTrashed,"both pairs discarded by effect");
        t=new();
        oden=t.Spawn(t.Them,Oden);t.Them.Hand=[Elmy];
        t.Play(Sables);Pick(t,oden);
        Check(t.Them.Hand is [Elmy,Oden],"one card cannot pay two");
    }

    static void MarcoChecks()
    {
        foreach(bool hit in new[]{false,true}){
            var t=new Table();
            var marco=t.Spawn(t.Us,Marco);
            t.Us.Draw.Add(hit?Elmy:Small);
            Attack(t,marco,t.Them.Leader);t.Do("effect");
            if(hit)t.Do("effect");
            Check(t.Us.PublicTop && marco.ThroughPower==(hit?1000:0) && t.S.Phase=="block",
                "attack reveals top, conditional buff uses Whitebeard subordinates too");
        }
        var v=new Table();
        var unit=v.Spawn(v.Them,Marco);
        v.Them.Hand=[Small,Elmy];
        v.Play(Pistol);Pick(v,unit);v.Do("saveDiscard",m=>m.Targets is [0]);
        Check(unit.Reacted && v.Them.Trash is [Small] && v.Them.Board.Contains(unit),"Marco replaces effect KO");
        v.Play(Pistol);Pick(v,unit);
        Check(v.Them.Trash is [Small,Marco] && v.Them.Hand is [Elmy],"Marco once per turn");
        v=new();unit=v.Spawn(v.Them,Marco);v.Them.Hand=[Small];
        v.Play(Sables);Pick(v,unit);
        Check(v.Them.Hand is [Small,Marco],"Marco cannot replace a bounce");
        v=new();unit=v.Spawn(v.Them,Marco,true);v.Them.Hand=[Small];
        Attack(v,v.Us.Leader,unit);v.Do("pass");v.Do("resolve");
        Check(v.Them.Trash is [Marco] && v.Them.Hand is [Small],"battle KO cannot be replaced");
    }

    static void PrintedCost()
    {
        foreach(bool two in new[]{false,true}){
            var t=new Table();
            var cabaji=t.Spawn(t.Us,Cabaji);
            t.Spawn(t.Us,Oden).TurnCost=-4;
            t.Spawn(t.Us,two?Guild:Small).TurnCost=8;
            JsonElement Current()=>View(t,0).GetProperty("me").GetProperty("board")[0];
            Check(Current().GetProperty("power").GetInt32()==1000,"no power bonus on own turn");
            t.S.Owner=t.S.Actor=1;Attack(t,t.Them.Leader,t.Us.Leader);
            Check(Current().GetProperty("power").GetInt32()==6000 && Current().GetProperty("cost").GetInt32()==(two?5:4) &&
                t.Moves.Any(m=>m.Kind=="block" && m.Source==cabaji.Uid)==two,
                "opponent-turn power is unconditional, cost and blocker use printed cost of two characters");
        }
    }

    static void DrawThenDeploy()
    {
        var t=new Table();
        t.Us.Hand=[Small,Guild];t.Us.Draw.AddRange([Cabaji,Marco]);
        t.Play(Guild);t.Do("effect");
        Check(t.Us.Hand is [Small,Guild,Marco,Cabaji] && t.Moves.All(m=>m.Kind=="discard"),"mandatory discard after drawing two");
        t.Do("discard",m=>m.Hand==2);
        Check(t.Moves.Length==2 && t.Moves.Single(m=>m.Hand>=0).Hand==2,"only Cross Guild up to cost four");
        t.Do("deploy",m=>m.Hand==2);
        Check(t.Us.Board.Select(u=>u.Id).SequenceEqual([Guild,Cabaji]) && t.Us.Trash is [Marco] &&
            t.Us.Active==2,"newly drawn card deploys without paying more DON");
    }

    static void GuildProtection()
    {
        var t=new Table();
        var source=t.Spawn(t.Them,Guild);
        var ally=t.Spawn(t.Them,Cabaji);
        t.Them.Hand=[Small,Elmy];
        t.Play(Sables);Pick(t,ally);t.Do("saveDiscard",m=>m.Targets is [1]);
        Check(t.Them.Board.Contains(ally) && source.Reacted && t.Them.Trash is [Elmy],"one discard protects ally from bounce");
        t.Play(Pistol);Pick(t,ally);
        Check(t.Them.Trash is [Elmy,Cabaji],"no second replacement this turn");
        t=new();source=t.Spawn(t.Them,Guild);source.TurnPower=-1000;
        var other=t.Spawn(t.Them,Small);t.Them.Hand=[Elmy];
        t.Play(Pistol);Pick(t,other);
        Check(t.Them.Trash is [Small],"unrelated characters are not covered");
        t.Play(Pistol);Pick(t,source);t.Do("saveDiscard");
        Check(t.Them.Board.Single()==source && t.Them.Trash is [Small,Elmy],"source can protect itself");
    }

    static void BuggyCosts()
    {
        foreach(bool valid in new[]{true,false}){
            var t=new Table(valid?BuggyLeader:"ST01-001");
            var buggy=t.Spawn(t.Us,Buggy);
            t.Us.Hand=[Elmy,Guild,Small,Cabaji];
            t.Do("activate",m=>m.Source==buggy.Uid);t.Do("decline");
            Check(t.Us.Board.Contains(buggy) && t.Us.Hand.Count==4,"declining pays neither cost");
            t.Do("activate",m=>m.Source==buggy.Uid);t.Do("discardCost",m=>m.Hand==0);
            Check(t.Us.Trash is [Elmy,Buggy] && t.Us.Board.Count==0,"discard hand and source as one payment");
            if(valid){
                Check(t.Moves.Single(m=>m.Hand>=0).Hand==2,"exclude expensive and off-trait characters");
                t.Do("deploy",m=>m.Hand==2);
            }else t.Do("unmet");
            Check(t.Us.Board.Count==(valid?1:0) && t.S.Phase=="main","leader gate is checked after cost");
        }
    }

    static void MaskDiscount()
    {
        var t=new Table();
        t.Us.Hand=[Mask];
        t.Spawn(t.Us,Sanji).TurnPower=5000;
        t.Spawn(t.Them,"OP05-065");
        Check(t.Moves.Single(m=>m.Kind=="play").Cost==7,"current power and enemy San-Gorou do not discount");
        var strong=t.Spawn(t.Us,"OP05-065");
        strong.TurnPower=-5000;
        t.Spawn(t.Us,Small);
        Check(t.Moves.Single(m=>m.Kind=="play").Cost==2,"base power threshold");
        t.Do("play");
        Check(t.Moves is [{Kind:"select",Targets:{Length:2}}],"must return all Sanji and San-Gorou");
        t.Do("select");
        Check(t.Us.Hand is [Sanji,"OP05-065"] && t.Us.Board.Select(u=>u.Id).SequenceEqual([Small,Mask]) &&
            t.Them.Board.Count==1 && t.Us.Active==8,"weaker Sanji returns too");
    }

    static void RestEither()
    {
        foreach(int mode in new[]{0,1,2}){
            var t=new Table();
            var target=t.Spawn(t.Them,Izo);
            t.Spawn(t.Them,Izo,true);t.Spawn(t.Them,Marco);
            t.Them.Don!.Move(t.S,1,"active","rested",[11]);
            t.Play(Chopper);t.Do("returnDon",don:[1,4]);
            Check(t.Moves.Count(m=>m.Kind=="select")==2 && t.Moves.Single(m=>m.Target>=0).Target==target.Uid &&
                t.Moves.Count(m=>m.Kind=="restDon")==9 && !t.Moves.Any(m=>m.Kind=="restDon" && m.Amount==11),
                "one eligible active character or an active DON or neither");
            if(mode==0)t.Do("select",m=>m.Targets is []);
            if(mode==1)Pick(t,target);
            if(mode==2)t.Do("restDon",m=>m.Amount==12);
            Check(t.Us.Total==8 && target.Rested==(mode==1) && t.Them.Rested==(mode==2?2:1) && t.S.Phase=="main",
                "rest choices are mutually exclusive");
        }
    }

    static void LeaderBase()
    {
        foreach(var (leader,n,hit) in new[]{("ST10-002",5,true),("ST10-002",4,false),("ST01-001",5,false),("ST10-003",5,false)}){
            var t=new Table(leader);
            var pool=t.Them.Don!;
            pool.Move(t.S,1,"active","deck",pool.Ids("active").Skip(n).ToArray());
            t.Play(Luffy);t.Do("returnDon",don:[1,7]);t.Do(hit?"effect":"unmet");
            Check(t.Us.Total==8 && t.Us.Leader.ThroughBase==(hit?7000:null),"Straw Hat, two colors and five enemy DON checked after payment");
            if(!hit)continue;
            t.Do("end");Check(t.Us.Leader.ThroughBase==7000,"lasts through opposing turn");
            t.Do("end");Check(t.Us.Leader.ThroughBase==null,"expires after opposing turn");
            Attack(t,t.Us.Board.Single(),t.Them.Leader);t.Do("returnDon");t.Do("effect");
            Check(t.Us.Leader.ThroughBase==7000 && t.S.Phase=="block","on-attack copy also works");
        }
    }
}
