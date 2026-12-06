#!/usr/bin/env bash
# パッケージの中のファイルとフォルダに、.meta がそろっているかを確かめる。
# 名前が ~ で終わるフォルダ（Unity が読まない）の中は対象外。
# 使い方: bash tools/check-meta.sh <パッケージのフォルダ>
set -euo pipefail
root="$1"
missing=0
while IFS= read -r path; do
  case "$path" in
    *.meta) [ -e "${path%.meta}" ] || { echo "アセットの無い .meta: $path"; missing=1; } ;;
    *) [ -e "$path.meta" ] || { echo ".meta がありません: $path"; missing=1; } ;;
  esac
done < <(find "$root" -mindepth 1 -name '*~' -prune -o -print)
exit "$missing"
