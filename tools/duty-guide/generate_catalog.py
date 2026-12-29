#!/usr/bin/env python3
"""Generate Japanese mechanic cards from the pinned BSD BossMod module source.
Uses only explicit enum IDs and recognized component types; unclassified mechanics
remain unclassified, never manufacture behavior from an ability name.
Human-authored, source-checked notes are maintained separately in research-ja.json.
"""
import json, re, pathlib, collections, gzip, sys
ROOT=pathlib.Path(__file__).resolve().parents[2]
MODULES=ROOT/'BossMod'/'Modules'
OUT=ROOT/'FantasiaStandalone'/'GuideData'/'catalog-ja.json'
FILES=list(MODULES.rglob('*.cs'))
PATTERN=re.compile(r'\[ModuleInfo\((.*?)\)\]\s*(?:(?://[^\n]*\n|/\*.*?\*/)\s*)*(?:public |internal |sealed |unsafe |partial )*class\s+(\w+)',re.S)
ENUM=re.compile(r'\benum\s+AID\s*:\s*uint\s*\{(.*?)\n\}',re.S)
ENTRY=re.compile(r'^\s*(\w+)\s*=\s*(0x[\da-fA-F]+|\d+)[uU]?\s*,?\s*(?://\s*(.*))?$',re.M)
COMPONENT=re.compile(r'\bclass\s+(\w+)[^;{\n]{0,160}?:\s*Components\.(\w+)\s*\(([^;{]{0,700})', re.S)
def getnum(attrs, key):
    m=re.search(r'\b'+key+r'\s*=\s*(\d+)[uU]?',attrs)
    return int(m[1]) if m else 0

texts={}
by_ns=collections.defaultdict(list)
for f in FILES:
    s=f.read_text(encoding='utf-8-sig', errors='replace')
    nm=re.search(r'\bnamespace\s+([\w.]+)\s*[;{]',s)
    if not nm:continue
    ns=nm[1]
    texts[f]=(ns,s)
    by_ns[ns].append(s)

RULES={
'raidwide': ('全体攻撃。ヒーラーは全員のHPを戻す。',8),
'stack': ('頭割り対象に集まって受ける。',10),
'spread': ('他のメンバーと重ならない位置に離れる。',10),
'gaze': ('視線の発生源から顔を背ける。',10),
'knockback': ('吹き飛ばされた先が安全か確認する。',9),
'interrupt': ('詠唱中断可能な場合は中断する。',10),
'tank': ('タンクへの強攻撃。防御バフ・回復を準備。',7),
'donut': ('ドーナツ状の攻撃範囲から外れる。中央の穴が安全なら入る。',6),
'cone': ('扇形の前方範囲を横や後方へ回避。',4),
'rect': ('直線範囲を横に避ける。',4),
'circle': ('表示された円形範囲から出る。',3),
}
def classify(component,args,comment):
    c=component.lower(); a=args.lower(); note=(comment or '').lower()
    if 'stackspread' in c or 'stackandspread' in c: return None
    if 'raidwide' in c:return 'raidwide'
    if 'stack' in c:return 'stack'
    if 'spread' in c:return 'spread'
    if 'gaze' in c:return 'gaze'
    if 'knockback' in c:return 'knockback'
    if 'interrupt' in c:return 'interrupt'
    if 'tankbuster' in c or ('tankbuster' in note and 'cast' in c):return 'tank'
    if 'aoe' in c or 'cleave' in c:
        if 'aoeshapedonut' in a:return 'donut'
        if 'aoeshapecone' in a:return 'cone'
        if 'aoeshaperect' in a:return 'rect'
        if 'locationtargeted' in c or 'aoeshapecircle' in a:return 'circle'
        if c=='simpleaoes' and re.search(r'AID\.\w+\s*,\s*\d+(?:\.\d+)?f?\b',args):return 'circle'
    return None
def read_actions(src):
    found={}
    for en in ENUM.finditer(src):
        for m in ENTRY.finditer(en[1]):
            found[m[1]]=(int(m[2],0),m[3] or '')
    return found
def read_oids(src):
    found={}
    for en in re.finditer(r'\benum\s+OID\s*:\s*uint\s*\{(.*?)\n\}',src,re.S):
        for m in ENTRY.finditer(en[1]):
            found[m[1]]=int(m[2],0)
    return found

