using Table = CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class WhiteStarterTests
{
    const string Atmos="ST15-001",Kingdew="ST15-003",Thatch="ST15-004",Ace="ST15-005",
        Newgate="OP02-001",CrewLeader="OP13-002",Luffy="ST01-001",Small="ST01-003",
        Pistol="ST01-015",Sables="ST03-015",Life="ST01-004";

    static void Check(bool ok,string reason)
    {
        if(!ok)throw new InvalidOperationException("ST15: "+reason);
    }
    static void Attack(Table t,Piece attacker,Piece target)=>
        t.Do("attack",a=>a.Source==attacker.Uid && a.Target==target.Uid);
    static void Pick(Table t,Piece? target=null)=>t.Do("select",a=>
        target==null?a.Targets is []:a.Target==target.Uid);
    static void MainPhase(Table t,int seat=0)=>Check(t.S.Actor==seat && t.S.Owner==seat &&
        t.S.Phase=="main" && t.S.Fight==null && t.S.Loss==null && t.S.Flow==null &&
        t.S.Queue.Count==0,"pending effect after returning to main");

    public static void Run()
    {
        Check(WhiteStarter.Ids.All(CardLibrary.Current.Value.Ready.ContainsKey),"card missing from pool");
        AtmosLock();
        ThatchPayment();
        KingdewBoost();
        AceRush();
        AceReplacement();
        EffectSourceAndType();
        AceToLife();
    }

    static void AtmosLock()
    {
        var t=new Table(Newgate);
        var enemy=t.Spawn(t.Them,Small);
        var atmos=t.Spawn(t.Us,Atmos);
        Attack(t,atmos,t.Them.Leader);
        t.Do("effect");
        t.Do("pass");t.Do("resolve");
        if(t.S.Phase=="trigger")t.Do("take");
        MainPhase(t);
        Check(t.Them.Hand is [Life],"Atmos does not prevent opponent from taking damage");
        t.Play(Thatch);Pick(t,enemy);t.Do("unmet");
        Check(enemy.TurnPower==-2000 && t.Us.Life is [Small,Life] && t.Us.Hand.Count==0,
            "Thatch reduces power even though mandatory Life cannot be taken");
        t.Play("OP01-008");
        Check(t.Moves.All(a=>a.Kind!="takeLife"),"neither edge may pay an optional Life cost");
        if(t.Moves is [{Kind:"decline"}])t.Do("decline");
        Check(t.Us.Life.Count==2 && !t.Us.Board[^1].Rush,"optional cost blocked, no reward");
        MainPhase(t);
        t.Do("end");t.Do("unmet");
        Check(t.Us.Life.Count==2 && t.Us.Hand.Count==0 && enemy.TurnPower==0,
            "Atmos lasts through Newgate's end-of-turn ability");
        MainPhase(t,1);
        t.Do("end");t.Play(Thatch);Pick(t);t.Do("takeLife");
        Check(t.Us.Life is [Small] && t.Us.Hand[^1]==Life,"Life lock expires before next own turn");
        MainPhase(t);

        t=new(CrewLeader);
        Attack(t,t.Spawn(t.Us,Atmos),t.Them.Leader);
        Check(t.S.Phase=="block","Atmos checks Newgate by name, not all Whitebeard leaders");
    }

    static void ThatchPayment()
    {
        foreach(bool select in new[]{true,false}){
            var t=new Table(CrewLeader);
            var target=t.Spawn(t.Them,Small);
            t.Spawn(t.Us,Small);
            t.Play(Thatch);
            Check(t.Moves.Length==2 && t.Moves.Single(a=>a.Target>=0).Target==target.Uid,"enemy characters only");
            Pick(t,select?target:null);
            Check(t.Moves is [{Kind:"takeLife",Target:1}],"taking top Life is compulsory even with no target");
            t.Do("takeLife");
            Check(target.TurnPower==(select?-2000:0) && t.Us.Hand is [Life] && t.Us.Life is [Small],
                "trait gate and exact Life card");
            MainPhase(t);
        }
        var wrong=new Table();
        var enemy=wrong.Spawn(wrong.Them,Small);
        wrong.Play(Thatch);
        Check(enemy.TurnPower==0 && wrong.Us.Life.Count==2,"wrong leader skips both instructions");
        MainPhase(wrong);

        var empty=new Table(Newgate);
        empty.Us.Life.Clear();enemy=empty.Spawn(empty.Them,Small);
        empty.Play(Thatch);Pick(empty,enemy);empty.Do("unmet");
        Check(enemy.TurnPower==-2000 && empty.Us.Hand.Count==0,"zero Life still permits the reduction");
        MainPhase(empty);
    }

    static void KingdewBoost()
    {
        foreach(bool take in new[]{true,false}){
            var t=new Table();
            var victim=t.Spawn(t.Them,Kingdew);
            t.Spawn(t.Them,Small);
            t.Play(Pistol);Pick(t,victim);
            Check(t.Them.Trash is [Kingdew] && t.S.Actor==1 && t.Moves.Length==2 &&
                t.Moves.Single(a=>a.Target>=0).Target==t.Them.Leader.Uid,"effect KO offers only the owner's leader");
            Pick(t,take?t.Them.Leader:null);MainPhase(t);
            Check(t.Them.Leader.TurnPower==(take?2000:0),"Kingdew optional +2000");
            t.Do("end");
            Check(t.Them.Leader.TurnPower==0,"Kingdew boost expires at turn end");
        }
        var battle=new Table();
        var blocker=battle.Spawn(battle.Them,Kingdew);
        Attack(battle,battle.Us.Leader,battle.Them.Leader);
        battle.Do("block",a=>a.Source==blocker.Uid);battle.Do("resolve");
        Check(battle.Them.Trash is [Kingdew] && battle.Them.Leader.TurnPower==0,"battle KO grants no boost");
        MainPhase(battle);

        var own=new Table();
        var unit=own.Spawn(own.Us,Kingdew);unit.TurnPower=-2000;
        own.Them.Hand=["ST10-015"];
        Attack(own,own.Us.Leader,own.Them.Leader);
        own.Do("pass");own.Do("counterEvent");Pick(own);Pick(own,unit);
        Check(own.Us.Trash is [Kingdew] && own.Us.Leader.TurnPower==0 && own.S.Phase=="counter",
            "opposing effect on Kingdew's own turn cannot grant power");
    }

    static void AceRush()
    {
        foreach(string leader in new[]{Newgate,CrewLeader,Luffy}){
            var t=new Table(leader);
            t.Play(Ace);
            var ace=t.Us.Board.Single();
            Check(t.Moves.Any(a=>a.Kind=="attack" && a.Source==ace.Uid)==(leader!=Luffy),
                "only Whitebeard leaders enable Rush");
        }
    }

    static void AceReplacement()
    {
        // The opponent in this fixture has a Kid Pirates leader. Saving Ace
        // is independent of his Rush condition.
        foreach(string first in new[]{Pistol,Sables}){
            var t=new Table();
            var ace=t.Spawn(t.Them,Ace);
            t.Play(first);Pick(t,ace);
            Check(t.S.Actor==1 && t.Moves.Any(a=>a.Kind=="savePower" && a.Source==ace.Uid) &&
                t.Moves.Any(a=>a.Kind=="decline"),"Ace can replace opposing KO or bounce");
            t.Do("savePower");
            Check(t.Them.Board.Single()==ace && ace.TurnPower==-2000 &&
                t.Them.Trash.Count==0 && t.Them.Hand.Count==0,"-2000 and stay on the field");
            MainPhase(t);
            t.Play(Pistol);Pick(t,ace);
            Check(t.Them.Trash is [Ace] && t.Them.Board.Count==0,"same Ace cannot save twice in one turn");
            MainPhase(t);
        }

        var reset=new Table();
        var saved=reset.Spawn(reset.Them,Ace);
        reset.Play(Pistol);Pick(reset,saved);reset.Do("savePower");
        reset.Do("end");
        Check(saved.TurnPower==0,"power penalty ends with turn");
        reset.Do("end");reset.Play(Pistol);Pick(reset,saved);
        Check(reset.Moves.Any(a=>a.Kind=="savePower"),"replacement refreshes on next turn");
        reset.Do("decline");
        Check(reset.Them.Trash is [Ace],"declining accepts original KO");MainPhase(reset);

        var self=new Table();
        var own=self.Spawn(self.Us,Ace);
        self.Play(Sables);Pick(self,own);
        Check(self.Us.Hand is [Ace] && self.Us.Board.Count==0,"own bounce cannot be replaced");
        MainPhase(self);

        var bottom=new Table();
        var leaving=bottom.Spawn(bottom.Them,Ace);
        bottom.Us.Hand=[Atmos,Thatch];
        bottom.Play("ST22-017");bottom.Do("reveal");bottom.Do("effect");Pick(bottom,leaving);
        bottom.Do("savePower");
        Check(bottom.Them.Board.Single()==leaving && leaving.TurnPower==-2000 && !bottom.Them.Draw.Contains(Ace),
            "sending to deck bottom can also be replaced");
        MainPhase(bottom);

        var counter=new Table();
        var ally=counter.Spawn(counter.Us,Ace);ally.TurnCost=-2;
        counter.Them.Hand=["ST03-016"];
        Attack(counter,counter.Us.Leader,counter.Them.Leader);
        counter.Do("pass");counter.Do("counterEvent");Pick(counter,ally);
        counter.Do("savePower");
        Check(counter.Us.Board.Single()==ally && ally.TurnPower==-2000 &&
            counter.S.Phase=="counter" && counter.S.Actor==1,"opposing effect can also happen on Ace's own turn");

        var combat=new Table();
        var rested=combat.Spawn(combat.Them,Ace,true);
        combat.Do("attach",a=>a.Target==combat.Us.Leader.Uid);
        Attack(combat,combat.Us.Leader,rested);combat.Do("pass");combat.Do("resolve");
        Check(combat.Them.Trash is [Ace] && combat.Them.Board.Count==0,"battle KO cannot be replaced");
        MainPhase(combat);

        var silenced=new Table();
        var blank=silenced.Spawn(silenced.Them,Ace);blank.Silenced=true;
        silenced.Play(Pistol);Pick(silenced,blank);
        Check(silenced.Them.Trash is [Ace],"silenced Ace cannot save");
        MainPhase(silenced);
    }

    static void EffectSourceAndType()
    {
        var own=new Table();
        var source=own.Spawn(own.Us,"ST27-005");
        var target=own.Spawn(own.Us,Ace);target.TurnCost=-2;
        own.Do("activate",a=>a.Source==source.Uid);own.Do("restSelf");Pick(own,target);
        Check(own.Us.Trash is [Ace] && own.Us.Board.Single()==source,"own KO cannot be replaced by Ace");
        MainPhase(own);

        foreach(string id in new[]{Ace,Kingdew}){
            var t=new Table();
            var victim=t.Spawn(t.Them,id);victim.TurnCost=-5;
            t.Play("ST19-003");t.Do("activate",a=>a.Source==t.Us.Board.Single().Uid);Pick(t,victim);
            if(id==Ace){
                t.Do("savePower");
                Check(t.Them.Board.Single()==victim && victim.TurnPower==-2000,
                    "Ace can replace being trashed even without a KO");
            }else Check(t.Them.Trash is [Kingdew] && t.Them.Leader.TurnPower==0,
                "directly trashing Kingdew is not an effect KO");
            MainPhase(t);
        }
    }

    static void AceToLife()
    {
        foreach(bool save in new[]{true,false})foreach(bool bottom in new[]{true,false}){
            var t=new Table();
            var ace=t.Spawn(t.Us,Ace);
            ace.TurnCost=-2;
            t.Them.Hand=["ST09-015"];
            Attack(t,ace,t.Them.Leader);
            t.Do("pass");t.Do("counterEvent");Pick(t,t.Them.Leader);
            t.Do(bottom?"addBottom":"addTop",a=>a.Target==ace.Uid);
            Check(t.S.Actor==0 && t.Us.Board.Single()==ace && t.Us.Life is [Small,Life] &&
                t.Moves.Any(a=>a.Kind=="savePower"),"replacement offered before moving attacker to Life");
            t.Do(save?"savePower":"decline");
            if(save){
                Check(t.Us.Board.Single()==ace && ace.TurnPower==-2000 && t.Us.Life is [Small,Life] &&
                    t.S.Phase=="counter" && t.S.Actor==1 && t.S.Fight?.Boost==4000,
                    "protected attacker stays in battle and the counter boost remains");
                t.Do("resolve");
            }else{
                int slot=bottom?0:2;
                Check(t.Us.Board.Count==0 && t.Us.Trash.Count==0 && t.Us.Life.Count==3 &&
                    t.Us.Life[slot]==Ace && t.Us.FaceUp?.Contains(slot)==true,
                    "declining moves Ace face up to the chosen Life edge and ends combat");
            }
            MainPhase(t);
        }
    }
}
