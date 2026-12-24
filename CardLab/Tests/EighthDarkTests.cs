using Table=CardLab.StarterTwentyTests.Table;
using System.Text.Json;

namespace CardLab;

internal static class EighthDarkTests
{
    static void Check(bool ok,string why){
        if(!ok)throw new InvalidOperationException("OP08: "+why);
    }
    static JsonElement View(Table t,int seat)=>JsonSerializer.SerializeToElement(
        new Referee(CardLibrary.Current.Value.Ready,t.S).Project(seat,0,false,t.Moves));
    static void Trigger(Table t,string id){
        t.S.Owner=1;t.S.Actor=0;t.S.Phase="trigger";t.S.RevealedToOwner=id;
        t.Do("trigger");
    }
    static void Select(Table t,Piece target)=>t.Do("select",m=>m.Target==target.Uid);
    static void Counter(Table t,string id){
        t.Them.Hand.Add(id);
        t.Do("attack",m=>m.Source==1 && m.Target==2);
        t.Do("pass");t.Do("counterEvent",m=>m.Hand==t.Them.Hand.Count-1);
    }
    static void Animals(){
        var t=new Table();var jack=t.Spawn(t.Us,"OP08-084");var small=t.Spawn(t.Them,"OP08-090");
        Check(View(t,1).GetProperty("other").GetProperty("board")[0].GetProperty("cost").GetInt32()==11,"Jack only costs 11 on the field");
        t.Do("activate",m=>m.Source==jack.Uid);t.Do("restSelf");t.Do("effect");t.Do("discard");Select(t,small);
        Check(jack.Rested && t.Them.Trash.Single()==small.Id && t.Us.Trash.Single()=="ST01-012","Jack draws and discards before KO");

        t=new Table();t.Us.Trash=["OP08-078","OP08-083","OP08-090"];t.Play("OP08-090");
        Check(t.Moves.Length==2,"Hamlet offers only the cheaper SMILE");t.Do("fromTrash",m=>m.Amount==2);
        Check(t.Us.Board.Last().Id=="OP08-083","SMILE deployed");
        t=new Table();t.Us.Trash=["OP08-078","OP08-083"];t.Play("OP08-092");
        Check(t.Moves.Length==2,"Page One names Ulti");t.Do("fromTrash",m=>m.Amount==1);
        Check(t.Us.Board.Last().Id=="OP08-078","Ulti deployed");

        t=new Table();var cp=t.Spawn(t.Us,"OP08-081");
        small=t.Spawn(t.Them,"OP08-083");small.TurnCost=-2;
        t.Us.Trash=["OP08-083","OP08-095","OP07-080","OP07-094"];
        t.Do("attack",m=>m.Source==cp.Uid);
        Check(t.Moves.Count(m=>m.Kind=="orderTrash")==3,"only CP cards, including Former CP9");
        foreach(int n in new[]{2,4,3})t.Do("orderTrash",m=>m.Amount==n);
        Select(t,small);
        Check(t.Them.Board.Count==0 && t.Us.Trash.Single()=="OP08-083","Guernica checks field cost");

        foreach(var when in new[]{Timing.Main,Timing.Trigger,Timing.Counter}){
            t=new Table();bool counter=when==Timing.Counter;
            var p=counter?t.Them:t.Us;
            var target=t.Spawn(counter?t.Us:t.Them,"OP08-083");
            p.Trash=["OP08-083","OP08-090","OP08-092"];
            if(counter)Counter(t,"OP08-094");
            else if(when==Timing.Trigger)Trigger(t,"OP08-094");
            else t.Play("OP08-094");
            foreach(int n in new[]{3,1,2})t.Do("orderTrash",m=>m.Amount==n);
            Select(t,target);
            Check(p.Draw.Take(3).SequenceEqual(["OP08-090","OP08-083","OP08-092"]) &&
                (counter?t.Us:t.Them).Board.Count==0,"Imperial Flame "+when);
        }

        t=new Table();small=t.Spawn(t.Us,"OP08-083");
        t.Us.Trash=Enumerable.Repeat("ST01-003",9).ToList();
        t.Play("OP08-095");Select(t,small);t.Do("end");
        Check(small.ThroughPower==2000,"Iron Body through opponent turn");
        t.Do("end");Check(small.ThroughPower==0,"Iron Body expires after opponent turn");
        foreach(bool high in new[]{true,false}){
            t=new Table();string top=high?"OP08-099":"OP08-092";
            t.Them.Draw.Add(top);Counter(t,"OP08-096");
            Check(!View(t,0).ToString().Contains(top),"mill private until resolved");
            t.Do("effect");
            Check(t.Them.Trash.Last()==top && View(t,0).ToString().Contains(top),"milled card public");
            if(high)Select(t,t.Them.Leader);
            Check(t.S.Phase=="counter" && t.S.Fight!.Boost==(high?5000:0),"only the card just milled sets the threshold");
        }
        t=new Table();t.Us.Hand=["OP08-097"];
        Check(t.Moves.All(m=>m.Kind!="play"),"Heliceratops leader gate");
        t=new Table("ST04-001");small=t.Spawn(t.Them,"OP08-083");
        t.Play("OP08-097");Select(t,small);Select(t,small);
        Check(!t.Them.Board.Contains(small),"Heliceratops recalculates cost before the KO");
    }

