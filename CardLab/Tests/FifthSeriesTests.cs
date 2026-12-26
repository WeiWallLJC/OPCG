using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class FifthSeriesTests
{
    const string Duck="ST01-003",Hack="OP05-012",Holy="OP05-110",Law="ST02-009";
    static void Check(bool ok,string why){
        if(!ok)throw new InvalidOperationException("OP05: "+why);
    }
    static void Attack(Table t,Piece from,Piece to)=>t.Do("attack",a=>a.Source==from.Uid && a.Target==to.Uid);
    static void Pick(Table t,Piece? u)=>t.Do("select",a=>a.Target==(u?.Uid??-1) && a.Amount==(u==null?0:1));
    static void Attach(Table t,Piece u,int n=1){
        for(int i=0;i<n;i++)t.Do("attach",a=>a.Target==u.Uid);
    }
    static void Activate(Table t,Piece u)=>t.Do("activate",a=>a.Source==u.Uid);
    static void Trigger(Table t,string id){
        t.S.Owner=1;t.S.Actor=0;t.S.Phase="trigger";t.S.RevealedToOwner=id;t.Do("trigger");
    }
    static void Defend(Table t){
        t.S.Owner=t.S.Actor=1;
        Attack(t,t.Them.Leader,t.Us.Leader);
    }
    public static void Run(){
        Revolution();Protection();Blockers();Stage();DeckOrder();RestAndRecycle();
        ExtraTurn();DurationWindows();LifeAndDraw();Removal();DoubleAttack();Events();Visibility();SampledSearch();
    }
    static string View(Table t,int seat)=>Wire.Digest(
        new Referee(CardLibrary.Current.Value.Ready,t.S).Project(seat,0,false,t.Moves));

    static void Visibility(){
        // Change one private decision in an otherwise identical position.
        void Paired(Func<int,Table> branch,string context){
            var a=branch(0);var b=branch(1);
            Check(View(a,0)!=View(b,0),context+" must be distinguishable to owner");
            Check(View(a,1)==View(b,1) && View(a,-1)==View(b,-1),context+" leaked to rival or spectators");
        }
        Paired(slot=>{
            var t=new Table("OP05-041");t.Us.PublicTop=true;t.Us.KnownTop=1;
            t.Play("OP05-043");t.Do("effect");t.Do("search",a=>a.Amount==slot+1);
            return t;
        },"hidden search after a public top");
        Paired(slot=>{
            var t=new Table("ST07-001");t.Us.Hand=[Duck,Hack];t.Us.ShownHand=[Duck];
            Attach(t,t.Us.Leader,2);Attack(t,t.Us.Leader,t.Them.Leader);
            t.Do("takeLife",a=>a.Target==1);t.Do("handLife",a=>a.Hand==slot);return t;
        },"concealed hand to life");
        Paired(slot=>{
            var t=new Table();t.Us.Trash=[Duck,Hack,Law];t.Play("OP05-093");
            foreach(int index in slot==0?new[]{1,2,3}:new[]{2,3,1})t.Do("orderTrash",a=>a.Amount==index);
            return t;
        },"trash payment order");
        Paired(slot=>{
            var t=new Table();var one=t.Spawn(t.Us,Duck);var two=t.Spawn(t.Us,Hack);
            t.Play("OP05-058");t.Do("select");t.Do("orderFieldBottom",a=>a.Target==(slot==0?one:two).Uid);
            return t;
        },"field to bottom order");
        Paired(slot=>{
            var t=new Table();t.Us.Hand=slot==0?[Duck,Hack,Law,Duck,Holy,Holy,Duck]:[Holy,Hack,Law,Duck,Duck,Holy,Duck];
            t.S.Owner=t.S.Actor=1;t.Them.Hand=["OP05-058"];t.Do("play");t.Do("select");t.Do("effect");t.Do("effect");
            t.Do("discard",a=>a.Hand==slot);
            Check(t.Us.Hand.Count==7 && t.S.Actor==0,"opponent discards are grouped");
            return t;
        },"unconfirmed opponent discard");
    }

    static void SampledSearch(){
        string[] ids=["OP05-043","OP02-061","OP02-062","OP02-063","OP02-064","OP02-065","OP01-070",
            "OP01-071","OP01-073","OP01-077","OP05-055","OP05-051","OP05-057"];
        var deck=new Deck("OP05-041",ids.SelectMany(id=>Enumerable.Repeat(id,4)).Take(50).ToArray());
        var setup=CardLibrary.Current.Value.Build(deck,deck);
        for(int seed=1;seed<=64;seed++){
            var game=new Game(setup,0,seed);
            Game Step(Game g,Choice c)=>g.Step(g.Status.Actor,g.Revision,c.Key);
            foreach(string kind in new[]{"keep","keep","end","end","end","end"})
                game=Step(game,game.Actions.Single(m=>m.Kind==kind));
            var play=game.Actions.FirstOrDefault(a=>a.Kind=="play" && a.Label.Contains("OP05-043",StringComparison.Ordinal));
            if(play==null)continue;
            game=Step(game,play);game=Step(game,game.Actions.Single(a=>a.Kind=="effect"));
            var top=game.Observe(0).GetProperty("me").GetProperty("search");
            if(top[0].GetString()==top[1].GetString())continue;
            SampledForkTests.Sample(game,81);
            Game Branch(int slot){
                var g=Step(game,game.Actions.Single(a=>a.Kind=="search" && a.Amount==slot));
                g=Step(g,g.Actions.Single(a=>a.Kind=="orderTop" && a.Targets is [1,2]));
                return Step(g,g.Actions.Single(a=>a.Kind=="end"));
            }
            var a=Branch(1);var b=Branch(2);
            Check(Wire.Digest(a.Observe(0))!=Wire.Digest(b.Observe(0)),"search choices must differ privately");
            foreach(string audience in new[]{"p1","public"})
                Check(Wire.Digest(a.Journal(audience))==Wire.Digest(b.Journal(audience)),"private search leaked to "+audience);
            string Estimate(Game g)=>Wire.Digest(g.Estimate(1,g.Revision,81,3,true,keys:[g.Actions.Single(m=>m.Kind=="end").Key]));
            Check(Estimate(a)==Estimate(b),"sampling depends on opponent private selection");
            Check(Wire.Digest(SampledForkTests.Sample(a,81).Observe(0))==
                Wire.Digest(SampledForkTests.Sample(b,81).Observe(0)),"real search choice exposed in sampled fork");
            Check(Wire.Digest(a.Observe(0))==Wire.Digest(Game.Load(a.Export()).Observe(0)),"replay preserves private order");
            return;
        }
        throw new InvalidOperationException("No distinct OP05-043 search found");
    }

    static void Revolution(){
        var t=new Table("OP05-002");var ally=t.Spawn(t.Us,Hack);var trigger=t.Spawn(t.Us,"OP05-073");
        var vanilla=t.Spawn(t.Us,Duck);t.Us.Hand=[Duck,Hack];Activate(t,t.Us.Leader);t.Do("discardCost");
        Check(t.Moves.All(a=>a.Targets!=null && !a.Targets.Contains(vanilla.Uid) && !a.Targets.Contains(t.Us.Leader.Uid)),
            "army or trigger characters only");
        t.Do("select",a=>a.Amount==2);Check(ally.TurnPower==3000 && trigger.TurnPower==3000,"Betty boosts both");
        t=new();var inv=t.Spawn(t.Us,"OP05-004");t.Us.Hand=[Hack,"OP05-004"];
        Check(!t.Moves.Any(a=>a.Kind=="activate" && a.Source==inv.Uid),"Ivankov power threshold");
        Attach(t,inv,2);Activate(t,inv);t.Do("deploy",a=>a.Hand>=0);
        Check(t.Us.Board.Last().Id==Hack,"Ivankov cannot deploy another Ivankov");
        t=new();var foe=t.Spawn(t.Them,Duck);t.Play("OP05-019");Pick(t,foe);Pick(t,foe);
        Check(t.Them.Trash.Contains(Duck),"Fire Fist checks power after reduction");
        t=new("OP05-001");Trigger(t,"OP05-011");Pick(t,null);
        Check(t.Us.Board.Single().Id=="OP05-011","multicolor trigger then on play");
    }
    static void Protection(){
        var t=new Table("OP05-001");Attach(t,t.Us.Leader);
        var target=t.Spawn(t.Us,"OP05-026",true);t.Us.Hand=[Hack];t.S.Owner=t.S.Actor=1;
        Attack(t,t.Them.Leader,target);t.Do("pass");t.Do("counter");t.Do("resolve");t.Do("saveGroup");
        Check(target.TurnPower==-1000 && t.Us.Board.Single()==target && t.Us.Leader.Reacted,
            "Sabo uses defending power after counter bonus");
        t=new("OP05-001");Attach(t,t.Us.Leader);
        var one=t.Spawn(t.Us,Hack);var two=t.Spawn(t.Us,Law);t.Spawn(t.Us,Duck);
        t.Them.Leader=new(2,"OP01-091",0){Pool=t.Them.Don};
        t.S.Owner=t.S.Actor=1;t.Them.Hand=["OP01-094"];t.Do("play");t.Do("returnDon");t.Do("select");t.Do("saveGroup");
        Check(one.TurnPower==-1000 && two.TurnPower==-1000 && t.Us.Board.Count==2,"one replacement covers all eligible targets");
        t=new("OP01-091");t.Spawn(t.Them,"OP05-030",true);t.Spawn(t.Them,Hack,true);t.Spawn(t.Them,Duck,true);
        t.Play("OP01-094");t.Do("returnDon");t.Do("select");t.Do("protect");
        Check(t.Them.Trash.Single()=="OP05-030" && t.Them.Board.Count==2,"trash Rosinante instead of batch KO");
        t=new();var pica=t.Spawn(t.Us,"OP05-032",true);var payer=t.Spawn(t.Us,Hack);
        t.S.Owner=t.S.Actor=1;Attach(t,t.Them.Leader);Attack(t,t.Them.Leader,pica);
        t.Do("pass");t.Do("resolve");t.Do("saveRestOnce");
        Check(t.Us.Board.Contains(pica) && payer.Rested && pica.Reacted,"Pica pays by resting an ally");
    }
    static void Blockers(){
        var t=new Table("OP05-022");var u=t.Spawn(t.Us,Duck,true);
        t.S.Owner=t.S.Actor=1;Attack(t,t.Them.Leader,u);t.Do("block");t.Do("resolve");
        Check(t.S.Phase=="trigger" && t.Us.Life.Count==1 && t.Us.Board.Contains(u),"leader blocker takes damage");
        t=new("OP05-022");u=t.Spawn(t.Us,Duck,true);var morley=t.Spawn(t.Them,"OP02-061");
        t.S.Owner=t.S.Actor=1;Attack(t,morley,u);t.Do("effect");
        Check(t.Moves.Any(a=>a.Kind=="block"),"character-only restriction still allows a leader to block");
        t=new("OP05-022");u=t.Spawn(t.Us,Duck,true);morley=t.Spawn(t.Them,"OP05-016");
        t.S.Owner=t.S.Actor=1;Attach(t,morley,3);Attack(t,morley,u);t.Do("effect");
        Check(!t.Moves.Any(a=>a.Kind=="block"),"unqualified restriction also prevents a leader from blocking");
        t=new();t.Spawn(t.Us,"OP05-029");var victim=t.Spawn(t.Them,Duck);Defend(t);t.Do("pay");Pick(t,victim);
        Check(victim.Rested && t.Us.Active==9 && t.S.Phase=="block","react before blocker step");
        t=new();var hawkins=t.Spawn(t.Us,"OP05-047");t.Us.Hand=[Duck,Duck,Duck,Duck];Defend(t);t.Do("block");t.Do("unmet");
        Check(hawkins.CombatPower==0 && t.Us.Hand.Count==4,"Hawkins misses both effects with four cards");
    }
    static void Stage(){
        var t=new Table("OP01-060");t.Play("OP05-040");
        t.Us.Don!.Move(t.S,0,"active","deck",[10]);var small=t.Spawn(t.Them,Hack,true);
        var large=t.Spawn(t.Them,"OP02-062",true);t.Do("end");t.Do("unmet");
        Check(small.Rested && !large.Rested && t.Us.Stage!=null,"Birdcage prevents only matching refresh");
        t=new();t.Play("OP05-040");t.Spawn(t.Us,Hack,true);t.Spawn(t.Them,Duck,true);t.Do("end");t.Do("select");t.Do("effect");
        Check(t.Us.Stage==null && t.Us.Board.Count+t.Them.Board.Count==0,"ten DON triggers even under another leader");
        t=new();t.Play("OP05-097");t.Us.Hand=["OP05-084",Hack];
        Check(t.Moves.Any(a=>a.Kind=="play" && a.Hand==0 && a.Cost==2) &&
            t.Moves.Any(a=>a.Kind=="play" && a.Hand==1 && a.Cost==3),"discount only applies to Celestial Dragon");
    }
    static void DeckOrder(){
        var t=new Table("OP05-001");t.Play("OP05-043");t.Do("effect");t.Do("search",a=>a.Amount==2);
        t.Do("orderTop",a=>a.Targets is [1,2]);
        Check(t.Us.Hand.Count==1 && t.Us.ShownHand==null && t.Us.KnownTop>=2,"hidden search and reorder remainder");
        t=new();t.Us.Hand=[Holy];t.Play("OP05-101");t.Do("effect");t.Do("search",a=>a.Amount==0);
        while(t.Moves.Any(a=>a.Kind=="bottom"))t.Do("bottom",a=>a.Amount==1);
        t.Do("deploy",a=>a.Hand==0);Check(t.Us.Board.Last().Id==Holy,"Ohm can play Holly even after missing search");
        t=new();var a1=t.Spawn(t.Us,Hack);var a2=t.Spawn(t.Us,Duck);var a3=t.Spawn(t.Us,"OP05-015");
        var b1=t.Spawn(t.Them,Duck);t.Spawn(t.Them,Hack);
        t.Us.Hand=[Duck,Duck,Duck,Duck,Duck,Duck];t.Them.Hand=[Duck,Duck,Duck,Duck,Duck,Duck];
        t.Play("OP05-058");t.Do("select");
        t.Do("orderFieldBottom",a=>a.Target==a2.Uid);t.Do("orderFieldBottom",a=>a.Target==a1.Uid);
        Check(t.S.Actor==1 && t.Us.Draw.Take(3).SequenceEqual([a3.Id,a1.Id,a2.Id]),"active player orders first");
        t.Do("orderFieldBottom",a=>a.Target==b1.Uid);t.Do("pickDiscard",a=>a.Hand==0);t.Do("effect");t.Do("discard",a=>a.Hand==0);
        Check(t.Us.Hand.Count==5 && t.Them.Hand.Count==5 && t.S.Phase=="main","both sides reduce hand to five");
    }
    static void RestAndRecycle(){
        var t=new Table();var unit=t.Spawn(t.Us,"OP05-088");t.Us.Trash=[Duck,Hack,"OP05-084"];
        Activate(t,unit);t.Do("orderTrash",a=>a.Amount==1);
        Check(t.Us.Active==10 && !unit.Rested && t.Us.Trash.Count==3,"first trash selection not paid yet");
        t.Do("orderTrash",a=>a.Amount==2);t.Do("recover",a=>a.Amount>0);
        Check(t.Us.Active==9 && unit.Rested && t.Us.Hand.Single()=="OP05-084","rest, pay, return then recover");
        t=new();var noble=t.Spawn(t.Us,"OP05-089");t.Spawn(t.Us,Hack);t.Spawn(t.Us,Duck);
        Activate(t,noble);Check(t.Moves.Count(a=>a.Kind=="restCost")==2 && t.Moves.Where(a=>a.Kind=="restCost")
            .All(a=>a.Targets!.Contains(noble.Uid) && a.Cost==1),"two-card payment always includes source");
        t=new();t.Us.Trash=["OP05-084"];t.Play("OP05-091");t.Do("recover",a=>a.Amount==1);t.Do("deploy",a=>a.Hand==0);
        Check(t.Us.Board.Last().Rested && t.Us.Board.Last().Id=="OP05-084","Rebecca deploys the card just recovered");
    }
    static void ExtraTurn(){
        var t=new Table();var a=t.Spawn(t.Us,Duck);t.Spawn(t.Us,Hack);t.Spawn(t.Them,Duck);
        t.Play("OP05-119");t.Do("returnDon");t.Do("select");t.Do("orderFieldBottom",m=>m.Target==a.Uid);t.Do("effect");
        Check(t.Us.Total==0 && t.Us.Board.Single().Id=="OP05-119" && t.Them.Board.Count==1,"only other allies return");
        t.Do("end");Check(t.S.Owner==0 && t.S.Turn==8 && t.Us.Total==2 && t.Us.Hand.Count==1,"extra turn refresh, draw and DON");
        Activate(t,t.Us.Board.Single());t.Do("pay");t.Do("addDon",m=>m.Amount==1);
        Check(t.Us.Total==3 && t.Us.Active==2,"pay then add one active");
        t.Do("end");Check(t.S.Owner==1,"extra turn consumed exactly once");
    }
    static void DurationWindows(){
        // Two buffs on the same leader end at different times. Repeated extra
        // turns must not consume the opponent's next end-of-turn window.
        var t=new Table();t.Us.Leader.ThroughPower=2000;
        var friend=t.Spawn(t.Us,Hack);var enemy=t.Spawn(t.Them,Hack);
        t.Play("OP02-120");t.Do("returnDon");t.Do("select");
        Check(t.Us.Leader.ThroughPower==3000 && friend.ThroughPower==1000,"Uta stacks before turn change");
        friend.BlockerThrough=friend.EffectShieldThrough=t.S.Turn+1;
        friend.ThroughCost=2;enemy.NoRestThrough=t.S.Turn+1;
        enemy.EffectShieldThrough=enemy.BattleShieldThrough=t.S.Turn;
        enemy.BattleShieldUntilStart=true;enemy.ThroughPower=enemy.PowerUntilStart=2000;
        enemy.ThroughBase=6000;enemy.BaseUntilStart=true;
        t.S.ExtraTurns=2;
        for(int i=0;i<2;i++){
            t.Do("end");
            Check(t.S.Owner==0 && t.Us.Leader.ThroughPower==2000 && friend.ThroughPower==0 &&
                friend.EffectShieldThrough==0 && friend.ThroughCost==2,"expire only own-start modifiers");
            Check(friend.BlockerThrough==t.S.Turn+1 && enemy.NoRestThrough==t.S.Turn+1 &&
                enemy.EffectShieldThrough==t.S.Turn && enemy.BattleShieldThrough==t.S.Turn &&
                enemy.ThroughBase==6000 && enemy.ThroughPower==2000,"preserve the waiting player's benefits and restrictions");
        }
        t.Do("end");
        Check(enemy.ThroughBase==null && enemy.ThroughPower==0 && enemy.EffectShieldThrough==0 &&
            enemy.BattleShieldThrough==0 && enemy.NoRestThrough==t.S.Turn && friend.BlockerThrough==t.S.Turn &&
            t.Moves.All(a=>a.Kind!="attack" || a.Source!=enemy.Uid),"first opposing turn after consecutive extras");
        t.Do("end");
        Check(enemy.NoRestThrough==0 && friend.BlockerThrough==0 && friend.ThroughCost==0 &&
            t.Us.Leader.ThroughPower==0,"opponent-end modifiers expire exactly once");

        t=new("OP01-062");enemy=t.Spawn(t.Them,Law);
        t.Play("OP04-065");Pick(t,enemy);t.S.ExtraTurns=1;t.Do("end");
        Check(enemy.NoAttackThrough==0,"Goldenweek restriction expires when its source player starts again");
        t.Play("OP05-042");Pick(t,enemy);t.Do("end");t.S.ExtraTurns=1;
        enemy.NoAttackUntilEnd=t.S.Turn;enemy.BattleShieldThrough=t.S.Turn;
        t.Do("end");
        Check(enemy.NoAttackUntilEnd==0 && enemy.NoAttackThrough==t.S.Turn && enemy.BattleShieldThrough==0 &&
            t.Moves.All(a=>a.Kind!="attack" || a.Source!=enemy.Uid),"stacked bans survive only until the caster returns");
        t.Do("end");Check(enemy.NoAttackThrough==0,"remaining attack ban expires");
    }
    static void LifeAndDraw(){
        var t=new Table("OP05-098");t.Us.Life=["OP02-066"];Defend(t);t.Do("pass");t.Do("resolve");
        Check(t.S.Phase=="trigger","Enel must wait for the life trigger");
        t.Do("trigger");t.Do("effect",a=>a.Source<0);t.Do("effect");t.Do("discard",a=>a.Hand==0);
        Check(t.Us.Life.Count==1 && t.Us.Hand.Count==1 && t.Us.Leader.Reacted,"Enel resolves after trigger");
        t=new();var page=t.Spawn(t.Them,"OP05-109");Trigger(t,"OP02-066");t.Do("effect");
        t.Do("effect");t.Do("discard",a=>a.Hand==1);t.Do("discard");
        Check(page.Reacted && t.Them.Trash.Count==2,"Pagaya notices opponent trigger");
        t=new("OP05-041");var moz=t.Spawn(t.Us,"OP05-053");t.Us.Hand=[Duck];Activate(t,t.Us.Leader);
        t.Do("discardCost");t.Do("effect");t.Do("effect");
        Check(moz.TurnPower==2000 && t.Us.Hand.Count==1,"effect-draw reaction");
        t.Do("end");t.Do("end");Check(t.S.Phase=="main" && moz.TurnPower==0,"normal draw does not trigger Mozambia");
        t=new();var space=t.Spawn(t.Us,"OP05-107");var attacker=t.Spawn(t.Us,"ST09-012");
        Attack(t,attacker,t.Them.Leader);t.Do("takeLife",a=>a.Target==1);t.Do("effect");t.Do("effect");
        Check(space.TurnPower==2000,"life enters hand during own turn");
    }
    static void Removal(){
        var t=new Table();var enel=t.Spawn(t.Us,"OP05-100");t.Play("OP01-047");
        t.Do("returnCost",a=>a.Target==enel.Uid);t.Do("saveLife");
        Check(t.S.Phase=="main" && t.Us.Board.Contains(enel) && t.Us.Life.Count==1,"saved cost cancels follow-up");
        t=new();enel=t.Spawn(t.Us,"OP05-100");t.Spawn(t.Them,"OP02-062");t.Play("OP01-047");
        t.Do("returnCost",a=>a.Target==enel.Uid);Check(t.Us.Hand.Single()==enel.Id,"opposing Luffy negates replacement");
        t=new();var foe=t.Spawn(t.Them,Duck);t.Spawn(t.Us,"OP05-084");t.Play("OP05-096");t.Do("addBottom");t.Do("effect");
        Check(t.Them.FaceUp?.Contains(0)==true && t.Them.Life[0]==foe.Id && t.Us.Hand.Count==1,"face-up bottom life then draw");
        t=new();var trade=t.Spawn(t.Us,"OP05-087");var kyros=t.Spawn(t.Us,"OP04-082");
        Attach(t,trade);Attack(t,trade,t.Them.Leader);t.Do("koCost",a=>a.Target==kyros.Uid);t.Do("saveRest");
        Check(t.S.Phase=="block" && t.Us.Board.Contains(kyros),"replacement cancels Hakuba cost");
        t=new();trade=t.Spawn(t.Us,"OP05-087");var immune=t.Spawn(t.Us,"OP03-088");
        Attach(t,trade);Attack(t,trade,t.Them.Leader);t.Do("koCost",a=>a.Target==immune.Uid);
        Check(t.S.Phase=="block" && t.Us.Board.Contains(immune),"immune target can be chosen but does not pay Hakuba cost");
    }
    static void DoubleAttack(){
        var t=new Table();var u=t.Spawn(t.Us,"OP05-080");t.Us.Trash=Enumerable.Repeat(Duck,20).ToList();
        Attack(t,u,t.Them.Leader);for(int i=1;i<=20;i++)t.Do("orderTrash",a=>a.Amount==i);
        t.Do("effect");t.Do("effect");
        Check(u.CombatPower==10000 && u.CombatDouble && t.Us.Draw.Count==25 && t.Us.Trash.Count==0,"Elizabello shuffles twenty");
        t.Do("pass");t.Do("resolve");t.Do("take");t.Do("take");
        Check(!u.CombatDouble && u.CombatPower==0 && t.Them.Life.Count==0,"double attack lasts one battle");
    }
    static void Events(){
        foreach(bool pay in new[]{true,false}){
            var t=new Table();t.Spawn(t.Us,"OP05-099");Defend(t);t.Do("restSelf");t.Do("effect");
            if(pay)t.Do("loseLife");else{t.Do("allowPenalty");Pick(t,t.Them.Leader);}
            Check(t.Them.Life.Count==(pay?1:2) && t.Them.Leader.TurnPower==(pay?0:-2000),"Amazon gives the attacker a choice");
        }
        var guard=new Table();guard.Us.Hand=["OP05-114"];Defend(guard);guard.Do("pass");guard.Do("counterEvent");Pick(guard,guard.Us.Leader);
        Check(guard.S.Fight?.Boost==4000,"El Thor checks opponent life");
    }
}
