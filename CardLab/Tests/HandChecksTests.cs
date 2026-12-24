using System.Text.Json;

namespace CardLab;

internal static class HandChecksTests
{
    const string Croc="ST03-001", Luffy="ST29-001", Filler="ST04-012", Hidden="OP18-089";
    static void Check(bool ok,string message)
    {
        if(!ok)throw new InvalidOperationException("HandChecks: "+message);
    }

    sealed class Position
    {
        public readonly State S=new(){Turn=11,Phase="main"};
        public Side Us=>S.Sides[0];
        public Side Them=>S.Sides[1];
        readonly Referee game;
        public Choice[] Moves=>game.Legal();

        public Position(int opponentCards,int owner=0,string leader=Croc)
        {
            S.Owner=S.Actor=owner;
            Us.Leader=new(1,leader,0);Them.Leader=new(2,"ST04-001",0);
            for(int seat=0;seat<2;seat++){
                var side=S.Sides[seat];
                side.Draw=Enumerable.Repeat(Filler,10).ToList();
                side.Life=[Filler];
                side.Bind(new(seat));
            }
            Them.Hand=Enumerable.Repeat(Filler,opponentCards).ToList();
            if(opponentCards>0)Them.Hand[0]=Hidden;
            game=new(CardLibrary.Current.Value.Ready,S);
        }
        public Piece Spawn(string id)
        {
            var unit=new Piece(S.Next++,id,1){Pool=Us.Don};
            Us.Board.Add(unit);
            return unit;
        }
        public void Step(string kind,Func<Choice,bool>? match=null)
        {
            var moves=Moves;
            var selected=moves.Where(a=>a.Kind==kind && (match==null || match(a))).ToArray();
            Check(selected.Length==1,$"{S.Phase} expected {kind}, got {string.Join(",",moves.Select(a=>a.Key))}");
            game.Apply(Referee.Specify(selected.Single(),null));
            Us.Don!.Audit(0,Us);Them.Don!.Audit(1,Them);
        }
        public void Play(string id)
        {
            var supply=Us.Don!;
            int cost=CardLibrary.Current.Value.Ready[id].Cost;
            supply.Move(S,0,"deck","active",supply.Ids("deck").Take(cost).ToArray());
            Us.Hand.Insert(0,id);
            Step("play",a=>a.Hand==0);
        }
        public void Attack(string id)
        {
            var unit=Spawn(id);
            Step("attack",a=>a.Source==unit.Uid && a.Target==Them.Leader.Uid);
        }
        public void Hit(Piece target)
        {
            if(target!=Us.Leader)target.Rested=true;
            Them.Leader.TurnPower=6000;
            Step("attack",a=>a.Source==Them.Leader.Uid && a.Target==target.Uid);
            Step("pass");Step("resolve");
        }
        public void Batch(int amount)
        {
            var before=Them.Hand.ToArray();
            int count=Math.Min(before.Length,amount);
            Step("effect");
            Check(S.Actor==1,"the opponent chooses their own cards");
            if(count==0)Step("empty");
            for(int i=0;i<count;i++){
                Check(Them.Hand.SequenceEqual(before) && Them.Trash.Count==0,"discarded before completing the batch");
                Check(!Moves.Any(a=>a.Hand<i),"duplicate hand slot");
                if(i>0){
                    foreach(int viewer in new[]{0,-1}){
                        var view=JsonSerializer.Serialize(game.Project(viewer,0,false,Moves),Wire.Json);
                        Check(!view.Contains(Hidden,StringComparison.Ordinal),"partial discard leaked to another viewer");
                    }
                }
                Step("discard",a=>a.Hand==i);
            }
            Check(Them.Hand.SequenceEqual(before.Skip(count)) && Them.Trash.Count==count &&
                (count==0 || Them.Trash.Contains(Hidden)) && S.OtherDecision==null,"incorrect grouped discard");
        }
    }

    public static void Run()
    {
        Check(HandChecks.Ids.All(CardLibrary.Current.Value.Ready.ContainsKey),"missing reviewed card");
        foreach(bool enough in new[]{true,false}){
            var t=new Position(enough?9:8);
            t.Play("EB05-028");
            if(enough)t.Batch(4);
            Check(t.S.Phase=="main" && t.Them.Hand.Count==(enough?5:8),"Hancock checks only once");

            t=new(enough?6:5);
            t.Us.Hand=[Filler];t.Attack("ST33-002");t.Step("discardCost");
            if(enough)t.Batch(1);else t.Step("unmet");
            Check(t.S.Phase=="block" && t.Us.Trash.Count==1,"Sakazuki pays before checking");

            t=new(enough?7:6);
            t.Attack("ST35-003");t.Step("effect");
            if(enough)t.Batch(1);else t.Step("unmet");
            Check(t.S.Phase=="block" && t.Us.Draw.Count==8 && t.Us.Trash.Count==2,"Karasu payment");

            t=new(enough?5:4);
            t.Spawn("ST37-013");t.Us.Hand=[Filler];
            t.Step("activate");t.Step("discardCost");t.Step("attachRested");
            if(enough)t.Batch(1);else t.Step("unmet");
            Check(t.S.Phase=="main" && !t.Moves.Any(a=>a.Kind=="activate"),"Vivi once per turn");

            t=new(enough?6:5,1,Luffy);
            t.Us.Life=["OP09-111"];t.Hit(t.Us.Leader);t.Step("trigger");
            if(enough)t.Batch(2);else t.Step("unmet");
            Check(t.S.Phase=="main" && t.Us.Trash.Contains("OP09-111"),"Brook life trigger");

            t=new(enough?9:8);
            t.Us.Hand=[Filler];t.Attack("EB05-053");
            if(enough)t.Step("handLife",a=>a.Hand==0);
            Check(t.S.Phase=="block" && t.Us.Life.Count==(enough?2:1),"Praline life");

            t=new(enough?5:4);
            t.Us.Hand=[Filler];t.Play("OP12-087");t.Step("discardCost");
            if(enough)t.Batch(2);else t.Step("unmet");
            Check(t.S.Phase=="main" && t.Us.Hand.Count==0,"Robin discard is independent of leader");
        }

        foreach(int hand in new[]{0,1,2}){
            var t=new Position(hand,1);
            t.Hit(t.Spawn("P-121"));t.Batch(2);
            Check(t.S.Phase=="main" && t.Them.Hand.Count==0,"discard as many as possible");
        }
        var low=new Position(7);
        low.Us.Draw=[Filler];low.Attack("ST35-003");
        Check(!low.Moves.Any(a=>a.Kind=="effect"),"cannot pay a two-card cost with one card");
        low.Step("decline");
        Check(low.S.Phase=="block" && low.Us.Draw.Count==1,"declining payment");
    }
}
