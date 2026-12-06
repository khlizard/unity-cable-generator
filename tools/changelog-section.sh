#!/usr/bin/env bash
# CHANGELOG から「## <版>」の節の本文を取り出す。節が無い・空なら失敗する。
# 使い方: bash tools/changelog-section.sh <CHANGELOG.md> <版>
set -euo pipefail
file="$1"
version="$2"
body=$(awk -v v="$version" '
  /^## / { if (found) exit; if ($2 == v) { found = 1; next } }
  found { print }
' "$file" | tr -d '\r')
if [ -z "$(printf '%s' "$body" | tr -d '[:space:]')" ]; then
  echo "CHANGELOG に ## $version の節がありません（または空です）: $file" >&2
  exit 1
fi
printf '%s\n' "$body"
