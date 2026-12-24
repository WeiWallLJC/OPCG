using System.Text.Json;
namespace CardLab;

internal static class DonTests
{
    static void Check(bool ok,string msg){if(!ok)throw new Exception(msg);}
    static void Deny(Action run){
        try{run();}catch(RuleException e) when(e.Code=="don"){return;}
        throw new Exception("Invalid DON payment was accepted");
    }
    public static void Run()
    {
        var setup=DuelCatalog.Build(Program.Table,true);
        var g=new Game(setup,0,18,"reverse");
        Game Take(Game game,string kind,int[]? selected=null){
            var m=game.Actions.First(x=>x.Kind==kind);
            return game.Step(game.Status.Actor,game.Revision,m.Key,donIds:selected);
        }
        g=Take(Take(g,"keep"),"keep");
        g=Take(Take(g,"end"),"end");
        g.Audit();
        var ids=g.Actions.First(a=>a.Kind=="attach").Don!.Eligible;
        Check(ids.Length==3,"three available");
        Deny(()=>Take(g,"attach",[]));
        Deny(()=>Take(g,"attach",[19]));
        Deny(()=>Take(g,"attach",[ids[0],ids[0]]));
        var a=Take(g,"attach",[ids[^1]]);
        var b=Take(g,"attach",[ids[0]]);
        Check(a.Undo()==g && b.Undo()==g,"branch");
        Deny(()=>Take(a,"attach",[ids[^1]]));
        var la=a.Export();var lb=b.Export();
        Check(la.Steps.Last().Check!=lb.Steps.Last().Check,"unique choice hash");
        Check(Game.Load(la).Observe(0).GetRawText()==a.Observe(0).GetRawText(),"restore explicit attachment");
        la.Steps.Last().DonIds![0]=ids[0];
        try{Game.Load(la);throw new Exception("accepted tampered attachment");}catch(RuleException){}
        var refreshed=Take(Take(a,"end"),"end");refreshed.Audit();
        var cards=refreshed.Observe(-1).GetProperty("me").GetProperty("don");
        var returned=cards.EnumerateArray().Single(x=>x.GetProperty("uid").GetInt32()==ids[^1]);
        Check(returned.GetProperty("zone").GetString()=="active","refresh same UID");
        PhysicalCosts(setup);
        Console.WriteLine("PASS unique DON, invalid spend, KO, explicit reactivation, replay integrity");
    }

    static void PhysicalCosts(Setup input)
    {
        var cards=input.Cards.ToDictionary(c=>c.Id);
        // Reuse a complete effect definition under a new ID. The engine must not recognize a card by number.
        cards["ALTERNATE"]=cards["OP17-029"] with {Id="ALTERNATE"};
        var s=new State{Turn=5,Phase="main"};
        var p=s.Sides[0];var o=s.Sides[1];
        p.Leader=new(1,"OP17-020",0);o.Leader=new(2,"OP16-001",0);
        o.Board.Add(new(30,"OP01-036",1));p.Hand.Add("ALTERNATE");
        p.Bind(new DonPool(0));o.Bind(new DonPool(1));
        p.Don!.Move(s,0,"deck","active",[1,2,3,4,5,6,7]);
        var r=new Referee(cards,s);
        var play=r.Legal().Single(x=>x.Kind=="play");
        Deny(()=>Referee.Specify(play,[3,4,5,5]));
        Deny(()=>Referee.Specify(play,[1,2,3,8]));
        r.Apply(Referee.Specify(play,[7,5,3,1]));
        var activate=r.Legal().Single(x=>x.Amount==1);
        Check(activate.Don?.Zone=="rested","reactivation window");
        Deny(()=>Referee.Specify(activate,[2]));
        r.Apply(Referee.Specify(activate,[5]));
        r.Apply(r.Legal().Single(x=>x.Target==30));
        Check(o.Board.Single().Rested && p.Don.Ids("active").Contains(5),"reactivate one and rest enemy");
        var own=p.Board.Single();
        r.Apply(Referee.Specify(r.Legal().Single(x=>x.Kind=="attach" && x.Target==own.Uid),[5]));
        Check(own.Attached==1 && p.Don.On(own.Uid)==1,"attach specific DON");
        own.Rested=true;
        s.Actor=s.Owner=1;s.Turn=6;
        r.Apply(r.Legal().Single(x=>x.Kind=="attack" && x.Target==own.Uid));
        r.Apply(r.Legal().Single(x=>x.Kind=="pass"));
        r.Apply(r.Legal().Single(x=>x.Kind=="resolve"));
        Check(p.Board.Count==0 && p.Don.Ids("rested").Contains(5) && p.Don.On(own.Uid)==0,"KO releases same DON rested");
        p.Don.Audit(0,p);
        Check(s.Events.Any(e=>e.Type=="donMove" && e.From=="attached" && e.To=="rested" &&
            e.DonIds!.SequenceEqual([5])),"DON event has exact IDs");
    }
}
