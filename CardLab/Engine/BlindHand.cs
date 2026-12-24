namespace CardLab;

internal sealed partial class Referee
{
    // The opponent may reorder their hand before a blind selection. No
    // decision key, observation or event ever contains their actual indices.
    void OfferEnemyHand(List<Choice> moves,Pending q,int index,Instruction ins){
        int count=s.Sides[1-q.Owner].Hand.Count;
        void Add(params int[] backs){
            string label=backs.Length==0?"对方没有手牌":"盲选对方手牌第 "+string.Join("、",backs)+" 张并公开";
            moves.Add(new($"revealEnemy:{q.Uid}:{index}:"+string.Join(",",backs),"revealEnemy",label,q.Uid,
                Amount:backs.Length,Targets:backs));
        }
        if(count==0)Add();
        for(int i=1;i<=count;i++){
            if(ins.Count==1 || count==1)Add(i);
            else for(int j=i+1;j<=count;j++)Add(i,j);
        }
    }
    bool RevealEnemyHand(int seat,Choice choice,Instruction ins){
        var rival=s.Sides[1-seat];
        if(rival.Hand.Count==0)return false;
        var backs=rival.Hand.ToList();
        s.Shuffle(backs);
        var chosen=choice.Targets!.Select(n=>backs[n-1]).ToArray();
        RevealHand(rival,chosen);
        foreach(string id in chosen)s.Emit("show",1-seat,"公开手牌 "+id,id,choice.Source);
        return chosen.Any(id=>Effects.Matches(pool[id],null,ins.Where,pool[id].Power));
    }
}
