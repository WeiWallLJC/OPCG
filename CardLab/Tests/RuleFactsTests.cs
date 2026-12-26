using System.Text.Json;
using Table=CardLab.StarterTwentyTests.Table;
namespace CardLab;

internal static class RuleFactsTests
{
    const string Leader="OP09-042",Big="OP09-051",Cabaji="ST25-002",Alvida="EB05-021",Guild="ST25-003";
    static void Check(bool pass,string message){
        if(!pass)throw new InvalidOperationException("ruleFacts: "+message);
    }
    static JsonElement View(Table t,int seat=0,bool cards=false){
        var game=new Referee(CardLibrary.Current.Value.Ready,t.S);
        return JsonSerializer.SerializeToElement(game.Project(seat,0,false,t.Moves,cards,cards),Wire.Json);
    }
    static JsonElement Facts(Table t,string kind,int hand=-1,int target=-1){
        var move=t.Moves.Single(m=>m.Kind==kind && (hand<0 || m.Hand==hand) &&
            (target<0 || m.Target==target) && (kind!="activate" || m.Source==1));
        return View(t).GetProperty("ruleFacts").GetProperty(move.Key);
    }
    static bool Flag(JsonElement facts,string key)=>facts.GetProperty(key).GetBoolean();
    static int Number(JsonElement facts,string key)=>facts.GetProperty(key).GetInt32();
    static bool ListIs(JsonElement facts,string key,params int[] expected)=>
        facts.GetProperty(key).EnumerateArray().Select(x=>x.GetInt32()).SequenceEqual(expected);

    static void Threshold(){
        foreach(bool enough in new[]{false,true}){
            var t=new Table(Leader);
            t.Spawn(t.Us,Alvida);t.Spawn(t.Us,Alvida);t.Spawn(t.Us,Guild);
            if(enough)t.Spawn(t.Us,Guild);
            t.Us.Hand=[Big];
            var f=Facts(t,"play");
            Check(Flag(f,"gate") && !Flag(f,"uncertain") && Number(f,"payDon")==10 &&
                Number(f,"matchingBoard")== (enough?5:4) && Number(f,"requiredBoard")==5 &&
                Number(f,"missingBoard")== (enough?0:1) && Flag(f,"selfBottom")!=enough,
                "post-entry threshold must include the entering unit");
            t.Do("play");t.Do("select",m=>m.Target<0);t.Do(enough?"unmet":"bottomSelf");
            Check(t.Us.Board.Any(u=>u.Id==Big)==enough,"prediction agrees with actual placement");
        }
        var full=new Table(Leader);
        var low=full.Spawn(full.Us,"ST01-003");
        var high=full.Spawn(full.Us,Guild);
        for(int i=0;i<3;i++)full.Spawn(full.Us,Alvida);
        full.Us.Hand=[Big];
        Check(Flag(Facts(full,"replace",0,high.Uid),"selfBottom") &&
            !Flag(Facts(full,"replace",0,low.Uid),"selfBottom"),"replacement removes the chosen unit first");
        full.Us.OnPlayLocked=true;
        var blocked=Facts(full,"replace",0,high.Uid);
        Check(!Flag(blocked,"gate") && !Flag(blocked,"selfBottom"),"suppressed on-play does not send self back");
    }

