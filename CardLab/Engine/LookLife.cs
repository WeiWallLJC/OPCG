namespace CardLab;

internal sealed partial class Referee
{
    // Keep the card in its owner's Life area. Choices and their public history
    // contain only the seat and placement, even while the viewer knows the id.
    void OfferLifeLook(List<Choice> moves,Pending? q=null,int index=0)
    {
        if(s.LifeLook is {} look){
            moves.Add(new($"placeLife:{look.Seat}:1","placeLife","放回生命区最上方",Target:look.Seat,Amount:1));
            moves.Add(new($"placeLife:{look.Seat}:0","placeLife","放到生命区最下方",Target:look.Seat,Amount:0));
            return;
        }
        ArgumentNullException.ThrowIfNull(q);
        void Add(int seat,string label)=>moves.Add(new($"inspectLife:{q.Uid}:{index}:{seat}",
            "inspectLife",label,q.Uid,Target:seat));
        // Choosing zero still resolves the following instruction.
        Add(-1,"不查看生命牌");
        if(s.Sides[q.Owner].Life.Count>0)Add(q.Owner,"查看己方最上方的生命牌");
        if(s.Sides[1-q.Owner].Life.Count>0)Add(1-q.Owner,"查看对方最上方的生命牌");
    }

    void InspectLife(Choice a)
    {
        if(a.Target<0)return;
        s.LifeLook=new(s.Actor,a.Target);
        string id=s.Sides[a.Target].Life[^1];
        s.Emit("privateLife",s.Actor,"查看生命牌 "+id,id,a.Source,a.Target,audience:s.Actor);
    }

    void FinishLifeLook(Choice a)
    {
        var look=s.LifeLook!;
        var p=s.Sides[look.Seat];
        int top=p.Life.Count-1;
        if(!PublicLife(p,top)){
            static int[] Remember(int[]? known,int i)=>known?.Contains(i)==true?known:[..known??[],i];
            if(look.Viewer==look.Seat)p.KnownToSelf=Remember(p.KnownToSelf,top);
            else p.KnownToRival=Remember(p.KnownToRival,top);
        }
        // Life indices start at the bottom. The inspected card retains its
        // orientation (comprehensive rules 3-10-3) and all prior knowledge.
        if(a.Amount==0 && top>0){
            int[]? Rotate(int[]? positions)=>positions?.Select(i=>i==top?0:i+1).Order().ToArray();
            p.Life.Insert(0,Pop(p.Life));
            p.FaceUp=Rotate(p.FaceUp);
            p.KnownLife=Rotate(p.KnownLife);
            p.KnownToSelf=Rotate(p.KnownToSelf);
            p.KnownToRival=Rotate(p.KnownToRival);
        }
        s.LifeLook=null;
        Continue(s.Resume);
    }
}
