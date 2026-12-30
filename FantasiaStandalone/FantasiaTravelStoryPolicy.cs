namespace Fantasia;

// Native event categories, reduced to the particular transport events MTR
// supports. Unknown means there is no confirmed active event identity;
// Other means an actual, non-transport event (including quest/story).
internal enum StoryEventKind { Unknown,Aethernet,Warp,ChocoboPorter,Other }

internal readonly record struct StoryEventEvidence(StoryEventKind First=StoryEventKind.Unknown,
    StoryEventKind Second=StoryEventKind.Unknown,StoryEventKind Target=StoryEventKind.Unknown,bool TalkVisible=false)
{
    public string Describe=>$"event={First}/{Second}, target={Target}, Talk={TalkVisible}";
}

internal static class FantasiaTravelStoryPolicy
{
    // These are the exact current-command strings from the documented MTR
    // GetNavigationStatus IPC, not an ownership guess or a route plan's next leg.
    private static StoryEventKind CommandKind(string? phase)=>phase switch
    {
        "UseAethernet"=>StoryEventKind.Aethernet,
        "UseWarp"=>StoryEventKind.Warp,
        "UseChocoboPorter"=>StoryEventKind.ChocoboPorter,
        _=>StoryEventKind.Unknown
    };

    private static bool Matches(string? phase,StoryEventKind kind) =>
        kind is not (StoryEventKind.Unknown or StoryEventKind.Other)&&
        (CommandKind(phase)==kind||
         // Foundation/housing transports can use an aetheryte on a warp leg.
         phase=="UseWarp"&&kind==StoryEventKind.Aethernet||
         phase is "Teleporting" or "WaitingForTerritory" or "UseReturn");

    // A genuine scene/cutscene flag is handled before this method. It is never
    // exempted here. Only the ambiguous OccupiedInQuestEvent can be a normal
    // menu state. An explicit non-transport event always defeats stale targets.
    public static bool TryTransport(bool ownRoute,string? phase,StoryEventEvidence evidence,
        bool betweenAreas,bool usingTaxi,StoryEventKind accepted,out StoryEventKind current)
    {
        current=StoryEventKind.Unknown;
        if(!ownRoute||evidence.First==StoryEventKind.Other||evidence.Second==StoryEventKind.Other)return false;
        var active=evidence.First!=StoryEventKind.Unknown?evidence.First:evidence.Second;
        if(evidence.First!=StoryEventKind.Unknown&&evidence.Second!=StoryEventKind.Unknown&&
            evidence.First!=evidence.Second)return false;
        if(active!=StoryEventKind.Unknown)
        {
            if(!Matches(phase,active))return false;
            // During a transition the old target may be unloaded; the active
            // native event is authoritative. Outside it, contradictory live
            // target evidence is safer to stop than to advance.
            if(!betweenAreas&&!usingTaxi&&evidence.Target!=active&&
                (evidence.Target!=StoryEventKind.Unknown||evidence.TalkVisible))return false;
            current=active;return true;
        }
        // MTR AdvanceRegularAethernet explicitly sets the source crystal as
        // target before awaiting OccupiedInQuestEvent. Its native event may not
        // be populated at the rising edge. An actual transport object/handler
        // AND matching owned command, never an ordinary Talk page, is enough
        // to recognize that menu before the first update.
        if(!evidence.TalkVisible&&Matches(phase,evidence.Target))
        {
            // WaitingForTerritory alone must not turn a stale target into a
            // new exception. Only a previously identified transition can.
            if(CommandKind(phase)!=StoryEventKind.Unknown||accepted==evidence.Target&&betweenAreas)
            {current=evidence.Target;return true;}
        }
        // Permit only an already confirmed ongoing transport across actual
        // loading/taxi frames when the source object is no longer loaded.
        if(!evidence.TalkVisible&&evidence.Target==StoryEventKind.Unknown&&
            (betweenAreas||usingTaxi)&&Matches(phase,accepted))
        {current=accepted;return true;}
        return false;
    }
}
