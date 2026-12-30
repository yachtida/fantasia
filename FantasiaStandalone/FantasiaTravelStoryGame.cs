using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.Enums;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Component.GUI;
using NativeGameObject=FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;

namespace Fantasia;

// Read-only evidence from the game's event framework; never advance a menu,
// change a target or send an input. An invalid/absent state remains unknown.
internal static class FantasiaTravelStoryGame
{
    private static StoryEventKind Kind(EventId id)=>id.Id==0?StoryEventKind.Unknown:id.ContentId switch
    {
        EventHandlerContent.Aetheryte or EventHandlerContent.HousingAethernet=>StoryEventKind.Aethernet,
        EventHandlerContent.Warp=>StoryEventKind.Warp,
        EventHandlerContent.ChocoboTaxiStand=>StoryEventKind.ChocoboPorter,
        _=>StoryEventKind.Other
    };

    private static StoryEventKind Active(EventState state)
    {
        // Do not classify every registered event or leftover EventId as active.
        // Only an event state holding a currently occupied game condition is
        // evidence for the interaction we are protecting.
        var occupied=(ConditionFlag)state.OccupiedConditionId;
        if(occupied is not (ConditionFlag.OccupiedInEvent or ConditionFlag.OccupiedInQuestEvent or ConditionFlag.Occupied))return StoryEventKind.Unknown;
        // On ConditionChange, the matching QuestEvent edge can precede the
        // condition service snapshot; the native state is itself evidence.
        if(occupied!=ConditionFlag.OccupiedInQuestEvent&&!Service.Condition[occupied])return StoryEventKind.Unknown;
        return Kind(state.EventId);
    }

    public static unsafe StoryEventEvidence Read()
    {
        var framework=EventFramework.Instance();
        var first=framework==null?StoryEventKind.Unknown:Active(framework->EventState1);
        var second=framework==null?StoryEventKind.Unknown:Active(framework->EventState2);
        var target=StoryEventKind.Unknown;
        if(Service.TargetManager.Target is {} selected&&selected.Address!=0)
        {
            var native=(NativeGameObject*)selected.Address;
            target=Kind(native->EventId);
            // A multi-handler NPC may expose a default talk EventId on the
            // object while the actual active event is the taxi/warp handler.
            // Only the native occupied state's exact GameObjectId may
            // override that static object hint.
            if(framework!=null&&selected.GameObjectId!=0)
            {
                bool firstIsTarget=first!=StoryEventKind.Unknown&&framework->EventState1.ObjectId.Id==selected.GameObjectId;
                bool secondIsTarget=second!=StoryEventKind.Unknown&&framework->EventState2.ObjectId.Id==selected.GameObjectId;
                if(firstIsTarget&&secondIsTarget&&first!=second)target=StoryEventKind.Other;
                else if(firstIsTarget)target=first;
                else if(secondIsTarget)target=second;
            }
            // Main crystals and city shards are explicitly typed by the game
            // even before the event handler is attached on the opening frame.
            if(target==StoryEventKind.Unknown&&selected.ObjectKind==ObjectKind.Aetheryte)target=StoryEventKind.Aethernet;
            else if(target==StoryEventKind.Unknown&&selected.ObjectKind!=ObjectKind.Aetheryte)target=StoryEventKind.Other;
        }
        var talk=(AtkUnitBase*)Service.GameGui.GetAddonByName("Talk").Address;
        return new(first,second,target,talk!=null&&talk->IsVisible);
    }
}
