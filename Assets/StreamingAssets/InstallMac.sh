#!/bin/sh
# Runs from the installed game. Only the local player can authorize the swap.
set -eu
PATH=/usr/bin:/bin:/usr/sbin:/sbin
export PATH
umask 077
stage=$1
app=$2
archive=$3
digest=$4
version=$5
game=$6
cd "$stage"
failed() { printf '%s\n' "$1" > failed; exit 1; }
prepared=no
finish() {
    if [ ! -f ready ] && [ ! -f failed ]; then
        printf '%s\n' 'Could not prepare this update.' > failed
    fi
    # Only remove the scratch directory this process created, never a backup.
    if [ "$prepared" = yes ] && [ ! -d previous.app ]; then rm -rf ./new; fi
    touch finished
}
trap finish EXIT
[ -d "$app/Contents" ] && [ ! -L "$app" ] || failed "Move Siltline to a writable folder first."
actual=$(shasum -a 256 < "$archive")
[ "${actual%% *}" = "$digest" ] || failed "File verification failed. Download again."
mkdir new
prepared=yes
ditto -x -k "$archive" new || failed "Could not unpack the update. Check free disk space."
next="$stage/new/Siltline.app"
[ -d "$next/Contents" ] && [ ! -L "$next" ] || failed "Missing Siltline app."
codesign --verify --strict --deep -R='identifier "game.siltline.vale"' "$next" || failed "The Mac game failed its signature check."
[ "$(plutil -extract CFBundleShortVersionString raw -o - "$next/Contents/Info.plist")" = "$version" ] ||
    failed "The game version does not match the release."
touch ready
# Never replace the application after cancellation, a crash or a hung shutdown.
i=0
while [ ! -f apply ] || kill -0 "$game" 2>/dev/null; do
    [ -d "$stage" ] && [ ! -f cancel ] && [ "$i" -lt 300 ] || exit 1
    i=$((i+1))
    sleep .2
done
mv "$app" previous.app || failed "Could not move the old game."
if ! mv "$next" "$app"; then
    mv previous.app "$app"
    failed "Could not replace the game."
fi
if ! open "$app"; then
    mv "$app" "$next"
    mv previous.app "$app"
    failed "Could not start the update. The previous game was restored."
fi
