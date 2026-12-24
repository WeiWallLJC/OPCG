namespace CardLab;

internal sealed partial class Referee
{
    // Life remains in its physical zone during each private choice. The
    // permutation contains only indices, in next-damage-first order.
    void BeginLifeOrder(int seat,bool toDeck,bool rival=false){
        var p=s.Sides[rival?1-seat:seat];
        if(p.Life.Count==0)return;
        if(rival)p.KnownToRival=Enumerable.Range(0,p.Life.Count).ToArray();
        else p.KnownToSelf=Enumerable.Range(0,p.Life.Count).ToArray();
        s.Emit("lookLife",seat,rival?"查看对方的全部生命牌":"查看自己的全部生命牌");
        s.Emit("privateLife",seat,"从上到下 "+string.Join("、",p.Life.AsEnumerable().Reverse()),audience:seat);
        if(toDeck || p.Life.Count>1)s.LifeSort=new(seat,toDeck,[],rival);
    }
    void OfferLifeOrder(List<Choice> moves,LifeSort sort){
        var p=sort.Rival?s.Sides[1-sort.Seat]:Mine;
        string kind=sort.MoveToDeck?"lifeToTop":"orderLife";
        string prompt=sort.MoveToDeck?"放到牌库顶":$"放到生命区第 {sort.Indices.Length+1} 位";
        for(int i=p.Life.Count-1;i>=0;i--){
            if(sort.Indices.Contains(i))continue;
            int n=p.Life.Count-i;
            moves.Add(new($"{kind}:{sort.Indices.Length}:{n}",kind,$"{prompt} · 第 {n} 张 {p.Life[i]}"+
                (FaceUp(p,i)?"（正面）":""),Amount:n));
        }
    }
    void ResolveLifeOrder(Choice a,LifeSort sort){
        var p=sort.Rival?s.Sides[1-sort.Seat]:Mine;int index=p.Life.Count-a.Amount;
        var chosen=sort.Indices;
        if(sort.MoveToDeck){
            // A face-up card is identifiable as it leaves the Life area.
            bool shown=FaceUp(p,index);
            string id=PopLife(p,index);
            p.Draw.Add(id);p.KnownTop++;p.PublicTop=shown;
            s.Emit("lifeToDeck",sort.Seat,"将 1 张生命放到牌库顶",shown?id:null);
        }else chosen=[..chosen,index];
        if(p.Life.Count-chosen.Length>1){
            s.LifeSort=sort with {MoveToDeck=false,Indices=chosen};
            return;
        }
        if(p.Life.Count>1){
            int remaining=Enumerable.Range(0,p.Life.Count).Single(i=>!chosen.Contains(i));
            int[] order=[remaining,..chosen.Reverse()];
            var up=Enumerable.Range(0,order.Length).Where(i=>FaceUp(p,order[i])).ToArray();
            p.Life=order.Select(i=>p.Life[i]).ToList();
            p.FaceUp=up.Length==0?null:up;
            // A hidden permutation invalidates all previously inferred
            // positions of face-down cards, including those privately peeked.
            p.KnownLife=p.FaceUp?.ToArray();p.KnownToRival=sort.Rival?Enumerable.Range(0,p.Life.Count).ToArray():null;
            p.KnownToSelf=sort.Rival?null:Enumerable.Range(0,p.Life.Count).ToArray();
            s.Emit("orderedLife",sort.Seat,"已重新排列生命牌");
        }
        s.LifeSort=null;
        Continue(s.Resume);
    }
    void OfferFaceLife(List<Choice> moves,Pending q,int step,Instruction ins){
        var p=Mine;
        bool CanAdd(string id)=>Effects.Matches(pool[id],null,ins.Where,pool[id].Power);
        void Add(int h,int n,string label)=>moves.Add(new($"addFaceLife:{q.Uid}:{step}:{h}:{n}","addFaceLife",
            label,q.Uid,Hand:h,Amount:n));
        Add(-1,0,"不再加入生命");
        if(ins.TrashOnly!=true)for(int h=0;h<p.Hand.Count;h++)if(CanAdd(p.Hand[h])){
            Add(h,0,"从手牌正面放入生命区顶部 "+p.Hand[h]);
            if(ins.OwnLifeEdges==true && p.Life.Count>0)Add(h,1,"从手牌正面放入生命区底部 "+p.Hand[h]);
        }
        if(ins.Op==Operation.HandFaceLife)return;
        for(int n=0;n<p.Trash.Count;n++)if(CanAdd(p.Trash[n]))Add(-1,n+1,"从废弃区正面放入生命 "+p.Trash[n]);
    }
}
