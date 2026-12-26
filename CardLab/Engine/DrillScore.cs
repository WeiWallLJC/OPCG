namespace CardLab;

public sealed partial class Game
{
    // Training targets only. Each root action receives an independent budget
    // and the very same sampled worlds. Never feed these fields to a policy.
    internal object DrillScore(string task,int seed,int samples)
    {
        bool guard=task=="defense";
        int seat=state.Actor;
        if(samples is <1 or >16 || seat is <0 or >1 || state.Winner>=0 ||
           (guard ? state.Phase is not ("block" or "counter") ||
                    state.Fight?.To!=state.Sides[seat].Leader.Uid || seat==state.Owner :
                    task!="lethal" || state.Phase!="main" || seat!=state.Owner))
            throw new RuleException("drill","专项或局面不匹配，采样数须为 1 至 16");
        var plan=Plan(seat,Revision,true,null);
        var roots=choices.Value;
        int n=roots.Length,budget=guard?80:48,depth=Math.Min(24,Limit-Revision);
        if(depth<1)throw new RuleException("limit","无法继续推演");
        var values=new double[n];
        var upper=new double[n];
        var wins=new int[n];
        var unknown=new int[n];
        var random=new Random(seed);
        // This stream does not consume the sampler or minimax ordering RNG.
        // Each sibling starts each continuation on the same random variates.
        var policy=new Random(seed ^ 0x4774B117);
        int repeats=guard?0:2,rolloutTrials=samples*repeats,rolloutLimit=Math.Min(128,Limit-Revision);
        var rolloutWins=new int[n];
        var rolloutCuts=new int[n];
        var streams=new int[repeats];
        // Even one more successful sample must outweigh the full difference
        // in resource use over *all* samples. This is a tie-breaker only.
        double resourceWeight=guard ? 1.0/(samples+2) : 0;
        for(int j=0;j<samples;j++){
            var world=SampleState(plan,(ulong)random.NextInt64());
            var available=new Referee(plan.Catalog,world).Legal();
            if(available.Length!=n)throw new RuleException("drill","采样后动作数量改变");
            int tieSeed=random.Next();
            for(int k=0;k<repeats;k++)streams[k]=policy.Next();
            for(int i=0;i<n;i++){
                if(roots[i].Key!=available[i].Key)throw new RuleException("drill","采样后动作顺序改变");
                var tree=new DrillTree(plan.Catalog,seat,guard,state.Turn,tieSeed,resourceWeight);
                int left=budget;
                var range=tree.Try(world,available[i],depth,0,ref left);
                values[i]+=range.Low;
                upper[i]+=range.High;
                if(range.Low>=.5)wins[i]++;
                else if(range.High>=.5)unknown[i]++;
                foreach(int stream in streams){
                    var result=FinishDrillTurn(world,available[i],plan.Catalog,stream,rolloutLimit);
                    if(result==true)rolloutWins[i]++;
                    if(result==null)rolloutCuts[i]++;
                }
            }
        }
        var success=new double[n];
        for(int i=0;i<n;i++){
            values[i]/=samples;upper[i]/=samples;
            success[i]=wins[i]/(double)samples;
        }
        return new{values,upper,wins,unknown,success,samples,budget,depth,
            rolloutWins,rolloutCuts,rolloutTrials,rolloutLimit};
    }

    // Uniform continuation from the specified first action, stopping at the
    // turn boundary even if the same player receives an extra turn. A budget
    // exhaustion has no outcome, and must not be counted as a failed attack.
    static bool? FinishDrillTurn(State world,Choice action,Dictionary<string,Card> catalog,int seed,int limit)
    {
        var branch=world.Copy();
        var referee=new Referee(catalog,branch);
        var policy=new Random(seed);
        for(int step=0;step<limit;step++){
            if(step>0){
                var moves=referee.Legal();
                action=moves[policy.Next(moves.Length)];
            }
            referee.Apply(action);
            if(branch.Winner>=0)return branch.Winner==world.Actor;
            if(branch.Turn!=world.Turn)return false;
            branch.Events.Clear();
        }
        return null;
    }

    // Interval minimax. Only a proven successful continuation against every
    // response raises the success lower bound. A cutoff stays undecided.
    sealed class DrillTree(Dictionary<string,Card> catalog,int seat,bool guard,int turn,int tieSeed,double resourceWeight)
    {
        internal readonly record struct Bounds(double Low,double High);
        readonly Random order=new(tieSeed);
        internal Bounds Try(State parent,Choice action,int depth,double spent,ref int left)
        {
            --left;
            var next=parent.Copy();
            var r=new Referee(catalog,next);
            r.Apply(action);
            // The resource term is subordinate to the result, and can only
            // decrease as more cards or DON are paid during this battle.
            if(guard && parent.Actor==seat){
                bool counter=action.Kind is "counter" or "counterEvent";
                int lost=parent.Sides[seat].Hand.Count-next.Sides[seat].Hand.Count;
                spent+=Math.Max(counter?1:0,lost)+action.Cost*.2+
                    (counter?Math.Max(action.Amount,0)/4000.0:0);
            }
            double reserve=resourceWeight/(1+spent);
            double ceiling=1-(resourceWeight-reserve);
            Bounds Outcome(bool ok)=>ok?new(ceiling,ceiling):new(reserve,reserve);
            if(next.Winner>=0)return Outcome(next.Winner==seat);
            if(guard){
                if(next.Events.Any(e=>e.Type=="damage" && e.Seat==seat))return Outcome(false);
                if(next.Fight==null && next.DamageAttacker==null)return Outcome(true);
            }else if(next.Turn!=turn)return Outcome(false);
            if(depth<=1 || left<=0)return new(0,ceiling);
            var moves=r.Legal();
            if(moves.Length==0)throw new RuleException("drill","未结束的推演没有合法操作");
            bool maximize=next.Actor==seat;
            double low=maximize?0:ceiling, high=low;
            // Shuffle free choices so the engine's main-phase enumeration
            // order does not determine which plans fit under a small budget.
            bool broad=next.Phase=="main" && moves.Length>1;
            if(broad)order.Shuffle(moves);
            foreach(var move in moves){
                if(left<=0){
                    if(maximize)high=ceiling;else low=0;
                    break;
                }
                int quota=broad?Math.Min(left,Math.Max(6,left/2)):left;
                int remain=quota;
                var child=Try(next,move,depth-1,spent,ref remain);
                left-=quota-remain;
                if(maximize){
                    low=Math.Max(low,child.Low);high=Math.Max(high,child.High);
                    if(low>=ceiling)break;
                }else{
                    low=Math.Min(low,child.Low);high=Math.Min(high,child.High);
                    if(high<=0)break;
                }
            }
            return new(low,high);
        }
    }
}
