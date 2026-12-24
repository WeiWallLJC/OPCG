using Table=CardLab.StarterTwentyTests.Table;
namespace CardLab;
internal static class SixthSeriesTests
{
    static void Check(bool ok,string why)
    {
        if(!ok)throw new InvalidOperationException("OP06: "+why);
    }

    static void Mechanics()
    {
        var t=new Table("OP06-001");var saga=t.Spawn(t.Us,"OP06-006");
        var film=t.Spawn(t.Us,"OP06-013");
        t.Do("attach",m=>m.Source==saga.Uid);
        t.Do("attack",m=>m.Source==saga.Uid);t.Do("effect");t.Do("effect");t.Do("pass");t.Do("resolve");t.Do("take");
        Check(t.S.AtEnd?.Count==1 && saga.ThroughPower==1000,"delayed FILM payment scheduled");
        t.Us.Board.Remove(film);t.Us.Trash.Add(film.Id);
        t.Do("end");t.Do("endTrash");
        Check(t.Us.Board.Count==0 && t.Us.Trash.Contains(saga.Id),"Saga trashes a current FILM at end of turn");
        t=new Table();var guard=t.Spawn(t.Us,"OP06-009");
        t.Do("attach",m=>m.Source==guard.Uid);t.Do("attack",m=>m.Source==guard.Uid);t.Do("effect");
        Check(guard.ThroughBase==5000 && guard.Attached==1,"Shuraiya copies leader power without losing attached DON");
        t=new Table();var swordsman=t.Spawn(t.Us,"OP02-100",true);
        t.Play("OP06-026");t.Do("select",m=>m.Target==swordsman.Uid);t.Do("effect");
        Check(!swordsman.Rested && t.Moves.All(m=>m.Kind!="attack"||m.Target!=2),"Koushirou locks leader targeting");
        t=new Table();var rival=t.Spawn(t.Them,"ST01-003");
        t.Play("OP06-035");int don=t.Them.Don!.Ids("active")[3];
        t.Do("restMixed",m=>m.Targets?.SequenceEqual([rival.Uid,-don-1])==true);t.Do("takeLife");
        Check(rival.Rested && t.Them.Don.Ids("rested").Single()==don && t.Us.Life.Count==1,"Hody rests exact DON and character");
        t=new Table("OP06-021");rival=t.Spawn(t.Them,"OP02-116");
        t.Do("activate");t.Do("mode",m=>m.Amount==2);t.Do("select",m=>m.Target==rival.Uid);
        Check(rival.TurnCost==-1 && t.Moves.All(m=>m.Kind!="activate"),"Perona choice spends the activation");
        t=new Table();var gion=t.Spawn(t.Us,"OP06-044");
        t.Them.Hand=["OP06-059"];t.Do("attack",m=>m.Source==gion.Uid);t.Do("pass");t.Do("counterEvent");
        t.Do("select",m=>m.Target==2);t.Do("effect");t.Do("effect");
        Check(t.S.Actor==1 && t.Them.Hand.Count==1 && gion.Reacted,"Gion waits for the entire opponent event to resolve");
        t.Do("handBottom");
        Check(t.Them.Hand.Count==0 && t.Them.Draw[0]=="ST01-012" && t.S.Phase=="counter","Gion uses opponent private selection");
        t=new Table();var zoro=t.Spawn(t.Us,"OP06-118");
        t.Do("attack",m=>m.Source==zoro.Uid);t.Do("decline");t.Do("pass");t.Do("resolve");t.Do("take");
        t.Do("activate",m=>m.Source==zoro.Uid);t.Do("readySelf");
        t.Do("attack",m=>m.Source==zoro.Uid);t.Do("pay");t.Do("readySelf");
        Check(zoro.Used && zoro.Reacted && !zoro.Rested && t.Us.Active==7,"Zoro has independent attack and main restands");
        t=new Table();var admiral=t.Spawn(t.Us,"OP06-043");t.Us.Hand=["ST01-003"];
        Check(t.Moves.All(m=>m.Kind!="activate"||m.Source!=admiral.Uid),"Aramaki cannot pay without a valid character");
        rival=t.Spawn(t.Them,"ST01-003");t.Do("activate",m=>m.Source==admiral.Uid);t.Do("discardCost");t.Do("effect");
        Check(t.Them.Draw[0]==rival.Id && admiral.TurnPower==3000 && t.Us.Hand.Count==0,"Aramaki pays both costs");
        t=new Table();t.Them.Hand=["OP06-047","OP06-042"];t.Them.Draw.Add("OP06-013");
        t.Play("OP06-047");
        Check(t.Them.Hand.Count==2,"effect waits for confirmation");t.Do("effect");
        Check(t.Them.Hand.Count==5 && t.Them.Draw.Count==3 && t.Us.Hand.Count==0,"opponent redraws exactly five");
        t=new Table();var target=t.Spawn(t.Them,"ST01-003");t.Us.Hand=["OP06-013","OP06-014"];
        t.Play("OP06-051");t.Do("discardCost");t.Do("effect");
        Check(t.S.Actor==1,"opponent chooses who returns");t.Do("returnCharacter");
        Check(t.Them.Hand.Single()==target.Id && !t.Them.Board.Contains(target),"opponent return to hand");
        t=new Table();t.Us.Trash=["OP06-060","OP06-060","OP06-064","OP06-066","OP06-068"];
        t.Us.Hand=["ST01-003","ST01-003"];t.Play("OP06-062");t.Do("returnDon");t.Do("discardCost");
        for(int i=0;i<4;i++){
            if(i>0)Check(t.Moves.All(m=>m.Amount!=1),"Judge cannot redeploy the same name");
            t.Do("fromTrash",m=>m.Amount==(i==0?1:2));
        }
        Check(t.Us.Board.Count==5 && t.Us.Total==9 && t.Us.Hand.Count==0,"Judge deploys four distinct names");

        t=new Table("OP06-042");var small=t.Spawn(t.Us,"OP06-066");
        t.Us.Trash=["OP06-067"];t.Do("activate",m=>m.Source==small.Uid);t.Do("returnDon");
        t.Do("fromTrash",m=>m.Amount==1);
        Check(t.Us.Board.Single().Id=="OP06-067" && t.Us.Trash.Single()==small.Id && t.Us.Total==9,
            "Vinsmoke upgrade from trash after payment");
        t=new Table();var blocker=t.Spawn(t.Them,"OP03-088");
        t.Play("OP06-074");t.Do("returnDon");t.Do("select",m=>m.Target==blocker.Uid);
        Check(!t.Them.Board.Contains(blocker),"silence removes effect immunity before checking power and KO");
        t=new Table();var oars=t.Spawn(t.Us,"OP06-083");var payment=t.Spawn(t.Us,"OP06-082");
        Check(t.Moves.All(m=>m.Kind!="attack" || m.Source!=oars.Uid),"Oars cannot attack with text");
        t.Do("activate",m=>m.Source==oars.Uid);t.Do("koCost",m=>m.Target==payment.Uid);t.Do("effect");
        Check(oars.Silenced && t.Moves.Any(m=>m.Kind=="attack" && m.Source==oars.Uid),"Oars can attack after silencing self");
        foreach(bool cheapFirst in new[]{true,false}){
            t=new Table();t.Us.Trash=["OP02-116","OP02-116","ST01-003"];
            t.Play("OP06-086");t.Do("fromTrash",m=>m.Amount==(cheapFirst?3:1));
            Check(t.Moves.Any(m=>m.Amount==1)==cheapFirst,"Moria requires one of the two to be cheap");
            t.Do("fromTrash",m=>m.Amount==(cheapFirst?1:2));
            Check(!t.Us.Board[1].Rested && t.Us.Board[2].Rested,"the second selection enters rested");
        }
        t=new Table();t.Spawn(t.Us,"OP06-082");t.Spawn(t.Us,"OP06-082");
        t.Play("OP06-095");t.Do("effect");t.Do("select",m=>m.Amount==2);
        Check(t.Us.Leader.TurnPower==3000 && t.Us.Board.Count==0,"Shadows Asgard counts actual KOs");
        t=new Table();var protectedUnit=t.Spawn(t.Them,"ST01-003",true);
        t.Them.Hand=["OP06-096"];t.Do("attack",m=>m.Target==protectedUnit.Uid);t.Do("pass");t.Do("counterEvent");
        t.Do("takeLife");t.Do("effect");t.Do("resolve");
        Check(t.Them.Board.Contains(protectedUnit) && t.Them.Life.Count==1,"battle shield after taking top life");
        t=new Table();t.Them.Stage=new(t.S.Next++,"OP04-096",1){Pool=t.Them.Don};
        var unit=t.Spawn(t.Us,"OP06-102");rival=t.Spawn(t.Them,"ST01-003");
        t.Do("activate",m=>m.Source==unit.Uid);t.Do("bottomCost");t.Do("select",m=>m.Target==rival.Uid);
        Check(t.Them.Stage==null && t.Them.Draw[0]=="OP04-096" && t.Them.Board.Count==0,"opponent stage payment");
        t=new Table();t.Them.Life=["OP04-113"];t.Play("OP06-116");
        t.Do("mode",m=>m.Amount==2);t.Do("effect");
        Check(t.S.Phase=="trigger" && t.S.Actor==1 && t.Us.Life.Count==2,"effect damage opens opponent trigger first");
        t.Do("trigger");t.Do("takeLife");
        Check(t.Them.Board.Single().Id=="OP04-113" && t.Us.Life.Count==1 && t.S.Phase=="main","Reject resumes after trigger");
        t=new Table();t.Play("OP06-116");t.Do("mode",m=>m.Amount==2);t.Do("unmet");
        Check(t.Us.Life.Count==2 && t.S.Phase=="main","Reject cannot take life if opponent is not at one");
        t=new Table("OP05-098");var foe=t.Spawn(t.Them,"ST01-003");
        t.Play("OP06-117");t.Do("activate",m=>m.Source==t.Us.Stage!.Uid);t.Do("restCost");t.Do("select");
        Check(t.Us.Leader.Rested && t.Us.Stage!.Rested && !t.Them.Board.Contains(foe),"Ark Maxim rests itself and Enel");
    }

    public static void Run()
    {
        foreach(string id in SixthSeries.Ids)Check(CardLibrary.Current.Value.Ready.ContainsKey(id),id+" registered");
        Mechanics();
        var t=new Table("OP06-001");
        var foe=t.Spawn(t.Them,"OP02-116");
        t.Us.Hand=["ST01-003","OP06-013"];
        t.Do("attack",a=>a.Target==2);t.Do("discardCost");t.Do("select",a=>a.Target==foe.Uid);
        t.Do("addDon");
        Check(foe.TurnPower==-2000 && t.Us.Hand.Single()=="ST01-003","FILM payment and targeted power reduction");
    }
}
