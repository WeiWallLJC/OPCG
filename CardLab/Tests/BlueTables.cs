using Table=CardLab.StarterTwentyTests.Table;
namespace CardLab;

internal static class BlueTables
{
    internal const string Duck="ST01-003",Luffy="ST01-012",Law="ST02-009",Nami="OP01-016",Crew="ST01-001";
    internal static void Check(bool pass,string why){
        if(!pass)throw new InvalidOperationException(why);
    }
    internal static void Pick(Table t,Piece? u)=>t.Do("select",a=>a.Target==(u?.Uid??-1) && a.Amount==(u==null?0:1));
    internal static void Activate(Table t,Piece u)=>t.Do("activate",a=>a.Source==u.Uid);
    internal static void Attack(Table t,Piece? who=null,Piece? to=null)=>t.Do("attack",a=>a.Source==(who??t.Us.Leader).Uid && a.Target==(to??t.Them.Leader).Uid);
    internal static void Attach(Table t,Piece u,int n=1){
        for(int i=0;i<n;i++)t.Do("attach",a=>a.Target==u.Uid);
    }
    internal static void Counter(Table t,string id){
        t.Them.Hand.Add(id);Attack(t);t.Do("pass");t.Do("counterEvent",a=>a.Hand==t.Them.Hand.Count-1);
    }
    internal static void Return(Table t,int n=1)=>t.Do("returnDon",a=>a.Amount==n);
    internal static void Add(Table t,int n=1)=>t.Do("addDon",a=>a.Amount==n);
    internal static void SetDon(Table t,int seat,int amount){
        var p=t.S.Sides[seat];var stack=p.Don!;
        stack.Move(t.S,seat,"active","deck",stack.Ids("active").Skip(amount).ToArray());
    }
    internal static void Enemy(Table t,string leader)=>t.Them.Leader=new(2,leader,0){Pool=t.Them.Don};
    internal static void Trigger(Table t,string id){
        t.S.Owner=1;t.S.Actor=0;t.S.Phase="trigger";t.S.RevealedToOwner=id;t.Do("trigger");
    }
    internal static void Search(Table t,int index=1){
        t.Do("effect");t.Do("search",a=>a.Amount==index);
        while(t.Moves.Any(a=>a.Kind=="bottom"))t.Do("bottom",a=>a.Amount==1);
    }
    internal static void KO(Table t,Piece target,int boosts=0){
        Attach(t,t.Us.Leader,boosts);Attack(t,to:target);t.Do("pass");t.Do("resolve");
    }
}
