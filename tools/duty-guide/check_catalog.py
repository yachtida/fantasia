"""Check catalog coverage against FFXIV public data CSVs (optional argv[1])."""
import csv, gzip, json, pathlib, sys
base=pathlib.Path(__file__).resolve().parents[2]/'FantasiaStandalone/GuideData'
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
    count=sum(m['cfc']==int(cfc) and m['kind']=='boss' for m in modules)
    assert count and all(1<=i['before']<=count and i['text'] for i in items),(cfc,count,items)
assert len([m for m in bosses if m['cfc']==1])==3
assert len([m for m in bosses if m['cfc']==2])==4
print(f'{len(dungeons)} dungeons, {len(bosses)} boss stages; {len(catalog["routes"])} duties with curated route notes; {len(catalog["reviewedDuties"])} individually reviewed duties')
if len(sys.argv)>1:
    with open(pathlib.Path(sys.argv[1])/'ContentFinderCondition.csv',encoding='utf-8-sig') as f:
        expected={int(r['#']) for r in csv.DictReader(f) if r['ContentType']=='2' and r['IsInDutyFinder']=='True'}
    assert expected==dungeons,(expected-dungeons,dungeons-expected)
    print(f'PASS {len(expected)}/{len(expected)} Duty Finder dungeon coverage')
hard=[m for m in bosses if m['cfc']==24]
assert len(hard)==3
assert '直接攻撃しない' in hard[0]['critical'][0] and 'ロッティングアロー' in hard[0]['critical'][1]
assert '接触' in hard[1]['critical'][0] and 'NPC' in hard[1]['critical'][0]
assert '優先して倒す' in hard[2]['critical'][0] and 'レッドウェディング' in hard[2]['critical'][0]
assert len(catalog['routes']['24'])==2 and 24 in catalog['reviewedDuties']
assert any('攻撃しない' in w for m in bosses if m['cfc']==40 for w in m.get('critical',[]))
assert all(isinstance(w,str) and w.strip() for m in modules for w in m.get('critical',[]))
print(f'PASS {sum(bool(m.get("critical")) for m in bosses)} boss stages with priority warnings; Tam-Tara Hard regression')
print('PASS catalog structural checks')


assert sum(bool(m.get("oid")) for m in modules)>=900
assert sum(len(m.get("liveRules",[])) for m in modules)>=11
assert all(r.get("text") and (r.get("cast") or r.get("oids")) for m in modules for r in m.get("liveRules",[]))
print("PASS independent encounter identities and live event rule schema")

syrcus=[m for m in modules if m['cfc']==102 and m['kind']=='boss']
assert [m['module'].split('.')[-1] for m in syrcus]==['A21Scylla','A22Glasya','A23Amon','A24Xande']
assert len([m for m in modules if m['cfc']==102 and m['kind']=='trash'])==3
assert any('浮遊' in w for w in syrcus[-1]['critical']) and any(r['cast']==2361 for r in syrcus[-1]['liveRules'])
assert len(catalog['routes']['102'])==3 and 102 in catalog['reviewedDuties']
assert all(m['kind']=='trash' for m in modules if '/Alliance/' in m['source'] and 'trash' in m['source'].lower())
assert len([m for m in modules if m['cfc']==92 and m['kind']=='boss'])==4
assert len([m for m in modules if m['cfc']==111 and m['kind']=='boss'])==4
print("PASS alliance trash never counted as bosses; Syrcus 4 bosses, 3 road encounters")
