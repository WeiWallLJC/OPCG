namespace CardLab;

internal sealed partial class Referee
{
    void Mill(int seat,int n){
        var side=s.Sides[seat];
        while(n-->0 && side.Draw.Count>0){
            var id=Pop(side.Draw);side.Trash.Add(id);
            side.PublicTop=false;
            side.KnownTop=Math.Max(0,side.KnownTop-1);
            s.Emit("mill",seat,"从牌顶弃置 "+id,id);
        }
        side.KnownBottom=Math.Min(side.KnownBottom,side.Draw.Count);
        if(side.Draw.Count==0)Win(1-seat,"deckOut");
    }
    static bool FaceUp(Side p,int index)=>p.FaceUp?.Contains(index)==true;
    internal static bool PublicLife(Side p,int index)=>FaceUp(p,index)||p.KnownLife?.Contains(index)==true;
    internal static bool KnownLifeAt(Side p,int index,int owner,int viewer,LifeLook? inspecting)=>
        PublicLife(p,index) || viewer>=0 && ((owner==viewer?p.KnownToSelf:p.KnownToRival)?.Contains(index)==true ||
        inspecting?.Viewer==viewer && inspecting.Seat==owner && index==p.Life.Count-1);
    static int[]? Shift(int[]? indexes,int removed){
        var kept=indexes?.Where(i=>i!=removed).Select(i=>i>removed?i-1:i).ToArray();
        return kept?.Length>0?kept:null;
    }
    string PopLife(Side p,int index,bool damage=false){
        p.FaceUp=Shift(p.FaceUp,index);p.KnownLife=Shift(p.KnownLife,index);
        p.KnownToSelf=Shift(p.KnownToSelf,index);p.KnownToRival=Shift(p.KnownToRival,index);
        var id=Pop(p.Life,index);
        p.LostLife=true;
        NotifyCharacters(p==s.Sides[0]?1:0,Timing.RivalLostLife);
        int own=p==s.Sides[0]?0:1;
        if(!s.Queue.Any(q=>q.Owner==own && q.Ability.When==Timing.LifeLeaves))LeaderResponse(own,Timing.LifeLeaves);
        NotifyCharacters(own,Timing.LifeLeaves);
        if(p.Life.Count==0 && At(pool[p.Leader.Id],Timing.ZeroLife)!=null){
            if(damage)s.ZeroLifeAfterDamage=true;
            else Enqueue(p==s.Sides[0]?0:1,p.Leader,Timing.ZeroLife);
        }
        return id;
    }
    bool RedirectLife(Side p,int index)=>FaceUp(p,index) && pool[p.Leader.Id].Modifiers?.FaceUpLifeToBottom==true;
    void LifeToBottom(int seat,string id){
        var p=s.Sides[seat];p.Draw.Insert(0,id);p.KnownBottom++;
        s.Emit("lifeToBottom",seat,id+" 正面生命改为放回牌库底",id);
    }
    void TakeLife(int seat,bool bottom){
        var p=s.Sides[seat];int i=bottom?0:p.Life.Count-1;
        bool replace=RedirectLife(p,i);
        bool known=PublicLife(p,i);
        string id=PopLife(p,i);
        if(replace){LifeToBottom(seat,id);return;}
        if(known)(p.ShownHand??=[]).Add(id);
        Receive(seat,id);
    }
    void ExposeLife(int seat,bool flip,int depth=0){
        var p=s.Sides[seat];
        if(p.Life.Count==0)return;
        int i=p.Life.Count-1-depth;
        if(flip && !FaceUp(p,i))p.FaceUp=[..p.FaceUp??[],i];
        if(p.KnownLife?.Contains(i)!=true)p.KnownLife=[..p.KnownLife??[],i];
        string id=p.Life[i];
        s.Emit("showLife",seat,(flip?"翻开生命 ":"公开生命 ")+id,id);
    }
    void PutLife(int seat,int target,bool bottom=false,bool enemyEffect=false,bool faceDown=false){
        var p=s.Sides[seat];string id=Unit(target).Id;
        Remove(seat,target,false,life:true,enemyEffect:enemyEffect);
        if(!bottom){p.Life.Add(id);ExposeLife(seat,!faceDown);return;}
        InsertLifeBottom(seat,id,faceDown);
    }
    void InsertLifeBottom(int seat,string id,bool faceDown=false){
        var p=s.Sides[seat];
        static int[]? Offset(int[]? a)=>a?.Select(i=>i+1).ToArray();
        p.Life.Insert(0,id);
        p.FaceUp=faceDown?Offset(p.FaceUp):[0,..Offset(p.FaceUp)??[]];p.KnownLife=[0,..Offset(p.KnownLife)??[]];
        p.KnownToSelf=Offset(p.KnownToSelf);p.KnownToRival=Offset(p.KnownToRival);
        s.Emit("showLife",seat,(faceDown?"生命区最下方背面放入 ":"生命区最下方正面放入 ")+id,id);
    }
    void OfferZone(List<Choice> moves,Pending q,int step,Instruction ins){
        var p=Mine;
        string kind=ins.Op switch {Operation.Recover=>"recover",Operation.PlayTopLife=>"playLife",_=>"fromTrash"};
        string prefix=$"{q.Uid}:{step}";
        bool life=ins.Op==Operation.PlayTopLife, recover=ins.Op==Operation.Recover;
        if(ins.Mandatory!=true || p.HandDeployLocked || !p.Trash.Any(id=>Effects.Matches(pool[id],null,ins.Where,pool[id].Power)))
            moves.Add(new((life?"decline":kind)+":"+prefix+":0",life?"decline":kind,
            q.Id+(recover?" · 不加入手牌":" · 不登场"),q.Uid));
        if(p.HandDeployLocked && !recover && ins.Where?.Kind!=CardKind.Stage)return;
        void Option(string id,int n,int hand,string label){
            var c=pool[id];
            if(ins.SameDiscardName==true && (s.Flow?.ReturnedId is not {} prior || !c.SameName(pool[prior])))return;
            if(ins.DistinctNames==true && s.Flow?.PlayedIds?.Any(name=>pool[name].SameName(c))==true)return;
            if(ins.PairMaxCost is int cap && c.Cost>cap && s.Flow?.PlayedIds is [string previous] && pool[previous].Cost>cap)return;
            if((!recover && (c.Kind!=(ins.Where?.Kind==CardKind.Stage?CardKind.Stage:CardKind.Character) || PlayRestricted(p,c,hand>=0))) || !Effects.Matches(c,null,ins.Where,c.Power))return;
            void Add(int replace){
                string mode=hand>=0?"deploy":kind;
                string text=q.Id+" · "+label+" "+id+(recover?" 加入手牌":" 登场")+(replace>=0?" 替换 "+Name(replace):"");
                moves.Add(new($"{mode}:{prefix}:{hand}:{n}:{replace}",mode,text,q.Uid,hand,replace,n));
            }
            if(recover || c.Kind==CardKind.Stage || p.Board.Count<5)Add(-1);
            else foreach(var u in p.Board)Add(u.Uid);
        }
        if(life){
            if(p.Life.Count>0)Option(p.Life[^1],1,-1,"生命区");
        }else{
            // At the first trigger step its physical copy was just moved to
            // the trash. Earlier copies with the same card number are legal.
            int source=ins.NotSelf==true?p.Trash.LastIndexOf(q.Id):-1;
            for(int i=0;i<Math.Min(p.Trash.Count,s.Flow?.TrashLimit??p.Trash.Count);i++)if(i!=source)Option(p.Trash[i],i+1,-1,$"废弃区第 {i+1} 张");
            if(ins.Op==Operation.FromEither)
                for(int i=0;i<p.Hand.Count;i++)Option(p.Hand[i],0,i,"手牌");
        }
    }
    void ResolveZone(Choice a,bool rested,bool ephemeral=false,string? playedBy=null,bool rush=false){
        var p=Mine;int seat=s.Actor;
        if(a.Amount==0 && a.Hand<0)return;
        string id=a.Kind switch {
            "playLife"=>PopLife(p,p.Life.Count-1),"deploy"=>LeaveHand(p,a.Hand),
            _=>Pop(p.Trash,a.Amount-1)};
        if(a.Kind=="recover"){
            p.Hand.Add(id);(p.ShownHand??=[]).Add(id);
            s.Emit("recovered",seat,id+" 从废弃区回到手牌",id);return;
        }
        if(a.Target>=0)Remove(seat,a.Target,false);
        var u=new Piece(s.Next++,id,s.Turn){Pool=p.Don,Rested=rested};
        if(pool[id].Kind==CardKind.Stage){
            if(p.Stage!=null)MoveStage(seat,false);
            p.Stage=u;
        }else p.Board.Add(u);
        if(rush || a.Kind=="fromTrash" && ActiveText(p.Leader)?.TrashRushTrait is {} tag && pool[id].Traits?.Contains(tag)==true){
            u.Rush=true;s.Emit("rush",seat,id+" 本回合获得速攻",id,u.Uid);
        }
        s.Emit("enter",seat,id+" 登场",id,u.Uid);
        if(ephemeral)ScheduleEndFor(seat,u,Operation.SendBottom);
        Enqueue(seat,u,Timing.Played,playedBy:playedBy,fromTrash:a.Kind=="fromTrash");
    }

