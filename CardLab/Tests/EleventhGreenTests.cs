using Table=CardLab.StarterTwentyTests.Table;

namespace CardLab;

internal static class EleventhGreenTests
{
    static void Check(bool ok,string why){if(!ok)throw new InvalidOperationException("OP11- "+why);}
    static void Pick(Table t,Piece u)=>t.Do("select",m=>m.Target==u.Uid);
    public static void Run(){
        foreach(var id in EleventhGreen.Ids){
            var card=CardLibrary.Current.Value.Ready[id];Effects.CheckCard(card);
            foreach(var a in card.Abilities??[])Effects.Validate(card,a);
        }
        var t=new Table("OP11-022");t.Us.Hand.Add("OP11-112");
        t.Do("activate");t.Do("showLife");t.Do("deploy",a=>a.Hand==0);
        Check(t.Us.Rested==1 && t.Us.FaceUp?.Contains(1)==true && t.Us.Board.Count==1,"Shirahoshi pays DON and flips life for Megalo");
        t=new Table("OP11-022");t.Us.FaceUp=[1];
        Check(t.Moves.All(m=>m.Kind!="activate" && m.Kind!="attack"),"face-up life cannot pay again");
        t=new Table();t.Them.Leader=new Piece(2,"OP11-001",0){Pool=t.Them.Don};
        var saved=t.Spawn(t.Them,"OP11-004");t.Them.Trash=["ST01-003","ST01-004","ST01-005"];
        t.Play("OP11-018");Pick(t,saved);Pick(t,saved);
        t.Do("saveTrash",a=>a.Amount==3);t.Do("saveTrash",a=>a.Amount==1);
        Check(t.Them.Trash.Count==3 && t.Them.Board.Contains(saved),"partial choices do not mutate zones");
        t.Do("saveTrash");Check(t.Them.Board.Contains(saved) && t.Them.Trash.Count==0 && t.Them.Draw[0]=="ST01-004" &&
            t.Them.Draw[2]=="ST01-005" && t.Them.Leader.Reacted,"Koby saves with exact bottom order");
        t=new Table("OP11-021");t.Us.Hand.Add("OP11-023");
        for(int i=0;i<5;i++)t.Spawn(t.Them,"OP10-027",true);
        Check(t.Moves.Single(m=>m.Kind=="play").Cost==4,"Arlong discount counts rested cards");
        t=new Table();t.Them.Leader=new Piece(2,"OP11-040",0){Pool=t.Them.Don};t.Do("end");
        Check(t.Them.Hand.Count==0 && t.Moves.Any(m=>m.Kind=="effect"),"start ability happens before normal draw");
        t.Do("decline");Check(t.Them.Hand.Count==1 && t.S.Phase=="main","declining resumes refresh exactly once");
    }
}