def actor_oid(attrs, own, scope):
    explicit=re.search(r'PrimaryActorOID\s*=\s*(?:\(uint\)\s*)?(?:OID\.(\w+)|(0x[\da-fA-F]+|\d+))',attrs)
    if explicit and explicit[2]:return int(explicit[2],0)
    key=explicit[1] if explicit else 'Boss'
    return read_oids(own).get(key,read_oids(scope).get(key,0))

notes=json.loads((OUT.parent/'research-ja.json').read_text()) if (OUT.parent/'research-ja.json').exists() else {'bosses':{},'routes':{}}
# Specific warnings present in source hint methods, not generic shape advice.
# Keep the exact translated instruction; don't infer a mechanic from a method or action name.
translations=json.loads((ROOT/'Localization'/'ja.json').read_text())
LITERAL_HINT=re.compile(r'\bhints\.Add\(\s*"((?:[^"\\]|\\.)+)"\s*[,)]')
SPECIFIC_HINT=re.compile(
    r"^(?:Don't (?:kill|attack|hit|touch)|Do not (?:kill|attack|hit|touch)|"
    r"Kill (?:the |a )?.+(?:first|before|to (?:free|stop|remove|bring)|quickly)|"
    r"Kill (?:the imps|the Putto|the clones|the small dolls)|Destroy the .+|"
    r"Interact with .+|Touch .+|Intercept .+|Pull (?:the boss|Kuribu|lever|the orb) .+|"
    r"Push defeated .+|Eat a fruit .+|Hit the bombs .+|Enter a Watery Grave .+|"
    r"Stand in (?:Mammet Admirer|a slime)|Step in a green circle|"
    r"Break line of sight behind .+|Hide behind (?:meteor|crystal)|"
    r"Pass (?:the tether|the lightning|flames debuff|Prey) .+|"
    r"Pick up (?:gold|seeds) .+|Stacking raidwides, drop bananas .+|"
    r"Avoid bomb chest|Take the arrow into .+|Bring the gel .+)", re.I)
def source_warnings(source):
    found=[]
    for match in LITERAL_HINT.finditer(source):
        key=match[1]
        if not SPECIFIC_HINT.search(key):continue
        value=translations.get(key)
        if value and value!=key and value not in found:
            found.append(value)
    # A direct prohibition must appear ahead of any other hint.
    return sorted(found,key=lambda value: 0 if any(word in value for word in ('攻撃しない','倒さず','触れない','攻撃禁止')) else 1)
