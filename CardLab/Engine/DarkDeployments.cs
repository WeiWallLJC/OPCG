namespace CardLab;

internal sealed partial class Referee
{
    // Revealing a card leaves it in hand. A "play this card" trigger is the
    // exception: move that same copy from the hand, not from life or trash.
    void OfferHandTrigger(List<Choice> moves,Pending q,int step,Instruction ins){
        var p=Mine;
        moves.Add(new($"reveal:{q.Uid}:{step}:pass","reveal","不展示手牌",q.Uid));
        for(int h=0;h<p.Hand.Count;h++){
            var card=pool[p.Hand[h]];
            if(!Effects.Matches(card,null,ins.Where,card.Power) || At(card,Timing.Trigger) is not {} trigger ||
                !Enabled(s.Actor,trigger))continue;
            void Add(int target=-1)=>moves.Add(new($"reveal:{q.Uid}:{step}:{h}:{target}","reveal",
                $"展示手牌 {h+1} {card.Id}，发动触发效果"+(target<0?"":"，替换 "+Name(target)),q.Uid,h,target));
            if(trigger.Plan?.Steps[0].Op==Operation.PlaySelf){
                if(PlayRestricted(p,card,true))continue;
                if(card.Kind==CardKind.Character && p.Board.Count>=5){
                    foreach(var u in p.Board)Add(u.Uid);
                    continue;
                }
            }
            Add();
        }
    }
    void UseHandTrigger(int seat,Choice choice){
        if(choice.Hand<0)return;
        var p=Mine;string id=p.Hand[choice.Hand];
        var trigger=At(pool[id],Timing.Trigger)!;
        int? triggerEntry=null;
        s.Emit("show",seat,"展示 "+id+" 并发动触发效果",id);
        if(trigger.Plan?.Steps[0].Op==Operation.PlaySelf){
            LeaveHand(p,choice.Hand);
            if(choice.Target>=0)Remove(seat,choice.Target,false);
            var u=new Piece(s.Next++,id,s.Turn){Pool=p.Don};
            if(pool[id].Kind==CardKind.Stage){if(p.Stage!=null)MoveStage(seat,false);p.Stage=u;}
            else p.Board.Add(u);
            s.Emit("enter",seat,id+" 从手牌触发登场",id,u.Uid);
            triggerEntry=u.Uid;Enqueue(seat,u,Timing.Played);
        }else{
            RevealHand(p,[id]);
            if(trigger.Plan!=null)s.Queue.Insert(0,new(seat,-1,id,trigger));
            else Resolve(seat,trigger,choice.Target);
        }
        NotifyTrigger(seat,triggerEntry);
    }

    void OfferTurnKeyword(List<Choice> moves,Pending q,int step,Instruction ins){
        moves.Add(new($"turnKeyword:{q.Uid}:{step}:pass","turnKeyword","不赋予效果",q.Uid));
        foreach(var u in Mine.Board.Where(u=>OnBoard(u,q.Owner,ins.Where)))
            foreach(var (n,text) in new[]{(1,"速攻"),(2,"放逐"),(3,"不可阻挡")})
                moves.Add(new($"turnKeyword:{q.Uid}:{step}:{u.Uid}:{n}","turnKeyword",Name(u.Uid)+" 本回合获得"+text,q.Uid,Target:u.Uid,Amount:n));
    }
    void UseTurnKeyword(int seat,Choice choice){
        if(choice.Target<0)return;
        var u=Unit(choice.Target);
        if(choice.Amount==1)u.Rush=true;
        else if(choice.Amount==2)u.Banish=true;
        else u.Unblockable=true;
        s.Emit("keyword",seat,choice.Label,u.Id,u.Uid);
    }

    // A card may occur in both zones. Preserve that distinction but never use
    // deck positions as handles. The player sees a sorted set of eligible IDs.
    (string id,bool trash)[] DeploymentOptions(TopLook look){
        return DeckMatches(look.Step).Select(id=>(id,trash:false))
            .Concat(Mine.Trash.Distinct().Order(StringComparer.Ordinal).Where(id=>
                Effects.Matches(pool[id],null,look.Step.Where,pool[id].Power)).Select(id=>(id,trash:true)))
            .Where(x=>!PlayRestricted(Mine,pool[x.id]) && look.Plays?.Any(prev=>pool[prev].SameName(pool[x.id]))!=true).ToArray();
    }
    void OfferJointDeployment(List<Choice> moves,TopLook look){
        int src=look.Effect.Uid;
        moves.Add(new($"deckPlay:{src}:0","deckPlay","结束登场并洗牌",src));
        if(Mine.HandDeployLocked)return;
        var options=DeploymentOptions(look);
        for(int i=0;i<options.Length;i++){
            var (id,trash)=options[i];
            void Add(int replace)=>moves.Add(new($"deckPlay:{src}:{i+1}:{replace}","deckPlay",
                (trash?"从废弃区登场 ":"从牌库登场 ")+id+(replace<0?"":"，替换 "+Name(replace)),src,Target:replace,Amount:i+1));
            if(Mine.Board.Count<5)Add(-1);
            else foreach(var unit in Mine.Board)Add(unit.Uid);
        }
    }
    void ResolveJointDeployment(Choice a,TopLook look){
        var p=Mine;int seat=s.Actor;
        if(a.Amount>0){
            var (id,trash)=DeploymentOptions(look)[a.Amount-1];
            if(trash)p.Trash.Remove(id);
            else{p.Draw.Remove(id);p.KnownBottom=p.KnownTop=0;p.PublicTop=p.RivalTop=false;}
            if(a.Target>=0)Remove(seat,a.Target,false);
            var u=new Piece(s.Next++,id,s.Turn){Pool=p.Don};p.Board.Add(u);
            s.Emit("enter",seat,id+(trash?" 从废弃区登场":" 从牌库登场"),id,u.Uid);
            Enqueue(seat,u,Timing.Played,playedBy:look.Effect.Id);
            string[] played=[..look.Plays??[],id];
            if(played.Length<look.Step.Count && p.Draw.Count>0){
                s.Look=look with {Plays=played,Count=p.Draw.Count};
                Continue(s.Resume);return;
            }
        }
        s.Look=null;
        s.Shuffle(p.Draw);p.KnownBottom=p.KnownTop=0;p.PublicTop=p.RivalTop=false;
        s.Emit("shuffle",seat,"已洗牌");
        if(p.Draw.Count==0)Win(1-seat,"deckOut");
        Continue(s.Resume);
    }
}
