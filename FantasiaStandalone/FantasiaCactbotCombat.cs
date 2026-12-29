namespace Fantasia;

internal static class FantasiaCactbotCombat
{
    public static IReadOnlyList<EncounterCue> Merge(IReadOnlyList<EncounterCue> fallback,IReadOnlyList<CactbotNotice> imported)
    {
        // Cactbot takes precedence over generic BMR-derived cards for the same
        // action. Exact, curated contextual hints remain the safety override.
        var trusted=fallback.Where(x=>x.Contextual&&x.Action!=0).Select(x=>x.Action).ToHashSet();
        var live=imported.Where(x=>x.Action==0||!trusted.Contains(x.Action)).ToArray();
        var replaced=live.Where(x=>x.Action!=0).Select(x=>x.Action).ToHashSet();
        return live.Select(n=>new EncounterCue(n.Action,n.Type,n.Text,n.Priority,Remaining:n.Remaining,Contextual:true))
            .Concat(fallback.Where(x=>x.Action==0||!replaced.Contains(x.Action)))
            .OrderByDescending(x=>x.Priority).ThenBy(x=>x.Remaining??float.PositiveInfinity).ToArray();
    }
}
