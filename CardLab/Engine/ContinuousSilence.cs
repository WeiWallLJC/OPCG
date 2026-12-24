namespace CardLab;

internal sealed partial class Referee
{
    // Persistent aura and temporary silence are independent. Removing the aura
    // cannot erase a separate "until end of turn" effect on the same unit.
    void UpdateSilence(Side p)
    {
        Filter? except=null;
        foreach(var source in p.Board)
            if(!source.TemporarySilence && pool[source.Id].Modifiers?.SilenceAlliesExcept is {} f){
                except=f;break;
            }
        p.Leader.AuraMuted=except!=null;
        foreach(var u in p.Board)
            u.AuraMuted=except!=null && !Effects.Matches(pool[u.Id],u,except,pool[u.Id].Power);
    }
}
