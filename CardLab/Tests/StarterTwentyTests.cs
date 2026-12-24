namespace CardLab;

internal static class StarterTwentyTests
{
    static void Check(bool ok,string why)
    {
        if(!ok)throw new InvalidOperationException("ST19–28: "+why);
    }

    internal sealed class Table
    {
        public readonly State S=new(){Turn=7,Phase="main"};
        readonly Referee game;
        public Side Us=>S.Sides[0];
        public Side Them=>S.Sides[1];
        public Choice[] Moves=>game.Legal();
        public Table(string leader="ST01-001")
        {
            game=new(CardLibrary.Current.Value.Ready,S);
            Us.Leader=new(1,leader,0);
            Them.Leader=new(2,"ST02-001",0);
            for(int i=0;i<2;i++){
                var p=S.Sides[i];
                p.Life=["ST01-003","ST01-004"];
                p.Draw=["ST01-003","ST01-004","ST01-005","ST01-011","ST01-012"];
                p.Bind(new(i));
                var pool=p.Don!;
                pool.Move(S,i,"deck","active",pool.Ids("deck"));
            }
        }
        public Piece Spawn(Side side,string id,bool rested=false)
        {
            var u=new Piece(S.Next++,id,1){Pool=side.Don,Rested=rested};
            side.Board.Add(u);
            return u;
        }
        public void Do(string kind,Func<Choice,bool>? test=null,int[]? don=null)
        {
            var moves=Moves;
            Check(moves.DistinctBy(m=>m.Key).Count()==moves.Length,"duplicate action keys");
            var matches=moves.Where(m=>m.Kind==kind && (test==null || test(m))).ToArray();
            Check(matches.Length==1,"expected one "+kind+", got "+string.Join(", ",moves.Select(m=>m.Key)));
            game.Apply(Referee.Specify(matches[0],don));
            Us.Don!.Audit(0,Us);Them.Don!.Audit(1,Them);
        }
        public void Play(string id)
        {
            Us.Hand.Add(id);
            Do("play",a=>a.Hand==Us.Hand.Count-1);
        }
    }

