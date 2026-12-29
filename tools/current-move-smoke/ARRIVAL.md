# Arrival interaction (v0.12.44.0)

User reported completed navigation without interaction. No live trace was supplied. This fixes reproducible contract and metadata mismatches, not a verified diagnosis of the user's specific last route.

MappingTheRealm [55b5400 revision](https://github.com/PunishXIV/MappingTheRealm/tree/55b5400edc6a045605290c5a4a03021d87fa4778bd):
- `MappingTheRealm/Travel/TravelHost.Endpoints.cs`, `RouteExecutor.PathToInteractableAsync` accepts custom range 0 for normal native approach and returns task on route completion.
- `RouteExecutor.Interactions.cs`, `WalkingPathValidation.cs`: default NPC reach is 6y plus both radii minus margin, with a game-native check. A successful route may end 5.5y away. The previous fixed 4.5y center-distance gate always rejected that otherwise valid interaction.
- `MappingTheRealm.WorldTravel/GameInterop/ClientStructsRuntime.cs`: native check `EventFramework.CheckInteractRange(player,target,1,false)`. Fantasia now checks that authority after its existing exact object and floor validation. It does not blindly expand distance.
- `TargetSystem.InteractWithObject(GameObject*, bool checkLineOfSight = true)` in [FFXIVClientStructs](https://github.com/aers/FFXIVClientStructs/blob/main/FFXIVClientStructs/FFXIV/Client/Game/Control/TargetSystem.cs). Keep true; sending once does not prove the conversation opened.

Navigation could also resolve an imprecise marker to a live NPC, but auto-interact armed against its original unrefined height. Only a unique already-loaded target of the known base ID close to the selected XZ, same map/territory, whose position matches the resolved destination, can now supply missing exact height. Area markers, ambiguous identity/floors, blocked interaction types, wrong quest stage, combat, duty, cutscene, another route and changed player/map remain excluded. Clear Japanese explanations for skipped arms, stops and timeout cause. No menu clicking, automatic retries, choice selection, reward automation or interaction from generic flags/saved points.

Unit and mock route tests cover native-in-range 5.5y, native denial, wrong floor, duplicate, exact live-height confirmation, timeout cause, and actual QuestMove → MTR completion → wait → one call → no repeats. SDK build/fixtures are not actual FF14 gameplay.
