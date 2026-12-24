using System.Text.Json;
using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class Pack31Tests
{
    const string Luffy="ST31-004",Mihawk="ST32-003",Marine="ST33-003",Borsalino="ST33-004",
        Linlin="ST34-004",Kid="ST36-005",Penguin="ST01-003",Sanji="ST01-004",Perona="ST12-005";
    static void Check(bool pass,string issue){
        if(!pass)throw new InvalidOperationException("ST31–36 "+issue);
    }
    static string View(Table t,int seat)=>JsonSerializer.Serialize(new Referee(CardLibrary.Current.Value.Ready,t.S)
        .Project(seat,0,false,t.Moves),Wire.Json);
    static void Attack(Table t,Piece from,Piece to)=>t.Do("attack",m=>m.Source==from.Uid && m.Target==to.Uid);
    public static void Run(){
        var t=new Table();
        var crew=t.Spawn(t.Us,Sanji);
        t.Us.Stage=new(t.S.Next++,"ST01-017",1){Pool=t.Us.Don};
        var foe=t.Spawn(t.Them,Perona);
        t.Play(Luffy);
        var captain=t.Us.Board.Last();
        t.Do("select",a=>a.Target==foe.Uid);
        Check(foe.TurnPower==-4000,"count leader, stage, character and source");
        foreach(var target in new[]{crew,t.Us.Leader})t.Do("attach",a=>a.Target==target.Uid);
        Check(!t.Moves.Any(a=>a.Kind=="attack" && a.Source==captain.Uid),"rush threshold");
        t.Do("attach",a=>a.Target==crew.Uid);
        Attack(t,captain,t.Them.Leader);

        t=new("ST12-001");t.Us.Hand=[Perona,"ST02-005",Mihawk,Sanji];
        t.Play(Mihawk);
        Check(t.Moves.Where(a=>a.Hand>=0).Select(a=>a.Hand).Order().SequenceEqual([0,1]),
            "Slash leader with two attributes, Perona or Slash cost 5 or below");
        t.Do("deploy",a=>a.Hand==0);
        Check(t.Us.Board.Last().Id==Perona,"Perona enters");
        t=new();t.Play(Mihawk);
        Check(t.S.Phase=="main","non-Slash leader");
        t=new();var swordsman=t.Spawn(t.Us,Mihawk);
        t.Us.Hand=[Borsalino];
        Check(t.Moves.Single(a=>a.Kind=="play").Cost==6,"printed cost");
        Attack(t,swordsman,t.Them.Leader);
        t.Do("effect");t.Do("discard",a=>a.Hand==1);
        Check(t.Us.Trash.Count==1 && t.Us.Hand.Single()==Borsalino && t.S.Phase=="block","rest draws and discards before block");
        t.Do("pass");t.Do("resolve");t.Do("take");
        Check(t.Moves.Single(a=>a.Kind=="play").Cost==3 && t.S.Copy().Sides[0].HandTrashed,"discount during turn");
        t.Do("end");Check(!t.Us.HandTrashed,"discount expires");

        string? opponent=null,observer=null,holder=null;
        foreach(bool reverse in new[]{false,true}){
            t=new();t.Us.Hand=[Borsalino,Penguin];
            var a=t.Spawn(t.Them,Penguin);
            var b=t.Spawn(t.Them,Sanji);
            t.Spawn(t.Them,Perona);
            t.Play(Marine);t.Do("discardCost",m=>m.Hand==1);
            Check(t.Moves.Count(m=>m.Kind=="select")==4,"zero, either or both low-cost units");
            t.Do("select",m=>m.Targets is {Length:2});
            Check(t.S.Actor==1 && t.Moves.Length==2,"owner decides deck order");
            t.Do("orderFieldBottom",m=>m.Target==(reverse?b:a).Uid);
            Check(t.Them.Draw[1]==(reverse?Sanji:Penguin) && t.Them.Board.Single().Id==Perona && t.S.Phase=="main",
                "both cards on bottom, unaffected unit stays");
            Check(t.Moves.Single(m=>m.Kind=="play").Cost==3,"discard during card resolution");
            if(reverse){
                Check(View(t,0)==opponent && View(t,-1)==observer && View(t,1)!=holder,"private order in live and public views");
            }else{opponent=View(t,0);observer=View(t,-1);holder=View(t,1);}
        }
        t=new();var saved=t.Spawn(t.Them,"ST15-005");saved.TurnCost=-4;
        t.Spawn(t.Them,Penguin);t.Us.Hand=[Sanji];t.Play(Marine);t.Do("discardCost");
        t.Do("select",m=>m.Targets is {Length:2});t.Do("savePower");
        Check(t.Them.Board.Single()==saved && t.Them.Draw[0]==Penguin && t.S.Phase=="main","protect before ordering");
        t=new();t.Play(Linlin);
        Check(t.Moves.All(m=>m.Kind=="decline"),"no partial payment without a hand");
        foreach(bool heal in new[]{false,true}){
            t=new();foe=t.Spawn(t.Them,Perona);foe.TurnPower=2000;
            t.Us.Hand=[Penguin];t.Play(Linlin);t.Do("returnDon");t.Do("discard");
            t.Do("heal",m=>m.Target==(heal?1:0));
            t.Do("select",m=>m.Target==foe.Uid);
            Check(t.Us.Total==6 && t.Us.Trash.Single()==Penguin && t.Us.Life.Count==(heal?3:2)
                && foe.TurnBase==0 && foe.TurnPower==2000,"combined payment, optional heal and base power only");
            t.Do("end");Check(foe.TurnBase==null,"base power expires");
        }
        foreach(int index in new[]{0,2}){
            t=new("ST02-001");var redirect=t.Spawn(t.Us,Kid);t.Us.Life=[Penguin,Perona,Sanji];
            var another=t.Spawn(t.Us,"ST02-013");
            t.Do("activate",m=>m.Source==redirect.Uid);
            Check(t.Moves.Count(m=>m.Kind=="showLife")==2,"only edges");
            t.Do("showLife",m=>m.Target==index);
            Check(t.Us.FaceUp!.Single()==index && t.Moves.All(m=>m.Target<0 || m.Target==t.Us.Leader.Uid),"flip the selected edge");
            t.Do("attachRested",m=>m.Target<0);
            Check(!t.Moves.Any(m=>m.Kind=="activate" && m.Source==redirect.Uid),"once per main");
            t.Do("end");another.TurnBase=4000;
            Attack(t,t.Them.Leader,t.Us.Leader);
            t.Do("flipDown");
            Check(t.Moves.Where(m=>m.Kind=="select").Select(m=>m.Target).Order().SequenceEqual([t.Us.Leader.Uid,redirect.Uid]),
                "required named target by current base power");
            t.Do("select",m=>m.Target==redirect.Uid);
            Check(t.Us.FaceUp==null && t.S.Fight!.To==redirect.Uid && t.S.Phase=="block" && !redirect.Rested,
                "changing attack target is not blocking");
        }
    }
}
