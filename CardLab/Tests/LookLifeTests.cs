using System.Text.Json;

namespace CardLab;

internal static class LookLifeTests
{
    const string Katakuri="ST07-003",Pudding="ST07-008",Mochi="ST07-016",Hidden="ST01-012",Other="ST01-013";

    static void Check(bool ok,string reason)
    {
        if(!ok)throw new InvalidOperationException("InspectLife: "+reason);
    }

    sealed class Table
    {
        public readonly State S;
        readonly Referee game;
        public Side Us=>S.Sides[0];
        public Side Them=>S.Sides[1];
        public Choice[] Moves=>game.Legal();
        public Table(State? fork=null)
        {
            S=fork??new(){Turn=7,Phase="main"};
            game=new(CardLibrary.Current.Value.Ready,S);
            if(fork!=null)return;
            Us.Leader=new(1,"ST01-001",0);
            Them.Leader=new(2,"ST02-001",0);
            Us.Life=[Other];
            Them.Life=["ST01-002","ST01-004","ST01-005","ST01-011",Hidden];
            for(int i=0;i<2;i++){
                var side=S.Sides[i];
                side.Draw=["ST01-004","ST01-005"];
                side.Bind(new(i));
                var pool=side.Don!;
                pool.Move(S,i,"deck","active",pool.Ids("deck").Take(4).ToArray());
            }
        }
        public JsonElement View(int seat)=>JsonSerializer.SerializeToElement(game.Project(seat,0,false,Moves),Wire.Json);
        public void Do(string kind,Func<Choice,bool>? filter=null)
        {
            var moves=Moves;
            Check(moves.DistinctBy(m=>m.Key).Count()==moves.Length,"duplicate action key");
            var match=moves.Where(m=>m.Kind==kind && (filter==null || filter(m))).ToArray();
            Check(match.Length==1,"expected "+kind+", got "+string.Join(", ",moves.Select(m=>m.Key)));
            S.Events.Clear();
            game.Apply(Referee.Specify(match[0],null));
        }
        public void Play(string id=Pudding)
        {
            Us.Hand.Add(id);
            Do("play",m=>m.Hand==Us.Hand.Count-1);
        }
        public void Look(int seat)=>Do("inspectLife",m=>m.Target==seat);
        public void Place(bool bottom)=>Do("placeLife",m=>m.Amount==(bottom?0:1));
    }

    public static void Run()
    {
        var t=new Table();
        t.Them.FaceUp=[0];t.Them.KnownLife=[1];t.Them.KnownToSelf=[2];t.Them.KnownToRival=[3];
        t.Play();
        Check(t.Moves.Select(m=>m.Target).Order().SequenceEqual([-1,0,1]),"optional choice of either owner");
        Check(!t.View(0).GetRawText().Contains(Hidden),"leaked before choosing a side");
        t.Look(1);
        var peek=t.View(0).GetProperty("me").GetProperty("inspectedLife");
        Check(peek.GetProperty("seat").GetInt32()==1 && peek.GetProperty("id").GetString()==Hidden,"viewer sees rival's top");
        Check(!t.View(1).GetRawText().Contains(Hidden) && !t.View(-1).GetRawText().Contains(Hidden),
            "owner or public saw hidden identity");
        Check(t.Moves.Length==2 && t.Moves.All(m=>m.Kind=="placeLife" && m.Target==1) &&
            !JsonSerializer.Serialize(t.Moves).Contains(Hidden),"placement must be anonymous and bound to original owner");
        var fork=new Table(t.S.Copy());
        fork.Place(false);
        Check(fork.Them.Life[^1]==Hidden && fork.Them.KnownToRival!.SequenceEqual([3,4]) &&
            fork.S.LifeLook==null && fork.S.Phase=="main","return on top");
        Check(t.S.LifeLook!=null && t.Them.KnownToRival!.SequenceEqual([3]),"fork changed original");
        t.Place(true);
        Check(t.Them.Life.SequenceEqual([Hidden,"ST01-002","ST01-004","ST01-005","ST01-011"]) &&
            t.Them.FaceUp!.SequenceEqual([1]) && t.Them.KnownLife!.SequenceEqual([2]) &&
            t.Them.KnownToSelf!.SequenceEqual([3]) && t.Them.KnownToRival!.SequenceEqual([0,4]),"bottom position rotation");
        var known=t.View(0).GetProperty("other").GetProperty("knownLife").EnumerateArray();
        Check(known.Any(x=>x.GetProperty("id").GetString()==Hidden && x.GetProperty("position").GetInt32()==5),
            "viewer lost memory of bottom card");
        Check(!t.View(1).GetRawText().Contains(Hidden) && !t.View(-1).GetRawText().Contains(Hidden),
            "private knowledge became public after placement");

        t=new();
        t.Play();t.Look(0);t.Place(true);
        t.Play();t.Look(0);t.Place(false);
        Check(t.Us.KnownToSelf!.SequenceEqual([0]) && t.Us.Life.SequenceEqual([Other]) &&
            !t.View(1).GetRawText().Contains(Other),"repeated inspection of single own life");
        t=new();t.Them.FaceUp=[4];
        t.Play();t.Look(1);t.Place(true);
        Check(t.Them.FaceUp!.SequenceEqual([0]) && t.View(-1).GetRawText().Contains(Hidden),"face-up card stayed face-up");
        t=new();t.Us.Life.Clear();t.Them.Life.Clear();
        t.Play();Check(t.Moves.Length==1,"empty life cannot be inspected");t.Look(-1);
        Check(t.S.Phase=="main" && t.S.LifeLook==null && t.S.Flow==null,"skip at zero life");

        t=new();t.Play(Katakuri);t.Look(-1);t.Do("effect");
        Check(t.Us.Board.Single().Rush && t.Moves.Any(m=>m.Kind=="attack" && m.Source==t.Us.Board[0].Uid),
            "skipping inspection still grants rush when behind in life");
        t=new();t.Them.Life=[Hidden];t.Play(Katakuri);t.Look(1);t.Place(false);t.Do("unmet");
        Check(!t.Us.Board.Single().Rush && t.S.Phase=="main","no rush at tied life");

        foreach(bool skip in new[]{true,false}){
            t=new();t.S.Phase="counter";t.S.Actor=1;t.S.Fight=new(1,2);
            t.Them.Hand.Add(Mochi);t.Do("counterEvent");
            t.Look(skip?-1:0);
            if(!skip){
                Check(t.S.Flow!=null && t.Moves.All(m=>m.Kind=="placeLife"),"next effect ran before placement");
                t.Place(false);
            }
            t.Do("select",m=>m.Target==2);
            Check(t.S.Fight?.Boost==2000 && t.S.Phase=="counter" && t.S.Actor==1 && t.S.LifeLook==null,
                "counter continues after inspecting or skipping");
        }
        t=new();t.S.Phase="trigger";t.S.Actor=1;t.S.RevealedToOwner=Mochi;
        t.Do("trigger");t.Do("effect");t.Look(0);t.Place(false);
        Check(t.Them.Hand.SequenceEqual(["ST01-005"]) && t.Us.KnownToRival!.SequenceEqual([0]) &&
            t.S.Phase=="main" && t.S.Actor==0,"trigger draws first, then returns to damage resolution");
    }
}
