namespace CardLab;

internal sealed partial class Referee
{
    int DistinctCharacterNames(Side p){
        List<Card> distinct=[];
        foreach(var unit in p.Board){
            var card=pool[unit.Id];
            if(!distinct.Any(card.SameName))distinct.Add(card);
        }
        return distinct.Count;
    }
}
