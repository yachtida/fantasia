#!/usr/bin/env bash
# One-time materialization of the exact public baseline; Fantasia changes always win.
set -euo pipefail
cd "$(git rev-parse --show-toplevel)"
base_commit=8396f20e160394b5180d1f89835cd634445770a3
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
if [ -n "${FANTASIA_BASE_REPO:-}" ]; then
    repo="$FANTASIA_BASE_REPO"
else
    repo="$tmp/repo"
    git init -q "$repo"
    git -C "$repo" fetch --depth=1 https://github.com/yachtida/bossmodreborn.git "$base_commit"
fi
git -C "$repo" cat-file -e "$base_commit^{commit}"
mkdir "$tmp/base"
git -C "$repo" archive "$base_commit" | tar -xf - -C "$tmp/base"
python3 - "$tmp/base" <<'PY'
from pathlib import Path
import hashlib, shutil, sys
base=Path(sys.argv[1])
root=Path('.')
exclude={'BossMod/BossModReborn.json','BossMod/BossModReborn.csproj.lscache'}
for f in base.rglob('*'):
    if not f.is_file(): continue
    rel=f.relative_to(base)
    if rel.parts[0]=='.github' or str(rel) in exclude: continue
    dest=root/rel
    if dest.exists(): continue
    dest.parent.mkdir(parents=True,exist_ok=True)
    shutil.copy2(f,dest)
# Verify source against the exact delivered v0.1.0 snapshot, allowing C# checkout line endings.
excluded={'README.md','manifest.json','tools/import-base.sh'}
files={str(f.relative_to(root)):f for f in root.rglob('*') if f.is_file() and not any(x in ('bin','obj','.git','__pycache__','.github') for x in f.relative_to(root).parts) and f.suffix!='.lscache' and str(f.relative_to(root)) not in excluded}
h=hashlib.sha256()
for path,f in sorted(files.items()):
    data=f.read_bytes()
    if f.suffix=='.cs': data=data.replace(b'\r\n',b'\n')
    h.update(path.encode()+b'\x00'+hashlib.sha256(data).digest())
assert len(files)==4373,(len(files),'source count mismatch')
assert h.hexdigest()=='81d0f58b02f0730187b7b39d5b9b9ab0292db7cc9d17ffc02a2fd493e4efad39',('source digest mismatch',h.hexdigest())
print('Verified Fantasia source: 4373 files, exact content digest.')
PY
