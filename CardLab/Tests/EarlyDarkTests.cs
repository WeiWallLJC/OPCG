using Table=CardLab.StarterTwentyTests.Table;
namespace CardLab;

internal static partial class EarlyDarkTests
{
    static void Check(bool ok,string why)
    {
        if(!ok)throw new InvalidOperationException("EarlyDark: "+why);
    }

    public static void Run()
    {
        foreach(string id in EarlyDark.Ids)Check(CardLibrary.Current.Value.Ready.ContainsKey(id),id+" registered");
        Navy();
        Pillars();
        Kingdoms();
    }
    static void Kingdoms()
    {
        var t=new Table("OP04-039");
        var rival=t.Spawn(t.Them,"ST01-003",true);
        t.Play("OP04-096");t.Play("OP04-082");t.Do("select",m=>m.Amount==0);t.Do("effect");
        Check(t.Moves.Any(m=>m.Kind=="attack" && m.Target==rival.Uid) &&
            t.Moves.All(m=>m.Kind!="attack" || m.Target!=2),"Coliseum grants rush only against characters");
        t=new Table();
        var victim=t.Spawn(t.Them,"ST01-003");
        var actor=t.Spawn(t.Us,"OP04-086");
        t.Play("OP04-080");t.Do("select",a=>a.Target==actor.Uid);
        Check(t.Moves.Any(m=>m.Kind=="attack" && m.Source==actor.Uid && m.Target==victim.Uid),"attack active characters granted to selected ally");
        t.Do("attach",m=>m.Source==actor.Uid);
        t.Do("attack",m=>m.Source==actor.Uid && m.Target==victim.Uid);t.Do("pass");t.Do("resolve");
        t.Do("effect");t.Do("discard",m=>m.Hand==0);t.Do("discard");
        Check(t.Us.Trash.Count==2 && t.Us.Hand.Count==0 && t.Them.Board.Count==0,"Chinjao filters after a battle KO");

        t=new Table();
        var kyros=t.Spawn(t.Them,"OP04-082",true);
        t.Them.Stage=new(t.S.Next++,"OP04-096",1){Pool=t.Them.Don};
        t.Do("attack",m=>m.Target==kyros.Uid);t.Do("pass");t.Do("resolve");
        Check(t.Moves.Count(m=>m.Kind=="saveRest")==2,"Kyros can rest leader or named stage");
        t.Do("saveRest",m=>m.Target==t.Them.Stage.Uid);
        Check(t.Them.Stage.Rested && t.Them.Board.Contains(kyros) && !t.Them.Leader.Rested,"Kyros stays after battle");

        t=new Table();
        var before=t.Spawn(t.Us,"ST01-003");
        t.Play("OP04-083");t.Do("effect");t.Do("effect");t.Do("discard",m=>m.Hand==0);t.Do("discard");
        var after=t.Spawn(t.Us,"ST01-003");
        t.Do("end");
        void TriggerKO(Piece target){
            t.S.Phase="trigger";t.S.Actor=1;t.S.Owner=0;t.S.RevealedToOwner="OP02-117";
            t.Do("trigger");t.Do("select",a=>a.Target==target.Uid);
        }
        Check(before.EffectShieldThrough==t.S.Turn && after.EffectShieldThrough==0,"Sabo only protects the current board");
        t.Them.Hand=["OP02-119"];t.Do("play");t.Do("select",m=>m.Target==before.Uid);
        t.Them.Hand=["OP02-119"];t.Do("play");t.Do("select",m=>m.Target==after.Uid);
        Check(t.Us.Board.Contains(before) && !t.Us.Board.Contains(after),"Sabo prevents effect KO on protected card");
        t.Do("end");
        Check(before.EffectShieldThrough==0,"Sabo protection expires at next own turn");
        TriggerKO(before);
        Check(!t.Us.Board.Contains(before),"Sabo expired");

        t=new Table();
        var luffy=t.Spawn(t.Us,"OP04-090",true);
        t.Us.Trash=["ST01-003","ST01-004","ST01-005","ST01-011","ST01-012","OP03-088","OP03-090"];
        t.Do("activate",m=>m.Source==luffy.Uid);t.Do("orderTrash",m=>m.Amount==6);t.Do("decline");
        Check(t.Us.Trash.Count==7 && !luffy.Used,"cancelling ordered payment is atomic");
        t.Do("activate",m=>m.Source==luffy.Uid);
        foreach(int i in new[]{6,2,3,4,5,1,7})t.Do("orderTrash",m=>m.Amount==i);
        t.Do("readySelf");
        Check(!luffy.Rested && luffy.Frozen && t.Us.Draw[6]=="OP03-088" && t.Us.Trash.Count==0,"seven-card bottom order and restand");
        luffy.Rested=true;t.Do("end");t.Do("end");
        Check(luffy.Rested && !luffy.Frozen,"Luffy skips his next refresh only");

        foreach(int starting in new[]{13,14}){
            t=new Table();var ally=t.Spawn(t.Us,"OP04-080");
            t.Us.Trash=Enumerable.Repeat("ST01-003",starting).ToList();
            t.Play("OP04-093");t.Do("select",m=>m.Target==ally.Uid);
            Check(ally.TurnPower==6000 && ally.DoubleAttack==(starting==14),"King Kong Gun includes itself and buffs the same target");
            t=new Table();var six=t.Spawn(t.Them,"OP02-099");
            t.Us.Trash=Enumerable.Repeat("ST01-003",starting).ToList();
            t.Play("OP04-094");
            Check(t.Moves.Any(m=>m.Target==six.Uid)==(starting==14),"Trueno Bastardo threshold");
            t=new Table();t.Them.Hand=["OP04-095"];t.Them.Trash=Enumerable.Repeat("ST01-003",starting).ToList();
            t.Do("attack");t.Do("pass");t.Do("counterEvent");t.Do("select",m=>m.Target==2);
            Check(t.S.Fight!.Boost==(starting==14?4000:2000),"Barrier threshold");
        }
        t=new Table();
        t.Play("OP04-097");t.Do("noLife");
        var animal=t.Spawn(t.Them,"ST01-003");
        t.Play("OP04-097");
        Check(!t.Moves.Any(m=>m.Kind=="addBottom"),"Otama only allows top life");
        t.Do("addTop");
        Check(t.Them.Life[^1]==animal.Id && t.Them.FaceUp?.Contains(2)==true,"Otama face-up life");
        t=new Table();
        var kin=t.Spawn(t.Us,"OP04-102",true);
        t.Do("activate",m=>m.Source==kin.Uid);t.Do("takeLife",m=>m.Target==0);t.Do("readySelf");
        Check(t.Us.Active==9 && t.Us.Hand.Single()=="ST01-003" && !kin.Rested && kin.Used,"Kin'emon pays one DON and takes bottom life");
        t=new Table();
        var hera=t.Spawn(t.Us,"OP04-111");
        var olin=t.Spawn(t.Us,"OP04-099",true);
        Check(t.Moves.All(m=>m.Kind!="activate" || m.Source!=hera.Uid),"Hera cannot trash herself");
        t.Spawn(t.Us,"OP04-113");
        t.Do("activate",m=>m.Source==hera.Uid);t.Do("trashAlly");t.Do("select",m=>m.Target==olin.Uid);
        Check(hera.Rested && !olin.Rested && t.Us.Trash.SequenceEqual(["OP04-113"]),"Hera pays another Homies and recognizes Olin alias");
        t=new Table();t.S.Phase="trigger";t.S.Owner=1;t.S.RevealedToOwner="OP04-099";
        Check(!t.Moves.Any(m=>m.Kind=="trigger"),"Olin requires at most one life to enter");
        t.Us.Life.RemoveAt(0);t.Do("trigger");
        Check(t.Us.Board.Single().Id=="OP04-099","Olin can trigger at one life");
        t=new Table();t.Us.Life.RemoveAt(0);
        var large=t.Spawn(t.Them,"OP02-096");
        var small=t.Spawn(t.Them,"OP02-116");
        t.Play("OP04-112");
        Check(t.Moves.All(m=>m.Target!=large.Uid),"Yamato uses combined life before healing");
        t.Do("select",m=>m.Target==small.Uid);t.Do("heal",m=>m.Target==1);
        Check(!t.Them.Board.Contains(small) && t.Us.Life.Count==2,"Yamato first KOs then heals");
    }

