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
prepared=no
installed=no
finish() {
    set +e
    rm -f ready progress
    if [ "$installed" = no ] && [ ! -f cancel ] && [ ! -f failed ]; then
        printf '%s\n' 'Could not prepare this update.' > failed
    fi
    # Only remove the scratch directory this process created, never a backup.
    if [ "$prepared" = yes ] && [ ! -d previous.app ]; then rm -rf ./new; fi
    if [ "$installed" = yes ]; then
        rmdir new 2>/dev/null
        rm -f apply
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
[ -d "$app/Contents" ] && [ ! -L "$app" ] || failed "Move Siltline to a writable folder first."
[ -f "$archive" ] || failed "Download missing. Check for updates again." check
actual=$(openssl dgst -sha256 -r < "$archive")
[ "${actual%% *}" = "$digest" ] || failed "File verification failed. Check for updates again." check
advance
mkdir new
prepared=yes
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
# Compress newly unpacked data where supported. Keep reused files as copy-on-write clones.
for name in resources.assets resources.assets.resS; do
    advance
    src="$app/Contents/Resources/Data/$name"
    dst="$data/$name"
    if [ ! -f "$dst.reuse" ]; then
        if [ -x /usr/bin/aa ] && [ -f "$dst" ] && [ ! -L "$dst" ] &&
            aa archive -d "$data" -include-path "$name" -a raw | aa extract -d new -afsc lzfse -afsc-all &&
            [ "$(stat -f %b "new/$name")" -lt "$(stat -f %b "$dst")" ] && cmp -s "$dst" "new/$name"; then
            mv -f "new/$name" "$dst"
        fi
        rm -f "new/$name"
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
touch ready
# Never replace the application after cancellation, a crash or a hung shutdown.
i=0
while [ ! -f apply ]; do
    [ -d "$stage" ] && [ ! -f cancel ] || exit 1
    if [ "$i" -ge 1200 ] || ! kill -0 "$game" 2>/dev/null; then
        rm -f ready
        [ -f apply ] || failed "Installer timed out. Your game is unchanged."
        break
    fi
    i=$((i+1))
    sleep .05
done
i=0
while kill -0 "$game" 2>/dev/null; do
    [ ! -f cancel ] && [ "$i" -lt 1200 ] || exit 1
    i=$((i+1))
    sleep .05
done
[ ! -f cancel ] || exit 1
restore() {
    mv previous.app "$app" || failed "Could not restore the previous game. The backup is in previous.app."
    open "$app" --args -siltline-update-restored || :
    failed "$1"
}
mv "$app" previous.app || failed "Could not move the old game."
mv "$next" "$app" || restore "Could not replace the game."
if ! open "$app"; then
    mv "$app" "$next"
    restore "Could not start the update. The previous game was restored."
fi
installed=yes
