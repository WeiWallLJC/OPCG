namespace CardLab;

public sealed record PartnerAura(string Name,int EnemyBase,bool Unblockable=false,bool DoubleAttack=false,bool CharactersOnly=false);

internal sealed partial class Referee
{
    PartnerAura? Partner(Piece u,Side side)
    {
        foreach(var source in side.Board){
            if(source.Silenced || pool[source.Id].Modifiers?.Partner is not {} rule)continue;
            if(source==u || (u!=side.Leader || !rule.CharactersOnly) && pool[u.Id].Named(rule.Name))return rule;
        }
        return null;
    }

    void OfferSaveByBottom(List<Choice> moves,Removal loss,Piece source,Filter filter){
        int[] covered=loss.Targets.Where(id=>OnBoard(Unit(id),loss.Seat,filter)).ToArray();
        if(covered.Length==0)return;
        foreach(var payer in s.Sides[loss.Seat].Board)
            moves.Add(new($"saveAllyBottom:{source.Uid}:{payer.Uid}","saveAllyBottom",
                "将 "+Name(payer.Uid)+" 放回牌底，保护 "+string.Join("、",covered.Select(Name)),source.Uid,Target:payer.Uid,Targets:covered));
    }
}
