namespace CardLab;

// UIDs are permanent within the match. Position is the order in one zone on one host.
// Two different cards may pay for the same logical key. Only the receipt records the choice.
public sealed record DonRequest(string Zone,int Count,int[] Eligible,string Destination);
internal sealed record DonCard(int Uid,int Seat,string Zone,int Target,int Position,bool? Frozen=null);
internal sealed class DonPool
{
    public DonCard[] Cards {get;}
    public DonPool(int seat,int size=10)=>Cards=Enumerable.Range(1,size).Select(n=>new DonCard(seat*10+n,seat,"deck",-1,n-1)).ToArray();
    DonPool(DonCard[] cards)=>Cards=cards;
    public DonPool Copy()=>new((DonCard[])Cards.Clone());
    public int Count(string zone)=>Cards.Count(c=>c.Zone==zone);
    public int On(int target)=>Cards.Count(c=>c.Zone=="attached" && c.Target==target);
    public void Freeze(int uid){
        int slot=Array.FindIndex(Cards,c=>c.Uid==uid && c.Zone=="rested");
        if(slot<0)throw new RuleException("don","只能冻结横置区的咚");
        Cards[slot]=Cards[slot] with {Frozen=true};
    }
    public void Refresh(State state,int seat){
        var frozen=Cards.Where(c=>c.Frozen==true).Select(c=>c.Uid).ToArray();
        Move(state,seat,"rested","active",Ids("rested").Except(frozen).ToArray());
        for(int i=0;i<Cards.Length;i++)if(Cards[i].Frozen==true){
            Cards[i]=Cards[i] with {Frozen=null};
            state.Events.Add(new("frozenDon",seat,$"咚 #{Cards[i].Uid} 跳过刷新重置",Turn:state.Turn,DonIds:[Cards[i].Uid]));
        }
    }
    public int[] Ids(string zone,int target=-1)=>Cards.Where(c=>c.Zone==zone && c.Target==target)
        .OrderBy(c=>c.Position).Select(c=>c.Uid).ToArray();

    public void Move(State state,int seat,string from,string to,int[] ids,int source=-1,int target=-1)
    {
        if(ids.Length==0)return;
        if(from==to && (from!="attached" || source==target) || (from=="attached")!=(source>=0) || (to=="attached")!=(target>=0) ||
           (target>=0 && !state.Sides[seat].Units().Any(u=>u.Uid==target)) ||
           ids.Distinct().Count()!=ids.Length || !ids.All(id=>Cards.Any(c=>c.Uid==id && c.Seat==seat &&
              c.Zone==from && c.Target==source))) throw new RuleException("don","咚的所在区域、持有者或编号不符");
        if(to=="attached")state.Sides[seat].Units().Single(u=>u.Uid==target).GivenThisTurn+=ids.Length;
        int index=Ids(to,target).Length;
        foreach(var id in ids){
            int slot=Array.FindIndex(Cards,c=>c.Uid==id);
            Cards[slot]=Cards[slot] with {Zone=to,Target=target,Position=index++,Frozen=to is "attached" or "deck"?null:Cards[slot].Frozen};
        }
        int order=0;
        foreach(var c in Cards.Where(c=>c.Zone==from && c.Target==source).OrderBy(c=>c.Position)){
            int slot=Array.IndexOf(Cards,c);
            if(c.Position!=order)Cards[slot]=c with {Position=order};
            order++;
        }
        static string Label(string zone)=>zone switch{
            "active"=>"可用区","rested"=>"横置区","deck"=>"咚卡组","attached"=>"附着区",_=>throw new InvalidOperationException()};
        state.Events.Add(new("donMove",seat,$"咚 #{string.Join("、#",ids)} · {Label(from)} → {Label(to)}"+
            (target>=0?$"（单位 #{target}）":""),Source:source,Target:target,Amount:ids.Length,Turn:state.Turn,
            DonIds:ids.ToArray(),From:from,To:to));
    }

    public void Audit(int seat,Side p)
    {
        if(!Cards.Select(c=>c.Uid).SequenceEqual(Enumerable.Range(1+10*seat,Cards.Length)) ||
           Cards.Any(c=>c.Seat!=seat || c.Zone is not ("deck" or "active" or "rested" or "attached") ||
                 (c.Zone=="attached"?!p.Units().Any(u=>u.Uid==c.Target):c.Target!=-1)) ||
           p.Units().Any(u=>u.Pool!=this) || p.Total+Count("deck")!=Cards.Length ||
           Cards.GroupBy(c=>(c.Zone,c.Target)).Any(g=>!g.Select(c=>c.Position).Order().SequenceEqual(Enumerable.Range(0,g.Count()))))
            throw new InvalidOperationException($"DON ownership invariant failed for seat {seat}");
    }
}

internal sealed partial class Referee
{
    void Annotate(List<Choice> list)
    {
        if(Mine.Don is not {} don)return;
        int[]? active=null,rested=null;
        for(int i=0;i<list.Count;i++){
            var a=list[i];
            DonRequest? payment=null;
            if(a.Cost>0 || a.Kind=="attach"){
                bool attach=a.Kind=="attach";
                payment=new("active",attach?Math.Max(1,a.Amount):a.Cost,active??=don.Ids("active"),attach?"attached":"rested");
            }else if(a.Kind=="attachRested" && a.Target>=0)
                payment=new("rested",a.Amount,rested??=don.Ids("rested"),"attached");
            else if(a.Kind=="select" && a.Targets==null && a.Amount>0)
                payment=new("rested",a.Amount,rested??=don.Ids("rested"),"active");
            else if(a.Kind=="revealAttach")payment=new("active",1,active??=don.Ids("active"),"attached");
            else if(a.Kind=="returnActive")payment=new("active",a.Amount,active??=don.Ids("active"),"deck");
            else if(a.Kind is "returnDon" or "saveReturnDon")
                payment=new("field",a.Amount,don.Cards.Where(c=>c.Zone!="deck").Select(c=>c.Uid).ToArray(),"deck");
            else if(a.Kind=="transferDon" && a.Amount>0)
                payment=new("attached",a.Amount,don.Cards.Where(c=>c.Zone=="attached" && c.Target!=a.Target).Select(c=>c.Uid).ToArray(),"attached");
            else if(a.Kind=="detachDon")
                payment=new("attached",a.Amount,don.Cards.Where(c=>c.Zone=="attached").Select(c=>c.Uid).ToArray(),"rested");
            if(payment!=null)list[i]=a with {Don=payment};
        }
    }
    internal static Choice Specify(Choice a,int[]? requested)
    {
        if(a.Don==null){
            if(requested is {Length:>0})throw new RuleException("don","此操作不需要选择咚");
            return a;
        }
        var req=a.Don;
        int[] ids=requested?.ToArray()??req.Eligible.Take(req.Count).ToArray();
        if(ids.Length!=req.Count || ids.Distinct().Count()!=ids.Length || ids.Any(i=>!req.Eligible.Contains(i)))
            throw new RuleException("don","所选咚的数量、编号或状态不合法");
        return a with {DonIds=ids};
    }
}
