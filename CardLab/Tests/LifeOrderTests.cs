using System.Text.Json;
using Table = CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class LifeOrderTests
{
    const string Newgate="ST13-004", Makino="ST13-012", Yamato="ST13-016", Flame="ST13-017",
        Ace="ST13-011", Sabo="ST13-007", Luffy="ST13-014", Kid="ST10-013", Added="ST12-012";

    static void Check(bool ok,string why)
    {
        if(!ok)throw new InvalidOperationException("ST13 life order: "+why);
    }

    static JsonElement View(Table t,int seat)
    {
        var game=new Referee(CardLibrary.Current.Value.Ready,t.S);
        return JsonSerializer.SerializeToElement(game.Project(seat,0,false,t.Moves),Wire.Json);
    }

    static JsonElement[] Known(Table t,int seat)=>View(t,seat).GetProperty(seat==1?"other":"me")
        .GetProperty("knownLife").EnumerateArray().ToArray();

    static void Private(Table t,params string[] ids)
    {
        foreach(int seat in new[]{1,-1}){
            string view=View(t,seat).GetRawText();
            Check(ids.All(id=>!view.Contains(id,StringComparison.Ordinal)),"unseen Life card leaked to another viewer");
        }
    }

    static void AllVisible(Table t)
    {
        string view=View(t,0).GetRawText();
        Check(t.Us.Life.All(id=>view.Contains(id,StringComparison.Ordinal)),"owner cannot see all Life cards");
    }

    static void Options(Table t,string kind,params int[] positions)
    {
        var moves=t.Moves;
        Check(t.S.Actor==0 && t.S.Phase=="effect" && moves.All(a=>a.Kind==kind) &&
            moves.Select(a=>a.Amount).Order().SequenceEqual(positions),
            $"expected {kind} at {string.Join(",",positions)}, got {string.Join(",",moves.Select(a=>a.Key))}");
    }

    static void Move(Table t,string kind,int amount)
    {
        t.S.Events.Clear();
        t.Do(kind,a=>a.Amount==amount);
    }

    static void MainPhase(Table t,int owner=0)=>Check(t.S.Phase=="main" && t.S.Owner==owner && t.S.Actor==owner &&
        t.S.Fight==null && t.S.Queue.Count==0 && t.S.Flow==null && t.S.Look==null && t.S.LifeLook==null,
        "pending effect did not return to main");

    public static void Run()
    {
        NewgateLife();
        YamatoLife();
        TakeAndOrder();
        CounterOrder();
        TriggerSwap();
    }

    static void NewgateLife()
    {
        var t=new Table();
        // Side.Life stores bottom first. Choices count from the top.
        t.Us.Life=[Ace,Sabo,Luffy,Kid];
        t.Us.FaceUp=[3];t.Us.KnownLife=[1];t.Us.KnownToRival=[0];
        t.Us.Draw.Add(Added);
        int count=t.Us.Draw.Count;
        t.Play(Newgate);
        Check(t.Moves is [{Kind:"effect"}],"healing is mandatory");
        t.Do("effect");
        Check(t.Us.Draw.Count==count-1 && t.Us.Life is [Ace,Sabo,Luffy,Kid,Added] &&
            t.Moves is [{Kind:"effect"}],"new Life card must be present before inspecting");
        Private(t,Added,Luffy);
        t.Do("effect");
        Options(t,"lifeToTop",1,2,3,4,5);
        AllVisible(t);Private(t,Added,Luffy);
        Move(t,"lifeToTop",3);
        Check(t.Us.Draw.Count==count && t.Us.Draw[^1]==Luffy && t.Us.KnownTop>0 &&
            !t.Us.PublicTop && t.Us.Hand.Count==0 && t.Us.Life is [Ace,Sabo,Kid,Added],
            "one hidden card goes to deck top, not hand");
        Options(t,"orderLife",1,2,3,4);
        AllVisible(t);Private(t,Luffy,Added);
        Move(t,"orderLife",2);
        Options(t,"orderLife",1,3,4);
        Move(t,"orderLife",4);
        Options(t,"orderLife",1,3);
        Check(t.Us.Life is [Ace,Sabo,Kid,Added] && t.Us.FaceUp is [2],
            "partial picks must not change positions or face-up markers");
        Private(t,Luffy,Added);
        Move(t,"orderLife",1);
        MainPhase(t);
        Check(t.Us.Life is [Sabo,Added,Ace,Kid] && t.Us.FaceUp is [3],
            "last card automatic, face-up card follows its new position");
        Check(Known(t,0).Select(x=>x.GetProperty("id").GetString()).SequenceEqual([Kid,Ace,Added,Sabo]),
            "owner knows chosen order");
        foreach(int seat in new[]{1,-1}){
            var visible=Known(t,seat);
            Check(visible.Length==1 && visible[0].GetProperty("id").GetString()==Kid &&
                visible[0].GetProperty("position").GetInt32()==1 && visible[0].GetProperty("faceUp").GetBoolean(),
                "old face-down positions must no longer be public or known to opponent");
        }
        Private(t,Luffy,Added);

        t=new();t.Us.Life.Clear();t.Us.Draw.Add(Added);
        t.Play(Newgate);t.Do("effect");t.Do("effect");
        Options(t,"lifeToTop",1);Move(t,"lifeToTop",1);
        Check(t.Us.Life.Count==0 && t.Us.Draw[^1]==Added && t.Us.Hand.Count==0,
            "at zero Life put the new card back on deck");
        MainPhase(t);
    }

    static void YamatoLife()
    {
        foreach(int count in new[]{0,1,2}){
            var t=new Table();
            t.Us.Life=[..new[]{Ace,Sabo}.Take(count)];
            int deck=t.Us.Draw.Count;
            t.Play(Yamato);t.Do("effect");
            if(count>0){
                Options(t,"lifeToTop",Enumerable.Range(1,count).ToArray());
                AllVisible(t);Private(t,Ace,Sabo);
                Move(t,"lifeToTop",1);
                Check(t.Us.Draw[^1]==(count==2?Sabo:Ace),"Yamato puts selected card on deck");
            }
            MainPhase(t);
            Check(t.Us.Draw.Count==deck+(count==0?0:1) && t.Us.Life.Count==Math.Max(0,count-1) &&
                t.Moves.Any(a=>a.Kind=="attack" && a.Source==t.Us.Board.Single().Uid),
                "Yamato still has Rush at empty Life or after ordering");
        }

        var duplicate=new Table();
        duplicate.Us.Life=[Ace,Sabo,Ace,Luffy];
        duplicate.Us.FaceUp=[0,1];
        duplicate.Play(Yamato);duplicate.Do("effect");
        Move(duplicate,"lifeToTop",1);
        Options(duplicate,"orderLife",1,2,3);
        Move(duplicate,"orderLife",3);
        Options(duplicate,"orderLife",1,2);
        Move(duplicate,"orderLife",1);
        MainPhase(duplicate);
        Check(duplicate.Us.Life is [Sabo,Ace,Ace] && duplicate.Us.FaceUp!.Order().SequenceEqual([0,2]),
            "duplicate printings retain the orientation of their own physical copy");
    }

    static void TakeAndOrder()
    {
        foreach(int edge in new[]{0,1}){
            var t=new Table();
            t.Us.Life=[Ace,Sabo,Luffy,Kid];
            int deck=t.Us.Draw.Count;
            t.Play(Makino);
            Check(t.Moves.Count(a=>a.Kind=="takeLife")==2 && t.Moves.Any(a=>a.Kind=="decline"),
                "Makino can pay either edge or stop");
            Private(t,Ace,Sabo,Luffy,Kid);
            t.Do("takeLife",a=>a.Target==edge);
            Check(t.Us.Hand.Single()==(edge==0?Ace:Kid) && t.Us.Life.Count==3 &&
                t.Moves is [{Kind:"effect"}],"pay before inspecting the remaining cards");
            t.Do("effect");Options(t,"orderLife",1,2,3);
            AllVisible(t);Private(t,Ace,Sabo,Luffy,Kid);
            Move(t,"orderLife",3);Options(t,"orderLife",1,2);
            Move(t,"orderLife",1);
            MainPhase(t);
            Check(t.Us.Draw.Count==deck && (edge==0?t.Us.Life is [Luffy,Kid,Sabo]:t.Us.Life is [Sabo,Luffy,Ace]),
                "reorder only the remaining Life cards, no deck placement");
            Private(t,Ace,Sabo,Luffy,Kid);
        }
        var skip=new Table();
        skip.Us.Life=[Ace,Sabo];
        skip.Play(Makino);skip.Do("decline");
        MainPhase(skip);
        Check(skip.Us.Hand.Count==0 && skip.Us.Life is [Ace,Sabo] && Known(skip,0).Length==0,
            "declining Makino never reveals Life");
        var last=new Table();
        last.Us.Life=[Sabo];last.Play(Makino);last.Do("takeLife");last.Do("effect");
        MainPhase(last);
        Check(last.Us.Hand is [Sabo] && last.Us.Life.Count==0,"taking last Life needs no reordering");
    }

    static Table OpposingAttack()
    {
        var t=new Table();
        t.S.Owner=t.S.Actor=1;
        t.Us.Life=[Ace,Sabo,Luffy];
        t.Do("attack",a=>a.Source==t.Them.Leader.Uid && a.Target==t.Us.Leader.Uid);
        t.Do("pass");
        return t;
    }

    static void CounterOrder()
    {
        foreach(bool boost in new[]{false,true}){
            var t=OpposingAttack();
            t.Us.Hand=[Flame];
            int deck=t.Us.Draw.Count;
            t.Do("counterEvent");
            t.Do("select",a=>boost?a.Target==t.Us.Leader.Uid:a.Targets is []);
            int power=boost?4000:0;
            Check(t.S.Fight?.Boost==power && t.Moves is [{Kind:"effect"}] && Known(t,0).Length==0,
                "optional combat boost resolves before inspection");
            t.Do("effect");Options(t,"orderLife",1,2,3);
            AllVisible(t);Private(t,Ace,Sabo,Luffy);
            Move(t,"orderLife",2);Options(t,"orderLife",1,3);
            Check(t.Us.Life is [Ace,Sabo,Luffy] && t.S.Fight?.Boost==power,"same battle while reordering");
            Move(t,"orderLife",3);
            Check(t.S.Phase=="counter" && t.S.Actor==0 && t.S.Fight?.Boost==power &&
                t.Us.Life is [Luffy,Ace,Sabo] && t.Us.Draw.Count==deck && t.Us.Trash is [Flame] &&
                t.Us.Rested==2,"resume the same battle after ordering even when no target was chosen");
            Private(t,Ace,Sabo,Luffy);
        }
        var empty=OpposingAttack();
        empty.Us.Life.Clear();empty.Us.Hand=[Flame];
        empty.Do("counterEvent");empty.Do("select",a=>a.Target==empty.Us.Leader.Uid);empty.Do("effect");
        Check(empty.S.Phase=="counter" && empty.S.Fight?.Boost==4000,"zero Life preserves boost without ordering");
    }

    static void TriggerSwap()
    {
        foreach(int edge in new[]{-1,0,1}){
            var t=OpposingAttack();
            t.Us.Life.Add(Flame);t.Us.Hand=[Added];
            t.Do("resolve");t.Do("trigger");
            Check(t.Moves.Count(a=>a.Kind=="takeLife")==2 && t.Moves.Any(a=>a.Kind=="decline"),
                "trigger offers a Life cost, not a view of the Life area");
            if(edge<0){
                t.Do("decline");
                Check(t.Us.Hand is [Added] && t.Us.Life is [Ace,Sabo,Luffy],"declined trigger cost");
            }else{
                t.Do("takeLife",a=>a.Target==edge);
                Check(t.Us.Hand[1]==(edge==0?Ace:Luffy) && t.Moves.All(a=>a.Kind=="handLife") &&
                    t.Moves.Select(a=>a.Hand).Order().SequenceEqual([-1,0,1]),"may replace with any one card or none");
                t.Do("handLife",a=>a.Hand==(edge==0?0:-1));
                Check(edge==0?t.Us.Life is [Sabo,Luffy,Added] && t.Us.Hand is [Ace]:
                    t.Us.Life is [Ace,Sabo] && t.Us.Hand is [Added,Luffy],"optional refill adds to top only");
            }
            MainPhase(t,1);
            Check(t.Us.Trash is [Flame] && t.Us.Active==10,"trigger never spends counter cost");
            Private(t,Ace,Sabo,Luffy,Added);
        }
    }
}
