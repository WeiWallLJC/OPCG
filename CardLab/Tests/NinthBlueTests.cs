using Table=CardLab.StarterTwentyTests.Table;
using static CardLab.BlueTables;
namespace CardLab;

internal static class NinthBlueTests
{
    public static void Run(){
        var t=new Table("OP09-042");t.Us.Hand=[Duck,"OP09-055",Nami];
        Activate(t,t.Us.Leader);t.Do("discardCost",a=>a.Hand==0);t.Do("deploy",a=>a.Hand>=0);
        Check(t.Us.Active==5 && t.Us.Board.Single().Id=="OP09-055" && !t.Us.Leader.Used,"Buggy can pay again");
        t=new("OP09-042");t.Play("OP09-060");t.Us.Hand=[Duck,Nami];Activate(t,t.Us.Stage!);
        t.Do("handBottom",a=>a.Targets is [0,1]);t.Do("effect");
        Check(t.Us.Stage!.Rested && t.Us.Hand.Count==2 && t.Us.Draw.Take(2).SequenceEqual([Nami,Duck]),"stage payment order");
        t=new();t.Us.Draw.Add("OP09-054");t.Play("OP09-053");Search(t);t.Do("deploy",a=>a.Hand==0);
        Check(t.Us.Board.Last().Id=="OP09-054","Mohji deploys Richie after search");
        t=new();var foe=t.Spawn(t.Them,Law);t.Spawn(t.Them,"OP09-065");t.Play("OP09-058");t.Do("effect");t.Do("returnCharacter");
        Check(t.Them.Hand.Single()==foe.Id,"opponent chooses only eligible costs");
        t=new();t.Them.Hand=[Nami,Duck];Counter(t,"OP09-059");Pick(t,t.Them.Leader);
        t.Do("pickDiscard",a=>a.Hand==1);t.Do("commitDiscard");
        Check(t.Them.Draw.Count==4 && t.Them.Trash.Contains(Luffy),"mill exactly the number discarded");
        foreach(int n in new[]{1,2,5}){
            t=new("OP09-061");t.Play("OP09-076");Return(t,n);Add(t);
            if(n>=2){Add(t);Add(t,Math.Min(1,n-2));}
            Check(t.Us.Leader.Reacted==(n>=2) && t.Us.Total==Math.Min(10,13-n),"return threshold and optional DON quantity");
        }
        t=new();foe=t.Spawn(t.Them,Law);t.Play("OP09-065");Return(t,3);t.Do("effect");Pick(t,foe);
        Check(t.Us.Board.Single().Rush && foe.Rested && t.Us.Total==7,"Sanji returns an arbitrary number");
        t=new();var chopper=t.Spawn(t.Us,"OP09-068",true);t.Do("end");Return(t);t.Do("readySelf");t.Do("effect");
        Check(!chopper.Rested && chopper.BlockerThrough==t.S.Turn,"Chopper gains blocker through opponent end");
        t=new("OP09-062");SetDon(t,0,7);t.Us.Hand=[Duck,"OP09-041"];Attack(t);t.Do("discardCost");Add(t);
        Check(t.Us.Total==8 && t.Us.Hand.Single()==Duck,"Robin discards only a trigger");
        t=new();t.Play("OP09-070");Return(t);t.Do("attachRested",a=>a.Amount==2 && a.Target==1);
        Check(t.Us.Leader.Attached==2,"Nami attaches two specific rested DON");
        t=new();t.Play("OP09-072");Check(t.Moves.All(a=>a.Kind!="returnDon"),"Franky cannot pay half");
        t=new();t.Play("OP09-119");Return(t,4);t.Do("effect");t.Do("effect");
        Check(t.Us.Board.Single().Rush && t.Us.Hand.Count==1,"Luffy rush and draw");
    }
}