    static void Sky(){
        foreach(int don in new[]{5,6}){
            var t=new Table("OP08-098");
            t.Us.Don!.Move(t.S,0,"active","deck",Enumerable.Range(don+1,10-don).ToArray());
            t.Us.Hand=["OP08-099","OP08-078","OP08-116"];t.Do("attach");t.Do("attack");
            Check(t.Moves.Length==(don==5?1:2) && !View(t,1).ToString().Contains("OP08-099"),"Kalgara counts attached DON and hides hand");
            if(don==5){
                t.Do("deploy");Check(t.Us.Life.Count==2 && t.S.Phase=="block","no life taken if no deployment");
            }else{
                t.Do("deploy",m=>m.Hand==0);t.Do("takeLife");
                Check(t.Us.Board.Single().Id=="OP08-099" && t.Us.Life.SequenceEqual(["ST01-003"]) &&
                    t.Us.Hand.Last()=="ST01-004" && t.Us.Active==5,"Kalgara plays then takes top life");
            }
        }
        var w=new Table();w.Us.Draw.Add("OP05-117");w.Play("OP08-110");w.Do("effect");
        w.Do("search",m=>m.Amount==1);
        while(w.Moves.Any(m=>m.Kind=="bottom"))w.Do("bottom",m=>m.Amount==1);
        w.Do("deploy",m=>m.Hand==0);
        Check(w.Us.Stage?.Id=="OP05-117" && w.Us.Hand.Count==0 && w.Moves.Any(m=>m.Kind=="effect"),
            "Wyper can play the stage he found and the stage gets its on-play effect");

        w=new Table();w.Them.Leader=new(2,"OP08-098",0){Pool=w.Them.Don};
        w.Them.Hand=["OP05-117"];Counter(w,"OP08-115");Select(w,w.Them.Leader);
        w.Do("deploy",m=>m.Hand==0);
        Check(w.Them.Stage?.Id=="OP05-117" && w.S.Fight!.Boost==3000,"counter boost and deploy Upper Yard");

        w=new Table();w.Them.Hand=["OP08-099","OP08-092"];Counter(w,"OP08-116");
        Select(w,w.Them.Leader);w.Do("takeLife",m=>m.Target==0);
        Check(w.Moves.Length==2 && !View(w,-1).ToString().Contains("OP08-099"),"Shandora card remains private before selection");
        w.Do("addFaceLife",m=>m.Hand==0);
        Check(w.Them.Life.SequenceEqual(["ST01-004","OP08-099"]) && w.Them.FaceUp!.Contains(1) &&
            View(w,0).ToString().Contains("OP08-099") && w.S.Fight!.Boost==4000,"Burn Bazooka takes bottom life and adds a public card to the top");

        w=new Table();var target=w.Spawn(w.Them,"OP08-089");w.Play("OP08-117");
        w.Do("trashLifeCost");Select(w,target);
        Check(w.Us.Trash.Last()=="ST01-004" && !w.Them.Board.Contains(target),"Burn Blade trashes top life");
        w=new Table();w.Us.Hand=["OP08-099"];Trigger(w,"OP08-117");w.Do("takeLife");w.Do("handLife",m=>m.Hand==0);
        Check(w.Us.Life.Last()=="OP08-099" && !View(w,1).ToString().Contains("OP08-099"),"Burn Blade trigger adds hidden life");
    }

