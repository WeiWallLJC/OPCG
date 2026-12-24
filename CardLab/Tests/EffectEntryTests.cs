namespace CardLab;

// Exercise resolution independently from the probability that a shuffled deck
// draws and activates a particular card. These are synthetic resolver inputs.
// Trigger eligibility and the expected result belong in the scenario tests.
internal static class EffectEntryTests
{
    public static void Run()
    {
        var lib=CardLibrary.Current.Value.Ready;
        int entries=0,decisions=0,scenarios=0;
        foreach(var card in lib.Values.OrderBy(c=>c.Id,StringComparer.Ordinal))
        foreach(var ability in card.Abilities??[]){
            if(ability.Plan==null)continue;
            entries++;
            for(int variant=0;variant<4;variant++){
                try{
                    decisions+=Exercise(card,ability,variant,lib);scenarios++;
                }catch(Exception ex){
                    throw new InvalidOperationException($"效果检查 {card.Id} {ability.When} 场景 {variant} 失败",ex);
                }
            }
        }
        Console.WriteLine($"PASS {entries} effect plans in {scenarios} synthetic scenarios, {decisions} choices");
    }

    static int Exercise(Card card,Ability ability,int variant,Dictionary<string,Card> lib)
    {
        string[] units=["ST01-003","ST01-006","ST01-008","ST01-009","ST01-004"];
        var p=new StarterTwentyTests.Table(card.Kind==CardKind.Leader?card.Id:"ST01-001");
        var s=p.S;
        var game=new Referee(lib,s);
        var random=new Random(1138+variant);
        bool empty=variant==0;
        for(int seat=0;seat<2;seat++){
            var player=s.Sides[seat];
            player.Draw=Enumerable.Range(0,24).Select(i=>units[i%5]).ToList();
            player.Life=empty?[]:["ST01-003","ST01-004","ST01-005"];
            if(variant==2)player.FaceUp=[0,2];
            if(empty)continue;
            player.Hand=["ST01-014","ST01-017","ST01-003","ST01-005","ST01-008"];
            player.Trash=Enumerable.Range(0,16).Select(i=>units[i%5]).ToList();
            for(int i=0;i<(variant==3?4:2);i++){
                var unit=p.Spawn(player,units[i],i%2==0);
                if(i==0 && variant==2)unit.TurnCost=-5;
            }
            player.Stage=new(s.Next++,"ST01-017",1){Pool=player.Don};
            player.Don!.Move(s,seat,"active","rested",player.Don.Ids("active").Take(3).ToArray());
            if(variant==2)player.Don.Move(s,seat,"active","deck",player.Don.Ids("active").Take(2).ToArray());
        }
        bool ko=ability.When is Timing.KnockedOut or Timing.EffectKO;
        bool trigger=ability.When==Timing.Trigger;
        Piece? src=null;
        if(card.Kind==CardKind.Leader)src=p.Us.Leader;
        else if(ko||trigger||card.Kind==CardKind.Event)p.Us.Trash.Add(card.Id);
        else if(card.Kind==CardKind.Stage)p.Us.Stage=src=new(s.Next++,card.Id,1){Pool=p.Us.Don};
        else src=p.Spawn(p.Us,card.Id,ability.When==Timing.Rested);
        if(src!=null && card.Kind!=CardKind.Stage && variant>0){
            var don=p.Us.Don!;
            don.Move(s,0,"active","attached",don.Ids("active").Take(2).ToArray(),target:src.Uid);
        }
        var rival=p.Them.Board.FirstOrDefault()??p.Them.Leader;
        if(ability.When is Timing.Attack or Timing.AfterCharacterBattle or Timing.EnemyBlock)
            s.Fight=new(src!.Uid,rival.Uid);
        if(ability.When is Timing.Counter or Timing.Blocked or Timing.OpponentAttack or Timing.Defending){
            s.Owner=1;s.Fight=new(rival.Uid,ability.When==Timing.Blocked?src!.Uid:p.Us.Leader.Uid);
        }
        if(trigger){
            p.Us.Trash.RemoveAt(p.Us.Trash.Count-1);
            s.Actor=0;s.Owner=1;s.Phase="trigger";s.RevealedToOwner=card.Id;
        }else{
            s.Queue.Add(new(0,src?.Uid??(ko?s.Next++:-1),card.Id,ability,rival.Uid));
            s.Phase="effect";
        }
        int steps=0;
        while(s.Winner<0 && s.Phase is "effect" or "trigger"){
            if(++steps>180)throw new InvalidOperationException("效果结算没有结束");
            var actions=game.Legal();
            if(actions.Length==0 || actions.Select(m=>m.Key).Distinct().Count()!=actions.Length)
                throw new InvalidOperationException("无可选操作或操作键重复");
            var selected=actions.FirstOrDefault(m=>m.Kind=="trigger")??(variant switch{
                0=>actions[0],1=>actions[^1],2=>actions.OrderByDescending(a=>a.Targets?.Length??(a.Target>=0?1:0)).First(),
                _=>actions[random.Next(actions.Length)]
            });
            game.Apply(Referee.Specify(selected,null));
            foreach(int seat in new[]{0,1}){
                var side=s.Sides[seat];
                side.Don!.Audit(seat,side);
                if(side.Board.Count>5 || side.KnownBottom>side.Draw.Count || side.KnownTop>side.Draw.Count ||
                    side.FaceUp?.Any(i=>i<0||i>=side.Life.Count)==true)
                    throw new InvalidOperationException("场上人数或可见区域越界");
            }
        }
        return steps;
    }
}