result=[]
for f,(ns,s) in texts.items():
    for m in PATTERN.finditer(s):
        attrs,name=m.groups()
        if not re.search(r'GroupType\s*=\s*BossModuleInfo\.GroupType\.CFC\b',attrs):continue
        cfc=getnum(attrs,'GroupID'); nid=getnum(attrs,'NameID')
        if not cfc or 'Maturity.Dummy' in attrs:continue
        if 'Maturity.WIP' in attrs: maturity='wip'
        else:maturity='registered'
        is_dungeon='Dungeon' in f.relative_to(MODULES).parts
        num=re.match(r'D[O0]?(\d+)',name)
        # Use explicit sort order when available (many trash modules specify it).
        num2=re.match(r'D(\d+)',name)
        sort=getnum(attrs,'SortOrder') or (int(num2[1]) if num2 else int(num[1]) if num else 0)
        kind='trash' if is_dungeon and (num2 and num2[1].endswith('0')) else 'boss'
        if is_dungeon and ('Trash' in name or 'trash' in f.name.lower()):kind='trash'
        if is_dungeon:
            # Module file numbering, not registry sort: mixes explicit and default orders in old IDs.
            digits=re.match(r'D(\d+)',name) or re.match(r'DO(\d+)',name)
            if digits:sort=int(digits[1])*10
            if name=='D012CaptainMadisonSecond':sort=121
            if name=='D120Hellbender':kind='boss';sort=730
            if name in ('D052ForgivenApathy','D054ForgivenRevelry','D073YokHuyAttestant'):kind='trash'
            if name=='D172Zu':nid=2261
            if name=='D043Tangata':nid=1197
            if name=='D053Graffias':sort=30
            if name=='D022GalvanthTheDominator':sort=240
        # Use own file first, then other files in the same exact namespace when enums are split.
        scope='\n'.join(by_ns[ns])
        actions=read_actions(scope)
        actions.update(read_actions(s))
        cards={}
        for cm in COMPONENT.finditer(scope):
            cl,component,args=cm.groups()
            for aid in re.findall(r'\bAID\.(\w+)',args):
                if aid not in actions:continue
                id,comment=actions[aid]
                key=classify(component,args,comment)
                if not key: continue
                if kind=='trash' and key not in ('gaze','interrupt','knockback','stack','spread'):continue
                text,priority=RULES[key]
                card={'action':id,'type':key,'text':text,'priority':priority}
                # These upstream component classes explicitly use the cast target,
                # not a ground position or guessed marker assignment.
                if component in ('SpreadFromCastTargets','StackWithCastTargets'):
                    card['targeted']=True
                if priority>cards.get(id,{}).get('priority',0):cards[id]=card
                elif priority==cards.get(id,{}).get('priority',0) and card.get('targeted'):
                    cards[id]['targeted']=True
        # Multiple module classes in one file can share enum/components. These cards are
        # listed as candidates, never asserted to be a timed sequence.
        for aid,(id,comment) in actions.items():
            # Explicit source comments can cover custom components, but never infer from action names.
            note=comment.lower(); key=None
            if 'raidwide' in note or 'raid-wide' in note:key='raidwide'
            elif 'tankbuster' in note:key='tank'
            elif re.search(r'\bgaze\b',note):key='gaze'
            elif 'knockback' in note and 'no knockback' not in note:key='knockback'
            if not key or (kind=='trash' and key not in ('gaze','knockback')):continue
            text,priority=RULES[key]
            cards.setdefault(id,{'action':id,'type':key,'text':text,'priority':priority})
        key=f'{cfc}:{name}'
        # Reviewed mechanic intent overrides generic shape/comment inference.
        for card in notes.get('cardOverrides',{}).get(key,[]):
            assert card['action'] in {v[0] for v in actions.values()}, (key,card)
            cards[card['action']]=card
        ordered=sorted(cards.values(),key=lambda x:(-x['priority'],x['action']))
        manual=notes['bosses'].get(key,[])
        # A file shared by multiple encounters cannot safely assign these hints to one boss.
        unique_module=sum('GroupType' in candidate[1] for candidate in PATTERN.finditer(s))==1
        critical=notes.get('critical',{}).get(key,[])
        if not critical and is_dungeon and unique_module:
            critical=source_warnings(s)
        # Alliance road fights use separate module names or explicit Trash directories.
        # Keep their mechanic cards, but never count them as chronological bosses.
        alliance='Alliance' in f.relative_to(MODULES).parts
        alliance_road={'A12Atomos','A14AllaganBomb','A31Garm','A33QueenScylla','A35Atomos','A10RhalgrEmissary','A10Lions'}
        if alliance and ('trash' in str(f.relative_to(MODULES)).lower() or name in alliance_road):
            kind='trash'
        result.append({'cfc':cfc,'nameId':nid,'oid':actor_oid(attrs,s,scope),'module':ns+'.'+name,'kind':kind,'dungeon':is_dungeon,'sort':sort,
                       'maturity':maturity,'cards':ordered,'liveRules':notes.get('liveRules',{}).get(key,[]),'notes':manual,'critical':critical,'source':str(f.relative_to(ROOT))})
special=[]
for row in result:
    if row['cfc']==2 and row['module'].endswith('.D021VoidSoulcounter'):
        row['sort']=210;row['variant']=1
        for variant in (2,3):
            special.append(dict(row,sort=210+variant,variant=variant))
result.extend(special)
for row in notes.get('synthetic',[]):
    result.append(dict(row,maturity='researched'))
result.sort(key=lambda m:(m['cfc'],m['kind']!='boss',m['sort'],m['module']))
catalog={'schema':1,'modules':result,'routes':notes['routes'],'sources':notes.get('sources',{}),'reviewedDuties':notes.get('reviewedDuties',[])}
encoded=(json.dumps(catalog,ensure_ascii=False,separators=(',',':'))+'\n').encode('utf-8')
if '--check' in sys.argv:
    previous=json.loads(gzip.decompress(OUT.with_suffix('.json.gz').read_bytes()))
    assert previous==catalog,'Catalog is stale; run generate_catalog.py and commit the generated gzip'
else:
    OUT.write_bytes(encoded)
    OUT.with_suffix('.json.gz').write_bytes(gzip.compress(encoded,compresslevel=9,mtime=0))
print('CFC',len({x['cfc'] for x in result}),'dungeons',len({x['cfc'] for x in result if x['dungeon']}),'modules',len(result),'cards',sum(len(x['cards']) for x in result),'trash',sum(x['kind']=='trash' and bool(x['cards'] or x['notes']) for x in result),'curated',sum(bool(x['notes']) for x in result),'bytes',len(encoded))

