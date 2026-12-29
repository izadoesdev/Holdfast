#!/bin/bash
# Farm entry point. One process and one log per start, including all three stages of a war.
# Optional fourth argument "lan" runs paired simulations. No sockets or game window.
set -eu
case ${4-} in ""|lan) ;; *) echo "Expected [lan]" >&2; exit 2 ;; esac
export mode=${4-}
cd /tmp/hl
export HF_MONO=1
T=/data/home/hf/bis-$1
O=/data/home/hf/out/crash-${1:0:10}
bash suite/roomy.sh "$O"
mkdir -p "$O"
if [[ ! -f $O/run.dll.mono.exe || $T/Tools/Crash.cs -nt $O/run.dll.mono.exe ]]; then
    # Keep the real checkpoint reader, writer and roster. Only the menu and
    # the entry point that opens the player's own careers depend on the view.
    sed '/public sealed partial class FieldGame/,/^    }/d' "$T/Assets/Scripts/ShortWar.cs" > "$O/War.cs"
    sed '/internal static VeteranRoster Open(/,/^        }/d' "$T/Assets/Scripts/VeteranRoster.cs" > "$O/Roster.cs"
    more=()
    if [[ -f $T/Assets/Scripts/MyArmy.cs ]]; then
        sed 's/=> SavedOptions\.File(.*;/=> null;/' "$T/Assets/Scripts/MyArmy.cs" > "$O/Army.cs"
        more=("$O/Army.cs")
    fi
    ./suite/build.sh "$T" "$O" "$T/Tools/Crash.cs" "$O/War.cs" "$O/Roster.cs" ${more[@]+"${more[@]}"} >"$O/build.log" 2>&1 ||
        { tail -10 "$O/build.log"; echo BUILD FAILED; exit 1; }
fi
d=$(mktemp -d /tmp/crash.XXXXXX)
export d T O
seq "$2" "$(($2+$3-1))" | xargs -P16 -n1 sh -c './suite/run.sh "$T" "$O" "$0" 14400 ${mode:+"$mode"} >"$d/$0.log" 2>&1 || echo "EXIT $?" >>"$d/$0.log"'
echo "battles $3 ended $(grep -l '^END ' "$d"/*.log | wc -l) crashes $(grep -lE '^FAULT |^EXIT ' "$d"/*.log | wc -l) changed-by-preview $(grep -l '^MUTATE' "$d"/*.log | wc -l)"
for f in $(grep -lE '^FAULT |^EXIT |^MUTATE' "$d"/*.log | head -4); do
    echo "== $f"
    grep -nE '^FAULT |^EXIT |^MUTATE|xception|^  at ' "$f" | cut -c1-260 | head -12
done
