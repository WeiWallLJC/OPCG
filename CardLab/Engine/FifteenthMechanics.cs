namespace CardLab;

internal sealed partial class Referee
{
    // The controller chooses the DON, but both the token and the receiving
    // card belong to the same side. Eligible UIDs retain the original owner.
    void OfferSharedDon(List<Choice> moves,Pending q,int index,Instruction step){
        bool cost=step.Op==Operation.RivalDonCost;
        bool either=step.Op==Operation.GiveEitherDon;
        bool restedOnly=cost || step.RestedEntry==true;
        moves.Add(new($"skipDon:{q.Uid}:{index}",cost?"decline":"giveDon",cost?"不支付":"不附着",q.Uid));
        for(int seat=0;seat<2;seat++){
            if(!either && seat==q.Owner)continue;
            var p=s.Sides[seat];var supply=p.Don!;
            int[] eligible=supply.Cards.Where(x=>x.Zone=="rested" || !restedOnly && x.Zone=="active").Select(x=>x.Uid).ToArray();
            foreach(var target in either?p.Units():p.Board){
                for(int count=1;count<=Math.Min(step.Count,eligible.Length);count++){
                    string where=seat==q.Owner?"己方":"对方";
                    moves.Add(new($"giveDon:{q.Uid}:{index}:{target.Uid}:{count}","giveDon",
                        $"给{where}{Name(target.Uid)} 附着 {count} 张{(restedOnly?"横置":"费用区")}咚",
                        q.Uid,Target:target.Uid,Amount:count,Don:new(restedOnly?"rested":"cost",count,eligible,"attached")));
                }
            }
        }
    }
    void GiveSharedDon(Choice a){
        if(a.Target<0)return;
        int owner=s.Sides[0].Units().Any(u=>u.Uid==a.Target)?0:1;
        var don=s.Sides[owner].Don!;
        foreach(var group in a.DonIds!.GroupBy(uid=>don.Cards.Single(d=>d.Uid==uid).Zone))
            don.Move(s,owner,group.Key,"attached",group.ToArray(),target:a.Target);
        GivenDon(owner,a.Amount);
    }

    void OfferFreezeAny(List<Choice> moves,Pending q,int index,int count){
        var other=s.Sides[1-q.Owner];
        var targets=other.Field().Where(u=>u.Rested).Select(u=>u.Uid).Concat(other.Don!.Ids("rested").Select(id=>-1-id)).ToArray();
        void Add(params int[] picks){
            string label=picks.Length==0?"不选择":"下次刷新不重置 "+string.Join("、",picks.Select(i=>i>=0?Name(i):"咚 #"+(-i-1)));
            moves.Add(new($"freezeAny:{q.Uid}:{index}:"+string.Join(",",picks),"freezeAny",label,q.Uid,Targets:picks));
        }
        Add();
        for(int i=0;i<targets.Length;i++){
            Add(targets[i]);if(count==2)for(int j=i+1;j<targets.Length;j++)Add(targets[i],targets[j]);
        }
    }

    void OfferRestPairSave(List<Choice> moves,Removal loss,Piece src,int[] covered){
        var p=s.Sides[loss.Seat];
        var candidates=RestOptions(loss.Seat,null).ToArray();
        void Add(int a,int b,int fee,string label)=>moves.Add(new($"savePair:{src.Uid}:{a}:{b}","savePair",
            "横置 "+label+" 代替离场",src.Uid,Target:a,Amount:b,Cost:fee,Targets:covered));
        if(p.Active>=2)Add(-1,-1,2,"2 张咚");
        foreach(var first in candidates){
            if(p.Active>=1)Add(first.Uid,-1,1,Name(first.Uid)+" 和 1 张咚");
            foreach(var second in candidates.Where(u=>u.Uid>first.Uid))Add(first.Uid,second.Uid,0,Name(first.Uid)+" 和 "+Name(second.Uid));
        }
    }
}
