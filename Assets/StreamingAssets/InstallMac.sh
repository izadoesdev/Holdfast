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
format=${7:-zip}
cd "$stage"
failed() { printf '%s\n' "$@" > failed; exit 1; }
# DesktopInstall reads the byte count, never the file contents.
advance() { [ ! -f cancel ] || exit 1; printf . >> progress; }
incompatible() { failed "Game data changed. Download the full update." full; }
invalid_bundle() {
    if [ "$format" = xz ]; then failed "$1 Download the ZIP instead." full; fi
    failed "$1"
}
discard_new=no
installed=no
finish() {
    set +e
    rm -f ready progress apply
    if [ "$installed" = no ] && [ ! -f cancel ] && [ ! -f failed ]; then
        printf '%s\n' 'Could not prepare this update.' > failed
    fi
    if [ "$discard_new" = yes ]; then rm -rf ./new; fi
    if [ "$installed" = yes ]; then
        rmdir new 2>/dev/null
        # Leave manual archives and any newer download alone.
        case "$archive" in
            */Updates/Siltline-mac.zip)
                current=$(nice -n 15 openssl dgst -sha256 -r < "$archive" 2>/dev/null)
                if [ "${current%% *}" = "$digest" ]; then rm -f "$archive"; fi ;;
        esac
    else
        touch finished
        if [ -f cancel ]; then
            rm -f cancel finished failed
            cd .. && rmdir "$stage" 2>/dev/null
        fi
    fi
}
trap finish EXIT
[ ! -f cancel ] || exit 1
[ -d "$app/Contents" ] && [ ! -L "$app" ] || failed "Move Siltline to a writable folder first."
[ -f "$archive" ] || failed "Download missing. Check for updates again." check
actual=$(openssl dgst -sha256 -r < "$archive")
[ "${actual%% *}" = "$digest" ] || failed "File verification failed. Check for updates again." check
advance
mkdir new
discard_new=yes
if [ "$format" = xz ]; then
    # Keep the bundle's executable modes despite the private staging umask.
    if ! /usr/bin/tar -xpf "$archive" -C new Siltline.app; then
        /usr/bin/tar -tf "$archive" Siltline.app >/dev/null ||
            failed "Could not unpack this download. Download the ZIP instead." full
        failed "Could not unpack the update. Check free disk space."
    fi
else
    ditto -x -k "$archive" new || failed "Could not unpack the update. Check free disk space."
fi
[ ! -f cancel ] || exit 1
next="$stage/new/Siltline.app"
[ -d "$next/Contents" ] && [ ! -L "$next" ] || invalid_bundle "Missing Siltline app."
data="$next/Contents/Resources/Data"
# Only newly written data benefits. Leave copy-on-write clones alone.
compress_resource() {
    [ ! -f cancel ] || exit 1
    if [ -x /usr/bin/aa ] && [ -f "$dst" ] && [ ! -L "$dst" ] &&
        aa archive -d "$data" -include-path "$name" -a raw | aa extract -d new -afsc lzfse -afsc-all &&
        [ "$(stat -f %b "new/$name")" -lt "$(stat -f %b "$dst")" ] && cmp -s "$dst" "new/$name"; then
        mv -f "new/$name" "$dst"
    fi
    rm -f "new/$name"
}
for name in resources.assets resources.assets.resS; do
    advance
    src="$app/Contents/Resources/Data/$name"
    dst="$data/$name"
    if [ ! -f "$dst.reuse" ]; then
        compress_resource
        continue
    fi
    [ "$format" != xz ] || invalid_bundle "Incomplete game data."
    [ -f "$src" ] && [ ! -L "$src" ] && [ ! -e "$dst" ] && [ ! -L "$dst" ] || incompatible
    if [ -f "$dst.blocks" ]; then
        # Little-endian size followed by (source, offset, length). Only fixed local files are read.
        /usr/bin/perl -e '
            use strict;
            my ($old,$dst)=@ARGV;
            open my $plan,"<:raw","$dst.blocks" or die;
            open my $base,"<:raw",$old or die;
            open my $pieces,"<:raw","$dst.pieces" or die;
            open my $out,">:raw",$dst or die;
            sub block {
                my ($stream,$length)=@_;
                my $n=read($stream,my $data,$length);
                defined $n or die;
                exit 65 if $n!=$length;
                return $data;
            }
            my $left=unpack("Q<",block($plan,8));
            while ($left) {
                my ($kind,$at,$n)=unpack("CQ<V",block($plan,13));
                exit 65 if $kind>1 || !$n || $n>1048576 || $n>$left;
                exit 1 if -f "cancel";
                my $in=$kind ? $pieces : $base;
                seek($in,$at,0) or die;
                print {$out} block($in,$n) or die;
                $left-=$n;
            }
            eof($plan) or exit 65;
            close($out) or die;
        ' "$src" "$dst" || {
            if [ "$?" = 65 ]; then incompatible; fi
            failed "Could not rebuild game data. Check free disk space and folder permissions."
        }
        rm "$dst.blocks" "$dst.pieces"
        compress_resource
    else
        cp -c "$src" "$dst" 2>/dev/null || cp "$src" "$dst" || failed "Could not copy game data. Check free disk space."
    fi
    actual=$(openssl dgst -sha256 -r < "$dst")
    [ "${actual%% *}" = "$(cat "$dst.reuse")" ] || incompatible
    rm "$dst.reuse"
done
advance
codesign --verify --strict --deep -R='identifier "game.siltline.vale"' "$next" || invalid_bundle "The Mac game failed its signature check."
[ "$(plutil -extract CFBundleShortVersionString raw -o - "$next/Contents/Info.plist")" = "$version" ] ||
    invalid_bundle "The game version does not match the release."
[ ! -f cancel ] || exit 1
touch ready
# Never replace the application after cancellation, a crash or a hung shutdown.
i=0
while [ ! -f apply ]; do
    [ -d "$stage" ] && [ ! -f cancel ] || exit 1
    if [ ! -f ready ] || [ "$i" -ge 1200 ] || ! kill -0 "$game" 2>/dev/null; then
        rm -f ready
        [ -f apply ] || failed "Installer timed out. Your game is unchanged."
        break
    fi
    i=$((i+1))
    sleep .05
done
i=0
while kill -0 "$game" 2>/dev/null; do
    [ ! -f cancel ] && [ -f apply ] || exit 1
    [ "$i" -lt 1200 ] || failed "Siltline did not close. Your game is unchanged."
    i=$((i+1))
    sleep .05
done
[ ! -f cancel ] && [ -f apply ] && [ ! -f ready ] || exit 1
# mv would put the bundle inside an existing directory, including a backup.
move_app() {
    [ -d "$1" ] && [ ! -L "$1" ] && [ ! -e "$2" ] && [ ! -L "$2" ] && mv "$1" "$2"
}
reopen() {
    [ -d "$app/Contents" ] && [ ! -L "$app" ] && open "$app" --args -siltline-update-restored ||
        failed "Could not reopen the previous game. Open Siltline manually."
    failed "$1"
}
restore() {
    move_app previous.app "$app" || failed "Could not restore the previous game. The backup is in previous.app."
    discard_new=yes
    reopen "$1"
}
move_app "$app" previous.app || reopen "Could not move the old game."
# Keep both bundles if rollback cannot finish.
discard_new=no
move_app "$next" "$app" || restore "Could not replace the game."
if ! open "$app"; then
    if [ -e "$app" ] || [ -L "$app" ]; then
        move_app "$app" "$next" || failed "Could not set aside the update. The backup is in previous.app."
    fi
    restore "Could not start the update. The previous game was restored."
fi
installed=yes