    public static void Run()
    {
        var t=new Table("ST06-001");
        t.Us.Hand=["ST06-008","ST27-002","ST19-001","ST01-003"];
        t.Play("ST19-002");
        Check(t.Moves.Single(m=>m.Kind=="discardCost").Targets!.SequenceEqual([0,2]),
            "only a pair of black Navy cards can pay");
        t.Do("discardCost");t.Do("effect");
        Check(t.Us.Trash.Order().SequenceEqual(["ST06-008","ST19-001"]) && t.Us.Hand.Count==5 &&
            t.Us.Draw.Count==2,"pay two, then draw three");

        t=new();
        var small=t.Spawn(t.Us,"ST20-003",true);
        t.Spawn(t.Us,"ST20-001",true);t.Spawn(t.Us,"ST01-003",true);
        t.Play("ST20-004");
        Check(t.Moves.Single(m=>m.Kind=="takeLife").Target==1,"only top life can pay");
        t.Do("takeLife");
        Check(t.Moves.Single(m=>m.Target>=0).Target==small.Uid,"only a small rested Big Mom ally");
        t.Do("select",m=>m.Target==small.Uid);
        Check(!small.Rested && t.Us.Hand.Single()=="ST01-004" && t.Us.Life.Single()=="ST01-003","life paid before ready");

        t=new("ST21-001");
        t.Play("ST21-015");
        var zoro=t.Us.Board.Single();
        Check(!t.Moves.Any(m=>m.Kind=="activate" || m.Kind=="attack" && m.Source==zoro.Uid),"DON and rush gates");
        t.Do("attach",m=>m.Target==1);
        t.Do("activate",m=>m.Source==1);
        Check(t.Moves.All(m=>m.Target<0 || m.Target==zoro.Uid),"leader cannot give rested DON to itself");
        t.Do("attachRested",m=>m.Amount==2,[2,4]);
        Check(zoro.Attached==2 && t.Moves.Any(m=>m.Kind=="attack" && m.Source==zoro.Uid) &&
            !t.Moves.Any(m=>m.Kind=="activate" && m.Source==1),"two rested DON unlock rush only once");
        t.Play("ST21-003");
        t.Do("select",m=>m.Target==zoro.Uid);
        Check(zoro.Unblockable,"Sanji uses current power including attached DON");

        t=new();
        var own=t.Spawn(t.Us,"ST01-012");var enemy=t.Spawn(t.Them,"ST01-003");
        t.Spawn(t.Them,"ST19-001");
        t.Us.Hand=["ST22-011","OP16-004","ST01-003"];
        t.Play("ST22-017");t.Do("reveal");t.Do("effect");
        Check(t.Moves.Where(m=>m.Target>=0).Select(m=>m.Target).Order().SequenceEqual([own.Uid,enemy.Uid]),
            "Fire Fist accepts characters on either side at cost five or less");
        t.Do("select",m=>m.Target==enemy.Uid);
        Check(t.Them.Draw[0]==enemy.Id && !t.Them.Board.Contains(enemy) && t.Us.ShownHand?.Count==2 &&
            t.Us.Hand.Count==4,"reveal, draw and move to owner's deck bottom");

        t=new("OP17-020");
        var weak=t.Spawn(t.Them,"ST01-003");weak.TurnPower=6000;
        t.Spawn(t.Them,"ST01-012").TurnPower=-5000;
        t.Us.Hand=["ST01-003"];
        t.Play("ST23-003");t.Do("discardCost");
        Check(t.Moves.Single(m=>m.Target>=0).Target==weak.Uid,"Beckman checks base power");
        t.Do("select",m=>m.Target==weak.Uid);
        Check(t.Them.Trash.Single()==weak.Id && t.Us.Hand.Count==0,"KO after paid discard");

        t=new("ST02-001");
        var victim=t.Spawn(t.Them,"ST01-012");
        t.Play("ST24-005");t.Do("select",m=>m.Target==victim.Uid);t.Do("effect");
        Check(victim.Rested && t.Us.Active==5 && t.S.AtEnd?.Count==1,"Drake's DON waits until turn end");
        t.Do("end");t.Do("select",m=>m.Amount==1);
        Check(t.S.Owner==1 && t.Us.Active==6 && t.Us.Rested==4,"ready one DON before changing turns");

        foreach(bool twoLarge in new[]{false,true}){
            t=new();
            var blocker=t.Spawn(t.Us,"ST25-005");
            t.Spawn(t.Us,"ST01-012").TurnCost=-4;
            t.Spawn(t.Us,twoLarge?"ST19-001":"ST25-001").TurnCost=5;
            t.S.Owner=1;t.S.Phase="block";t.S.Fight=new(2,1);
            Check(t.Moves.Any(m=>m.Kind=="block" && m.Source==blocker.Uid)==twoLarge,"printed costs control blocker");
            if(twoLarge){
                t.Do("block",m=>m.Source==blocker.Uid);
                Check(blocker.Rested && t.S.Fight?.To==blocker.Uid,"Mohji actually blocks");
            }
        }

        t=new();
        t.Do("attach",m=>m.Target==1,don:[10]);t.Play("ST26-003");
        t.Do("returnDon",don:[10,1]);
        Check(t.Us.Leader.Attached==0 && t.Us.Total==8 && t.Us.Rested==2,"return attached and rested DON together");
        t.Do("addDon",m=>m.Amount==1);
        Check(t.Us.Active==7 && t.Us.Total==9,"Robin adds active DON");

        t=new();
        var devon=t.Spawn(t.Us,"ST27-002");
        t.Do("activate",m=>m.Source==devon.Uid);t.Do("trashSelf");t.Do("unmet");
        Check(t.Us.Trash.Single()==devon.Id && t.Us.Hand.Count==0 && t.S.Phase=="main","trashing self is not KO");

        foreach(int life in new[]{3,4}){
            t=new("OP16-079");
            t.Them.Life=Enumerable.Repeat("ST01-003",life).ToList();
            t.S.Owner=1;t.S.Phase="trigger";t.S.RevealedToOwner="ST28-003";
            t.Do("trigger");t.Do(life==3?"playTrigger":"unmet");
            Check(t.Us.Board.Count==(life==3?1:0) && t.Us.Trash.Count==(life==3?0:1) &&
                t.S.Actor==1 && t.S.Phase=="main","Kin'emon checks opposing life at the three-life boundary");
        }
        Console.WriteLine("PASS ST19–28 costs, choices, timing, keywords and trigger conditions");
    }
}
