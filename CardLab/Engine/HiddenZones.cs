namespace CardLab;

// A search is a window on Draw, never a duplicate zone. Positions count from
// the top. Ordering is incremental: the first card placed will be drawn first.
internal sealed partial class Referee
{
    string[] Top(int seat,int count)=>s.Sides[seat].Draw.TakeLast(count).Reverse().ToArray();
    static string LeaveHand(Side p,int index)
    {
        string id=Pop(p.Hand,index);
        if(p.ShownHand?.Remove(id)==true){if(p.ShownHand.Count==0)p.ShownHand=null;}
        else if(p.PrivatelySeen?.Remove(id)==true && p.PrivatelySeen.Count==0)p.PrivatelySeen=null;
        return id;
    }
    // A hidden hand-to-deck choice cannot confirm which previously shown
    // card is still in hand. Retain only copies guaranteed to remain.
    static string ConcealFromHand(Side p,int index)
    {
        var id=Pop(p.Hand,index);
        if(p.PrivatelySeen is {} privateCards){
            var kept=privateCards.GroupBy(x=>x).SelectMany(g=>g.Skip(p.ShownHand?.Contains(g.Key)==true?0:1)).ToList();
            p.PrivatelySeen=kept.Count>0?kept:null;
        }
        if(p.ShownHand is {} known){
            var certain=known.GroupBy(x=>x).SelectMany(g=>g.Skip(1)).ToList();
            p.ShownHand=certain.Count>0?certain:null;
        }
        return id;
    }
    static void RevealHand(Side p,IEnumerable<string> cards)
    {
        p.ShownHand??=[];
        foreach(var group in cards.GroupBy(x=>x)){
            int known=p.ShownHand.Count(id=>id==group.Key);
            for(int i=known;i<group.Count();i++){
                if(p.PrivatelySeen?.Remove(group.Key)==true && p.PrivatelySeen.Count==0)p.PrivatelySeen=null;
                p.ShownHand.Add(group.Key);
            }
        }
    }
    void ShowTop(int seat,int uid)
    {
        var p=s.Sides[seat];
        if(p.Draw.Count==0)return;
        p.PublicTop=true;p.KnownTop=Math.Max(1,p.KnownTop);
        s.Emit("showTop",seat,"公开牌顶 "+p.Draw[^1],p.Draw[^1],source:uid);
    }
    void BeginLook(Pending pending,Instruction ins)
    {
        int seat=pending.Owner;
        int count=Math.Min(Mine.Draw.Count,ins.Count);
        if(count==0)return;
        s.Look=new(pending,ins,count);
        if(ins.PublicReveal==true || ins.Op==Operation.DeployTop)ShowTop(seat,pending.Uid);
        s.Emit("look",seat,$"查看牌顶 {count} 张",source:pending.Uid,amount:count);
        s.Emit("privateLook",seat,"牌顶顺序 "+string.Join("、",Top(seat,count)),audience:seat);
    }
    // Searching the deck exposes its contents but never its shuffled order.
    string[] DeckMatches(Instruction step)=>Mine.Draw.Distinct().Where(id=>{
        var card=pool[id];
        return (step.Op==Operation.SearchDeck || card.Kind==CardKind.Character || step.Where?.Kind==CardKind.Stage && card.Kind==CardKind.Stage) && Effects.Matches(card,null,step.Where,card.Power);
    }).Order(StringComparer.Ordinal).ToArray();

