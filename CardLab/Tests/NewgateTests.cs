using System.Text.Json;
namespace CardLab;

internal static class NewgateTests
{
    const string Leader="OP17-001",Izo="OP17-003",Duo="OP17-004",Oden="OP17-007",Jozu="OP17-008",
        Haruta="OP17-009",Bay="OP17-014",Roger="OP09-118",Search="OP17-019",Show="OP16-019";

    static void Check(bool ok,string why)
    {
        if(!ok)throw new InvalidOperationException("Newgate: "+why);
    }

    sealed class Table
    {
        readonly Dictionary<string,Card> cards;
        public readonly State S;
        public readonly Referee R;
        public Side Us=>S.Sides[0];
        public Side Them=>S.Sides[1];
        public Choice[] Moves=>R.Legal();
        public Table(Setup setup,int owner=0,string leader=Leader)
        {
            cards=setup.Cards.ToDictionary(c=>c.Id);
            S=new(){Turn=11,Owner=owner,Actor=owner,Phase="main"};
            R=new(cards,S);
            Us.Leader=new(1,leader,0);
            Them.Leader=new(2,"OP17-020",0);
            Us.Draw=[Duo,Izo,Oden,Haruta];
            Them.Draw=["OP17-029","OP17-031","OP17-028"];
            Us.Bind(new(0));
            Them.Bind(new(1));
        }
        public Piece Add(Side side,string id,bool down=false)
        {
            var u=new Piece(S.Next++,id,1){Pool=side.Don,Rested=down};
            side.Board.Add(u);
            return u;
        }
        public void Do(string kind,Func<Choice,bool>? match=null)
        {
            var all=Moves;
            Check(all.DistinctBy(a=>a.Key).Count()==all.Length,"duplicate action keys");
            var hits=all.Where(a=>a.Kind==kind && (match==null||match(a))).ToArray();
            Check(hits.Length==1,$"expected one {kind} in {S.Phase}, got {string.Join(", ",all.Select(a=>a.Key))}");
            S.Events.Clear();
            R.Apply(hits[0]);
            Us.Don!.Audit(0,Us);
            Them.Don!.Audit(1,Them);
        }
        public void Play(string id,int spare=0)
        {
            var pool=Us.Don!;
            pool.Move(S,0,"deck","active",pool.Ids("deck").Take(cards[id].Cost+spare).ToArray());
            Us.Hand.Add(id);
            Do("play",a=>a.Hand==Us.Hand.Count-1);
            Check(Us.Active==spare && Us.Rested==cards[id].Cost,id+" printed cost");
        }
        public int Power(Piece? u=null)
        {
            var view=JsonSerializer.SerializeToElement(R.Project(0,0,false,Moves),Wire.Json).GetProperty("me");
            var unit=u==null?view.GetProperty("leader"):view.GetProperty("board").EnumerateArray()
                .Single(x=>x.GetProperty("uid").GetInt32()==u.Uid);
            return unit.GetProperty("power").GetInt32();
        }
        public void Main(int seat=0)=>Check(S.Phase=="main" && S.Actor==seat && S.Owner==seat &&
            S.Queue.Count==0 && S.Flow==null && S.Fight==null && S.Look==null && S.Loss==null,"incomplete resolution");
        public void Select(Piece? target=null)=>Do("select",a=>a.Targets!=null &&
            (target==null?a.Targets.Length==0:a.Targets.SequenceEqual([target.Uid])));
        public void Attack(Piece from,Piece to)=>Do("attack",a=>a.Source==from.Uid && a.Target==to.Uid);
        public void Deploy(string? id=null,Piece? replace=null)=>Do("deploy",a=>
            (id==null?a.Hand<0:a.Hand>=0 && Us.Hand[a.Hand]==id) && a.Target==(replace?.Uid??-1));
        public void PassBlock()
        {
            // A Newgate with no hand may have only a decline action.
            if(S.Phase=="effect")Do("decline",a=>a.Source==Us.Leader.Uid);
            Do("pass");
            Do("resolve");
        }
    }

