#!/usr/bin/env python3
"""python3 Tools/fun_read.py [--box holdfast-farm-3] [--games 16] [--seed 20101] [--length standard] [--proof]
Run only on an assigned farm. --proof requires both baseline film cues and checks
one complete replay against the uninstrumented rules. Outputs go to Logs/fun/.
"""
import argparse
import csv
import io
import math
import os
from pathlib import Path
import shlex
import subprocess
import sys
import tarfile
import time
from statistics import median
from collections import Counter, defaultdict
from concurrent.futures import ThreadPoolExecutor

ROOT = Path(__file__).resolve().parents[1]
HL = Path('/tmp/hl')


def sweep(args):
    box = args.box
    subprocess.run(['python3', '-I', HL/'box.py', 'run', 'uptime; nproc'],
                   env=dict(os.environ, HF_BOX=box), check=True)
    # Send a private copy. box.py sync shares its destination with other farm jobs.
    ssh = ['ssh', '-S', HL/f'box-{box}.sock', 'box']
    revision = subprocess.check_output(['git', 'rev-parse', '--short=10', 'HEAD'], cwd=ROOT, text=True).strip()
    if subprocess.call(['git', 'diff', '--quiet', 'HEAD', '--', 'Assets/Scripts/Simulation', 'Assets/Resources/Field'], cwd=ROOT):
        revision += '-modified'
    command = shlex.join(['python3', '-I', 'Tools/fun_read.py', '--worker', revision, *sys.argv[1:]])
    remote = f"""set -eu
d=$(mktemp -d /data/home/hf/fun.XXXXXXXX)
trap 'rm -rf "$d"' EXIT
cd "$d"
tar -xzf -
{command} >&2
tar -czf - -C results .
"""
    data = io.BytesIO()
    with tarfile.open(fileobj=data, mode='w:gz', compresslevel=1) as archive:
        for glob in ('Assets/Scripts/Simulation/**/*.cs', 'Assets/Scripts/Checks/*Stag*.cs',
                     'Assets/Resources/Field/*.json', 'Assets/Resources/Field/*Heights.bytes',
                     'Tools/FunRead.cs', 'Tools/fun_read.py', 'docs/ROSTER.md'):
            for p in ROOT.glob(glob):
                archive.add(p, p.relative_to(ROOT))
        for name in 'engine.sh build.sh run.sh Run.cs StandIn.cs Patch.cs options.txt refs.txz plates.json plates.diggers.json'.split():
            archive.add(HL/'suite'/name, 'suite/'+name)
    result = subprocess.check_output(ssh+[remote], input=data.getvalue())
    folder = ROOT/'Logs/fun'
    with tarfile.open(fileobj=io.BytesIO(result), mode='r:gz') as archive:
        archive.extractall(folder, filter='data')
    print(folder/'baseline-report.md')


def observe():
    # Farm-only taps at the actual state transitions. Fail closed on source drift.
    def tap(file, anchor, call, before=False):
        path = ROOT/'Assets/Scripts/Simulation'/(file+'.cs')
        src = path.read_text()
        if src.count(anchor) != 1:
            raise ValueError(f'Check {file}.cs observer at {anchor}')
        path.write_text(src.replace(anchor, call+'\n'+anchor if before else anchor+'\n'+call))

    tap('Production', 'f.Queue.Add(item);', 'FunRead.Buy(f,item);')
    tap('AirSupport', 'f.Supplies-=f.Aircraft.Price;', 'FunRead.Buy(f,null);')
    tap('Combat', 'AllShots.Add(local);', 'FunRead.Fire(p);')
    tap('Mortars', 'inbound.Add((shells.Count-1,s,mission,gunner));', 'FunRead.Fire(gunner);')
    tap('Combat', 'windups.RemoveAt(i);', 'else FunRead.Fire(actor);', before=True)
    tap('Logistics', 'site.Lost = false;', 'FunRead.Capture(site.Position);')
    tap('Logistics', 'Fall(f,id);', 'FunRead.Capture(site.Position);')
    tap('VehicleCapture', 'hull.Injuries=source.Injuries;', 'FunRead.Transfer(source,hull);')
    tap('Combat', 'if (!incoming.Travelling) ShotSystem.PassingCrews(this,incoming,shooter);',
        'using var observed=FunRead.Direct(incoming,shooter);', before=True)
    tap('Mortars', 'bool aerial=adjust && AirObserves(round.Side,at,report.y+1);',
        'using var observed=FunRead.Burst(round,source,building,landing.Ground());')
    tap('Combat', 'if (amount<=.01f && tick<pressureUntil) return;',
        'if (amount>0) FunRead.Reaction();', before=True)
    tap('Structures', 'if (!hit.Opened) return;', 'FunRead.Reaction();')
    tap('Walls', 'any=true;', 'FunRead.Reaction();')
    tap('Combat', 'DamageTick=tick;', 'FunRead.Hit(this);')
    tap('ServiceRecord', 'Team.History?.Append(new BattleEvent(tick,kind,new BattleActor(this),source,',
        'FunRead.Record(this,kind,source);', before=True)


