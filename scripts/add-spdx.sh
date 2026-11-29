#!/usr/bin/env bash
# Prepends the SPDX header to every .cs file that lacks it (excluding bin/obj).
set -euo pipefail
cd "$(dirname "$0")/.."
header='// SPDX-License-Identifier: AGPL-3.0-or-later'
while IFS= read -r -d '' f; do
  if ! head -n1 "$f" | grep -qF "$header"; then
    { printf '%s\n' "$header"; cat "$f"; } > "$f.tmp" && mv "$f.tmp" "$f"
    echo "added: $f"
  fi
done < <(find . -name '*.cs' -not -path '*/bin/*' -not -path '*/obj/*' -not -path './.git/*' -print0)
