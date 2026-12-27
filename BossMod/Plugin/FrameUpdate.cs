using Dalamud.Game.ClientState.Conditions;
using System.Diagnostics;

namespace BossMod;

// Presentation-only frame loop: preserve the observed world and encounter state.
sealed class FrameUpdate(WorldStateGameSync wsSync, PartyRolesManager partyRoles, BossModuleManager bossmod, ZoneModuleManager zonemod)
{
    private TimeSpan _prevUpdateTime;

    public void Run()
    {
        var tsStart = Stopwatch.GetTimestamp();
        Camera.Instance?.Update();
        wsSync.Update(_prevUpdateTime);
        partyRoles.Update();
        bossmod.Update();
        zonemod.ActiveModule?.Update();
        // No action queue, autorotation, automatic movement, or executable hints.
        var uiHidden = Service.GameGui.GameUiHidden || Service.Condition[ConditionFlag.OccupiedInCutSceneEvent]
            || Service.Condition[ConditionFlag.WatchingCutscene78] || Service.Condition[ConditionFlag.WatchingCutscene];
        if (!uiHidden)
            Service.WindowSystem?.Draw();
        _prevUpdateTime = Stopwatch.GetElapsedTime(tsStart);
    }
}
