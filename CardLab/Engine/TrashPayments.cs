namespace CardLab;

internal sealed partial class Referee
{
    // A seven-card payment has too many permutations to expand eagerly.
    // Keep positions private and stable while the player chooses the order.
    void OfferTrashPayment(List<Choice> moves,Pending effect,int index,Instruction step){
        var p=Mine;
        var chosen=s.Flow?.Chosen??[];
        var eligible=Enumerable.Range(0,p.Trash.Count).Where(i=>{
            if(step.NotSelf==true && p.Trash.LastIndexOf(effect.Id)==i)return false;
            var card=pool[p.Trash[i]];
            return !chosen.Contains(i) && Effects.Matches(card,null,step.Where,card.Power);
        }).ToArray();
        bool variable=step.Op==Operation.RecycleForPower;
        if(variable){
            moves.Add(new($"returnTrash:{effect.Uid}:{index}","returnTrash",
                $"将已选 {chosen.Length} 张放回牌底，力量 +{chosen.Length/step.Count*step.Value}",effect.Uid,Targets:chosen));
        }else if(eligible.Length+chosen.Length<step.Count)return;
        foreach(int i in eligible)
            moves.Add(new($"orderTrash:{effect.Uid}:{index}:{i+1}","orderTrash",
                $"废弃区第 {i+1} 张 {p.Trash[i]} "+(step.Op==Operation.ReturnToShuffle?"洗回牌库":"放入牌底，抽取顺序")+
                (variable?$" {chosen.Length+1}":$" {chosen.Length+1}/{step.Count}"),effect.Uid,Amount:i+1,Cost:chosen.Length+1==step.Count?step.Pay??0:0));
    }

    void PayTrashCost(int seat,int[] ordered){
        var p=s.Sides[seat];
        var cards=ordered.Select(i=>p.Trash[i]).ToArray();
        foreach(int i in ordered.OrderDescending()){
            string id=Pop(p.Trash,i);
            // Reveal what left the public zone, never the chosen deck order.
            s.Emit("toBottom",seat,id+" 从废弃区放到牌库底",id);
        }
        p.Draw.InsertRange(0,cards.Reverse());
        p.KnownBottom+=cards.Length;
    }
}
