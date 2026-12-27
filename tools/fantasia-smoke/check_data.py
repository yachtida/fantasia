"""Validate the joined game table relationships with an independently exported CSV snapshot.
Run with the path to English CSV data from https://github.com/xivapi/ffxiv-datamining.
No game records are redistributed with this test.
"""
import csv, sys
from pathlib import Path
from collections import defaultdict
p=Path(sys.argv[1])
def rows(name):
    with (p/(name+".csv")).open(encoding="utf-8-sig",newline="") as f:
        yield from csv.DictReader(f)
cur={int(r['#']):int(r['Quest']) for r in rows('AetherCurrent')}
zones={int(r['Territory']):{int(v) for k,v in r.items() if k.startswith('AetherCurrents') and int(v)} for r in rows('AetherCurrentCompFlgSet')}
field={i for i,q in cur.items() if not q}&set.union(*zones.values())
eobj={int(r['#']):int(r['Data']) for r in rows('EObj') if int(r['Data']) in field}
coords=defaultdict(list)
for r in rows('Level'):
    c=eobj.get(int(r['Object']))
    if c and c in zones.get(int(r['Territory']),set()) and int(r['Map']):coords[c].append(r)
assert set(coords)==field, sorted(field-set(coords))
assert all(len(x)==1 for x in coords.values())
print(f'Field aether currents: {len(coords)}/{len(field)} uniquely matched through EObj → Level')
items={int(r['#']):r for r in rows('Item')}
cats={int(r['#']):r for r in rows('ClassJobCategory')}
offers=defaultdict(list)
for r in rows('SpecialShop'):
    ispoetics = 'Allagan Tomestones of Poetics' in r['Name']
    for i in range(60):
        prefix=f'Item[{i}].'
        costs=[(int(r[prefix+f'ItemCost[{j}]']),int(r[prefix+f'CurrencyCost[{j}]'])) for j in range(3)]
        paid=[(c,n) for c,n in costs if n]
        if not paid or any(not (c==28 or (c==1 and r['UseCurrencyType']=='4' and ispoetics)) for c,n in paid):continue
        price=sum(n for _,n in paid)
        for j in range(2):
            item=items.get(int(r[prefix+f'Item[{j}]']))
            if item and int(item['EquipSlotCategory']) and item['IsPvP']=='False':offers[int(item['#'])].append((price,r['Name']))
print(f'Unique equippable Poetics offers: {len(offers)}')
for lvl,ilvl in [(50,130),(60,270),(70,400),(80,530),(90,660)]:
    valid=[i for i in offers if int(items[i]['LevelEquip'])<=lvl and cats.get(int(items[i]['ClassJobCategory']),{}).get('WHM')=='True']
    # White mage's best available cap-tier equipment should correspond to known augmented Poetics series.
    best=max(int(items[i]['LevelItem']) for i in valid)
    assert best==ilvl,(lvl,best)
    chest=[i for i in valid if items[i]['EquipSlotCategory']=='4' and int(items[i]['LevelItem'])==ilvl]
    assert chest,(lvl,'missing chest')
    i=chest[0]
    price=min(x[0] for x in offers[i])
    assert price==510,(lvl,price)
    print(f'WHM Lv{lvl} IL{ilvl}: {items[i]["Name"]} / {price} Poetics')
