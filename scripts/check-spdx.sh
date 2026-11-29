#!/usr/bin/env bash
# Fails if any .cs file does not start with the SPDX license header (OSS-02).
set -euo pipefail
cd "$(dirname "$0")/.."
header='// SPDX-License-Identifier: AGPL-3.0-or-later'
missing=0
while IFS= read -r -d '' f; do
  if [ "$(head -n1 "$f")" != "$header" ]; then
    echo "missing SPDX header: $f" >&2
    missing=1
  fi
done < <(find . -name '*.cs' -not -path '*/bin/*' -not -path '*/obj/*' -not -path './.git/*' -print0)
if [ "$missing" -ne 0 ]; then
  echo "Run scripts/add-spdx.sh to fix." >&2
  exit 1
fi
echo "SPDX headers OK"
