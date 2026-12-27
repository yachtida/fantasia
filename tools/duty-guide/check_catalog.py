"""Check catalog coverage against FFXIV public data CSVs (optional argv[1])."""
import csv, gzip, json, pathlib, sys
base=pathlib.Path(__file__).resolve().parents[2]/'BossMod/Fantasia/GuideData'
with gzip.open(base/'catalog-ja.json.gz','rt',encoding='utf-8') as f:
    catalog=json.load(f)
if (base/'catalog-ja.json').exists():
    assert json.loads((base/'catalog-ja.json').read_text())==catalog
modules=catalog['modules']
dungeons={m['cfc'] for m in modules if m['dungeon'] and m['kind']=='boss'}
bosses=[m for m in modules if m['dungeon'] and m['kind']=='boss']
assert all(m['cards'] or m['notes'] for m in bosses)
assert all(m['nameId']>0 for m in bosses)
assert all(c['action']>0 and c['text'] for m in modules for c in m['cards'])
for cfc,items in catalog['routes'].items():
    count=sum(m['cfc']==int(cfc) for m in bosses)
    assert count and all(1<=i['before']<=count and i['text'] for i in items),(cfc,count,items)
assert len([m for m in bosses if m['cfc']==1])==3
assert len([m for m in bosses if m['cfc']==2])==4
print(f'{len(dungeons)} dungeons, {len(bosses)} boss stages; {len(catalog["routes"])} duties with curated route notes; {len(catalog["reviewedDuties"])} individually reviewed duties')
if len(sys.argv)>1:
    with open(pathlib.Path(sys.argv[1])/'ContentFinderCondition.csv',encoding='utf-8-sig') as f:
        expected={int(r['#']) for r in csv.DictReader(f) if r['ContentType']=='2' and r['IsInDutyFinder']=='True'}
    assert expected==dungeons,(expected-dungeons,dungeons-expected)
    print(f'PASS {len(expected)}/{len(expected)} Duty Finder dungeon coverage')
print('PASS catalog structural checks')
