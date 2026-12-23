#!/usr/bin/env bash
# Lists the built-in visuals that main's changes took out and what took each one's place, for the apps' what's
# new: "commit<tab>old name<tab>new name" a line, newest change first, with no new name when nothing did. The
# title of a change that replaces many at once can't name them all, so the apps add them from this list.
# A visual counts as taken out when its file was deleted and no other file has its name; what replaced it is
# what AppSettings.ReplacedVisuals said as of that change (it moves people's favorites over). Give it the commit
# to list up to.
set -euo pipefail
presets=content/Presets
settings=src/Lucent.Core/Settings/AppSettings.cs
until=${1:-HEAD}

git log --first-parent -m --no-renames --diff-filter=D -n 500 --format=%H "$until" -- "$presets/*.hlsl" | while read -r commit; do
  names=$(git grep -h '^// Name:' "$commit" -- "$presets/*.hlsl" | tr -d '\r')
  replaced=$(git show "$commit:$settings" 2> /dev/null | tr -d '\r' || true)
  git -c core.quotePath=false diff --no-renames --diff-filter=D --name-only "$commit^1" "$commit" -- "$presets/*.hlsl" | while IFS= read -r file; do
    old=$(git show "$commit^1:$file" | tr -d '\r' | sed -n 's/^\xEF\xBB\xBF//; s/^\/\/ Name: *//p' | sed -n 1p)
    if [ -z "$old" ] || grep -Fxq "// Name: $old" <<< "$names"; then continue; fi
    new=$(grep -F "[\"$old\"] = \"" <<< "$replaced" | sed -n '1s/.*\] = "\(.*\)",.*/\1/p' || true)
    printf '%s\t%s\t%s\n' "$commit" "$old" "$new"
  done
done