    static void Pillars()
    {
        var t=new Table();
        t.Us.Trash=["OP03-088","ST01-003","OP03-090"];
        t.Play("OP03-092");
        Check(t.Moves.Count(m=>m.Kind=="orderTrash")==2,"only CP cards pay");
        t.Do("orderTrash",m=>m.Amount==3);
        Check(t.Us.Trash.Count==3 && t.Moves.Single(m=>m.Kind=="orderTrash").Amount==1,
            "stable positions and no duplicate payment");
        t.Do("orderTrash");t.Do("effect");
        Check(t.Us.Trash.SequenceEqual(["ST01-003"]) && t.Us.Draw.Take(2).SequenceEqual(["OP03-088","OP03-090"]) &&
            t.Moves.Any(m=>m.Kind=="attack" && m.Source==t.Us.Board.Single().Uid),"Lucci ordered payment and rush");
        t=new Table();
        t.Play("OP03-083");t.Do("effect");t.Do("search",a=>a.Targets?.SequenceEqual([1,3])==true);
        Check(t.Us.Trash.Count==2 && t.Us.Hand.Count==0 && t.Us.Trash.Contains("ST01-012") && t.Us.Trash.Contains("ST01-005"),
            "Corgy mills only selected cards");
        t.Do("bottom",m=>m.Amount==1);t.Do("bottom",m=>m.Amount==1);
        Check(t.Us.Draw.Count==3 && t.S.Phase=="main","unselected cards ordered on bottom");
        t=new Table("OP03-076");
        t.Us.Draw=["ST01-003","OP03-088","OP03-092","OP03-094","ST01-003","OP03-090"];
        t.Play("OP03-094");t.Do("effect");
        Check(t.Moves.Where(a=>a.Kind=="playSeen").Select(a=>a.Amount).Order().SequenceEqual([0,1,5]),
            "top-five deployment limits CP, cost and type");
        t.Do("playSeen",a=>a.Amount==1);
        Check(t.Us.Board.Single().Id=="OP03-090" && t.Us.Draw.Count==1 && t.Us.Trash.Count==5,"remaining four trashed plus event");
        t=new Table();
        var blank=t.Spawn(t.Them,"OP02-116");
        var silenced=t.Spawn(t.Them,"OP03-088");silenced.Silenced=true;
        t.Play("OP03-091");
        Check(t.Moves.All(a=>a.Target!=silenced.Uid),"silencing does not remove printed text");
        t.Do("select",a=>a.Target==blank.Uid);
        Check(blank.TurnCost==-3,"printed vanilla to zero");
        t=new Table("OP03-099");
        t.Do("attach");t.Do("attack");t.Do("inspectLife",m=>m.Target==1);t.Do("placeLife",m=>m.Amount==0);t.Do("effect");
        Check(t.Them.Life[0]=="ST01-004" && t.Us.Leader.CombatPower==1000,"Katakuri moves enemy life before gaining power");
        t=new Table();
        var own=t.Spawn(t.Us,"OP03-113");
        var rival=t.Spawn(t.Them,"OP03-110");
        t.Play("OP03-123");
        Check(t.Moves.Count(m=>m.Target==own.Uid || m.Target==rival.Uid)==4,"both owners, both life edges");
        t.Do("addBottom",m=>m.Target==own.Uid);
        Check(t.Us.Life[0]==own.Id && t.Us.FaceUp?.Contains(0)==true && !t.Us.Board.Contains(own),"face-up bottom life");
        t=new Table();
        t.S.Owner=1;t.S.Phase="trigger";t.S.RevealedToOwner="OP03-108";t.Us.Hand=["ST01-003"];
        t.Do("trigger");t.Do("discardCost");t.Do("playTrigger");
        Check(t.Us.Board.Single().Id=="OP03-108" && t.Us.Trash.SequenceEqual(["ST01-003"]),"trigger paid and entered exactly once");
    }

