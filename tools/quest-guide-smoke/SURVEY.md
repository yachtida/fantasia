# Survey-site navigation regression (v0.12.47)

A red quest circle is a horizontal area, not an exact point. MTR's
`PathToArea` contract permits any reachable point inside that radius.
Some quests, however, put an exact, interactable survey object inside
a very large red circle. Treating those as pure areas is misleading.

Sources inspected:
- Questionable source archive pin `c8e3c2d932640fec5b65d594927e1b77b3268dd5`
  (the optional archive already supported by Fantasia). Source schema:
  `Combat` + `EnemySpawnType: AfterInteraction`, with DataId, XYZ,
  TerritoryId, and optional six-byte completion flags.
- MappingTheRealm source `55b5400`; PathToArea/AreaGroundSearch:
  horizontal radius membership, not center arrival.
- FFXIV Quest, Level, and EObj sheets: exact EObj association is checked
  against the actual quest's row, never the localized object name.
  QuestWork is read for the current accepted sequence.

Regression fixture facts (minimal, no third-party archive distributed):

| Quest | Level/marker | Verified EObj ID | Progress |
|---|---|---|---|
| 67771 ただいま警備強化中！ | 6185526, radius 203 | 2006869 | sixth byte bit 128 |
| 67771 ただいま警備強化中！ | 6200210, radius 203 | 2006870 | sixth byte bit 64 |
| 66764 焼かれし者どもの浄化 | 4553373, radius 203 | 2003167 | high-nibble mask 4 |
| 66764 焼かれし者どもの浄化 | 4553370, radius 204 | 2003169 and 2003168 | high-nibble masks 1 and 2 |
| 66754 灰燼を成す者 | 4507094, direct event object | 2002931 | single-step sequence, no flags |

The pinned archive contains 608 AfterInteraction combat steps across
373 quests. 472 have potential EObj IDs and XYZ; this is a candidate
count, not a claim of 472 verified or runnable in-game sites.
Only the uniquely nearest compatible real marker (maximum 32y from an
area center, inside its radius), exact quest-specific EObj, and
unambiguously pending completion predicate may promote a circle to the
authored XYZ. A second equally close marker or multiple pending targets
for one marker stays an area. Completed targets are excluded from
selection. Current stage is rechecked on the player's click. Missing
archive, unverified data, or unsupported progress semantics fall back to
the ordinary quest marker. Movement toward a verified exact survey site
never automatically triggers an encounter or interacts with the object.

Pure search circles still use their original horizontal center and
radius. MTR mesh elevation may refine Y only. A completed IPC task
does not count as arrival if the player is outside the requested
circle or on the wrong map.

Run:
```sh
dotnet run -c Release --project tools/quest-guide-smoke
dotnet run -c Release --project tools/current-move-smoke
```

These tests exercise resolver logic and movement through mock IPC,
including stale/unknown progress, both orders of the two wolf survey
flags, shared-area ambiguity, and center/edge/floor conditions.
Real game traversal and interaction need in-game confirmation.
