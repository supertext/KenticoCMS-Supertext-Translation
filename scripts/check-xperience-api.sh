#!/usr/bin/env bash
# Checks that the package, built against the oldest supported Xperience (31.0.0), still binds to every
# Xperience member it calls in a newer refresh (default: the newest 31.x). See docs/DEVELOPER.md → Xperience versions.
# Usage: scripts/check-xperience-api.sh [version, e.g. 31.11.0 or 31.*]
set -euo pipefail
newest="${1:-31.*}"
root="$(cd "$(dirname "$0")/.." && pwd)"
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
dotnet build "$root/src/Supertext.Kentico.Xperience.Translation" -c Release -p:KenticoVersion=31.0.0 -o "$tmp/package" -nologo -v q
dotnet build "$root/tools/XperienceApiCheck" -c Release "-p:KenticoVersion=$newest" -o "$tmp/check" -nologo -v q
aspnet="$(dotnet --list-runtimes | awk '$1 == "Microsoft.AspNetCore.App" && $2 ~ /^10\./ { v = $2; d = $3 } END { gsub(/[\[\]]/, "", d); print d "/" v }')"
dotnet "$tmp/check/XperienceApiCheck.dll" "$tmp/package/Supertext.Kentico.Xperience.Translation.dll" "$tmp/check" "$aspnet"
