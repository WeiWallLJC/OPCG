using System.Text.Json;
using Table = CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class DeckWindowTests
{
    const string Mihawk="ST12-003", Pair="ST12-006", Ivan="ST12-010", Pudding="ST12-012",
        Zeff="ST12-013", Shot="ST12-017", Croc="ST17-001", Buggy="ST17-003", Boa="ST17-004",
        Teach="ST17-005", Perona="ST12-005", Slash="ST12-015", One="ST12-009",
        Event="ST12-016", Next="ST10-014", Other="ST01-003", Warlord="ST03-001";

    static void Check(bool ok,string why)
    {
        if(!ok)throw new InvalidOperationException("ST12/17: "+why);
    }

    static string View(Table t,int seat)
    {
        var game=new Referee(CardLibrary.Current.Value.Ready,t.S);
        return JsonSerializer.Serialize(game.Project(seat,0,false,t.Moves),Wire.Json);
    }

    static void MainPhase(Table t)=>Check(t.S.Phase=="main" && t.S.Actor==0 && t.S.Owner==0 &&
        t.S.Flow==null && t.S.Look==null && t.S.Fight==null && t.S.Queue.Count==0,"incomplete effect");
    static void Attack(Table t,Piece from)=>t.Do("attack",a=>a.Source==from.Uid && a.Target==t.Them.Leader.Uid);

    static void Reveal(Table t,string top)
    {
        t.S.Events.Clear();t.Do("effect");
        Check(t.Us.PublicTop && t.Us.Draw[^1]==top,"top is revealed in place");
        foreach(int seat in new[]{-1,0,1}){
            var view=View(t,seat);
            Check(view.Contains(top,StringComparison.Ordinal) && !view.Contains(Next,StringComparison.Ordinal),
                "only the exposed card is visible");
        }
    }

    public static void Run()
    {
        HandDeployment();
        AttackModes();
        ReturnSelf();
        TopDeployment();
        IvanDraw();
        ZeffPlayAndAttack();
        CounterDeployment();
        Crocodile();
        PrivateOrder();
        TeachPayment();
    }

    static void HandDeployment()
    {
        foreach(int index in new[]{-1,0,1}){
            var t=new Table();
            t.Spawn(t.Us,Other);
            // Perona qualifies by trait, Patty & Carne by attribute. Both
            // printings of Mihawk fail the name check, including the four-cost one.
            t.Us.Hand=[Perona,Slash,Mihawk,"ST03-005",Pudding,"ST10-007",Event];
            t.Play(Mihawk);
            Check(t.Moves.All(a=>a.Kind=="deploy") &&
                t.Moves.Select(a=>a.Hand).Order().SequenceEqual([-1,0,1]),"trait OR Slash, excluding Mihawk");
            var selected=index<0?null:t.Us.Hand[index];
            t.Do("deploy",a=>a.Hand==index);
            Check(t.Us.Board.Count==(index<0?2:3) && t.Us.Active==7 &&
                (index<0 || t.Us.Board[^1].Id==selected && t.Us.Board[^1].Rested),"free rested play or pass");
            MainPhase(t);
        }
        var crowded=new Table();
        crowded.Spawn(crowded.Us,One);crowded.Spawn(crowded.Us,Other);
        crowded.Us.Hand=[Perona];crowded.Play(Mihawk);
        Check(crowded.Us.Board.Count==3 && crowded.Us.Hand is [Perona],"count Mihawk himself");
        MainPhase(crowded);
    }

    static void AttackModes()
    {
        var t=new Table();
        Attack(t,t.Spawn(t.Us,Pair));
        Check(t.S.Phase=="block","no choice without attached DON");
        foreach(int mode in new[]{1,2}){
            t=new();
            var from=t.Spawn(t.Us,Pair);
            var active=t.Spawn(t.Them,Slash);
            var rested=t.Spawn(t.Them,Slash,true);
            t.Spawn(t.Them,Slash).TurnCost=1;
            t.Spawn(t.Them,Slash,true).TurnCost=1;
            t.Do("attach",a=>a.Target==from.Uid);Attack(t,from);
            Check(t.Moves.All(a=>a.Kind=="mode") && t.Moves.Select(a=>a.Amount).Order().SequenceEqual([1,2]),
                "choose exactly one branch");
            t.Do("mode",a=>a.Amount==mode);
            var target=mode==1?active:rested;
            Check(t.Moves.Length==2 && t.Moves.Single(a=>a.Target>=0).Target==target.Uid,
                "correct posture and current cost ≤2");
            t.Do("select",a=>a.Target==target.Uid);
            Check(t.S.Phase=="block" && active.Rested==(mode==1) && t.Them.Board.Contains(rested)==(mode==1),
                "only the chosen mode resolves before block");
        }
    }

    static void ReturnSelf()
    {
        var t=new Table();
        var first=t.Spawn(t.Us,Pudding);
        var second=t.Spawn(t.Us,Pudding);
        t.Do("attach",a=>a.Target==first.Uid);
        t.Do("activate",a=>a.Source==first.Uid);
        Check(t.Moves is [{Kind:"effect"}],"cannot choose a different Pudding");
        t.Do("effect");
        Check(t.Us.Board.Single()==second && t.Us.Hand is [Pudding] && t.Us.ShownHand is [Pudding] &&
            t.Us.Rested==1 && t.Us.Trash.Count==0,"only the source returns, attached DON released");
        MainPhase(t);
    }

    static void TopDeployment()
    {
        foreach(var top in new[]{One,"ST10-011",Event,Slash}){
            var t=new Table();
            t.Us.Draw=[Other,Next,top];
            t.Play(Ivan);
            Reveal(t,top);
            Check(t.Moves.Any(a=>a.Kind=="playTop")== (top==Slash) &&
                t.Moves.Any(a=>a.Kind=="keepTop") && t.Moves.Any(a=>a.Kind=="bottomTop"),
                "only a character costing exactly two, always permit keeping or bottoming");
            t.Do("keepTop");
            Check(t.Us.PublicTop && t.Us.Draw[^1]==top && t.Us.Board.Count==1,"keeping preserves public top");
            MainPhase(t);
        }
        foreach(bool play in new[]{false,true}){
            var t=new Table();
            var paid=t.Spawn(t.Us,Other);
            t.Do("attach",a=>a.Target==paid.Uid);
            for(int i=0;i<3;i++)t.Spawn(t.Us,One);
            t.Us.Draw=[Other,Next,Slash];
            t.Play(Ivan);Reveal(t,Slash);
            Check(t.Moves.Where(a=>a.Kind=="playTop").Select(a=>a.Target).Order()
                .SequenceEqual(t.Us.Board.Select(u=>u.Uid).Order()),"five distinct replacement choices");
            if(play)t.Do("playTop",a=>a.Target==paid.Uid);else t.Do("bottomTop");
            Check(t.Us.Draw[^1]==Next && !t.Us.PublicTop && t.Us.Board.Count==5 &&
                (play?t.Us.Trash is [Other] && t.Us.Board[^1].Id==Slash && !t.Us.Board[^1].Rested &&
                      t.Us.Rested==4:t.Us.Draw[0]==Slash && t.Us.Trash.Count==0),"replace or bottom exactly once");
            MainPhase(t);
        }
    }

    static void IvanDraw()
    {
        foreach(int cards in new[]{6,7}){
            var t=new Table();
            t.Us.Hand=[..Enumerable.Repeat(Other,cards)];
            var from=t.Spawn(t.Us,Ivan);
            Attack(t,from);t.Do(cards==6?"effect":"unmet");
            Check(t.S.Phase=="block" && t.Us.Hand.Count==7,"Ivankov hand threshold");
            if(cards==6){
                Check(from.Reacted,"draw consumes once per turn");
                t.Do("pass");t.Do("resolve");
                if(t.S.Phase=="trigger")t.Do("take");
                t.Us.Hand.RemoveAt(0);from.Rested=false;
                Attack(t,from);
                Check(t.S.Phase=="block" && t.Us.Hand.Count==6,"no second draw after readying");
            }
        }
    }

    static void ZeffPlayAndAttack()
    {
        var t=new Table();
        t.Us.Draw=[Other,One,Next,Slash];
        t.Play(Zeff);t.Do("effect");
        Check(t.Moves.Count(a=>a.Kind=="orderTop")==6 && t.Moves.Count(a=>a.Kind=="orderBottom")==6,
            "Zeff may order three cards at either end");
        t.Do("orderTop",a=>a.Targets is [1,2,3]);MainPhase(t);
        t.Do("end");t.Do("end");
        // The refresh drew Slash. Zeff cannot play the new three-cost top.
        Attack(t,t.Us.Board.Single());t.Do("effect");
        Check(t.Us.PublicTop && t.Us.Draw[^1]==Next && t.Moves.All(a=>a.Kind!="playTop"),"Zeff misses cost three");
        t.Do("bottomTop");Check(t.S.Phase=="block" && t.Us.Draw[0]==Next,"resume at block");
        t=new();t.Us.Draw=[Other,Next,Slash];
        Attack(t,t.Spawn(t.Us,Zeff));Reveal(t,Slash);t.Do("playTop");
        Check(t.S.Phase=="block" && t.Us.Board[^1].Id==Slash && t.Us.Board[^1].Rested &&
            t.Us.Draw[^1]==Next && !t.Us.PublicTop,"Zeff deploys rested before block");
    }

    static void CounterDeployment()
    {
        foreach(bool boost in new[]{true,false}){
            var t=new Table();
            t.S.Owner=t.S.Actor=1;
            t.Us.Draw=[Other,Next,boost?Slash:Event];t.Us.Hand=[Shot];
            t.Do("attack",a=>a.Source==t.Them.Leader.Uid && a.Target==t.Us.Leader.Uid);
            t.Do("pass");t.Do("counterEvent");
            t.Do("select",a=>boost?a.Target==t.Us.Leader.Uid:a.Targets is []);
            Check(t.S.Fight?.Boost==(boost?2000:0) && !t.Us.PublicTop,"counter resolves before revealing");
            Reveal(t,boost?Slash:Event);
            if(boost)t.Do("playTop");
            else{
                Check(t.Moves.All(a=>a.Kind!="playTop"),"two-cost event cannot enter");
                t.Do("bottomTop");
            }
            Check(t.S.Phase=="counter" && t.S.Actor==0 && t.Us.Trash is [Shot] &&
                (boost?t.Us.Board.Single().Id==Slash && !t.Us.Board.Single().Rested:t.Us.Board.Count==0),
                "return to same counter window");
        }
        // Duval's on-play effect must finish before the counter step resumes.
        const string duval="ST12-014";
        var nested=new Table();
        nested.S.Owner=nested.S.Actor=1;
        nested.Us.Hand=[Shot];nested.Us.Draw=[One,Other,Next,duval];
        nested.Do("attack",a=>a.Source==nested.Them.Leader.Uid && a.Target==nested.Us.Leader.Uid);
        nested.Do("pass");nested.Do("counterEvent");nested.Do("select",a=>a.Targets is []);
        Reveal(nested,duval);nested.Do("playTop");
        Check(nested.S.Phase=="effect" && nested.S.Fight!=null && nested.Moves is [{Kind:"effect"}],
            "on-play is queued within combat");
        nested.Do("effect");nested.Do("orderTop",a=>a.Targets is [3,2,1]);
        Check(nested.S.Phase=="counter" && nested.Us.Draw[^1]==One,"on-play resumes the original battle");
    }

    static void Crocodile()
    {
        var miss=new Table();
        miss.Us.Draw=[Other,Next,Slash];
        miss.Play(Croc);Reveal(miss,Slash);
        Check(miss.Us.Hand.Count==0 && miss.Us.Draw.Count==3,"Crocodile misses non-Warlord");
        MainPhase(miss);

        foreach(int put in new[]{0,1,2}){
            var t=new Table();
            t.Us.Draw=[Other,One,Next,Buggy];t.Us.Hand=[Pudding];
            t.Play(Croc);Reveal(t,Buggy);
            Check(t.Us.Hand is [Pudding] && t.Moves is [{Kind:"effect"}],"reveal before drawing");
            t.Do("effect");
            Check(t.Us.Hand is [Pudding,Buggy,Next] && t.Us.ShownHand is [Buggy] && !t.Us.PublicTop &&
                !View(t,1).Contains(Next,StringComparison.Ordinal),"only the first draw is public");
            Check(t.Moves.All(a=>a.Kind=="handTop") && t.Moves.Select(a=>a.Hand).Order().SequenceEqual([0,1,2]),
                "must put back one card from entire hand");
            string picked=t.Us.Hand[put];
            t.S.Events.Clear();t.Do("handTop",a=>a.Hand==put);
            Check(t.Us.Hand.Count==2 && t.Us.Draw is [Other,One,var top] && top==picked &&
                !t.Us.PublicTop && t.Us.KnownTop>=1,"put exactly one card on top privately");
            if(picked==Next)Check(!View(t,1).Contains(Next,StringComparison.Ordinal),"hidden second card remains hidden");
            MainPhase(t);
        }
    }

    static void PrivateOrder()
    {
        foreach(string source in new[]{Buggy,Boa}){
            var t=new Table(Warlord);
            t.Us.Draw=[Other,Next,Slash,One];
            t.Spawn(t.Us,Other);var valid=t.Spawn(t.Us,Buggy);
            t.Play(source);t.S.Events.Clear();t.Do("effect");
            Check(t.Moves.Count(a=>a.Kind=="orderTop")==6 &&
                t.Moves.Count(a=>a.Kind=="orderBottom")== (source==Buggy?0:6) &&
                t.Moves.All(a=>a.Kind is "orderTop" or "orderBottom"),"Buggy only top, Boa either end");
            Check(View(t,0).Contains(Next,StringComparison.Ordinal) && !View(t,1).Contains(Next,StringComparison.Ordinal)
                && !View(t,-1).Contains(Next,StringComparison.Ordinal),"private look");
            t.Do(source==Buggy?"orderTop":"orderBottom",a=>a.Targets is [2,3,1]);
            var result=source==Buggy?t.Us.Draw.TakeLast(3):t.Us.Draw.Take(3);
            Check(result.Reverse().SequenceEqual([Slash,Next,One]) && !View(t,1).Contains(Next,StringComparison.Ordinal),
                "private reordering follows future draw order");
            if(source==Boa){
                var targets=t.Moves.Where(a=>a.Amount>0).Select(a=>a.Target).Order();
                Check(t.Moves.All(a=>a.Kind=="attachRested" && a.Amount<=1) &&
                    targets.SequenceEqual([t.Us.Leader.Uid,valid.Uid,t.Us.Board.Last().Uid]),
                    "only Warlords after the order is complete");
                t.Do("attachRested",a=>a.Target==valid.Uid);
                Check(valid.Attached==1 && t.Us.Rested==3,"one rested DON assigned");
            }
            MainPhase(t);
        }
        var limited=new Table();
        limited.Us.Draw=[Next,One];
        limited.Play(Boa);limited.Do("effect");
        Check(limited.Moves.Length==4,"only permutations of the available cards");
        limited.Do("orderTop",a=>a.Targets is [2,1]);
        Check(limited.Moves.All(a=>a.Target!=limited.Us.Leader.Uid),"non-Warlord leader excluded");
        limited.Do("attachRested",a=>a.Amount==0);
        Check(limited.Us.Draw[^1]==Next && limited.Us.Rested==4,"attachment is optional");
        MainPhase(limited);
    }

    static void TeachPayment()
    {
        foreach(int n in new[]{0,1,2}){
            var t=new Table();
            var ally=t.Spawn(t.Us,Other);
            t.Us.Hand=[Pudding,Next];
            t.Play(Teach);
            var teach=t.Us.Board[^1];
            void Begin()=>t.Do("activate",a=>a.Source==teach.Uid);
            Begin();t.Do("decline");
            Check(!teach.Used && t.Us.Hand.Count==2 && t.Us.Rested==2,"declining preserves activation");
            Begin();
            Check(t.Moves.Count(a=>a.Kind=="handTop")==2,"pay with any hand slot");
            t.S.Events.Clear();t.Do("handTop",a=>a.Hand==1);
            Check(t.Us.Hand is [Pudding] && t.Us.Draw[^1]==Next && !t.Us.PublicTop && t.Us.KnownTop>=1 &&
                !View(t,1).Contains(Next,StringComparison.Ordinal),"unrevealed payment before attaching DON");
            Check(t.Moves.All(a=>a.Kind=="attachRested" && a.Amount<=2) &&
                t.Moves.Count(a=>a.Amount==2)==3,"can attach to any one friendly leader or character");
            t.Do("attachRested",a=>a.Amount==n && (n==0 || a.Target==ally.Uid));
            Check(ally.Attached==n && t.Us.Rested==2-n && !t.Moves.Any(a=>a.Kind=="activate" && a.Source==teach.Uid),
                "one activation even if no DON attached");
            MainPhase(t);
        }
    }
}