    public static void Run(Setup setup)
    {
        Check(setup.Cards.Single(c=>c.Id==Leader) is {Life:5,Power:5000,Name:"Edward.Newgate"},"leader identity");
        Defense(setup);
        SmallKo(setup);
        RushAndPower(setup);
        FreePlay(setup);
        TwoCharacters(setup);
        Victory(setup);
        Events(setup);
    }

    static void Defense(Setup setup)
    {
        var t=new Table(setup,1);
        var weak=t.Add(t.Them,"OP17-032");
        var another=t.Add(t.Them,"OP17-032");
        var ally=t.Add(t.Us,Izo,true);
        t.Us.Hand=[Duo,Oden];
        t.Attack(weak,t.Us.Leader);
        t.Do("decline");
        t.PassBlock();
        t.Attack(t.Them.Leader,t.Us.Leader);
        Check(t.Moves.Count(a=>a.Kind=="discardCost")==2,"decline preserves once-per-turn ability");
        t.Do("discardCost",a=>a.Hand==1);
        Check(t.Us.Trash.SequenceEqual([Oden]) && t.S.Events.Any(e=>e.Card==Oden && e.Audience<0),"discard is public");
        Check(t.Moves.Length==3 && t.Moves.Any(a=>a.Target==ally.Uid) &&
            t.Moves.Any(a=>a.Targets is {Length:0}),"may choose ally, leader or no target");
        t.Select(t.Us.Leader);
        Check(t.Power()==9000 && t.S.Phase=="block","boost precedes block");
        t.PassBlock();
        t.Main(1);
        Check(t.Power()==5000,"boost ends with battle");
        t.Attack(another,t.Us.Leader);
        Check(t.S.Phase=="block" && t.Us.Hand.Count==1,"cannot reuse on a later attack");
        t.PassBlock();
        t.Do("end");
        t.Do("end");
        t.Attack(t.Them.Leader,t.Us.Leader);
        t.Do("discardCost",a=>a.Hand==0);
        t.Select(ally);
        Check(t.Power()==5000 && t.Power(ally)==10000,"next turn reset, buff follows selected unit");

        // Whitey Bay boosts the leader even when the defender is a Character.
        var b=new Table(setup,1);
        var bay=b.Add(b.Us,Bay);
        var defender=b.Add(b.Us,Jozu,true);
        b.Attack(b.Them.Leader,defender);
        Check(!b.Moves.Any(a=>a.Kind=="discardCost"),"OP17 Q1366 empty hand");
        b.Do("trashSelf",a=>a.Source==bay.Uid);
        Check(b.Us.Trash.SequenceEqual([Bay]) && b.S.Events.All(e=>e.Type!="ko"),"sacrifice is not KO");
        b.Do("effect");
        Check(b.Power()==6000 && b.Power(defender)==8000,"fixed recipient");
        b.PassBlock();
        Check(b.Power()==5000,"Whitey Bay expires");

        var canceled=new Table(setup,1);
        var target=canceled.Add(canceled.Us,Bay,true);
        canceled.Us.Hand.Add(Izo);
        canceled.Attack(canceled.Them.Leader,target);
        canceled.Do("discardCost");
        canceled.Select(canceled.Us.Leader);
        canceled.Do("trashSelf");
        canceled.Do("effect");
        canceled.Main(1);
        Check(canceled.Power()==5000,"target left battle, no combat boost persists");
    }

    static void SmallKo(Setup setup)
    {
        foreach(string id in new[]{Bay,Haruta}){
            var t=new Table(setup);
            var small=t.Add(t.Them,"OP17-032");
            small.TurnPower=3000;
            var large=t.Add(t.Them,"OP17-028");
            large.TurnPower=-3000;
            t.Play(id);
            Check(t.Moves.Length==2 && t.Moves.Any(a=>a.Targets is {Length:0}),id+" KO up to one by base power");
            t.Select(small);
            t.Main();
            Check(t.Them.Board.Single()==large && t.Them.Trash.SequenceEqual([small.Id]),"KO base 2000, not current 0");
            if(id!=Haruta)continue;
            var haruta=t.Us.Board.Single();
            Check(t.Power(haruta)==5000,"no own-turn bonus");
            t.Do("end");
            Check(t.Power(haruta)==8000,"opponent-turn bonus");
            t.Do("end");
            Check(t.Power(haruta)==5000,"bonus removed");
        }
    }

