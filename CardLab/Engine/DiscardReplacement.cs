namespace CardLab;

public sealed record DiscardReplacement(int Count=1,bool Once=false,bool OnlyKO=false,Filter? Allies=null,Filter? Payment=null,bool IncludeOwnEffect=false,bool AllCauses=false,bool RestSource=false,bool Unconditional=false,bool AnyKO=false,bool RivalTurnOnly=false);

internal sealed partial class Referee
{
    // A null filter protects only this instance. A team filter applies to all
    // matching victims of the same removal, including the source if eligible.
    int[] SavedGroup(Removal loss,Piece source,DiscardReplacement rule)=>
        loss.Targets.Where(id=>rule.Allies==null?id==source.Uid:OnBoard(Unit(id),loss.Seat,rule.Allies)).ToArray();

    void OfferDiscardSaves(List<Choice> moves,Removal loss,Piece source)
    {
        if(source.Silenced || pool[source.Id].Modifiers?.SaveByDiscard is not {} rule ||
            rule.RivalTurnOnly && loss.Seat==s.Owner || !rule.Unconditional && ActiveText(source)==null || rule.RestSource && !CanRest(source) || rule.Once && source.SavedOnce || rule.OnlyKO && !IsKO(loss))return;
        var hand=s.Sides[loss.Seat].Hand;
        if(hand.Count<rule.Count)return;
        var group=SavedGroup(loss,source,rule);
        if(group.Length==0)return;
        string names=string.Join("、",group.Select(Name));
        void Add(int[] slots){
            string cards=string.Join("、",slots.Select(h=>$"手牌 {h+1} {hand[h]}"));
            moves.Add(new($"saveDiscard:{source.Uid}:"+string.Join(",",slots),"saveDiscard",
                (rule.RestSource?"横置本卡并":"")+$"弃置 {cards}，保护 {names}",source.Uid,Targets:slots));
        }
        for(int i=0;i<hand.Count;i++){
            if(!Effects.Matches(pool[hand[i]],null,rule.Payment,pool[hand[i]].Power))continue;
            if(rule.Count==1)Add([i]);
            else for(int j=i+1;j<hand.Count;j++)if(Effects.Matches(pool[hand[j]],null,rule.Payment,pool[hand[j]].Power))Add([i,j]);
        }
    }
    void SaveByDiscard(Choice a,Removal loss)
    {
        var source=Unit(a.Source);
        var rule=pool[source.Id].Modifiers!.SaveByDiscard!;
        var group=SavedGroup(loss,source,rule);
        if(rule.Once){source.SavedOnce=true;if(pool[source.Id].Abilities?.Any(a=>a.Plan?.Once==true)!=true)source.Reacted=true;}
        if(rule.RestSource)RestUnit(loss.Seat,source);
        foreach(int h in a.Targets!.OrderDescending()){
            string id=DiscardForEffect(loss.Seat,h,source.Id);
            s.Emit("discard",loss.Seat,"弃置 "+id,id,source.Uid);
        }
        s.Emit("protect",loss.Seat,"保护 "+string.Join("、",group.Select(Name)),source.Id,source.Uid);
        ContinueLoss(loss with {Targets=loss.Targets.Except(group).ToArray()});
    }
}