    void OfferDeck(List<Choice> moves,TopLook look){
        if(look.Step.IncludeTrash==true){OfferJointDeployment(moves,look);return;}
        var matches=DeckMatches(look.Step);
        int src=look.Effect.Uid;
        if(look.Step.Op==Operation.SearchDeck){
            moves.Add(new($"deckTake:{src}:0","deckTake","不拿牌，洗牌",src));
            for(int i=0;i<matches.Length;i++)
                moves.Add(new($"deckTake:{src}:{i+1}","deckTake","公开 "+matches[i]+" 加入手牌，洗牌",src,Amount:i+1));
            return;
        }
        moves.Add(new($"deckPlay:{src}:0","deckPlay","不登场，洗牌",src));
        if(Mine.HandDeployLocked)return;
        for(int i=0;i<matches.Length;i++){
            if(PlayRestricted(Mine,pool[matches[i]]))continue;
            void Add(int replace)=>moves.Add(new($"deckPlay:{src}:{i+1}:{replace}","deckPlay",
                "登场 "+matches[i]+(replace<0?"":" 替换 "+Name(replace))+" 后洗牌",src,Target:replace,Amount:i+1));
            if(pool[matches[i]].Kind==CardKind.Stage || Mine.Board.Count<5)Add(-1);else foreach(var u in Mine.Board)Add(u.Uid);
        }
    }
    void OfferOrder(List<Choice> moves,TopLook look){
        int[] positions=new int[look.Count];
        void Generate(int n){
            if(n<look.Count){
                for(int i=1;i<=look.Count;i++)if(!positions.AsSpan(0,n).Contains(i)){
                    positions[n]=i;Generate(n+1);
                }
                return;
            }
            int src=look.Effect.Uid;
            var cards=string.Join(" → ",positions.Select(i=>Mine.Draw[^i]));
            foreach(string kind in look.Step.TopOnly==true?new[]{"orderTop"}:new[]{"orderTop","orderBottom"})
                moves.Add(new($"{kind}:{src}:"+string.Join(",",positions),kind,
                    (kind=="orderTop"?"放回顶部":"全部放底")+" · 抽取顺序 "+cards,src,Targets:[..positions]));
        }
        Generate(0);
    }
    void OfferTop(List<Choice> moves,TopLook look)
    {
        var step=look.Step;
        if(step.Op==Operation.DeployTop){
            int source=look.Effect.Uid;
            var top=pool[Mine.Draw[^1]];
            if(step.BottomOnly!=true)moves.Add(new($"keepTop:{source}","keepTop","放回牌顶",source));
            if(step.TopOnly!=true)moves.Add(new($"bottomTop:{source}","bottomTop","放到牌底",source));
            if(!PlayRestricted(Mine,top) && top.Kind==CardKind.Character && Effects.Matches(top,null,step.Where,top.Power)){
                void Enter(int target)=>moves.Add(new($"playTop:{source}:{target}","playTop",
                    (step.RestedEntry==true?"横置登场 ":"登场 ")+top.Id+(target<0?"":" 替换 "+Name(target)),source,Target:target));
                if(Mine.Board.Count<5)Enter(-1);else foreach(var u in Mine.Board)Enter(u.Uid);
            }
            return;
        }
        if(step.Op is Operation.DeployFromDeck or Operation.SearchDeck){OfferDeck(moves,look);return;}
        if(!look.Ordering && step.Op==Operation.DeployFromLook){
            int src=look.Effect.Uid;
            moves.Add(new($"playSeen:{src}:0","playSeen",step.TrashRemaining==true?"不登场，全部弃置":"不登场，全部放到牌底",src));
            if(Mine.HandDeployLocked)return;
            for(int i=1;i<=look.Count;i++){
                var top=pool[Mine.Draw[^i]];
                if(PlayRestricted(Mine,top))continue;
                if(!Effects.Matches(top,null,step.Where,top.Power))continue;
                void Enter(int replace)=>moves.Add(new($"playSeen:{src}:{i}:{replace}","playSeen",
                    $"登场第 {i} 张 {top.Id}"+(replace<0?"":" 替换 "+Name(replace)),src,Target:replace,Amount:i));
                if(top.Kind==CardKind.Stage || Mine.Board.Count<5)Enter(-1);else foreach(var u in Mine.Board)Enter(u.Uid);
            }
            return;
        }
        if(step.Op==Operation.ReorderTop){OfferOrder(moves,look);return;}
        string kind=look.Ordering?"bottom":"search";
        void Add(int n,string label)=>moves.Add(new($"{kind}:{look.Effect.Uid}:{n}",kind,label,look.Effect.Uid,Amount:n));
        if(!look.Ordering)Add(0,step.TrashSelected==true?"不弃置，全部放到牌底":step.Op==Operation.SearchTrash?"不拿牌，剩余卡片弃置":step.OrderRemainder==true?"不拿牌，选择放回牌顶或牌底":"不拿牌，剩余卡片放回牌底");
        for(int i=1;i<=look.Count;i++){
            var c=pool[Mine.Draw[^i]];
            if(look.Ordering || Effects.Matches(c,null,step.Where,c.Power))
                Add(i,$"第 {i} 张 {c.Id} · "+(look.Ordering?"下一张放底":step.TrashSelected==true?"弃置":step.Op==Operation.SearchLife?(step.FaceDownLife==true?"背面加入生命区":"正面加入生命区"):step.Op==Operation.SearchHidden?"加入手牌":"公开并加入手牌"));
            if(!look.Ordering && step.SearchLimit==2 && Effects.Matches(c,null,step.Where,c.Power)){
                for(int j=i+1;j<=look.Count;j++){
                    var second=pool[Mine.Draw[^j]];
                    if(Effects.Matches(second,null,step.Where,second.Power))
                        moves.Add(new($"search:{look.Effect.Uid}:{i},{j}","search",$"同时{(step.TrashSelected==true?"弃置":"拿取")}第 {i} 张 {c.Id} 与第 {j} 张 {second.Id}",
                            look.Effect.Uid,Targets:[i,j]));
                }
            }
        }
    }
    void ResolveTop(Choice a,TopLook look)
    {
        int seat=s.Actor;
        var p=Mine;
        int n=look.Count;
        if(look.Step.Op==Operation.DeployTop){
            s.Look=null;
            if(a.Kind!="keepTop"){
                string id=Take(1);
                if(a.Kind=="playTop"){
                    if(a.Target>=0)Remove(seat,a.Target,false);
                    var unit=new Piece(s.Next++,id,s.Turn){Pool=p.Don,Rested=look.Step.RestedEntry==true,Rush=look.Step.GrantRushOnEntry==true};
                    p.Board.Add(unit);
                    s.Emit("enter",seat,id+" 从牌库顶登场",id,unit.Uid);
                    Enqueue(seat,unit,Timing.Played,playedBy:look.Effect.Ability.When==Timing.Trigger?null:look.Effect.Id);
                }else{
                    p.Draw.Insert(0,id);p.KnownBottom++;
                    if(p.Draw.Count==1){p.PublicTop=true;p.KnownTop=1;}
                    s.Emit("bottomDone",seat,id+" 放入牌底",id);
                }
            }
            if(p.Draw.Count==0)Win(1-seat,"deckOut");
            Continue(s.Resume);
            return;
        }
        if(look.Step.Op is Operation.DeployFromDeck or Operation.SearchDeck){
            if(look.Step.IncludeTrash==true){ResolveJointDeployment(a,look);return;}
            s.Look=null;
            if(a.Amount>0){
                var id=DeckMatches(look.Step)[a.Amount-1];
                p.Draw.Remove(id);
                if(look.Step.Op==Operation.SearchDeck){
                    p.Hand.Add(id);(p.ShownHand??=[]).Add(id);
                    s.Emit("found",seat,"公开 "+id+" 并加入手牌",id);
                }else PlaySeen(id);
            }
            s.Shuffle(p.Draw);p.KnownBottom=p.KnownTop=0;p.PublicTop=false;
            s.Emit("shuffle",seat,"已洗牌");
            if(p.Draw.Count==0)Win(1-seat,"deckOut");
            Continue(s.Resume);
            return;
        }
        if(look.Step.Op==Operation.ReorderTop){
            s.Look=null;
            p.PublicTop=false;
            string[] batch=a.Targets!.Reverse().Select(i=>p.Draw[^i]).ToArray();
            p.Draw.RemoveRange(p.Draw.Count-n,n);
            p.KnownBottom=Math.Min(p.Draw.Count,p.KnownBottom);
            p.KnownTop=Math.Max(0,p.KnownTop-n);
            if(a.Kind=="orderTop"){p.Draw.AddRange(batch);p.KnownTop+=n;}
            else {p.Draw.InsertRange(0,batch);p.KnownBottom+=n;}
            if(look.Step.PublicReveal==true){
                p.PublicTop=a.Kind=="orderTop" || p.Draw.Count==1;
                if(p.PublicTop)p.KnownTop=Math.Max(1,p.KnownTop);
                var revealed=pool[batch[0]];
                if(look.Step.RushOnMatch is {} filter && Effects.Matches(revealed,null,filter,revealed.Power) &&
                    FindSource(look.Effect) is {} runner){
                    runner.Rush=true;
                    s.Emit("rush",seat,runner.Id+" 本回合获得速攻",runner.Id,runner.Uid);
                }
            }
            s.Emit("ordered",seat,a.Kind=="orderTop"?"已放回牌顶":"已放入牌底",amount:n);
            Continue(s.Resume);return;
        }
        void PlaySeen(string id){
            if(pool[id].Kind==CardKind.Stage){
                if(p.Stage!=null)MoveStage(seat,false);
                p.Stage=new(s.Next++,id,s.Turn){Pool=p.Don};
                s.Emit("enter",seat,id+" 从牌库登场",id,p.Stage.Uid);
                Enqueue(seat,p.Stage,Timing.Played);return;
            }
            if(a.Target>=0)Remove(seat,a.Target,false);
            var unit=new Piece(s.Next++,id,s.Turn){Pool=p.Don,Rested=look.Step.RestedEntry==true};p.Board.Add(unit);
            s.Emit("enter",seat,id+(unit.Rested?" 从牌库横置登场":" 从牌库登场"),id,unit.Uid);Enqueue(seat,unit,Timing.Played,playedBy:look.Effect.Ability.When==Timing.Trigger?null:look.Effect.Id);
        }
        string Take(int i){
            // During a private pick/order the public marker must not reveal
            // whether the previously exposed card was selected this step.
            if(i==1 || look.Ordering || look.Step.Op==Operation.SearchHidden || look.Step.FaceDownLife==true)p.PublicTop=false;
            var id=Pop(p.Draw,p.Draw.Count-i);n--;
            if(i<=p.KnownTop)p.KnownTop--;
            p.KnownBottom=Math.Min(p.KnownBottom,p.Draw.Count);
            return id;
        }
        void Bottom(int i){
            string id=Take(i);
            p.Draw.Insert(0,id);
            p.KnownBottom=Math.Min(p.Draw.Count-n,p.KnownBottom+1);
            s.Emit("privateBottom",seat,"放入牌底 "+id,id,audience:seat);
        }
        if(look.Ordering)Bottom(a.Amount);
        else if(look.Step.Op==Operation.DeployFromLook){
            if(a.Amount>0)PlaySeen(Take(a.Amount));
            if(a.Amount>0 && n>0 && look.Step.SearchLimit==2){
                s.Look=look with {Count=n,Step=look.Step with {SearchLimit=null}};
                Continue(s.Resume);return;
            }
        }
        else if(look.Step.TrashSelected==true){
            foreach(int pos in (a.Targets??[a.Amount]).Where(i=>i>0).OrderDescending()){
                var id=Take(pos);
                p.Trash.Add(id);s.Emit("mill",seat,"从查看的牌中弃置 "+id,id);
            }
        }
        else if(a.Targets is [int left,int right]){
            string second=Take(right),first=Take(left);
            foreach(string id in new[]{first,second}){
                p.Hand.Add(id);(p.ShownHand??=[]).Add(id);s.Emit("found",seat,"公开 "+id+" 并加入手牌",id);
            }
        }
        else if(look.Step.Op==Operation.SearchLife){
            if(a.Amount>0){
                p.Life.Add(Take(a.Amount));
                if(look.Step.FaceDownLife==true){
                    p.KnownToSelf=[..p.KnownToSelf??[],p.Life.Count-1];
                    s.Emit("found",seat,"从查看的牌中将 1 张背面加入生命区");
                    s.Emit("privateFound",seat,"加入生命区 "+p.Life[^1],p.Life[^1],audience:seat);
                }else ExposeLife(seat,true);
            }
            else s.Emit("found",seat,"未将牌加入生命区");
        }
        else if(a.Amount>0){
            string id=Take(a.Amount);p.Hand.Add(id);
            bool reveal=look.Step.Op!=Operation.SearchHidden;
            if(reveal){
                (p.ShownHand??=[]).Add(id);
                s.Emit("found",seat,"公开 "+id+" 并加入手牌",id);
            }else{
                s.Emit("found",seat,"从查看的牌中将 1 张加入手牌");
                s.Emit("privateFound",seat,"加入手牌 "+id,id,audience:seat);
            }
        }else s.Emit("found",seat,"未将牌加入手牌");
        if(!look.Ordering && look.Step.DrawOnMiss==true && a.Amount==0)
            s.Queue.Insert(0,new(seat,-1,look.Effect.Id,new(Timing.Main,Operation.Sequence,1,Plan:new([new(Operation.Draw)]))));
        if(look.Step.Op==Operation.SearchTrash || look.Step.TrashRemaining==true){
            s.Look=null;Mill(seat,n);Continue(s.Resume);return;
        }
        if(n>0 && look.Step.OrderRemainder==true){
            s.Look=look with {Count=n,Step=new(Operation.ReorderTop,n)};
            Continue(s.Resume);return;
        }
        if(n==1)Bottom(1);
        s.Look=n==0?null:look with {Count=n,Ordering=true};
        if(n==0){
            s.Emit("bottomDone",seat,"剩余牌已按自选顺序放底");
            if(p.Draw.Count==0)Win(1-seat,"deckOut");
        }
        Continue(s.Resume);
    }
}