    static void RushAndPower(Setup setup)
    {
        foreach(bool allowed in new[]{true,false}){
            var t=new Table(setup,leader:allowed?Leader:"OP17-020");
            var down=t.Add(t.Them,"OP17-029",true);
            t.Add(t.Them,"OP17-028");
            t.Play(Izo);
            if(allowed){
                Check(t.Moves.Length==2,"Izo targets rested only");
                t.Select(down);
            }
            t.Main();
            var izo=t.Us.Board.Single();
            Check(down.TurnPower==(allowed?-6000:0) && t.Moves.Single(a=>a.Kind=="attack" &&
                a.Source==izo.Uid).Target==down.Uid,"Rush Character independent of on-play condition");
            t.Do("end");
            Check(down.TurnPower==0,"reduction ends this turn");

            var j=new Table(setup,leader:allowed?Leader:"OP17-020");
            if(allowed)j.Us.Leader.TurnBase=7000;
            j.Play(Jozu,1);
            if(allowed)j.Do("effect");
            j.Main();
            j.Do("attach",a=>a.Target==j.Us.Leader.Uid);
            Check(j.Power()==(allowed?9000:6000),"OP17 Q1368 sets base before DON");
            j.Do("end");
            Check(j.Power()==(allowed?8000:5000),"base survives into opponent turn");
            j.Do("end");
            Check(j.Power()==5000,"base expires");
        }
        var d=new Table(setup);
        var ally=d.Add(d.Us,Bay);
        var wano=d.Add(d.Us,"ST32-001");
        var unrelated=d.Add(d.Us,Roger);
        d.Play(Duo);
        var self=d.Us.Board.Last();
        Check(d.Moves.Length==4 && d.Moves.Any(a=>a.Target==ally.Uid) && d.Moves.Any(a=>a.Target==wano.Uid) &&
            d.Moves.All(a=>a.Target!=unrelated.Uid),"Rush target trait union includes allies and Wano");
        d.Select(self);
        Check(d.Moves.Any(a=>a.Kind=="attack" && a.Source==self.Uid && a.Target==d.Them.Leader.Uid),"can give self Rush");
        d.Do("end");
        Check(!self.Rush,"temporary Rush removed");
    }

    static void FreePlay(Setup setup)
    {
        var wrong=new Table(setup,leader:"OP17-020");
        wrong.Us.Hand.Add(Izo);
        wrong.Play(Oden);
        wrong.Main();
        Check(wrong.Us.Hand.SequenceEqual([Izo]),"Oden leader gate");
        var t=new Table(setup);
        t.Us.Hand=[Izo,Bay,"ST32-002",Jozu,"OP17-032",Search,"OP16-021"];
        t.Play(Oden);
        Check(t.Moves.All(a=>a.Kind=="deploy") && t.Moves.Select(a=>a.Hand).Order().SequenceEqual([-1,0,1,2]),
            "Oden from hand only, character, Wano or Whitebeard, power up to 6000");
        t.Deploy(Izo);
        t.Select();
        t.Main();
        Check(t.Us.Active==0 && t.Us.Rested==7 && t.Us.Board.Last().Id==Izo,"no second DON payment");
    }

