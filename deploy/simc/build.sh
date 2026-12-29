#!/usr/bin/env bash
# Builds SimulationCraft with pvp-multipliers.patch and puts the stripped binary at the given path.
#   deploy/simc/build.sh <output file> [work folder]
# Needs git, make, strip and g++ (Ubuntu: apt install git build-essential). JOBS sets the compile jobs.
# SimulationCraft is GPLv3: https://github.com/simulationcraft/simc
set -euo pipefail

SIMC_REPO=https://github.com/simulationcraft/simc.git
SIMC_COMMIT=2415d1e36115f35723552e0a72ada0032048c37f

if [ $# -lt 1 ]; then
  echo "usage: $0 <output file> [work folder]" >&2
  exit 2
fi

here=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
out=$(realpath -m "$1")
jobs=${JOBS:-$(nproc)}

for tool in git make strip g++; do
  if ! command -v "$tool" >/dev/null; then
    echo "$tool is missing" >&2
    exit 1
  fi
done

if [ $# -ge 2 ]; then
  work=$(realpath -m "$2")
  mkdir -p "$work"
else
  work=$(mktemp -d)
  trap 'rm -rf "$work"' EXIT
fi

src=$work/simc
if [ ! -d "$src/.git" ]; then
  git init -q "$src"
fi
git -C "$src" fetch -q --depth 1 "$SIMC_REPO" "$SIMC_COMMIT"
git -C "$src" checkout -q --force FETCH_HEAD
git -C "$src" apply --whitespace=nowarn "$here/pvp-multipliers.patch"

# The Makefile builds for the machine it runs on, but this binary moves to another one: any 64-bit server
# since about 2009 has x86-64-v2
sed -i 's/-march=native/-march=x86-64-v2/' "$src/engine/Makefile"

make -C "$src/engine" -j"$jobs" optimized SC_NO_NETWORKING=1

mkdir -p "$(dirname "$out")"
# Copy next to the target and rename, so a running simc is never written over
tmp=$(mktemp "$out.XXXXXX")
strip -o "$tmp" "$src/engine/simc"
chmod 755 "$tmp"
mv -f "$tmp" "$out"

# A short sim shows that the binary runs and that PvP mode is accepted
"$out" pvp=1 "$src/profiles/MID2/MID2_Mage_Fire.simc" iterations=5 threads=1 output=/dev/null >/dev/null
ls -l "$out"
