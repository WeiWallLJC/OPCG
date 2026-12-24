using Table=CardLab.StarterTwentyTests.Table;
namespace CardLab;

internal static class EighthGreenTests
{
    static void Check(bool ok,string why){if(!ok)throw new InvalidOperationException("OP08 "+why);}
    static void Pick(Table t,Piece u)=>t.Do("select",a=>a.Target==u.Uid);
    static void Protections(){
        var pica=new Table();var unit=pica.Spawn(pica.Them,"OP10-074",true);
        pica.Play("OP02-046");Pick(pica,unit);var selected=pica.Them.Don!.Ids("active")[2..4];
        pica.Do("saveByDon",don:selected);
        Check(unit.Reacted && pica.Them.Board.Contains(unit) && pica.Them.Rested==2 &&
            selected.All(id=>pica.Them.Don.Ids("rested").Contains(id)),"Pica pays selected active DON");
        pica.Play("OP02-046");Pick(pica,unit);
        Check(pica.Them.Board.Count==0,"Pica once per turn");
        pica=new();unit=pica.Spawn(pica.Them,"OP10-074",true);
        pica.Do("attack",a=>a.Target==unit.Uid);pica.Do("pass");pica.Do("resolve");
        Check(pica.Them.Board.Count==0,"Pica cannot save a battle KO");

        foreach(var pair in new[]{("OP01-031",6),("OP01-031",5),("ST01-001",6)}){
            var rest=new Table();rest.Them.Leader=new(2,pair.Item1,0){Pool=rest.Them.Don};
            var smith=rest.Spawn(rest.Them,"OP12-021");var don=rest.Them.Don!;
            don.Move(rest.S,1,"active","rested",don.Ids("active")[..pair.Item2]);
            rest.Play("OP04-024");bool immune=pair==("OP01-031",6);
            Check(rest.Moves.Any(a=>a.Target==smith.Uid)!=immune,"Ipponmatsu checks Slash and rested DON");
            rest.Do("select",m=>m.Amount==0);rest.Do("attack",m=>m.Source==1);
            rest.Do("block",a=>a.Source==smith.Uid);Check(smith.Rested,"Ipponmatsu still blocks");
        }
        foreach(int count in new[]{6,7}){
            var elder=new Table();var topman=elder.Spawn(elder.Them,"OP13-089");
            elder.Them.Trash=Enumerable.Repeat("OP08-007",count).ToList();
            elder.Play("OP04-056");Pick(elder,topman);
            Check(elder.Them.Board.Contains(topman)==(count==7),"Topman removal threshold");
            elder.Do("attack",m=>m.Source==1);
            Check(elder.Moves.Any(m=>m.Kind=="block")== (count==7),"Topman blocker threshold");
            if(count==7){
                elder.Do("block");elder.Do("resolve");elder.Do("effect");
                Check(elder.Them.Board.Count==0 && elder.Them.Hand.Count==1,"Topman can fall in battle and draws on KO");
            }
        }
    }
    public static void Run(){
        Protections();
        foreach(var id in EighthGreen.Ids){
            var card=CardLibrary.Current.Value.Ready[id];Effects.CheckCard(card);
            foreach(var a in card.Abilities??[])Effects.Validate(card,a);
        }
        var paired=System.Text.Json.JsonSerializer.SerializeToElement(Referee.Describe(CardLibrary.Current.Value.Ready["OP07-053"]),Wire.Json);
        Check(paired.GetProperty("description").GetString()!.Contains("相同的一端"),"two-card returns keep the same deck end");
        foreach(bool top in new[]{false,true}){
            var m=new Table("OP08-002");var target=m.Spawn(m.Them,"OP08-007");
            m.Us.Hand=["OP04-004"];m.Do("attach",a=>a.Target==1);m.Do("activate");m.Do("effect");
            m.Do(top?"handTop":"handBottom",a=>a.Hand==0);Pick(m,target);
            Check(m.Us.Hand.Count==1 && (top?m.Us.Draw[^1]:m.Us.Draw[0])=="OP04-004" && target.TurnPower==-2000,
                "Marco returns exactly one to either end, then debuffs");
        }
        var t=new Table();t.Us.Draw=["OP08-007","OP04-004"];
        t.Play("OP08-007");t.Do("effect");t.Do("playSeen",a=>a.Amount>0);
        Check(t.Us.Board.Last().Id=="OP04-004" && t.Us.Board.Last().Rested && t.Us.Draw.Single()=="OP08-007",
            "Chopper plays an eligible Animal rested and retains the other card");
        t=new("OP08-002");var foe=t.Spawn(t.Them,"OP08-007");
        t.Play("OP08-008");Pick(t,foe);t.Do("attach",a=>a.Target==t.Us.Board.Single().Uid);
        t.Do("activate");t.Do("takeLife");t.Do("effect");
        Check(t.Us.Life.Count==1 && t.Us.Board.Single().Rush && foe.TurnPower==-1000,"Dalton takes top life for rush");

        t=new();var mink=t.Spawn(t.Us,"OP08-030");var outcast=t.Spawn(t.Us,"OP08-008");
        foe=t.Spawn(t.Them,"OP08-007");t.Play("OP08-037");
        Check(t.Moves.All(a=>a.Target!=outcast.Uid),"Garchu requires a Mink");
        t.Do("restCost");Pick(t,foe);
        Check(mink.Rested && foe.Rested,"Garchu rests two opposing units");
        t=new();var first=t.Spawn(t.Us,"OP08-030");var second=t.Spawn(t.Us,"OP08-007");
        t.Play("OP08-038");t.Do("restCost");t.Do("effect");
        Check(first.Rested && second.Rested && first.RivalEffectsShieldEnd==t.S.Turn+1 && second.RivalEffectsShieldEnd==t.S.Turn+1 &&
            first.EffectShieldThrough==0,"Protection only applies to the opponent's effects");

        t=new("OP08-002");foe=t.Spawn(t.Them,"OP08-030");t.Spawn(t.Them,"OP08-008");
        t.Us.Hand=["OP02-018","OP02-019","OP08-007"];
        t.Play("OP08-040");t.Do("reveal");
        Check(t.Moves.Count(a=>a.Target>=0)==1,"Atmos checks current cost");
        Pick(t,foe);Check(t.Them.Hand.Single()==foe.Id && t.Us.Hand.Count==3,"Atmos reveals without discarding");
    }
}