    static void HandEffects(){
        var t=new Table(Leader);
        t.Spawn(t.Us,Cabaji);
        t.Spawn(t.Us,Alvida);
        var enemy=t.Spawn(t.Them,"ST01-003");
        t.Us.Hand=[Big];
        Check(Number(Facts(t,"activate"),"deployable")==0,"cannot discard and deploy the same card");
        t.Us.Hand.Add("ST01-003");
        var f=Facts(t,"activate");
        Check(Number(f,"payDon")==5 && Number(f,"discard")==1 && ListIs(f,"eligibleHand",0),
            "deferred DON and hand costs, Cross Guild filter");
        t.Do("activate",m=>m.Source==1);t.Do("discardCost",m=>m.Hand==1);
        f=Facts(t,"deploy",0);
        Check(Number(f,"payDon")==0 && Number(f,"matchingBoard")==3 && Number(f,"missingBoard")==2 &&
            Flag(f,"selfBottom") && ListIs(f,"eligibleTargets",enemy.Uid),"deployment uses field cost and available targets");
        t.Do("deploy",m=>m.Hand==0);
        Check(View(t).GetProperty("me").GetProperty("board")[0].GetProperty("cost").GetInt32()==5,
            "Cabaji counts as a five-cost character");
        t.Do("select",m=>m.Target==enemy.Uid);t.Do("bottomSelf");
        Check(t.Us.Draw[0]==Big,"observed side effect after deployment");

        t=new Table(Leader);
        t.Us.Hand=[Guild,Alvida,Big,Cabaji,"ST01-003"];
        f=Facts(t,"play",0);
        Check(Number(f,"draw")==2 && Number(f,"discard")==1 && ListIs(f,"eligibleHand",3) &&
            !Flag(f,"deployLocked") && Flag(f,"uncertain"),"4-cost follow-up ignores unknown draws");
        f=Facts(t,"play",1);
        Check(Number(f,"draw")==2 && Flag(f,"lockHandDeploy") && Number(f,"deployable")==2 &&
            ListIs(f,"eligibleHand",0,3),"8-cost follow-up maps slots back to pre-action hand");
        t.Do("play",m=>m.Hand==1);t.Do("effect");
        f=Facts(t,"deploy",0);
        Check(Flag(f,"gate") && Number(f,"draw")==2 && Number(f,"discard")==1 &&
            ListIs(f,"eligibleHand") && Number(f,"deployable")==0 && Flag(f,"deployLocked"),
            "parent locks deployment before child resolves, draw and discard still work");
        t.Do("deploy",m=>m.Hand==0);t.Do("effect");t.Do("effect");t.Do("discard",m=>m.Hand==0);
        Check(t.Us.HandDeployLocked && t.Moves.All(m=>m.Kind=="deploy" && m.Hand<0),
            "actual follow-up has no legal character");
    }

    static void Visibility(){
        var t=new Table(Leader);
        t.Us.Hand=[Alvida,Big,Guild];t.Them.Hand=[Cabaji];
        string before=Wire.Digest(t.S);
        string compact=View(t).GetProperty("ruleFacts").GetRawText();
        Check(compact==View(t,cards:true).GetProperty("ruleFacts").GetRawText(),"compact and normal agree");
        Check(!View(t,1).TryGetProperty("ruleFacts",out _) && !View(t,-1).TryGetProperty("ruleFacts",out _),
            "no opponent or public annotation");
        Check(Wire.Digest(t.S)==before,"query leaves the live state intact");
        t.Us.Draw[^1]=Cabaji;t.Us.Life[0]=Big;t.Them.Draw[^1]=Guild;t.Them.Hand[0]=Big;t.Them.Life[0]=Alvida;
        Check(compact==View(t).GetProperty("ruleFacts").GetRawText(),"unknown cards do not change rule facts");
    }

    public static void Run(){
        Threshold();HandEffects();Visibility();
        var t=new Table("ST04-001");
        foreach(int remaining in new[]{1,0}){
            t.Them.Life.RemoveAt(0);
            var f=Facts(t,"activate");
            Check(Number(f,"returnDon")==7 && Number(f,"removeLife")==remaining &&
                !Flag(f,"lethal") && Flag(f,"optional"),"removing life is not dealing lethal damage");
        }
        var input=JsonSerializer.SerializeToElement(new{ids=new[]{Big,Cabaji}},Wire.Json);
        var cards=JsonSerializer.SerializeToElement(Workshop.Request("cardRules",input),Wire.Json).GetProperty("cards");
        Check(cards.GetArrayLength()==2 && cards[0].GetProperty("id").GetString()==Big &&
            cards[0].GetProperty("abilities")[0].GetProperty("plan").GetProperty("steps")[1].GetProperty("maxMatchingBoard").GetInt32()==4,
            "public rule definitions are returned in request order");
        foreach(var bad in new[]{"{}","{\"ids\":[]}","{\"ids\":[1]}","{\"ids\":[\"P-998\"]}",JsonSerializer.Serialize(new{ids=Enumerable.Repeat(Big,129)})}){
            try{Workshop.Request("cardRules",JsonSerializer.Deserialize<JsonElement>(bad));}
            catch(RuleException){continue;}
            throw new InvalidOperationException("cardRules accepted an invalid batch");
        }
        Console.WriteLine("PASS pre-action rule facts, redaction, payment, deployment and public card rules");
    }
}
