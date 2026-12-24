using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class SeventhGreenTests
{
    static void Check(bool ok,string label){
        if(!ok)throw new InvalidOperationException("OP07 "+label);
    }
    static void Pick(Table t,Piece u)=>t.Do("select",m=>m.Target==u.Uid);
    public static void Run(){
        foreach(var id in SeventhGreen.Ids){
            var card=CardLibrary.Current.Value.Ready[id];Effects.CheckCard(card);
            foreach(var a in card.Abilities??[])Effects.Validate(card,a);
        }
        foreach(int count in new[]{2,3}){
            var battle=new Table();
            for(int i=0;i<count;i++)battle.Spawn(battle.Them,"OP07-006");
            battle.Them.Hand=["OP07-035"];battle.Do("attack",m=>m.Source==1);
            battle.Do("pass");battle.Do("counterEvent");Pick(battle,battle.Them.Leader);
            Check(battle.S.Fight?.Boost==(count==3?3000:2000),"Karmic Punishment three-character threshold");
        }
        var red=new Table();
        red.Play("OP07-006");red.Do("leaderCost");red.Do("effect");red.Do("discard");
        Check(red.Us.Leader.TurnPower==-5000 && red.Us.Trash.Count==1,"Sterry leader power payment");
        var dragon=red.Spawn(red.Us,"OP07-015");var enemy=red.Spawn(red.Them,"OP07-006");
        red.Play("OP07-016");Pick(red,dragon);Pick(red,enemy);
        Check(dragon.TurnPower==2000 && enemy.TurnPower==-1000,"Galaxy Wink applies both modifiers");
        var t=new Table("OP07-038");var unit=t.Spawn(t.Them,"OP07-031");
        t.Play("OP04-056");Pick(t,unit);t.Do("decline");
        Check(!t.Us.Leader.Reacted,"Hancock can decline");
        var friend=t.Spawn(t.Us,"OP07-006");t.Play("OP03-057");Pick(t,friend);t.Do("effect");
        Check(t.Us.Leader.Reacted && t.Us.Hand.Count==1,"Hancock also sees friendly removal");

        t=new();var barto=t.Spawn(t.Us,"OP07-031");var helper=t.Spawn(t.Us,"OP07-006");
        t.Play("OP07-036");Pick(t,barto);t.Do("restCost",a=>a.Target==barto.Uid);t.Do("select");t.Do("effect");t.Do("discard");
        Check(barto.Rested && barto.Reacted && !helper.Rested && t.Us.Trash.Count==2,"Bartolomeo triggers on a cost");
        t=new();barto=t.Spawn(t.Us,"OP07-031");var foe=t.Spawn(t.Them,"OP07-006");
        t.Play("OP04-024");Pick(t,foe);t.Do("effect");t.Do("discard");
        Check(barto.Reacted && foe.Rested,"Bartolomeo also sees enemy characters rested by our effects");
        t=new();barto=t.Spawn(t.Us,"OP07-031");
        t.Do("attack",a=>a.Source==barto.Uid);
        Check(t.S.Phase=="block" && !barto.Reacted,"ordinary attacks are not effects");

        t=new();var hawkins=t.Spawn(t.Them,"OP07-029");helper=t.Spawn(t.Us,"OP07-031");
        t.Play("OP04-056");Pick(t,hawkins);t.Do("saveRestEnemy");
        Check(hawkins.Reacted && helper.Rested && !helper.Reacted && t.Them.Board.Contains(hawkins),
            "Hawkins independent of blocker leader condition and no enemy Bartolomeo trigger");

        t=new();t.Them.Leader=new(2,"OP07-019",0){Pool=t.Them.Don};var ally=t.Spawn(t.Us,"OP07-006");
        t.Do("attack",a=>a.Source==1);t.Do("pay");Pick(t,ally);
        Check(ally.Rested && t.Them.Leader.Reacted && t.Them.Active==9,"Bonney pays and rests before blocking");

        t=new();t.Play("OP07-015");t.Do("attachRested",a=>a.Target==1 && a.Amount==2);
        Check(t.Us.Leader.Attached==2 && t.Moves.Any(a=>a.Kind=="attack" && a.Source==t.Us.Board.Single().Uid),"Dragon rush and two DON");
    }
}
