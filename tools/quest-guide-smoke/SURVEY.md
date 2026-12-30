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

## v0.12.48 general objective resolver

The v0.12.47 bounded EObj-only implementation above is now superseded.
A single uniquely containing red area can identify a quest-specific
object anywhere inside the radius, not just within 32y of its center.
Overlapping same-map circles require a clearly closest compatible real
marker; different-map or near-tied assignments remain unresolved.
An explicit game Level object ID takes precedence over a broad circle.

Additional real cross-checked fixtures (Questionable same fixed source,
game Quest/Level/ENpcBase/ENpcResident/EObj data):

| Quest, stage | Marker | Authored goal |
|---|---|---|
| 67773 償うべきは, 2 | 6185577 r205; center (473.749,219.58,810.344) | NPC 1016581 オノロワ, (477.37842,223.92603,872.6787), 62.44y XZ offset, Interact |
| 66856 人造硝石強奪犯を追え, 5 | 4629006 r203 | sole WalkTo, 3D position |
| 66280 シルフ族と蛮神ラムウ, 1 | 4323366 r202 | position-only lookout |
| 67033 風のごとく, 1 | 4891652 r203 | NPC1009633 Say, manual |
| 68307 臆病な羊の捕獲, 1 | 6875124 r204 | EObj2008318 Snipe, manual |
| 66323 怨念岩の謎, 1 | 4273290 EObj2001983 | GroundTarget use at known position, manual |
| 67120 Work in Progress, 2 | three overlapping r204 markers | EObj2005403/4/5, AfterInteraction; third is 34.6y from center |
| 68017 Alisaie's Stones, 2 | repeated Level6829460 r105 | EObj2007912/3, AfterItemUse, both ~59y from shared center |
| 67123 Reconnaissance Lost, 4 | 5856623 r204 | no-ID AutoOnEnterArea, exact position |
| 66764 焼かれし者どもの浄化, 1 | shared red centers | distinct target branch eligibility and completion masks |

Rule classification:
- explicit quest-bound Interact/CompleteQuest, and issuer AcceptQuest:
  precise NPC or EObj, preserve the existing restricted interaction feature.
- quest-bound Combat triggered by interaction/item/action/emote,
  duty, item/action/emote/chat, snipe, verified rendezvous:
  movement only, never operate the goal.
- unique authored point trigger (WalkTo, AutoOnEnterArea, position-only
  item/emote etc.) matched against current actual area and progress:
  precise XYZ movement only. Intermediate route waypoints are not
  treated as objectives.
- ordinary OverworldEnemies/FateEnemies hunts, instruction/wait or
  other unmatched/unsupported steps, invalid/unavailable archive:
  leave existing area as such. No inferred hidden coordinates.
- RequiredQuestVariables matches exact specified nibbles (OR alternatives
  across slots), CompletionQuestVariablesFlags matches all specified
  flags (Bitwise or Exact). Unknown conditional state stays unresolved.
  Other SkipConditions, job requirements and unsupported contextual
  predicates are deliberately not guessed.
- Shared circle with several proved pending distinct IDs uses first
  authored pending site; advance on next user request only. Unknown or
  competing locations of the same ID remain unresolved. Exact goal
  positions improve nearest-target selection without trusting stale UI.
- Existing MTR PathToArea validates original map + horizontal circle.
  Exact point-trigger success additionally requires same map and 3D
  distance <=4y; known object route retains MTR's native interaction range
  contract and verifies the map. No additional automatic item/action/
  combat input; no actual FF14/Pad runtime test.
