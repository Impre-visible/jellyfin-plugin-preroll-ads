#!/usr/bin/env bash
# CalVer for releases: YYYY.M.D.N (four numbers, as Jellyfin/System.Version requires).
#   calver.sh from-tag v2026.12.2      -> 2026.12.2.0
#   calver.sh from-tag v2026.12.02.1   -> 2026.12.2.1
#   calver.sh next [YYYY-MM-DD]        -> next free version for that day (default: today, UTC),
#                                         given the existing v* tags in the repository
set -euo pipefail

normalize() { # strips leading zeros: 02 -> 2
  local out=() p
  IFS=. read -ra parts <<< "$1"
  for p in "${parts[@]}"; do out+=("$((10#$p))"); done
  (IFS=.; echo "${out[*]}")
}

case "${1:-}" in
  from-tag)
    tag="${2:?tag required}"
    if [[ ! "$tag" =~ ^v(20[0-9]{2})\.(0?[1-9]|1[0-2])\.(0?[1-9]|[12][0-9]|3[01])(\.([0-9]{1,4}))?$ ]]; then
      echo "Invalid CalVer tag '$tag' (expected vYYYY.M.D or vYYYY.M.D.N)" >&2
      exit 1
    fi
    v="$(normalize "${tag#v}")"
    [[ "$v" =~ ^[0-9]+\.[0-9]+\.[0-9]+$ ]] && v="$v.0"
    echo "$v"
    ;;
  next)
    day="${2:-$(date -u +%Y-%m-%d)}"
    base="$(normalize "${day//-/.}")"
    n=0
    while git rev-parse -q --verify "refs/tags/v$base.$n" >/dev/null \
       || { [ "$n" -eq 0 ] && git rev-parse -q --verify "refs/tags/v$base" >/dev/null; }; do
      n=$((n + 1))
    done
    echo "$base.$n"
    ;;
  *)
    echo "usage: calver.sh from-tag <tag> | next [YYYY-MM-DD]" >&2
    exit 2
    ;;
esac
