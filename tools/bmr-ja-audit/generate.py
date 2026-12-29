"""Transfer the existing human-reviewed dictionary plus reviewed stable output templates."""
from pathlib import Path
import json
root=Path(__file__).resolve().parents[2]
d=json.loads(Path(__file__).with_name('base-fixed.json').read_text(encoding='utf-8-sig'))
d={k:v for k,v in d.items() if k!=v and v}
d.update({
 'Raidwide damage incoming!':'全体攻撃が来る','Raidwide damage incoming':'全体攻撃が来る',
 'Spread out!':'散開！','Spread out':'散開！',
 'Move out of the AoE!':'攻撃範囲外へ！','Move out of the AoE':'攻撃範囲外へ！',
 'Drop your meteor away from the others!':'自分の隕石は他の隕石から離して置く！',
 'Raidwides':'全体攻撃が複数回','Spread and avoid the cone!':'散開して、扇範囲を避ける！',
 'Spread and get hit by the cone!':'散開して、扇範囲を受ける！','Stack middle for chains!':'鎖に備えて中央に集合！',
 'Stack with partner!':'相方と頭割り！','Your tower misses the platforms!':'自分の塔が足場に重なっていない！',
 'Spread! (debuff: green)':'散開！（緑デバフ）','Spread! (debuff: purple)':'散開！（紫デバフ）','Spread! (debuff: none)':'散開！（デバフなし）',
})
rules=[]
for line in Path(__file__).with_name('templates.tsv').read_text().splitlines():
 if not line or line.startswith('#'):continue
 pat,ja=line.replace('\\n','\n').split('\t')
 if pat in d and d[pat]!=ja:raise ValueError(f'conflicting fixed rule {pat}')
 if '{' not in pat:d[pat]=ja
 else:rules.append(dict(pattern=pat,text=ja))
(r:=root/'FantasiaStandalone/GuideData/bmr-hints-ja.json').write_text(json.dumps(dict(fixed=dict(sorted(d.items())),dynamic=rules),ensure_ascii=False,indent=2)+'\n')
print(len(d),len(rules),r.name)
