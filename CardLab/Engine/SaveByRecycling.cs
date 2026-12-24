namespace CardLab;

internal sealed partial class Referee
{
    // Pay all three cards only after selecting the complete, private bottom order.
    void OfferSaveTrash(List<Choice> moves,Removal loss){
        var p=s.Sides[loss.Seat];
        foreach(var source in p.Units()){
            if(loss.SavingSource!=null && source.Uid!=loss.SavingSource || source!=p.Leader && !IsKO(loss) && pool[source.Id].Modifiers?.RepeatRecycleGroup!=true)continue;
            if(pool[source.Id].Modifiers?.SaveByRecycling!=null)OfferSaveTrashFrom(moves,loss,p,source);
        }
    }
    void OfferSaveTrashFrom(List<Choice> moves,Removal loss,Side p,Piece leader){
        bool self=pool[leader.Id].Modifiers?.SelfRecycleOnly==true;
        bool repeat=pool[leader.Id].Modifiers?.RepeatRecycleGroup==true;
        if((self?s.Owner==loss.Seat:loss.OwnEffect==true || loss.Battle==true) || !repeat && leader.Reacted || p.Trash.Count<3 ||
            (repeat?IndependentText(leader):ActiveText(leader))?.SaveByRecycling is not {} group)return;
        int[] covered=loss.Targets.Where(uid=>(!self || uid==leader.Uid) && OnBoard(Unit(uid),loss.Seat,group)).ToArray();
        if(covered.Length==0)return;
        int[] chosen=loss.SaveTrash??[];
        for(int i=0;i<p.Trash.Count;i++){
            if(chosen.Contains(i))continue;
            // One payment replaces the entire simultaneous set (OP17-095 FAQ).
            moves.Add(new($"saveTrash:{leader.Uid}:{i}","saveTrash",
                $"保护 {string.Join("、",covered.Select(Name))}，第 {chosen.Length+1}/3 张放回牌底 · {p.Trash[i]}",
                leader.Uid,Amount:i+1,Targets:covered));
        }
    }
    void SaveWithTrash(Choice a,Removal loss){
        int[] chosen=[..loss.SaveTrash??[],a.Amount-1];
        if(chosen.Length<3){s.Loss=loss with {SaveTrash=chosen,SavingSource=a.Source};return;}
        var p=s.Sides[loss.Seat];
        var source=Unit(a.Source);
        PayTrashCost(loss.Seat,chosen);if(pool[source.Id].Modifiers?.RepeatRecycleGroup!=true)source.Reacted=true;
        s.Emit("protection",loss.Seat,"将 3 张废弃区卡牌放到牌底，代替己方人物离场",source.Id,source.Uid);
        ContinueLoss(loss with {Targets=loss.Targets.Except(a.Targets!).ToArray(),SaveTrash=null,SavingSource=null});
    }
}
