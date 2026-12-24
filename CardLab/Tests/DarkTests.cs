using Table=CardLab.StarterTwentyTests.Table;
using System.Text.Json;
namespace CardLab;

internal static class DarkTests
{
    public static void Validate(string[] ids){
        foreach(string id in ids){
            var c=CardLibrary.Current.Value.Ready[id];
            Check(c.Abilities?.Length>0 || c.Modifiers!=null || c.Keywords!=Keyword.None || c.Passive!=null,"missing "+id);
            Referee.Describe(c);
        }
    }
    public static void Check(bool ok,string why){
        if(!ok)throw new InvalidOperationException(why);
    }
    public static JsonElement View(Table t,int seat)=>JsonSerializer.SerializeToElement(
        new Referee(CardLibrary.Current.Value.Ready,t.S).Project(seat,0,false,t.Moves));
    public static void Trigger(Table t,string id){
        t.S.Owner=1;t.S.Actor=0;t.S.Phase="trigger";t.S.RevealedToOwner=id;
        t.Do("trigger");
    }
    public static void Select(Table t,Piece target)=>t.Do("select",m=>m.Target==target.Uid);
    public static void Use(Table t,Piece source)=>t.Do("activate",m=>m.Source==source.Uid);
    public static void Counter(Table t,string id){
        t.Them.Hand.Add(id);
        t.Do("attack",m=>m.Source==1 && m.Target==2);
        t.Do("pass");t.Do("counterEvent",m=>m.Hand==t.Them.Hand.Count-1);
    }
}