    void Heal(int seat){
        var p=s.Sides[seat];
        if(p.Draw.Count==0)return;
        p.Life.Add(Pop(p.Draw));
        if(p.RivalTop){p.KnownToRival=[..p.KnownToRival??[],p.Life.Count-1];p.RivalTop=false;}
        if(p.PublicTop){p.KnownLife=[..p.KnownLife??[],p.Life.Count-1];p.PublicTop=false;}
        if(p.KnownTop>0 || p.KnownBottom>p.Draw.Count)p.KnownToSelf=[..p.KnownToSelf??[],p.Life.Count-1];
        p.KnownTop=Math.Max(0,p.KnownTop-1);p.KnownBottom=Math.Min(p.Draw.Count,p.KnownBottom);
        s.Emit("lifeAdded",seat,"将牌顶 1 张加入生命区");
        if(p.Draw.Count==0)Win(1-seat,"deckOut");
    }
    void OfferOther(List<Choice> moves){
        if(OfferForcedChoice(moves,s.OtherDecision!))return;
        if(s.OtherDecision!.Op==Operation.LifeOrPenalty){
            if(Mine.Life.Count>0)moves.Add(new("loseLife","loseLife","弃置最上方生命，结束效果"));
            moves.Add(new("allowPenalty","allowPenalty","不弃置生命，继续结算"));
        }else if(s.OtherDecision.Op==Operation.ReturnActiveOrPenalty){
            moves.Add(new("returnActive","returnActive","放回 1 张活动咚",Amount:1));
            moves.Add(new("refuse","refuse","不放回咚，继续效果"));
        }else if(s.OtherDecision.Op==Operation.OpponentAddDon){
            moves.Add(new("addDon:0","addDon","不添加咚"));
            if(Mine.Total<Mine.DonCapacity)moves.Add(new("addDon:1","addDon","从咚卡组添加 1 张活动咚",Amount:1));
        }else if(s.OtherDecision.Op==Operation.OpponentReturnDon){
            int count=s.OtherDecision.Count!.Value;
            moves.Add(new("returnDon","returnDon",$"选择自己场上 {count} 张咚放回咚卡组",Amount:count));
        }else if(s.OtherDecision.Op==Operation.OpponentRecycle){
            var chosen=s.OtherDecision.Chosen??[];
            var slots=Recyclable(Mine,s.OtherDecision);
            int count=Math.Min(slots.Length,s.OtherDecision.Count??1);
            foreach(int i in slots)
                if(!chosen.Contains(i))moves.Add(new("recycle:"+i,"recycle",$"从靠近牌顶的一张开始选 {chosen.Length+1}/{count} · "+Mine.Trash[i],Target:i));
            if(count==0)moves.Add(new("empty","empty","废弃区没有卡"));
        }else if(s.OtherDecision.Op==Operation.BlindDiscard){
            int count=s.Sides[1-s.Actor].Hand.Count;
            for(int n=1;n<=count;n++)
                moves.Add(new("blindDiscard:"+n,"blindDiscard",$"盲选对方背面手牌第 {n} 张",Amount:n));
            if(count==0)moves.Add(new("empty","empty","对方没有手牌"));
        }else if(s.OtherDecision is {Op:Operation.OpponentChoice,CanDecline:true}){
            moves.Add(new("allowHeal","allowHeal","让对方弃 1 张手牌，再从牌顶补至多 1 生命"));
            moves.Add(new("randomLoss","randomLoss","自己随机弃置 1 张手牌"));
        }else if(s.OtherDecision is {Op:Operation.OpponentDiscard,CanDecline:true} offer){
            moves.Add(new("allowPenalty","allowPenalty","不弃置手牌，继续结算"));
            if(Mine.Hand.Count>=(offer.Count??1))moves.Add(new("chooseDiscard","chooseDiscard",$"弃置 {offer.Count??1} 张手牌"));
        }else if(s.OtherDecision.Op==Operation.OppDiscardOrLife){
            moves.Add(new("chooseDiscard","chooseDiscard",$"弃置 {s.OtherDecision.Count} 张手牌"));
            moves.Add(new("loseLife","loseLife","弃置最上方 1 张生命"));
        }else if(s.OtherDecision.Op==Operation.OpponentChoice){
            moves.Add(new("loseLife","loseLife","自己最上方的生命牌进入废弃区"));
            moves.Add(new("otherHeal","otherHeal","对方将牌库顶 1 张加入生命"));
        }else{
            var selected=s.OtherDecision.Chosen??[];
            int n=Math.Min(s.OtherDecision.Count??1,Mine.Hand.Count);
            string label=n<=1?"弃置 ":$"选第 {selected.Length+1}/{n} 张一并弃置 ";
            for(int i=0;i<Mine.Hand.Count;i++)
                if(!selected.Contains(i))moves.Add(new("discard:"+i,"discard",label+Mine.Hand[i],Hand:i));
            if(Mine.Hand.Count==0)moves.Add(new("empty","empty","无手牌可弃置"));
        }
    }
    void TrashLife(int seat,int index){
        var p=s.Sides[seat];
        if(index<0)return;
        var id=PopLife(p,index);p.Trash.Add(id);s.Emit("trashLife",seat,id+" 从生命区弃置",id);
    }
    void ResolveOther(Choice a){
        int seat=s.Actor;var p=Mine;
        var decision=s.OtherDecision!;
        if(decision.Op==Operation.RestNextMain){s.OtherDecision=null;Continue(s.Resume);return;}
        if(decision.Op is Operation.OpponentHandBottom or Operation.OpponentReturnCharacter or Operation.OpponentBottomCharacter){
            ResolveForcedChoice(a);return;
        }
        if(decision.Op==Operation.OpponentRecycle){
            int[] chosen=a.Target<0?[]:[..decision.Chosen??[],a.Target];
            if(chosen.Length<Math.Min(decision.Count??1,Recyclable(p,decision).Length)){
                s.OtherDecision=decision with {Chosen=chosen};return;
            }
            // Only the selected set is public. Never reveal the private order in the event stream.
            foreach(int i in chosen){p.Draw.Insert(0,p.Trash[i]);p.KnownBottom++;}
            foreach(int i in chosen.OrderDescending()){
                string id=p.Trash[i];p.Trash.RemoveAt(i);
                s.Emit("recycle",seat,id+" 从废弃区返回牌库底",id);
            }
            s.OtherDecision=null;Continue(s.Resume);return;
        }
        if(a.Kind=="chooseDiscard"){
            if(decision.CanDecline==true)s.Flow=null;
            s.OtherDecision=decision with {Op=Operation.OpponentDiscard,CanDecline=null};return;
        }
        // Keep partial selections private. Nothing leaves the hand until the
        // entire group is determined, even if the hand threshold then changes.
        int[] slots=a.Hand>=0?[..decision.Chosen??[],a.Hand]:[];
        if(decision.Op==Operation.OpponentDiscard && decision.CanDecline!=true && slots.Length<Math.Min(decision.Count??1,p.Hand.Count)){
            s.OtherDecision=decision with {Chosen=slots};return;
        }
        s.OtherDecision=null;
        if(decision.Op==Operation.OpponentReturnDon)ReturnDonCards(seat,1-seat,a.DonIds!);
        if(decision.Op==Operation.ReturnActiveOrPenalty && a.Kind=="returnActive"){ReturnDonCards(seat,1-seat,a.DonIds!);s.Flow=null;}
        if(decision.Op==Operation.OpponentAddDon && a.Amount>0)p.Don!.Move(s,seat,"deck","active",p.Don.Ids("deck").Take(a.Amount).ToArray());
        if(a.Kind=="randomLoss"){
            s.Flow=null;
            if(p.Hand.Count>0){
                string id=DiscardForEffect(seat,s.RandomIndex(p.Hand.Count));
                s.Emit("discard",seat,"随机弃置 "+id,id);
            }
        }
        if(a.Kind=="blindDiscard"){
            // Select among face-down backs. A fresh hidden rotation makes
            // every choice uniform without exposing the owner's slot order.
            int size=s.Sides[1-seat].Hand.Count;
            int index=(s.RandomIndex(size)+a.Amount-1)%size;
            string id=DiscardForEffect(1-seat,index);
            s.Emit("discard",1-seat,"对方盲选弃置 "+id,id);
        }
        if(a.Kind=="otherHeal")Heal(1-seat);
        if(a.Kind=="loseLife"){
            TrashLife(seat,p.Life.Count-1);
            if(decision.Op==Operation.LifeOrPenalty)s.Flow=null;
        }
        foreach(int index in slots.OrderDescending()){
            string card=DiscardForEffect(seat,index);s.Emit("discard",seat,"弃置 "+card,card);
        }
        Continue(s.Resume);
    }
    void BattleStart(){
        var f=s.Fight!;
        void WhenFacing(Piece unit,Piece enemy,int owner){
            if(ActiveText(unit) is not {BattleAttribute:{} attribute,BattleAttributePower:int bonus} ||
               pool[enemy.Id].Kind!=CardKind.Character || !Effects.HasAttribute(pool[enemy.Id],enemy,attribute))return;
            unit.TurnPower+=bonus;
            s.Emit("power",owner,unit.Id+$" 与 {attribute} 人物战斗，本回合 +{bonus}",unit.Id,unit.Uid,amount:bonus);
        }
        var from=Unit(f.From);var to=Unit(f.To);
        WhenFacing(from,to,s.Owner);WhenFacing(to,from,1-s.Owner);
    }
    void Declare(int seat,int from,int to){
        RestUnit(seat,Unit(from),causedBy:-1);s.Fight=new(from,to);
        Enqueue(seat,Unit(from),Timing.Attack);
        if(from==s.Sides[seat].Leader.Uid)NotifyCharacters(seat,Timing.LeaderBattle);
        if(to==s.Sides[1-seat].Leader.Uid)NotifyCharacters(1-seat,Timing.LeaderBattle);
        foreach(var reacting in s.Sides[1-seat].Field())Enqueue(1-seat,reacting,Timing.OpponentAttack);
        Continue("block");
    }
    void EnemyResponds(int seat,bool block=false,int originalCost=0){
        if(!block)s.Sides[seat].HighestEvent=Math.Max(s.Sides[seat].HighestEvent,originalCost);
        if(!block && s.Sides[seat].Units().Any(u=>At(pool[u.Id],Timing.OwnEvent)!=null))s.EventUser=seat;
        foreach(var reacting in s.Sides[1-seat].Units()){
            Enqueue(1-seat,reacting,Timing.EnemyEventOrBlock);
            if(!block)Enqueue(1-seat,reacting,Timing.EnemyEventOrTrigger);
            Enqueue(1-seat,reacting,block?Timing.EnemyBlock:Timing.EnemyEvent);
        }
    }
    void AfterDamage(int seat){
        var leader=s.Sides[seat].Leader;
        if(leader.DamagedOnce || s.Queue.Any(q=>q.Uid==leader.Uid && q.Ability.When==Timing.DamageOrKO))return;
        Enqueue(seat,leader,Timing.DamageOrKO);
    }
}