    static void Navy()
    {
        var t=new Table("OP02-093");
        var unit=t.Spawn(t.Them,"ST01-003");
        Check(!t.Moves.Any(a=>a.Kind=="activate"),"Smoker requires attached DON!!");
        t.Do("attach",a=>a.Source==t.Us.Leader.Uid);
        t.Do("activate");t.Do("select",a=>a.Target==unit.Uid);t.Do("effect");
        Check(unit.TurnCost==-1 && t.Us.Leader.TurnPower==1000 && !t.Moves.Any(a=>a.Kind=="activate"),
            "Smoker checks zero after cost reduction, once per turn");

        t=new Table("OP02-093");
        var expensive=t.Spawn(t.Them,"OP02-096");
        t.Do("attach",a=>a.Source==1);t.Do("activate");t.Do("select",a=>a.Target==expensive.Uid);t.Do("unmet");
        Check(t.Us.Leader.TurnPower==0,"no zero-cost character, no buff");
        t=new Table();
        var four=t.Spawn(t.Them,"OP02-096");
        var six=t.Spawn(t.Them,"OP02-099");
        t.Play("OP02-121");
        Check(t.Moves.Any(a=>a.Target==four.Uid)&&!t.Moves.Any(a=>a.Target==six.Uid),"Kuzan aura before on-play KO");
        t.Do("select",a=>a.Target==four.Uid);
        Check(!t.Them.Board.Contains(four) && t.Them.Board.Contains(six) && six.TurnCost==0,
            "continuous costs do not mutate field pieces");
        t=new Table();
        var isuka=t.Spawn(t.Us,"OP02-094");
        var first=t.Spawn(t.Them,"ST01-003",true);
        var second=t.Spawn(t.Them,"ST01-003",true);
        t.Do("attach",a=>a.Target==isuka.Uid);
        void Attack(Piece from,Piece to){
            t.Do("attack",a=>a.Source==from.Uid && a.Target==to.Uid);
            t.Do("pass");t.Do("resolve");
        }
        Attack(isuka,first);t.Do("readySelf");
        Check(!isuka.Rested && isuka.Reacted,"victorious attack readies Isuka");
        Attack(isuka,second);
        Check(isuka.Rested && t.S.Phase=="main","Isuka only once");
        t=new Table();
        isuka=t.Spawn(t.Us,"OP02-094");
        var jango=t.Spawn(t.Them,"OP02-100",true);
        t.Spawn(t.Them,"OP02-111");
        t.Do("attach",a=>a.Target==isuka.Uid);Attack(isuka,jango);
        Check(isuka.Rested && t.Them.Board.Contains(jango) && t.S.Phase=="main","protection prevents a KO response");
        t=new Table();
        var defended=t.Spawn(t.Them,"ST01-003",true);
        t.Them.Hand=["OP02-118","ST01-003"];
        t.Do("attack",a=>a.Target==defended.Uid);t.Do("pass");t.Do("counterEvent");t.Do("discardCost");
        t.Do("select",a=>a.Target==defended.Uid);t.Do("resolve");
        Check(t.Them.Board.Contains(defended) && t.Them.Hand.Count==0 && t.S.Fight==null,"single-battle KO shield");
        var next=t.Spawn(t.Us,"OP02-116");Attack(next,defended);
        Check(!t.Them.Board.Contains(defended),"shield expires with combat");

    }
}
