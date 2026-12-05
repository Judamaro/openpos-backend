#!/usr/bin/env bash
# Fails if the code style rules (CONTRIBUTING.md, "Code style") are broken:
#  - a .cs file other than GlobalUsings.cs contains a `using` directive (EF-generated Migrations/ and obj/ are excluded);
#  - a project under src/, tests/ or samples/ has no GlobalUsings.cs.
set -euo pipefail
cd "$(dirname "$0")/.."
failed=0
while IFS= read -r -d '' f; do
  if grep -nE '^(global )?using ' "$f" >/dev/null; then
    echo "using directive outside GlobalUsings.cs: $f" >&2
    failed=1
  fi
done < <(find src tests samples -name '*.cs' ! -name 'GlobalUsings.cs' -not -path '*/obj/*' -not -path '*/bin/*' -not -path '*/Migrations/*' -print0)
while IFS= read -r -d '' project; do
  dir="$(dirname "$project")"
  if [ ! -f "$dir/GlobalUsings.cs" ]; then
    echo "missing GlobalUsings.cs: $dir" >&2
    failed=1
  fi
done < <(find src tests samples -name '*.csproj' -not -path '*/obj/*' -not -path '*/bin/*' -print0)
if [ "$failed" -ne 0 ]; then
  echo "See the \"Code style\" section of CONTRIBUTING.md." >&2
  exit 1
fi
echo "Code style OK"