    static void TwoCharacters(Setup setup)
    {
        var t=new Table(setup);
        t.Us.Hand=[Jozu,Oden,Izo,"OP17-005",Roger,Search];
        t.Play(Show);
        Check(t.Moves.Select(a=>a.Hand).Order().SequenceEqual([-1,0,1]),"Show requires exactly 8000");
        t.Deploy(Jozu);
        Check(t.Power()==5000 && t.Moves.All(a=>a.Kind=="deploy") && t.Moves.Length==2,
            "both deployments precede all on-play effects");
        t.Deploy(Oden);
        Check(t.Us.Board.Count==2 && t.Moves.Any(a=>a.Kind=="effect") &&
            t.Moves.Any(a=>a.Kind=="deploy"),"both triggers pending");
        t.Deploy(Izo);
        t.Select();
        t.Do("effect");
        t.Main();
        Check(t.Power()==8000 && t.Us.Rested==9 && t.Us.Board.Select(x=>x.Id).SequenceEqual([Jozu,Oden,Izo]) &&
            t.Us.Trash.SequenceEqual([Show]),"nested deployments paid only event cost");

        var full=new Table(setup);
        var old=full.Add(full.Us,"OP16-118");
        foreach(var id in new[]{Izo,Duo,Bay,Haruta})full.Add(full.Us,id);
        full.Us.Hand=[Jozu,Oden];
        full.Play(Show);
        Check(full.Moves.Length==11 && full.Moves.All(a=>a.Hand<0 || a.Target>=0),"five replacements per eligible card");
        full.Deploy(Jozu,old);
        full.Deploy();
        full.Do("effect");
        full.Main();
        Check(full.Us.Board.Count==5 && full.Us.Hand.SequenceEqual([Oden]) && full.Us.Trash.Contains(old.Id)
            && full.Power()==8000,"replace without KO, second deployment optional");
    }

    static void Victory(Setup setup)
    {
        // Official OP09 FAQ: Roger only has to be present when Blocker is used.
        foreach(var (ours,theirs,attacks) in new[]{(0,1,false),(1,0,true),(1,1,false),(0,0,false)}){
            var t=new Table(setup);
            if(ours>0)t.Us.Life.Add(Izo);
            if(theirs>0)t.Them.Life.Add("OP17-031");
            var blocker=t.Add(t.Them,"OP17-029");
            t.Play(Roger);
            t.Attack(attacks?t.Us.Board.Single():t.Us.Leader,t.Them.Leader);
            Check(t.S.Winner<0 && t.S.Phase=="block","declaring attack alone cannot win");
            t.Do("block",a=>a.Source==blocker.Uid);
            if(ours==0||theirs==0)
                Check(t.S.Winner==0 && t.S.Reason=="blockWin" && t.Moves.Length==0,"either side zero on block");
            else Check(t.S.Phase=="counter" && t.S.Winner<0,"both have life");
        }
        var pass=new Table(setup);
        pass.Add(pass.Them,"OP17-029");
        pass.Play(Roger);
        pass.Attack(pass.Us.Board.Single(),pass.Them.Leader);
        pass.Do("pass");
        Check(pass.S.Phase=="counter" && pass.S.Winner<0,"passing the block window never activates Roger");
    }

    static void Events(Setup setup)
    {
        var t=new Table(setup);
        t.Us.Draw=[Izo,Roger,"OP16-118","OP16-021",Show,Bay];
        t.Play(Search);
        t.Do("effect");
        Check(t.Moves.Select(a=>a.Amount).Order().SequenceEqual([0,1,2,3,4]),"search 5 includes allies, events and stages");
        t.Do("search",a=>a.Amount==3);
        for(int n=4;n>1;n--)t.Do("bottom",a=>a.Amount==n);
        t.Main();
        Check(t.Us.ShownHand?.Single()=="OP16-021" && t.Us.Draw.SequenceEqual([Bay,Show,"OP16-118",Roger,Izo]),
            "public hit and chosen bottom order");

        foreach(var id in new[]{Search,Show})foreach(bool use in new[]{false,true}){
            var b=new Table(setup,1);
            b.Us.Life.Add(id);
            b.Attack(b.Them.Leader,b.Us.Leader);
            b.PassBlock();
            Check(b.S.Phase=="trigger" && b.Moves.Length==2,"trigger or take");
            b.Do(use?"trigger":"take");
            if(use)b.Do("effect");
            b.Main(1);
            Check(b.Power()==(use?6000:5000) && b.Us.Trash.Contains(id)==use && b.Us.Hand.Contains(id)!=use,
                "life trigger goes to trash and boosts only leader, no DON required");
            b.Do("end");
            Check(b.Power()==5000,"life trigger ends this turn");
        }
    }
}
