"""Audit static coverage and safety wiring; execute in the upstream checkout with Python 3."""
from pathlib import Path
import json, re
root=Path(__file__).resolve().parents[2]
table=json.loads((root/'Localization/ja.json').read_text(encoding='utf-8-sig'))
keys=set()
for p in (root/'BossMod').rglob('*.cs'):
    src=p.read_text(encoding='utf-8-sig')
    for m in re.finditer(r'\bhints\.Add\(\s*"((?:\\.|[^"\\])*)"',src):
        keys.add(m.group(1).replace('\\n','\n'))
missing=sorted(k for k in keys if k not in table or table[k]==k)
assert not missing, missing
print(f'PASS {len(keys)}/{len(keys)} direct literal hint keys translated')
# Direction/opposite and format anchor tests for high-consequence phrases.
for k,v in {
    'GTFO from aoe!':'攻撃範囲外へ！','Get hit by AOE!':'範囲攻撃を受ける！',
    'Soak the tower!':'塔に入る！','GTFO from tower!':'塔から離れる！',
    'Move!':'移動！',"Don't move!":'動かない！',
    'Spread!':'散開！','Stack!':'頭割り！'
}.items():
    assert table[k]==v, (k,table.get(k))
for k,v in table.items():
    if k==v: continue
    pattern=r'\{(\d+)(?:[^{}]*)\}'
    assert sorted(re.findall(pattern,k)) == sorted(re.findall(pattern,v)), (k,v)
frame=(root/'BossMod/Plugin/FrameUpdate.cs').read_text()
for forbidden in ('FinishActionGather(', 'QueueManualActions(', 'RunAutomovement(', 'hintExecutor.Execute(', 'planner.Update(', 'ai.Update('):
    assert forbidden not in frame, forbidden
for name in ('_updateHook','_useActionHook','_useBozjaFromHolsterDirectorHook','_usePomanderHook','_useStoneHook','_setAutoAttackStateHook'):
    assert re.search(re.escape(name)+r' = new\([^\n]+autoEnable: false\);', (root/'BossMod/Game/ActionManagerEx.cs').read_text()),name
for name in ('_rmiWalkHook','_rmiFlyHook','_mcIsInputActiveHook'):
    assert re.search(re.escape(name)+r' = new\([^\n]+autoEnable: false\);', (root/'BossMod/Game/MovementOverride.cs').read_text()),name
assert 'MultiboxUnlock.Exec();' not in (root/'BossMod/Plugin/Plugin.cs').read_text()
assert 'text = HintTranslation.Translate(text);' in (root/'BossMod/UI/Widgets/UIText.cs').read_text()
print('PASS format placeholders and display-only frame/action/movement wiring')