    static void Egghead(){
        var t=new Table();
        var bonney=t.Spawn(t.Us,"OP08-105");
        var second=t.Spawn(t.Us,"OP08-099");
        t.Do("attach",m=>m.Source==bonney.Uid);
        t.Them.Life=["OP08-078","OP08-092"];
        t.Do("attack",m=>m.Source==1);t.Do("pass");t.Do("resolve");
        Check(t.S.Actor==0 && !View(t,0).ToString().Contains("OP08-092"),"Bonney reacts without seeing the life card");
        t.Do("effect");t.Do("discard",m=>m.Hand==0);t.Do("take");
        t.Do("attack",m=>m.Source==second.Uid);t.Do("pass");t.Do("resolve");t.Do("take");
        Check(bonney.Reacted && t.Us.Hand.Count==1 && t.Them.Hand.Count==2,"Bonney only once across multiple life cards");

        foreach(bool attached in new[]{true,false}){
            t=new Table();
            bonney=t.Spawn(t.Us,"OP08-105");
            if(attached)t.Do("attach",m=>m.Source==bonney.Uid);
            t.Them.Life.AddRange(["OP08-078","OP08-092"]);
            t.Play("OP03-120");t.Do("trashLife",m=>m.Target<0);
            if(attached){t.Do("effect");t.Do("discard",m=>m.Hand==0);}
            Check(t.S.Phase=="main" && t.Them.Trash.Single()=="OP08-092" && bonney.Reacted==attached,
                "Bonney also sees non-damage life loss and needs attached DON");
        }

        t=new Table();t.Us.Hand=["OP08-097","OP08-099","OP08-099","OP08-099"];
        var target=t.Spawn(t.Them,"OP08-092");
        t.Play("OP08-106");t.Do("discardCost");Select(t,target);t.Do("effect");
        Check(t.Us.Hand.Count==4 && t.Us.Trash.Single()=="OP08-097" && t.Them.Board.Count==0,
            "Nami checks for a trigger at payment and hand size after payment");
        t=new Table();t.Us.Hand=["OP08-097","OP08-099","OP08-099","OP08-099","OP08-099"];
        Trigger(t,"OP08-106");t.Do("discardCost");t.Do("select");t.Do("unmet");
        Check(t.Us.Hand.Count==4 && t.Us.Draw.Count==5 && t.S.Phase=="main",
            "Nami's copied effect cannot draw with four cards after payment");
        t=new Table();t.S.Owner=1;t.S.Phase="trigger";t.Us.OnPlayLocked=true;
        foreach(var id in new[]{"OP08-106","OP08-112"}){
            t.S.RevealedToOwner=id;
            Check(t.Moves.All(m=>m.Kind!="trigger"),"cannot copy a suppressed on-play effect");
        }
        t.Us.OnPlayLocked=false;
        var luffy=t.Spawn(t.Them,"ST01-012");
        target=t.Spawn(t.Them,"OP08-099");
        t.Do("trigger");
        Check(t.Moves.All(m=>m.Target!=luffy.Uid),"S-Snake excludes Luffy");
        Select(t,target);
        Check(target.NoAttackThrough>0,"S-Snake locks attack");

        t=new Table();var shark=t.Spawn(t.Us,"OP08-111");
        t.Spawn(t.Them,"ST01-006");t.Do("attach",m=>m.Source==shark.Uid);
        t.Do("attack",m=>m.Source==shark.Uid);t.Do("effect");
        Check(t.S.Fight!.CannotBlock!=null && t.Moves.All(m=>m.Kind!="block"),"S-Shark locks blockers only for its attack");
        t=new Table();target=t.Spawn(t.Them,"OP08-090");
        t.Us.Hand=["OP08-099"];Trigger(t,"OP08-113");t.Do("discardCost");t.Do("playTrigger");Select(t,target);
        Check(t.Us.Board.Single().Id=="OP08-113" && t.Them.Board.Count==0 && t.Us.Trash.Single()=="OP08-099",
            "S-Bear enters before KO");
        t=new Table();t.Us.Life.Add("OP08-092");t.Us.Hand=["OP08-099"];
        Trigger(t,"OP08-113");t.Do("discardCost");t.Do("unmet");
        Check(t.Us.Board.Count==0 && t.S.Phase=="main","over two life prevents both entry and KO");

        foreach(bool behind in new[]{true,false}){
            t=new Table();var hawk=t.Spawn(t.Them,"OP08-114",true);
            t.Them.Don!.Move(t.S,1,"active","attached",[11],target:hawk.Uid);
            if(behind)t.Them.Life.RemoveAt(0);
            var zoro=t.Spawn(t.Us,"ST01-013");
            t.Do("attach",m=>m.Source==zoro.Uid);t.Do("attach",m=>m.Source==zoro.Uid);
            Check(View(t,0).GetProperty("other").GetProperty("board")[0].GetProperty("power").GetInt32()==(behind?7000:5000),
                "S-Hawk life comparison gates power");
            t.Do("attack",m=>m.Source==zoro.Uid && m.Target==hawk.Uid);t.Do("pass");t.Do("resolve");
            Check(t.Them.Board.Contains(hawk)==behind,"S-Hawk life comparison gates Slash immunity");
        }
    }
    static void Emperors(){
        var t=new Table();var kaido=t.Spawn(t.Us,"OP08-119");
        var ally=t.Spawn(t.Us,"OP08-099");var rival=t.Spawn(t.Them,"OP08-083");
        var protectedUnit=t.Spawn(t.Them,"OP02-102");
        t.Do("attach",m=>m.Source==ally.Uid);
        t.Do("attack",m=>m.Source==kaido.Uid);t.Do("returnDon");t.Do("select");
        Check(t.Us.Total==0 && t.Us.Board.Single()==kaido && t.Them.Board.Single()==protectedUnit &&
            t.Us.Trash.Contains(ally.Id) && t.Them.Trash.Contains(rival.Id),"DON -10 and KO all except self and protected cards");
        t.Do("heal",m=>m.Target==1);t.Do("trashLife",m=>m.Target<0);
        Check(t.Us.Life.Count==3 && t.Them.Life.Count==1 && t.S.Phase=="block","life effects resume battle");
    }
    public static void Run(){
        foreach(var id in EighthDark.Ids)Check(CardLibrary.Current.Value.Ready.ContainsKey(id),"missing "+id);
        Animals();Sky();Egghead();Emperors();
    }
}
