namespace CardLab;

internal sealed partial class Referee
{
    // A delayed departure is tied to this exact instance. Settle only after
    // damage, triggers and battle KO responses, including a cancelled attack.
    bool ResolveBattleDeparture(){
        var board=s.Sides[s.Owner].Board;
        for(int i=0;i<board.Count;i++){
            var u=board[i];
            if(!u.BottomAfterBattle)continue;
            Remove(s.Owner,u.Uid,false,bottom:true);
            return true;
        }
        return false;
    }

    void ClearBattleBonuses(){
        foreach(var side in s.Sides)foreach(var unit in side.Units()){
            unit.CombatPower=0;unit.CombatBase=null;
            unit.BattleBlocker=false;
            unit.CombatDouble=false;
        }
    }

    IEnumerable<Piece> TrashWithSource(int seat,int source,Filter filter)=>
        s.Sides[seat].Board.Where(u=>u.Uid!=source && OnBoard(u,seat,filter));

    void ReturnDonCards(int seat,int causedBy,int[] ids,bool detach=false){
        var supply=s.Sides[seat].Don!;
        foreach(var group in ids.Select(id=>supply.Cards.Single(c=>c.Uid==id)).GroupBy(t=>(t.Zone,t.Target)))
            supply.Move(s,seat,group.Key.Zone,detach?"rested":"deck",group.Select(t=>t.Uid).ToArray(),source:group.Key.Target);
        if(!detach)NotifyDonReturned(seat,causedBy,ids.Length);
    }
}
