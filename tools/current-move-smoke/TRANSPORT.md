# Transport vs. story-event cancellation regression (0.12.49)

Reported after 0.12.48: MTR 2.0.0.6 caller Fantasia,
PathToInteractable, territory 418, base ID 1012251, range 3.
Route: sprinting -> Aethernet (70:82) -> sprinting.
First leg completed at 1.25s; "Using aethernet" and
"Route cancelled" both at 1.27s. Manual aethernet before
requesting the route again worked.

## Source evidence

MappingTheRealm public source at
`55b5400edc6a045605290c5a4a03021d87fa4778bd` and
`48408f178597cb46dac1e5be26eaf7f995e1887bbccff1f3758ff9920de17964`:

- `MappingTheRealm/Travel/RouteExecutor.Aethernet.cs`:
  `AdvanceRegularAethernet` opens the actual source crystal menu;
  its menu advancement explicitly requires the source target base ID
  and `OccupiedInQuestEvent` OR `OccupiedInEvent`.
- `MappingTheRealm/Travel/TravelHost.NavigationEndpoints.cs`:
  documented `GetNavigationStatus` returns the current command type
  (`UseAethernet`, `UseWarp`, `UseChocoboPorter`) or the explicit
  transition status `Teleporting`/`WaitingForTerritory`.
  `IsPathingForCaller` identifies actual caller ownership.
- `MappingTheRealm/Travel/TravelHost.cs`: "Route cancelled" is
  recorded when its route cancellation token is cancelled. Interrupted
  but uncancelled movement is reported as a failed route instead.
  `TravelHost.Endpoints.cs` Stop is caller-scoped; `ActiveRoute.cs`
  also permits route replacement, UI/global stops and shutdown.
- Fantasia 0.12.46 through 0.12.48 treated every
  `OccupiedInQuestEvent` rising edge as a story event, immediately
  stopping its owned route. That collides with MTR's documented
  aethernet interaction path. Timing is consistent with the report,
  but the actual game flag/event-state values were not captured,
  so the user's exact stop trigger remains a strong inference.

## Safe distinction

The ambiguous QuestEvent flag alone may be a travel menu.
Require an outstanding Fantasia request, caller ownership and an allowed
current MTR transport command plus corroboration from the game's active
event state (`EventFramework.EventState1/2` occupied condition and
`EventHandlerContent.Aetheryte`, `HousingAethernet`, `Warp`,
`ChocoboTaxiStand`) or actual transport target/handler before the menu
opens. An active event for another purpose overrides the target hint.
A regular target-only exception cannot advance an ordinary Talk page.
A verified ongoing transport can cross an actual loading/taxi transition
when the source target is unloaded. Clearing the flag clears that
exception. A new/unverified flag, unknown IPC or contradictory state
fails closed. No game input is added.

The three cutscene flags (`WatchingCutscene`, `WatchingCutscene78`,
`OccupiedInCutSceneEvent`) still stop immediately, even on a
confirmed traffic leg or during loading. Every frame rechecks the
active event, so a quest/story event replacing a menu while QuestEvent
stays set also stops the route. Pending local/arrival continuations
are discarded as before. Unknown scripted CustomTalk warps remain
protected; do not guess based on an arbitrary NPC name or phase.
Cancellation reasons now distinguish a confirmed Fantasia story stop
from an MTR task reporting cancelled.

## Verification

Run `dotnet run -c Release --project tools/current-move-smoke` against
mock IPC/condition transitions. Tests use the same OnStoryConditionChanged
method called from the production Dalamud event subscription, and the
actual movement entry/scheduling loop. Exercise the reported 3-leg route,
normal teleport/warp/porter, the rise and fall of the ambiguous flag,
loading with source target unloaded, every movie flag even while
transport evidence is valid, same-flag transition to story, ambiguous
Talk/unknown/contradictory event, other caller ownership, late task
completion and one-shot arrival interaction. No real FF14 runtime or
actual MTR DLL/Pad hardware was run.
