namespace CardLab;

internal sealed partial class Referee
{
    // Finish the original simultaneous rest before choosing a substitute.
    // A remaining active ally may only be used once across the whole batch.
    void OfferRestWindow(List<Choice> moves){
        var window=s.RestWindows![0];
        moves.Add(new("acceptRest:"+window.Uid,"acceptRest","按原效果横置 "+Name(window.Uid),window.Uid));
        var protectedIds=s.RestWindows.Select(w=>w.Uid).ToHashSet();
        foreach(var other in Mine.Board.Where(u=>!protectedIds.Contains(u.Uid) && CanRest(u)))
            moves.Add(new($"redirectRest:{window.Uid}:{other.Uid}","redirectRest","改为横置 "+Name(other.Uid),window.Uid,Target:other.Uid));
    }
    void ResolveRestWindow(Choice a){
        var window=s.RestWindows![0];
        s.RestWindows=s.RestWindows.Length==1?null:s.RestWindows[1..];
        int who=window.Seat;
        bool replace=a.Kind=="redirectRest";
        var affected=Unit(replace?a.Target:window.Uid);
        RestUnit(who,affected,causedBy:replace?who:1-who,source:replace?Unit(window.Uid).Id:window.Source,redirected:true);
        s.Emit("rest",replace?who:1-who,(replace?"替代横置 ":"横置 ")+Name(affected.Uid),target:affected.Uid);
        Continue(s.Resume);
    }
}