def worker(args):
    if not ROOT.match('/data/home/hf/fun.*') or Path.cwd() != ROOT or sys.platform != 'linux':
        raise RuntimeError('Requires a private farm directory')
    started = time.monotonic()
    def build(name):
        subprocess.run(['suite/build.sh', ROOT, ROOT/name, ROOT/'Tools/FunRead.cs'], check=True)
        for line in (ROOT/name/'run.txt').read_text().splitlines():
            if 'FunRead.cs' in line and 'warning' in line:
                raise RuntimeError(line)
    if args.proof:
        build('plain')
    observe()
    build('read')
    games = []
    for i in range(args.games):
        pair = 'UR CU RT TC RU UC TR CT UT RC TU CR'.split()[(i//2) % 12]
        games.append(('Foundry' if i%2 == 0 else 'RedSalt', str(args.seed+i), pair))
    def play(i):
        with open(f'{i}.tsv', 'w') as f:
            subprocess.run(['suite/run.sh', ROOT, ROOT/('plain' if i<0 else 'read'),
                            *games[max(i,0)], str(i), args.length], stdout=f, check=True, timeout=600)
    start = time.monotonic()
    with ThreadPoolExecutor(max_workers=16) as pool:
        list(pool.map(play, range(-int(args.proof), len(games))))
    elapsed = time.monotonic()-start
    print(f'{len(games)} matches in {elapsed:.2f}s, with compilation {time.monotonic()-started:.2f}s', flush=True)
    report(args, games, elapsed)


# Match published card codes to runtime role names. Only the game decides availability.
def roster(armies):
    text = (ROOT/'docs/ROSTER.md').read_text()
    labels = dict(zip('Line Medic Guard AntiArmor Mortar Sniper Drone Engineer Scout'.split(),
                      'I1 I2 I3 I4 I5 I6 I7 I8 I9'.split()))
    labels.update(Tank='V1', IFV='V2', AFV='V3', Warden='V3', Mole='V4', Badger='V5',
                  Branik='V5', Himars='V6', Katyusha='V6', SPG9='V6', TOS1A='V7', AFT10='V7',
                  Hauler='S1', Ambulance='S2', FieldBus='S3', AirDefense='Air defence',
                  Apache='Attack helicopter', BlackHawk='Transport helicopter',
                  Air='Air', Specialist='Special operations')
    for army in armies:
        labels['Sokol'] = 'V5' if army=='Russia' else 'V6'
        rows = {}
        for line in text.split('## Tank handling')[0].splitlines():
            if not line.startswith(('| '+army+' |', '| All four |')):
                continue
            _, _, code, model, *_ = (c.strip() for c in line.split('|'))
            codes = code.split(' / ')
            for k, part in enumerate(codes):
                key = part.split()[0] if part[1:2].isdigit() else part
                rows[key] = model.split(' / ')[k] if len(codes)>1 else model
        if '| '+army+' · ' in text.split('## Special operations')[-1]:
            rows['Special operations'] = 'Special operations'
        for card, label in labels.items():
            if card in armies[army]:
                yield army, card, label, rows.pop(label)
        if rows:
            raise ValueError(f'Unmatched roster entries for {army}: {rows}')
        yield army, 'Convoy', 'Upgrade', 'Convoy upgrade'


def report(args, games, elapsed):
    out = Path('results')
    out.mkdir()
    keys = 'map seed pair armies mode goal'.split()
    point = 'tick timeSec worldX worldZ'.split()
    fields = 'category oneLineReason shooterRole weapon targetRole rangeM hits firstDamageTick weaponClass'.split()
    metrics = ('winner margin contactSec firstVehicleLossSec longestGapSec gaps60 gaps120 deadMinutes '
               'townFlips townLeader10Won scoreFlips scoreLeader10Won gap50 gap75').split()
    kinds = ('one-hit rapid-loss vehicle-loss wipe quiet-mortar-house quiet-shell no-reaction '
             'off-front-shot off-front-death never-fired open trench-exit idle clump reversed abandoned stuck').split()
    def save(name, columns, rows):
        with (out/name).open('w') as stream:
            writer = csv.writer(stream, delimiter='\t', lineterminator='\n')
            writer.writerow(columns)
            writer.writerows(rows)

    events, battles, purchases = [], [], []
    available, names = defaultdict(dict), {}
    tips, losses = {}, Counter()
    armed_losses = openings = 0
    for i, game in enumerate(games):
        raw = defaultdict(list)
        for row in csv.reader(open(f'{i}.tsv'), delimiter='\t'):
            raw[row[0]].append(row[1:])
        (mode, goal, tick, _, *stats), = raw['end']
        stats = dict(zip(metrics, stats, strict=True))
        (hash_tick, fingerprint), = raw['hash']
        if tick != hash_tick:
            raise ValueError(f'Incomplete result for {game}')
        if args.proof and i==0 and f'hash\t{tick}\t{fingerprint}' not in Path('-1.tsv').read_text().splitlines():
            raise ValueError('Observer changed the final state or match length')
        cards = {}
        for army, role, name in raw['card']:
            cards[army+' '+role] = name
            available[army][role] = name
        pair = list(dict.fromkeys(row[0] for row in raw['card']))
        names.update(zip(game[2],pair))
        replay = [*game, ' vs '.join(pair), mode, goal]
        count, bought, unfired = Counter(), defaultdict(list), Counter()
        peak = 0
        for stamp, sec, x, z, kind, why, *info in sorted(raw['cue'], key=lambda row:int(row[0])):
            if not 0<=int(stamp)<=int(tick) or not all(map(math.isfinite,map(float,[x,z,sec]))):
                raise ValueError(f'Invalid film cue for {game}')
            event = replay+[stamp,sec,x,z,kind,why]
            events.append(event+info+['']*(len(fields)-2-len(info)))
            count[kind] += 1
            tip = kind
            if kind=='purchase':
                if why not in cards:
                    raise ValueError(f'Unknown order {why}')
                bought[why].append(event)
            elif kind=='quiet' and stamp=='0':
                openings += 1
            elif kind=='never-fired':
                unfired[why.split(' #')[0]] += 1
                if why.endswith('(armed)'):
                    armed_losses += 1
                    tip = 'armed-loss'
            elif kind in ('one-hit','rapid-loss','vehicle-loss'):
                shooter, weapon, target, distance, hits, first, weapon_class = info
                if (kind=='one-hit')!=(hits=='1') or int(first)>int(stamp):
                    raise ValueError('Inconsistent hull damage history')
                if kind!='vehicle-loss':
                    losses[shooter or weapon, target, kind] += 1
                if kind=='one-hit' and target=='AFV' and weapon_class=='Launcher':
                    tip = 'rocket'
                    count['rocket'] += 1
                    if shooter=='Line':
                        tips[tip] = event
            elif kind=='fronts':
                peak = max(peak,int(why.split()[0]))
                if tip in tips and int(tips[tip][-1].split()[0])>=peak:
                    continue
            elif kind=='finish':
                final = event[len(keys):len(keys)+4]
            tips.setdefault(tip,event)
            if kind=='fronts':
                tips[tip] = event
        if (count['finish']!=1 or count['quiet']!=int(stats['gaps60']) or
                count['lead-flip']!=int(stats['townFlips']) or sum(unfired.values())!=count['never-fired'] or
                not unfired.keys() <= cards.keys()):
            raise ValueError(f'Event totals disagree for {game}')
        battles.append(replay+final+list(stats.values())+[peak,count['rocket']]+[count[k] for k in kinds]+[fingerprint])
        for card, name in cards.items():
            first = bought[card][0][len(keys):len(keys)+4] if bought[card] else ['']*4
            purchases.append(replay+first+card.split()+[name,len(bought[card]),unfired[card]])

    if args.proof and not {'rocket','quiet-mortar-house'} <= tips.keys():
        raise ValueError('Missing baseline proof. Expand the seeds or use the standard length.')
    save('events.tsv', keys+point+fields, events)
    save('roster.tsv', keys+point+['army','role','name','purchases','lostBeforeFiring'], purchases)
    columns = keys+point+metrics+['peakFronts','oneRocketMRAP']+kinds+['hash']
    save('battles.tsv', columns, battles)
    order = ('rocket quiet-mortar-house rapid-loss wipe armed-loss quiet-shell open trench-exit '
             'stuck clump idle reversed abandoned fronts lead-flip off-front-death no-reaction').split()
    picks = [tips[k] for k in order if k in tips]
    save('film.tsv', keys+point+fields[:2], picks)

    lines = ['# Holdfast battle reading', '',
             f'{args.games} complete Veteran vs Veteran Town Control games at {goal} points on {args.box}. '
             f'Rules `{args.worker}`. Farm play took {elapsed:.2f} s. '
             f'Run `python3 Tools/fun_read.py --length {args.length} --games {args.games} --seed {args.seed}'+
             (' --proof' if args.proof else '')+'`.',
             'Both commanders start with the game defaults. Pair order is west then east. '+
             ', '.join(f'{c} = {n}' for c,n in names.items())+'.']
    if args.proof:
        lines.append(f'First match also run untouched. Final tick and state hash agree at `{battles[0][-1]}`.')
    def table(title, cols, rows):
        lines.extend(['', '## '+title, '', '| '+' | '.join(cols)+' |', '|'+'---|'*len(cols)])
        lines.extend('| '+' | '.join(map(str,row))+' |' for row in rows)

    table('Film first', keys+point+fields[:2], picks)
    rows = [dict(zip(columns,b)) for b in battles]
    def values(k):
        return [float(r[k]) for r in rows if r[k]!='-']
    def lead(k):
        counts = Counter(r[k] for r in rows)
        return f"{counts['yes']} of {counts['yes']+counts['no']} ({counts['tie']} tied, {counts['early']} ended earlier)"
    lines.extend(['','## Across the matches','',
        'Wins by army — '+', '.join(f'{a} {sum(r["winner"]==a for r in rows)}' for a in available)+'.',
        'Minute 10 leader won on towns in '+lead('townLeader10Won')+' and on points in '+lead('scoreLeader10Won')+'.',
        f"Quiet intervals over 60 s total {sum(values('gaps60')):.0f}, including {sum(values('gaps120')):.0f} over 120 s. "
        f"These cover {sum(values('deadMinutes')):.1f} min, with {openings} opening gaps. "
        f"Longest {max(values('longestGapSec')):.2f} s. Peak simultaneous areas {max(values('peakFronts')):.0f}."])
    table('Pacing', ['Measure','Median','Min','Max','Games'],
          [(k, f'{median(v):g}',min(v),max(v),len(v)) for k in
           'timeSec contactSec firstVehicleLossSec margin gap50 gap75 townFlips scoreFlips'.split() if (v:=values(k))])
    table('Review markers', ['Category','Count','Games'],
          [(k,int(sum(values(k))),sum(n>0 for n in values(k))) for k in ['oneRocketMRAP',*kinds]])
    lines.append(f"Of {sum(values('never-fired')):.0f} losses before firing, {armed_losses} had weapons in their profile.")
    table('One-hit and other sub-three-second losses', ['Shooter','Target','Category','Losses'],
          [(*k,n) for k,n in losses.most_common()])
    table('Match results at last activity position', keys+point+metrics+['peakFronts'],
          [row[:len(keys+point+metrics)+1] for row in battles])
    summary, never = [], defaultdict(list)
    for army, card, label, model in roster(available):
        entries = [p for p in purchases if p[-5:-3]==[army,card]]
        first = min((p for p in entries if p[-2]),key=lambda p:int(p[len(keys)]),default=None)
        if not first:
            never[army].append(label+' '+available[army][card])
        summary.append([army,label,card,model,sum(p[-2] for p in entries),sum(p[-1] for p in entries),
                        ' '.join(first[:len(keys+point)]) if first else '—'])
    if len(summary)!=sum(map(len,available.values())):
        raise ValueError('Runtime roster and documented cards disagree')
    table('Never bought in these matches', ['Army','Roster cards'],[(a,', '.join(v)) for a,v in never.items()])
    table('Orders by national roster', ['Army','Card','Role','Roster entry','Bought','Lost before firing','Earliest replay (map seed pair armies mode goal tick seconds x z)'], summary)
    lines.extend(['','## Reading the evidence','',
        'Use [film.tsv](film.tsv) for selected moments and [events.tsv](events.tsv) for all cues. '
        '[battles.tsv](battles.tsv) has counts, times and hashes. [roster.tsv](roster.tsv) has every available card per battle. '
        'Zero purchases have no first purchase location. Opening units, passengers and captured vehicles are excluded from orders. '
        'An accepted queue entry counts even if refunded later. Convoy upgrades and air orders are separate.',
        '', 'One hit means one strike recorded by the vehicle, including cab and exposed seat hits. Rapid losses are the other losses under 3 s. '
        'Range runs from the muzzle to the victim at impact. No launch point is invented for off-map effects. '
        'Wipes cross half the full squad down within a rolling 2 s. Never-fired counts destroyed vehicles and fully dead squads, including unarmed support.',
        '', 'Contact starts at first fire. Quiet gaps include the opening and ending, reset by fire, shell impacts or captures of blocks, towns and sites. '
        'Gap coordinates mark the preceding action or an opening town. Leaders change across ties. Score gaps are absolute.',
        '', 'Front counts are per-minute peaks of impact points greedily separated by more than 60 m within one clock second. '
        'Off-front means outside contested towns with no two-sided fire or impacts within 60 m in the preceding 5 s. '
        'No reaction means no immediate wound, hull damage, positive suppression or new opening observed during resolution. '
        'Quiet shells hit a house or fell within the game’s pressure radius of active infantry. Later damage, fire, sound and visible reactions require film review.',
        '', 'Open flags require all mobile members waiting or holding without recent fire or cover for 1 s. Distances use the door or nearest trench segment. '
        'Trench exits follow individual walkers between connected segments under the same order. Idle squads wait over 15 s inside a forward site’s guard radius. '
        'Clumps require two such squads. Reversals and abandoned moves are new orders received mid-march. Stuck vehicles have a pending journey and unchanged position for over 15 s. Helicopters must also be more than 5 m from their destination. '
        'These are film candidates. Intent, fairness and enjoyment require review.'])
    (out/'baseline-report.md').write_text('\n'.join(lines)+'\n')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--box', choices=['holdfast-farm-3', 'holdfast-farm-34'], default='holdfast-farm-3')
    parser.add_argument('--games', type=int, default=16)
    parser.add_argument('--length', choices=['default','standard','long'], default='standard')
    parser.add_argument('--seed', type=int, default=20101)
    parser.add_argument('--proof', action='store_true')
    parser.add_argument('--worker', help=argparse.SUPPRESS)
    args = parser.parse_args()
    if args.games < 1 or not 0 < args.seed <= 2**31-args.games:
        parser.error('Use a positive game count and positive Int32 seeds')
    (worker if args.worker else sweep)(args)
