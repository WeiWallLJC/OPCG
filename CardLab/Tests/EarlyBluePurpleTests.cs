using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class EarlyBluePurpleTests
{
    const string Duck="ST01-003",Ivan="OP02-049",Meg="OP02-085";
    static void Check(bool ok,string why){
        if(!ok)throw new InvalidOperationException("Early blue/purple: "+why);
    }
    static void Attack(Table t,Piece p,Piece to)=>t.Do("attack",a=>a.Source==p.Uid && a.Target==to.Uid);
    static void Pick(Table t,Piece? u)=>t.Do("select",a=>a.Target==(u?.Uid??-1) && a.Amount==(u==null?0:1));
    static void Attach(Table t,Piece u,int n=1){
        for(int i=0;i<n;i++)t.Do("attach",a=>a.Target==u.Uid);
    }
    static void Trigger(Table t,string id){
        t.S.Owner=1;t.S.Actor=0;t.S.Phase="trigger";t.S.RevealedToOwner=id;t.Do("trigger");
    }
    static void Defend(Table t,string id){
        t.Us.Hand.Add(id);t.S.Owner=t.S.Actor=1;
        Attack(t,t.Them.Leader,t.Us.Leader);t.Do("pass");t.Do("counterEvent");
    }
    public static void Run(){
        LowHand();BattleDeparture();Prison();DonAndKO();Purple();
        WaterSeven();Leaders();OpposingAttacks();Baroque();Dressrosa();
    }
    static void LowHand(){
        var t=new Table();
        var attacker=t.Spawn(t.Us,"OP02-061");t.Spawn(t.Them,"OP02-065");
        t.Us.Hand=[Duck];Attack(t,attacker,t.Them.Leader);t.Do("effect");
        Check(t.Moves.All(a=>a.Kind!="block"),"cost-restricted blocker");
        t=new();t.Us.Hand=[Duck,Duck];var victim=t.Spawn(t.Them,"OP02-065");t.Play("OP02-062");
        t.Do("discardCost");Pick(t,victim);t.Do("effect");
        Check(t.Us.Hand.Count==0 && t.Us.Board.Single().DoubleAttack && t.Them.Hand.Single()==victim.Id,"bounce then double attack");
        t=new();t.Us.Trash=[Duck,"OP02-066","OP02-067"];t.Play("OP02-063");
        t.Do("recover",a=>a.Amount>0);
        Check(t.Us.Hand.Single()=="OP02-066","only cost one blue Event");
        t=new();t.Us.Hand=[Duck];Defend(t,"OP02-068");t.Do("discardCost");Pick(t,t.Us.Leader);
        Check(t.S.Fight?.Boost==3000 && t.Us.Hand.Count==0,"zero-cost counter requires a discard");
        t=new();Defend(t,"OP02-069");Pick(t,t.Us.Leader);
        t.Do("effect");
        Check(t.S.Fight?.Boost==6000 && t.Us.Hand.Count==2,"counter replenishes to two");
    }
    static void BattleDeparture(){
        foreach(bool cancel in new[]{true,false}){
            var t=new Table();var u=t.Spawn(t.Us,"OP02-064");var other=t.Spawn(t.Them,Duck,true);
            t.Us.Hand=[Duck];Attach(t,u);Attack(t,u,cancel?other:t.Them.Leader);t.Do("discardCost");
            Pick(t,other);t.Do("effect");
            if(!cancel){
                Check(t.S.Phase=="block" && u.BottomAfterBattle,"remain on board during battle");
                t.Do("pass");t.Do("resolve");
                Check(t.Us.Board.Contains(u) && t.S.Phase=="trigger","departure waits for damage");
                t.Do("take");
            }
            Check(t.S.Phase=="main" && t.Us.Board.Count==0 && t.Us.Draw[0]==u.Id && t.Us.Rested==1,
                "bottom after finished or cancelled battle");
        }
    }
    static void Prison(){
        var t=new Table();var guard=t.Spawn(t.Us,"OP02-065",true);
        t.Us.Hand=[Duck];t.Do("end");t.Do("discardCost");t.Do("readySelf");
        Check(!guard.Rested && t.Us.Hand.Count==0,"ready at end");
        t=new(Ivan);t.Us.Hand=[Duck,Duck];t.Play("OP02-066");t.Do("discardCost");t.Do("effect",a=>a.Amount==1);
        Check(t.Us.Hand.Count==1,"may draw only one");
        t=new(Ivan);t.Play("OP02-070");t.Us.Hand=[Duck,Duck,Duck,Duck];
        t.Do("activate");t.Do("restSelf");t.Do("effect");t.Do("discard",a=>a.Hand==0);
        for(int i=0;i<3;i++)t.Do("pickDiscard",a=>a.Hand==i);
        Check(t.Moves.All(a=>a.Kind=="commitDiscard"),"stage limits additional discards to three");
        t.Do("commitDiscard");
        Check(t.Us.Hand.Count==1 && t.Us.Trash.Count==4,"mandatory and optional stage discards");
        t=new();t.Us.Hand=[Duck,"OP02-086"];t.Play("OP02-073");t.Do("deploy",a=>a.Hand>=0);
        Check(t.Us.Board.Last().Id=="OP02-086","only jailer beast");
        t=new();t.Us.Hand=["OP02-078","OP02-077"];t.Play("OP02-078");t.Do("returnDon");t.Do("deploy",a=>a.Hand>=0);
        Check(t.Us.Board.Last().Id=="OP02-077","SMILE excludes same name");
    }
    static void DonAndKO(){
        var t=new Table();
        var foe=t.Spawn(t.Them,Duck);t.Them.Don!.Move(t.S,1,"active","attached",[19],target:foe.Uid);
        t.Play(Meg);t.Do("returnDon",don:[1]);t.Do("effect");
        Check(t.S.Actor==1 && t.Moves.Single().Don!.Eligible.Contains(19),"victim chooses any field DON");
        t.Do("returnDon",don:[19]);
        Check(t.Us.Total==9 && t.Them.Total==9 && foe.Attached==0,"both returned one");
        t=new();var magellan=t.Spawn(t.Us,Meg,true);
        t.S.Actor=t.S.Owner=1;Attach(t,t.Them.Leader);
        Attack(t,t.Them.Leader,magellan);t.Do("pass");t.Do("resolve");t.Do("effect");
        t.Do("returnDon",don:[11,18]);
        Check(t.Them.Total==8 && t.Us.Trash.Contains(Meg),"opponent-turn KO returns exactly two");
        t=new();Trigger(t,"OP02-089");t.Do("effect");t.Do("returnDon");
        Check(t.Them.Total==9 && t.Us.Total==10,"six-DON trigger");
        t=new();t.Them.Don!.Move(t.S,1,"active","deck",[11,12,13,14,15]);
        Trigger(t,"OP02-091");t.Do("unmet");Check(t.Them.Total==5,"five DON does not qualify");
        t=new();Trigger(t,"OP02-075");t.Do("returnDon");t.Do("playTrigger");
        Check(t.Us.Total==9 && t.Us.Board.Single().Id=="OP02-075" && t.Us.Trash.Count==0,"paid trigger enters");
    }
    static void WaterSeven(){
        var t=new Table();var victim=t.Spawn(t.Them,Duck);
        t.Us.Don!.Move(t.S,0,"active","deck",[8,9,10]);
        t.Play("OP03-066");t.Do("pay");t.Do("addDon",a=>a.Amount==1);Pick(t,victim);
        Check(t.Us.Total==8 && t.Us.Active==1 && t.Them.Board.Count==0,"Paulie checks after adding DON");
        t=new();t.Us.Hand=[Duck];t.Play("OP03-070");
        Check(t.Moves.All(a=>a.Kind!="returnDon"),"cannot partially pay Luffy without exact character cost");
        t.Do("decline");Check(!t.Us.Board.Single().Rush && t.Us.Total==10,"decline leaves costs intact");
        t=new();t.Us.Hand=[Duck,"ST02-009"];t.Play("OP03-070");
        t.Do("returnDon");t.Do("discard");t.Do("effect");
        Check(t.Us.Board.Single().Rush && t.Us.Hand.Single()==Duck,"Luffy gains rush after both costs");
        t=new();victim=t.Spawn(t.Them,Duck);t.Play("OP03-122");Pick(t,victim);t.Do("effect");
        t.Do("discard",a=>a.Hand==1);t.Do("discard");
        Check(t.Them.Hand.Single()==Duck && t.Us.Trash.Count==2 &&
            CardLibrary.Current.Value.Ready["OP03-122"].Named("Usopp"),"Sogeking alias and full sequence");
        t=new();victim=t.Spawn(t.Them,Duck);Trigger(t,"OP03-074");t.Do("returnDon");Pick(t,victim);
        Check(t.Us.Total==8 && t.Them.Draw[0]==Duck && !t.Them.Board.Any(),"trigger pays DON and bottoms enemy");
    }
    static void Leaders(){
        var t=new Table("OP03-076");var first=t.Spawn(t.Them,Duck,true);var second=t.Spawn(t.Them,Duck,true);
        t.Us.Hand=[Duck,Duck];
        Attack(t,t.Us.Leader,first);t.Do("pass");t.Do("resolve");t.Do("discardCost");t.Do("readySelf");
        Check(!t.Us.Leader.Rested && t.Us.Hand.Count==0,"Lucci restands after an enemy KO");
        t.Us.Hand=[Duck,Duck];Attack(t,t.Us.Leader,second);t.Do("pass");t.Do("resolve");
        Check(t.S.Phase=="main" && t.Us.Leader.Rested,"Lucci cannot use the effect twice");
        t=new("OP03-077");t.Us.Life=[Duck];t.Us.Hand=[Duck];Attach(t,t.Us.Leader,2);
        Attack(t,t.Us.Leader,t.Them.Leader);t.Do("discardCost");t.Do("heal",a=>a.Target==1);
        Check(t.Us.Active==6 && t.Us.Life.Count==2 && t.Us.Hand.Count==0,"Linlin two attached and two paid");
    }
    static void OpposingAttacks(){
        Table Defence(string id,out Piece unit,bool rested=false){
            var game=new Table();unit=game.Spawn(game.Us,id,rested);
            game.S.Owner=game.S.Actor=1;
            Attach(game,game.Them.Leader);
            Attack(game,game.Them.Leader,game.Us.Leader);return game;
        }
        var t=Defence("OP04-069",out var copy);t.Do("returnDon");t.Do("effect");
        Check(copy.TurnBase==6000,"Bon Kurei includes attacker's attached DON");
        t.Do("pass");t.Do("resolve");t.Do("take");Check(copy.TurnBase==6000,"copy lasts this turn");
        t.Do("end");Check(copy.TurnBase==null,"copied power expires");
        t=Defence("OP04-071",out var blocker);t.Do("returnDon");t.Do("effect");t.Do("effect");
        Check(t.Moves.Any(a=>a.Kind=="block") && blocker.CombatPower==1000,"temporary blocker");
        t.Do("pass");t.Do("resolve");t.Do("take");
        Check(!blocker.BattleBlocker && blocker.CombatPower==0,"blocker and bonus expire together");
        t=Defence("OP04-072",out var bomber,true);
        Check(t.Moves.All(a=>a.Kind=="decline"),"rested Mr.5 cannot pay either part");t.Do("decline");
        t=Defence("OP04-072",out bomber);var foe=t.Spawn(t.Them,Duck);t.Do("returnDon");Pick(t,foe);
        Check(bomber.Rested && bomber.Reacted && t.Us.Total==8 && !t.Them.Board.Any(),"Mr.5 costs and KO");
        t=new();t.Spawn(t.Us,"OP04-068");var attacker=t.Spawn(t.Them,Duck);
        t.S.Owner=t.S.Actor=1;Attack(t,attacker,t.Us.Leader);t.Do("returnDon");Pick(t,attacker);
        Check(t.S.Phase=="main" && t.Them.Hand.Single()==Duck,"return attacker cancels battle");
    }
    static void Baroque(){
        var t=new Table();t.Us.Don!.Move(t.S,0,"active","deck",[6,7,8,9,10]);t.Play("OP04-064");
        t.Do("addDon",a=>a.Amount==1);t.Do("effect");
        Check(t.Us.Total==6 && t.Us.Hand.Count==1,"All Sunday adds before testing six");
        t=new();Trigger(t,"OP04-064");t.Do("returnDon");t.Do("playTrigger");
        t.Do("addDon",a=>a.Amount==1);t.Do("effect");
        Check(t.Us.Total==9 && t.Us.Hand.Count==1,"paid trigger also resolves on play");
        t=new("OP01-062");var foe=t.Spawn(t.Them,"ST02-009");t.Play("OP04-065");Pick(t,foe);
        Check(foe.NoAttackThrough==t.S.Turn+1,"Goldenweek prevents attacking through opponent's turn");
        t=new();var pair=t.Spawn(t.Us,"OP04-073");t.Spawn(t.Us,Duck);
        Check(!t.Moves.Any(a=>a.Kind=="activate" && a.Source==pair.Uid),"must have a second Baroque ally");
        t.Spawn(t.Us,"OP02-063");t.Us.Don!.Move(t.S,0,"active","deck",[8]);
        t.Do("activate",a=>a.Source==pair.Uid);t.Do("trashSelf");t.Do("addDon",a=>a.Amount==1);
        Check(t.Us.Trash.Count==2 && t.Us.Board.Single().Id==Duck && t.Us.Active==10,"trash both, including former Baroque");
        t=new();Defend(t,"OP04-076");t.Do("returnDon");Pick(t,t.Us.Leader);t.Do("resolve");
        Check(t.Us.Leader.TurnPower==1000 && t.S.Phase=="main","counter persists past battle");
    }
    static void Dressrosa(){
        var t=new Table();var u=t.Spawn(t.Us,"OP04-079");var friend=t.Spawn(t.Us,"OP04-077");
        var foe=t.Spawn(t.Them,"ST02-009");t.Do("activate",a=>a.Source==u.Uid);Pick(t,foe);t.Do("effect");
        Check(foe.TurnCost==-4 && t.Us.Trash.Count==2 && t.Moves.Length==2 && t.Moves.All(a=>a.Amount==1),
            "mandatory mill then exact one Dressrosa KO");
        Pick(t,friend);Check(t.Us.Trash.Contains(friend.Id) && t.Us.Board.Single()==u,"choose ally instead of self");
        t=new();t.Us.Hand=[Duck,"ST02-009"];t.Play("OP04-119");t.Do("restSelf");t.Do("deploy",a=>a.Hand>=0);
        Check(t.Us.Board.First().Rested && t.Us.Board.Last().Id=="ST02-009","Rosinante rests to deploy green cost five");
        t=new("OP01-091");var protector=t.Spawn(t.Them,"OP04-119",true);
        var active=t.Spawn(t.Them,"ST02-009");active.TurnCost=-3;
        t.Spawn(t.Them,"ST02-009",true);t.Spawn(t.Them,Duck).TurnCost=4;
        t.Play("OP01-094");t.Do("returnDon");t.Do("select");
        Check(t.Them.Trash.Contains(protector.Id) && t.Them.Board.Single()==active,
            "simultaneous KO checks original cost, active position and protection before removal");
    }
    static void Purple(){
        var t=new Table("OP02-072");var foe=t.Spawn(t.Them,Duck);
        Attack(t,t.Us.Leader,t.Them.Leader);t.Do("returnDon");Pick(t,foe);t.Do("effect");
        Check(t.Us.Leader.TurnPower==1000 && !t.Them.Board.Any(),"Zephyr KO and own power");
        t=new();var world=t.Spawn(t.Us,"OP02-082");t.Do("activate",a=>a.Source==world.Uid);t.Do("returnDon");t.Do("effect");
        Check(world.TurnPower==792000 && t.Us.Total==2,"World's printed boost");
        t=new();foe=t.Spawn(t.Them,Duck);Defend(t,"OP02-089");t.Do("returnDon");t.Do("select",a=>a.Amount==2);
        Check(foe.TurnPower==-3000 && t.Them.Leader.TurnPower==-3000,"two distinct power reductions");
        t=new();var existing=t.Spawn(t.Us,Duck);t.Play("OP02-120");t.Do("returnDon");t.Do("select");
        var late=t.Spawn(t.Us,Duck);
        Check(t.Us.Leader.ThroughPower==1000 && existing.ThroughPower==1000 && late.ThroughPower==0,"Uta targets current field");
        t.Do("end");Check(existing.ThroughPower==1000,"Uta persists on opponent turn");
        t.Do("end");Check(existing.ThroughPower==0,"Uta expires before next own turn");
    }
}
