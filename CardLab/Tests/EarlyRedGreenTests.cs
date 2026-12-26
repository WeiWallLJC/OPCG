using Table=CardLab.StarterTwentyTests.Table;
namespace CardLab;

internal static partial class EarlyRedGreenTests
{
    static void Check(bool ok,string what){
        if(!ok)throw new InvalidOperationException("OP02–04 "+what);
    }
    static void Pick(Table t,Piece u)=>t.Do("select",a=>a.Target==u.Uid);
    static void Attach(Table t,Piece u)=>t.Do("attach",a=>a.Target==u.Uid);
    static void Attack(Table t,Piece u)=>t.Do("attack",a=>a.Source==u.Uid && a.Target==t.Them.Leader.Uid);
    static bool Attacks(Table t,Piece u)=>t.Moves.Any(a=>a.Kind=="attack" && a.Source==u.Uid);
    public static void Run(){
        foreach(string id in EarlyRedGreen.Ids){
            var card=CardLibrary.Current.Value.Ready[id];
            Effects.CheckCard(card);
            foreach(var a in card.Abilities??[])Effects.Validate(card,a);
        }
        War();
        HandAndDon();
        EastBlue();
        Kingdoms();
        DamageReplay();
        SugarReplay();
    }
    static void SugarReplay(){
        var pool=CardLibrary.Current.Value.Ready;
        Deck Sample(string leader,string color,bool sugar=false){
            string[] ids=pool.Values.Where(c=>c.Colors.SequenceEqual([color]) && Effects.IsVanilla(c))
                .OrderBy(c=>c.Cost).ThenBy(c=>c.Id,StringComparer.Ordinal).SelectMany(c=>Enumerable.Repeat(c.Id,4))
                .Take(sugar?46:50).ToArray();
            return new(leader,sugar?[..ids,..Enumerable.Repeat("OP04-024",4)]:ids);
        }
        Deck[] decks=[Sample("OP04-019","Green",true),Sample("OP03-040","Blue")];
        var cards=decks.SelectMany(d=>d.Cards.Append(d.Leader)).Distinct().Select(id=>pool[id]).ToArray();
        for(int seed=1;seed<=64;seed++){
            var game=new Game(new(cards,decks),0,seed);
            void Step(string kind,Func<Choice,bool>? match=null){
                var a=game.Actions.First(m=>m.Kind==kind && (match==null || match(m)));
                game=game.Step(game.Status.Actor,game.Revision,a.Key);game.Audit();
            }
            Step("keep");Step("keep");Step("end");Step("select");Step("end");
            if(!game.Actions.Any(a=>a.Kind=="play" && a.Label.Contains("OP04-024")))continue;
            Step("play",a=>a.Label.Contains("OP04-024"));Step("select");Step("end");Step("select",a=>a.Amount==0);
            if(!game.Actions.Any(a=>a.Kind=="play"))continue;
            Step("play");
            Check(game.Status.Actor==0 && game.Status.TurnOwner==1,"Sugar response transfers only the decision");
            Step("select",a=>a.Amount==1);Step("restSelf");
            var replay=Game.Load(Wire.Copy(game.Export()));replay.Audit();
            Check(replay.Status.Actor==1 && Wire.Digest(replay.Journal("public"))==Wire.Digest(game.Journal("public")),
                "Sugar reaction and return to main replay");
            return;
        }
        throw new InvalidOperationException("No playable Sugar hand");
    }
    static void DamageReplay(){
        var pool=CardLibrary.Current.Value.Ready;
        // Use legal four-copy deck lists. The second seat has hidden alternatives
        // so the estimate must include the pending life card among unknowns.
        Deck Sample(string leader,string color){
            string[] ids=pool.Values.Where(c=>c.Colors.SequenceEqual([color]) &&
                Effects.IsVanilla(c)).OrderBy(c=>c.Id,StringComparer.Ordinal)
                .SelectMany(c=>Enumerable.Repeat(c.Id,4)).Take(50).ToArray();
            return new(leader,ids);
        }
        Deck[] decks=[Sample("OP03-040","Blue"),Sample("ST02-001","Green")];
        var cards=decks.SelectMany(d=>d.Cards.Append(d.Leader)).Distinct().Select(id=>pool[id]).ToArray();
        var game=new Game(new(cards,decks),0,506);
        void Step(string kind){
            var action=game.Actions.First(m=>m.Kind==kind);
            game=game.Step(game.Status.Actor,game.Revision,action.Key);game.Audit();
        }
        foreach(string kind in new[]{"keep","keep","end","end","attach","attack","pass","resolve"})Step(kind);
        var owner=game.Observe(1).GetProperty("me").GetProperty("viewed").GetString();
        Check(owner!=null && !game.Observe(0).GetProperty("other").TryGetProperty("viewed",out _) &&
            !game.Observe(-1).GetProperty("other").TryGetProperty("viewed",out _),"Defender alone sees life before damage response");
        var before=Wire.Digest(game.Export());
        Check(Enumerable.Range(0,8).Select(seed=>SampledForkTests.Sample(game,seed).Observe(1)
            .GetProperty("me").GetProperty("viewed").GetString()).Distinct().Count()>1,"Fixed hidden damage card in search");
        game.Estimate(0,game.Revision,42,2,true);
        Check(before==Wire.Digest(game.Export()),"Sampling preserves live state");
        Step("effect");Check(game.Observe(1).GetProperty("me").GetProperty("viewed").GetString()==owner,"Life identity remains stable");
        Step("take");
        var replay=Game.Load(Wire.Copy(game.Export()));replay.Audit();
        Check(Wire.Digest(replay.Export())==Wire.Digest(game.Export()) &&
            Wire.Digest(replay.Journal("public"))==Wire.Digest(game.Journal("public")),"Damage and Trigger window replay");
    }
    static void Kingdoms(){
        var t=new Table("OP04-001");
        t.Play("OP04-013");var pell=t.Us.Board.Single();
        Check(!Attacks(t,t.Us.Leader) && !Attacks(t,pell),"Vivi cannot attack");
        t.Do("activate");t.Do("effect");Pick(t,pell);
        Check(t.Us.Hand.Count==1 && Attacks(t,pell),"Vivi pays two, draws, and grants rush");

        t=new("OP04-039");t.Us.Draw=["OP02-011","OP04-021","OP04-024"];
        t.Do("activate");t.Do("effect");t.Do("search",m=>m.Amount==0);
        Check(t.Us.Draw.Count==1 && t.Us.Trash.Count==2 && !Attacks(t,t.Us.Leader),"Rebecca trashes remaining cards");

        t=new();t.Them.Leader=new(2,"OP04-019",0){Pool=t.Them.Don};
        var sugar=t.Spawn(t.Them,"OP04-024");
        t.Play("OP02-011");Pick(t,sugar);Check(t.S.Phase=="main" && t.Them.Board.Count==0,"On Play removes Sugar before opponent's response");
        sugar=t.Spawn(t.Them,"OP04-024");t.Play("OP01-036");
        Check(t.S.Actor==1 && t.Moves.All(m=>m.Kind=="select"),"Sugar must respond to first entry");
        Pick(t,t.Us.Board.Last());t.Do("restSelf");t.Play("OP01-036");
        Check(sugar.Rested && t.S.Phase=="main" && !t.Us.Board.Last().Rested,"Sugar once per turn");

        t=new("OP04-040");t.Spawn(t.Us,"OP04-047");Attach(t,t.Us.Leader);Attack(t,t.Us.Leader);
        Check(t.Moves.Any(m=>m.Kind=="effect") && t.Moves.Any(m=>m.Kind=="heal"),"Queen chooses draw or life");
        t.Do("heal");Check(t.Us.Life.Count==3 && t.Us.Hand.Count==0,"Queen replaces draw");

        t=new();var enemy=t.Spawn(t.Them,"OP02-018");
        t.Us.Hand=["OP04-047"];t.Play("OP04-055");t.Do("discardCost");
        Check(t.Moves.All(m=>m.Amount>0),"Plague Rounds must play Ice Oni after paying");
        t.Do("fromTrash");
        Check(t.Us.Board.Single().Id=="OP04-047" && t.Them.Draw[0]==enemy.Id,"Plague Rounds cost and play");
        t=new();t.Us.Hand=["OP04-047"];t.Play("OP04-055");
        Check(t.Moves.Single().Kind=="decline","Plague Rounds cannot pay only part of the cost");

        t=new();t.Us.Hand=["OP04-044","OP04-042"];t.Us.ShownHand=["OP04-044"];t.Us.KnownTop=1;
        t.Play("OP04-048");t.Do("effect");
        Check(t.Us.ShownHand==null && t.Us.Hand.Count==2 && t.Us.KnownTop==0,"Sasaki redraw resets public knowledge");

        t=new();var nami=t.Spawn(t.Us,"OP04-011");t.Us.Draw.Add("OP04-044");
        Attack(t,nami);t.Do("effect");Check(nami.TurnPower==3000 && t.Us.Draw[0]=="OP04-044","Nami reveal and bottom");
        t=new();var koza=t.Spawn(t.Us,"OP04-006");Attack(t,koza);t.Do("leaderCost");t.Do("effect");
        Check(t.Us.Leader.TurnPower==-5000 && koza.ThroughPower==2000,"Koza pays active leader power");
        t=new();t.Play("OP04-118");t.Play("OP04-006");
        Check(!Attacks(t,t.Us.Board.First()) && Attacks(t,t.Us.Board.Last()),"Vivi grants rush only to other red characters");
    }
    static void EastBlue(){
        var t=new Table("OP03-040");
        t.Us.Draw=["OP03-002"];Attach(t,t.Us.Leader);Attack(t,t.Us.Leader);
        t.Do("pass");t.Do("resolve");
        Check(t.S.Phase=="effect" && t.S.Actor==0 && t.S.RevealedToOwner=="ST01-004","Nami acts after life check and before Trigger");
        t.Do("effect");Check(t.S.Winner==0 && t.S.Reason=="deckOutWin","Nami wins on final card");
        t=new("OP03-040");t.Us.Draw=["OP03-002"];t.Play("OP03-044");t.Do("effect");
        Check(t.S.Winner==0,"Nami also wins by drawing last card");

        t=new();var gaimon=t.Spawn(t.Us,"OP03-043");Attack(t,t.Us.Leader);t.Do("pass");t.Do("resolve");t.Do("effect");t.Do("effect");
        Check(t.Us.Board.Count==0 && t.Us.Trash.Count==4 && t.S.Phase=="trigger" && t.S.Actor==1,"Gaimon reacts to other attackers");
        t.Do("take");Check(t.S.Phase=="main","resume after life effect");

        t=new("OP03-021");var east=t.Spawn(t.Us,"OP03-029");var other=t.Spawn(t.Us,"OP03-031");
        t.Us.Leader.Rested=true;t.Do("activate");t.Do("restCost");t.Do("readySelf");t.Do("select");
        Check(east.Rested && other.Rested && t.Us.Active==7 && !t.Us.Leader.Rested,"Kuro pays DON and rests two East Blue characters");

        t=new("OP03-001");t.Us.Hand=["OP02-048","OP02-021","OP02-011"];
        Attack(t,t.Us.Leader);Check(t.Moves.Count(m=>m.Kind=="pickDiscard")==2,"Ace permits exactly stages and events");
        t.Do("pickDiscard",m=>m.Hand==0);t.Do("pickDiscard",m=>m.Hand==1);t.Do("commitDiscard");Pick(t,t.Us.Leader);
        Check(t.Us.Leader.CombatPower==2000 && t.Us.Hand.Single()=="OP02-011","Ace attack scales with discards");
        t=new();t.Them.Leader=new(2,"OP03-001",1){Pool=t.Them.Don};t.Them.Hand=["OP02-021"];
        var blocker=t.Spawn(t.Them,"OP02-018");Attack(t,t.Us.Leader);t.Do("block",a=>a.Source==blocker.Uid);
        Check(t.S.Phase=="counter","Ace no defensive effect if blocked");

        t=new();var a=t.Spawn(t.Them,"OP02-018");t.Spawn(t.Them,"OP02-018");var b=t.Spawn(t.Them,"OP02-008");
        t.Us.Hand=["OP02-021"];t.Play("OP03-018");t.Do("discardCost");
        Check(t.Moves.Where(m=>m.Targets?.Length==2).Count()==2 && t.Moves.Where(m=>m.Targets?.Length==2).All(m=>m.Targets!.Contains(b.Uid)),
            "Fire Fist cannot KO two 5000-power targets");
        t.Do("select",m=>m.Targets?.Length==2 && m.Targets.Contains(a.Uid));
        Check(t.Them.Board.Count==1,"Fire Fist KOs selected pair simultaneously");
    }
    static void HandAndDon(){
        var t=new Table("OP02-002");
        var ace=t.Spawn(t.Them,"OP02-013");var oden=t.Spawn(t.Them,"OP02-030");
        Attach(t,t.Us.Leader);Check(!t.Moves.Any(m=>m.Target==oden.Uid),"Garp excludes cost 8");
        Pick(t,ace);oden.TurnCost=-1;
        t.Play("ST01-011");t.Do("attachRested",m=>m.Amount==2 && m.Target==t.Us.Leader.Uid);
        Pick(t,oden);Pick(t,ace);
        Check(oden.TurnCost==-2 && ace.TurnCost==-2,"Garp reacts once per DON and tests current cost");

        t=new("OP02-025");t.Do("activate");t.Do("effect");
        t.Play("OP01-036");t.Us.Hand=["OP01-035","OP01-035"];
        Check(t.Moves.First(a=>a.Hand==0).Cost==2 && t.S.Copy().Sides[0].NextPlayDiscount!=null,"Kin'emon keeps discount through cost 1");
        t.Do("play",m=>m.Hand==0);
        Check(t.Moves.First(a=>a.Hand==0).Cost==3,"Kin'emon discount expires on payment");

        t=new("OP02-026");t.Play("OP02-031");t.Play("OP01-036");
        Check(t.Moves.All(m=>m.Kind=="select"),"Sanji must resolve first vanilla entry");
        t.Do("select",m=>m.Amount==2);t.Play("OP01-036");
        Check(t.S.Phase=="main" && t.Us.Active==9,"Sanji once per turn");
        t=new("OP02-026");for(int n=0;n<3;n++)t.Spawn(t.Us,"OP01-036");
        t.Play("OP01-036");Check(t.S.Phase=="main","Sanji counts new character");

        t=new();var inu=t.Spawn(t.Them,"OP02-027",true);
        var pool=t.Them.Don!;pool.Move(t.S,1,"active","rested",pool.Ids("active"));
        t.Play("OP02-046");Pick(t,inu);Check(t.Them.Board.Count==1,"Inuarashi immune to enemy removal");
        pool.Move(t.S,1,"rested","attached",[pool.Ids("rested")[0]],target:inu.Uid);
        t.Play("OP02-046");Pick(t,inu);
        Check(t.Them.Board.Count==0,"Attached DON is not rested");

        t=new();t.Us.Draw=["OP02-011","OP02-005","OP02-055"];
        t.Play("OP02-057");t.Do("effect");t.Do("search",a=>a.Amount==1);t.Do("orderTop");
        Check(t.Us.Hand.Single()=="OP02-055" && t.Us.Draw[^1]=="OP02-005","Kuma may return one card to top");
        t=new();t.Us.Draw=["OP02-005","OP02-058","OP02-055","OP02-059"];
        t.Play("OP02-051");t.Do("effect");
        Check(t.Us.Hand.Count==3 && t.Moves.Count(a=>a.Hand>=0)==2,"Ivankov draws to three before checking Impel Down");
        t.Do("deploy",a=>a.Hand==0);Check(t.Us.Board.Last().Id=="OP02-059","Ivankov plays drawn character");
    }
    static void War(){
        var t=new Table("OP02-001");
        t.Play("OP02-004");Pick(t,t.Us.Leader);t.Do("effect");
        Check(t.Us.NoOwnLifeToHand && t.Us.Leader.ThroughPower==2000,"Newgate buff and life restriction");

        t=new("OP02-001");
        var small=t.Spawn(t.Them,"OP02-005");var big=t.Spawn(t.Them,"OP02-004");
        t.Play("OP02-013");t.Do("select",m=>m.Targets?.Length==2);t.Do("effect");
        Check(small.TurnPower==-3000 && big.TurnPower==-3000 && t.Us.Board.Single().Rush,"Ace both targets and rush");
        t.Play("OP02-011");Pick(t,small);
        Check(t.Them.Board.Single()==big,"Vista checks modified power");

        t=new("OP02-001");t.Play("OP02-008");var jozu=t.Us.Board.Single();
        Check(!Attacks(t,jozu),"Jozu needs DON");Attach(t,jozu);Check(Attacks(t,jozu),"Jozu gains rush");
        t.Us.Life.Add("OP02-011");Check(!Attacks(t,jozu),"Jozu loses rush at 3 life");

        t=new("OP02-001");t.Play("OP02-010");t.Us.Hand=["OP02-010","OP02-015","OP02-016","OP02-011"];
        t.Do("activate");t.Do("restSelf");
        Check(t.Moves.Where(a=>a.Hand>=0).Select(a=>a.Hand).Order().SequenceEqual([1,2]),"Dogura excludes its own name, cost and color");
        t.Do("deploy",a=>a.Hand==1);var dog=t.Us.Board.First();
        t.Do("activate");t.Do("restSelf");Pick(t,dog);
        Check(dog.TurnPower==3000,"Makino buff");
    }
}
