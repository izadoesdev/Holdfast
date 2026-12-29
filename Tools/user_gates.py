#!/usr/bin/env python3
"""python3 Tools/user_gates.py [new] [old] [--box holdfast-farm-43]
Fails when one of the user's complaints is worse in commit `new` (HEAD) than in `old` (t3/fun-first):
  fidget   soldiers and vehicles begin small movements and take them back, in the same battles played by both versions. A turn that a
           vehicle plans in several strokes is counted on a line of its own
  answer   under fire they take longer to their first round, so that nobody gets calm by getting slow. "Alarmed" includes sightings.
           For vehicles count seconds with a target until any mount fires, listing unanswered alarms separately. Squads use elapsed time.
           "Shot at" starts with the first enemy round that passes, from within their own range.
           There a crew also answers by turning its gun, driving off or getting out of sight. A squad shot at by armour or an aircraft
           that none of them can hurt also answers by getting out of its sight, and has a line of its own. Whoever never does counts as 30 s
  armour   a vehicle in a town, shot at from a window: gun or eyes there, then it fires, drives or is out of sight. This one stands on its own
  idle     a fit unit with an enemy, comrades under fire or an open street in reach neither moves nor fires, and doesn't say why. Once for the
           computer's units, once for a player's who gave them one order at the start and none after
--sky plays the 24 battles under an attack helicopter instead, without the ambushes, and adds:
  sky      a missile team or an IFV has it in reach and sight for three seconds and doesn't fire
  helpless men on their feet are hit by it after three seconds in which they neither aimed, moved nor took cover
--starts N plays the 24 battles from other starting points: does a red line that came out close to the limit come back?
--scene N prints one ambush of `new` second by second. Runs on a farm only; nothing is played on this Mac.
"""
import argparse
import hashlib
import io
import os
import random
import re
import subprocess
import sys
import tarfile
from collections import Counter, defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
HL = Path('/tmp/hl')
PAIRS = 'UC TR CU RT UR CT'.split()
# In the second half the west is a player who gives one order.
BATTLES = [(m, p, 1+n, ' alone' if n//12 else '') for n, (p, m) in enumerate((p, m) for p in PAIRS*2 for m in ('Foundry', 'RedSalt'))]
SQUADS = 'squad ', 'outgunned squad '
MINUTES, SCENES = 15, 96
STANDING = 'Assets/Scripts/Simulation/Standing.cs'
# Two seconds to look: one to notice (the user's own measure) and one for a turret to be seen moving.
# Four without doing anything in somebody's sights: Laws.OpeningSeconds, after which the rules themselves call a search in vain.
LOOK, SIT = 2, 4
MAPS = [f'Assets/Resources/Field/{name}' for name in
        'RedSalt.json RedSaltHeights.bytes Foundry.json FoundryHeights.bytes Architecture.json Masonry.json'.split()]


def git(*args):
    return subprocess.check_output(['git', '-C', ROOT, *args])


def played(box, commit, scene=None):
    """The raw lines of one version. The farm keeps them, so that the version before is played once."""
    paths = ['Assets/Scripts/Simulation', 'Assets/Scripts/Checks', *MAPS]
    tool = (ROOT/'Tools/UserGates.cs').read_bytes()+(ROOT/STANDING).read_bytes()
    key = hashlib.sha1(b''.join(git('rev-parse', f'{commit}:{p}') for p in paths)+tool+f'{BATTLES}{MINUTES}{SCENES}'.encode()).hexdigest()[:16]
    data = io.BytesIO(git('archive', '--format=tar', commit, '--', *paths))
    with tarfile.open(fileobj=data, mode='a') as archive:
        archive.add(ROOT/'Tools/UserGates.cs', 'UserGates.cs')
        # Both versions are judged by the same reading of who stands about, also one from before the play log had it.
        archive.add(ROOT/STANDING, STANDING)
        # The farm's copy says who asked for a new road. Without the line the counts are the same and only the reasons are missing.
        path = 'Assets/Scripts/Simulation/People.cs'
        source = re.sub(r'(\n        bool Route\(Battlefield map, Vector2 point, Duty next[^\n]*\n        \{\n)',
                        r'\1            UserGates.Asked(this);\n', git('show', f'{commit}:{path}').decode('utf-8-sig')).encode()
        entry = tarfile.TarInfo(path)
        entry.size = len(source)
        archive.addfile(entry, io.BytesIO(source))
        for name in 'engine.sh build.sh run.sh Run.cs StandIn.cs Patch.cs options.txt refs.txz plates.json plates.diggers.json'.split():
            archive.add(HL/'suite'/name, 'suite/'+name)
    jobs = [f'battle {m} {p} {seed} {MINUTES}{alone}' for m, p, seed, alone in BATTLES]
    jobs += [f'ambush {i} {i+7}' for i in range(0, SCENES, 8)]
    if scene is not None:
        jobs = [f'ambush {scene} {scene} trace']
    remote = f"""set -e
keep=/data/home/hf/gates; mkdir -p $keep
if [ -f $keep/{key} ] && [ -z "{'' if scene is None else 1}" ]; then cat $keep/{key}; exit; fi
home=/data/home/hf; [ "$(df --output=avail -k /data | tail -1)" -gt 1500000 ] || home=/var/tmp
d=$(mktemp -d $home/gates.XXXXXXXX); trap 'rm -rf "$d"' EXIT; cd "$d"; tar -xf -
suite/build.sh "$d" "$d/out" UserGates.cs >&2
printf '%s\\n' {' '.join(f"'{j}'" for j in jobs)} | nice -n 5 xargs -P 16 -I@ sh -c 'suite/run.sh "$0" "$0/out" @ > "$0/$(echo @ | tr " " -)" 2>&1' "$d" || true
for f in battle-* ambush-*; do [ -f "$f" ] && sed "s/^/$f\\t/" "$f"; done > all
{'cat all' if scene is not None else f'cat all; grep -q Exception all || mv all $keep/{key}'}
"""
    result = subprocess.run(['ssh', '-S', HL/f'box-{box}.sock', 'box', remote], input=data.getvalue(), stdout=subprocess.PIPE)
    if result.returncode:
        sys.exit(f'{commit} could not be played on {box}')
    lines = [line.split('\t') for line in result.stdout.decode().splitlines()]
    broken = [' '.join(line)[:200] for line in lines if 'Exception' in ' '.join(line)]
    if broken:
        sys.exit(f'{commit} broke down: {broken[0]}')
    return lines


class Version:
    def __init__(self, lines):
        self.sums = defaultdict(Counter)
        self.kinds = defaultdict(Counter)
        self.states = Counter()
        self.scenes, self.idle = [], []
        for battle, *line in lines:
            if line[0] == 'sum':
                self.sums[battle][line[1]] += float(line[2])
            elif line[0] == 'where':
                self.kinds[battle][line[1]] += int(line[3])
                self.states[line[1], line[2]] += int(line[3])
            elif line[0] == 'scene':
                self.scenes.append(line[1:])
            elif line[0] == 'idle':
                self.idle.append(line[1:])
        if len(self.sums) != len(BATTLES) or len(self.scenes) != SCENES:
            sys.exit(f'{len(self.sums)} of {len(BATTLES)} battles and {len(self.scenes)} of {SCENES} ambushes came back')

    def rate(self, table, what, per):
        """Per battle, so that the same start is compared with itself."""
        return {b: table[b][what]/self.sums[b][per] if self.sums[b][per] else None for b in self.sums}

    def share(self, table, what, per):
        return sum(table[b][what] for b in self.sums)/max(1e-9, sum(self.sums[b][per] for b in self.sums))


def chance(old, new):
    """How often equally good versions would come out this bad. By rank, so that one battle that went wild decides nothing."""
    gaps = sorted((new[b]-old[b] for b in new if old.get(b) is not None and new[b] is not None and new[b] != old[b]), key=abs)
    if not gaps:
        return 1
    dice = random.Random(1)
    worse, total = sum(i for i, gap in enumerate(gaps, 1) if gap > 0), 20000
    return (1+sum(sum(i for i in range(1, len(gaps)+1) if dice.random() < .5) >= worse for _ in range(total)))/(1+total)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument('new', nargs='?', default='HEAD')
    parser.add_argument('old', nargs='?', default='t3/fun-first')
    parser.add_argument('--box', default='holdfast-farm-43')
    parser.add_argument('--scene', type=int)
    parser.add_argument('--starts', type=int, default=0)
    parser.add_argument('--sky', action='store_true')
    args = parser.parse_args()
    BATTLES[:] = [(m, p, seed+len(BATTLES)*args.starts, alone) for m, p, seed, alone in BATTLES]
    if args.sky:
        global SCENES
        SCENES = 0
        BATTLES[:] = [(m, p, seed, alone+' sky') for m, p, seed, alone in BATTLES]
    if not re.fullmatch(r'holdfast-(farm|city)-\d+', args.box):
        parser.error('Name a farm or city box')
    subprocess.run(['python3', '-I', HL/'box.py', 'run', 'true'], env=dict(os.environ, HF_BOX=args.box), check=True)
    new, old = (git('rev-parse', '--short=10', c).decode().strip() for c in (args.new, args.old))
    if args.scene is not None:
        for line in played(args.box, new, args.scene):
            print(*line[1:], sep='\t')
        return
    after, before = Version(played(args.box, new)), Version(played(args.box, old))
    print(f'{new} against {old}, {len(BATTLES)} battles of {MINUTES} minutes '
          f"{'under an attack helicopter' if args.sky else f'and {SCENES} ambushes'}")
    red = []

    def gate(name, text, bad, details=()):
        print(f"{'RED  ' if bad else 'green'} {name:7} {text}")
        for line in list(details)[:12] if bad else ():
            print('              '+line)
        if bad:
            red.append(name)

    def compare(table, what, per):
        a, b = (v.rate(getattr(v, table), what, per) for v in (before, after))
        return before.share(getattr(before, table), what, per), after.share(getattr(after, table), what, per), chance(a, b)

    for who, name, move in (('man', 'soldiers', 'small movements taken back'), ('vehicle', 'vehicles', 'small movements taken back'),
                            ('stroke', 'vehicles', 'changes of gear within a planned turn')):
        minutes = ('vehicle' if who == 'stroke' else who)+' minutes'
        was, now, luck = compare('sums', who+' fidget', minutes)
        kinds = sorted({k for v in (before, after) for b in v.kinds.values() for k in b if k.startswith(who+' ')})
        worse = []
        for kind in kinds:
            a, b, p = compare('kinds', kind, minutes)
            # One in a hundred for the whole, and the same shared out among its kinds.
            if p < .01/len(kinds):
                worse.append(f'{kind}: {a:.2f} -> {b:.2f} a minute')
                rose = Counter({s: n-before.states[k, s] for (k, s), n in after.states.items() if k == kind})
                worse += [f'    {n:+d} {state}' for state, n in rose.most_common(3)]
        gate('fidget', f'{name} {was:.2f} -> {now:.2f} {move} a minute (chance {luck:.3f})', luck < .01 or worse, worse)
    for who, name in (('squad', 'squads'), ('outgunned squad', "squads that can't hurt who it is"), ('vehicle', 'vehicles')):
        if who != 'outgunned squad':
            was, now, luck = compare('sums', who+' answer s', who+' asked')
            clock = 's with a target' if who == 'vehicle' else 's'
            gate('answer', f'{name} alarmed {was:.1f} -> {now:.1f} {clock} to their first round (chance {luck:.3f})', luck < .01)
            if who == 'vehicle':
                for version, label in ((before, 'before'), (after, 'after')):
                    totals = sum(version.sums.values(), Counter())
                    if not totals['vehicle asked']:
                        sys.exit(f'No vehicle with a firing opportunity in the {label} battles')
                    print(f"              {label}: {totals['vehicle unanswered']:.0f} of {totals['vehicle asked']:.0f} unanswered,"
                          f" {totals['vehicle no target']:.0f} more with no target or shot")
        was, now, luck = compare('sums', who+' reply s', who+' shot at')
        quick, never = ([100*v.share(v.sums, who+what, who+' shot at') for v in (before, after)] for what in (' quick reply', ' no reply'))
        gate('answer', f'{name} shot at {was:.1f} -> {now:.1f} s to their answer (chance {luck:.3f}), within 5 s '
             f'{quick[0]:.0f} -> {quick[1]:.0f} %, never in 30 s {never[0]:.0f} -> {never[1]:.0f} %', luck < .01)

    def judge(version):
        faults, shot_at = [], 0
        for scene in version.scenes:
            number, shooter, state, role, cause, *rest = scene
            if cause in ('none', 'quiet'):
                continue
            shot_at += 1
            look, _, _, sits, end, _ = rest
            what = []
            # A crew that is lost first had no time to look.
            if look == '-' and end == 'fit' or look not in ('-', 'away') and float(look) > LOOK:
                what.append('never looks there' if look == '-' else f'looks there after {look} s')
            if float(sits) >= SIT:
                what.append(f'sits {sits} s in their sights and does nothing')
            if what:
                faults.append(f"scene {number}: {role}, {state}, {shooter}: {', '.join(what)}")
        return faults, shot_at

    if args.sky:
        for name, what, per, text in (('sky', 'sky silent', 'sky asked', 'chances at the aircraft let go by'),
                                      ('helpless', 'sky helpless', 'sky victims', 'men hit by it had done nothing about it')):
            was, now, luck = compare('sums', what, per)
            states = sorted({k[1] for v in (before, after) for k in v.states if k[0] == what[4:]}, key=lambda k: -after.states[what[4:], k])
            gate(name, f'{100*was:.0f} -> {100*now:.0f} % of the {text} (chance {luck:.3f})', luck < .01,
                 [f'{before.states[what[4:], k]} -> {after.states[what[4:], k]} {k}' for k in states])
        for version, name in ((before, 'before'), (after, 'after')):
            total = Counter()
            for battle in version.sums.values():
                total.update(battle)
            print(f"      {name:7} {total['sky lost']:.0f} aircraft lost in {total['sky minutes']:.0f} minutes in the air, "
                  f"{total['sky victims']:.0f} men hit on their feet, {total['sky asked']:.0f} chances at it; "
                  + ', '.join(f"a squad shot at {by} answers in {sum(total[k+by+' s'] for k in SQUADS)/max(1, sum(total[k+by] for k in SQUADS)):.1f} s "
                              f"({sum(total[k+by] for k in SQUADS):.0f})"
                              for by in ('under a gunship', 'without one')))

    (faults, shot_at), (old_faults, old_shot) = judge(after), judge(before)
    if not args.sky:
        gate('armour', f'{len(faults)} of {shot_at} ambushed vehicles do nothing about it (before: {len(old_faults)} of {old_shot})', faults, faults)
    for owner, name in ('computer', "the computer's units"), ('player', "a player's units after one order"):
        was, now, luck = compare('sums', owner+' idle minutes', owner+' minutes')
        gate('idle', f'{100*was:.2f} -> {100*now:.2f} % of their time {name} stand beside a job without a word (chance {luck:.3f})',
             luck < .01, (f'{battle}, {int(at)//60}:{int(at)%60:02} {role} {unit} at {place}: "{says}" ({task})'
                          for battle, at, role, unit, place, says, task, whose, *_ in after.idle if whose == owner))
    sys.exit(1 if red else 0)


if __name__ == '__main__':
    main()
