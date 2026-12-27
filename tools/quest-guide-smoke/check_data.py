"""Verify quest links and current-sequence coordinates against public FFXIV CSV exports."""
import csv, pathlib, sys
base=pathlib.Path(sys.argv[1])
fixes={(2818065,67328):67326,(2818066,67334):67333,(2818096,67365):67364,(2818110,67437):67410,(2818328,70030):69793}
links={fixes.get((int(r['#']),int(r['Quest'])),int(r['Quest'])) for r in csv.DictReader((base/'AetherCurrent.csv').open()) if int(r['Quest'])}
quests={int(r['#']):r for r in csv.DictReader((base/'Quest.csv').open()) if int(r['#']) in links}
assert set(quests)==links
stages={}
for id,r in quests.items():
    for i in range(24):
        seq=int(r.get(f'TodoParams[{i}].ToDoCompleteSeq','0'))
        if not seq: continue
        locs={int(r.get(f'TodoParams[{i}].ToDoLocation[{j}]','0')) for j in range(8)}-{0}
        stages.setdefault((id,seq),set()).update(locs)
assert all((q,255) in stages for q in links)
assert all(stages.values())
print(f'{len(links)} corrected unique quest links, {len(stages)} quest/sequence pairs with one or more EXD Level rows')
if (base/'Level.csv').exists():
    needed=set.union(*stages.values())
    valid={int(r['#']) for r in csv.DictReader((base/'Level.csv').open()) if int(r['#']) in needed and int(r['Map']) and int(r['Territory'])}
    good=sum(bool(v&valid) for v in stages.values())
    print(f'{good}/{len(stages)} sequence pairs have valid map/territory coordinates')
