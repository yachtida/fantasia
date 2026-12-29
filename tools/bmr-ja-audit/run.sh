#!/usr/bin/env bash
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
DOTNET=${DOTNET:-dotnet}
bmr=$(cd "${BMR_SRC:?set BMR_SRC to a clean BMR 7.5.8.39 checkout}" && pwd)
test "$(git -C "$bmr" rev-parse HEAD)" = 2851935a97a0774b7a75a91376ec883aa4c65d36
python "$here/generate.py"
"$DOTNET" run --project "$here/Audit.csproj" -p:UseSharedCompilation=false -- "$bmr" "$here/hint-inputs.json"
"$DOTNET" run --project "$root/tools/bmr-ja-smoke/Smoke.csproj" -p:UseSharedCompilation=false -- "$here/hint-inputs.json" "$here/coverage.json" | tee "$here/smoke.log"
