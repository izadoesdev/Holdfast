#!/usr/bin/env python3
"""Turn the picture's numbers and see the same moment again, without a build. For a Linux film box with a check player.

  python3 Tools/tune.py <player> "<one film for -views>" <numbers.json> [--players 4] [--out <folder>]

numbers.json names what differs from Assets/Resources/Field/Tuning.json: {"FlashTime": 0.07}. {} is the game as it is.
Each time it is saved, the players take the film again, and <out>/002.mp4 is the film with 002.json. 002-beside.mp4 has the first take
on its left. Several players share the pictures. They get ready for the next take while you look at the last one.
"""
import argparse, atexit, json, os, re, signal, subprocess, sys, time
from pathlib import Path

args = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
args.add_argument('player', type=Path)
args.add_argument('film')
args.add_argument('numbers', type=Path)
args.add_argument('--players', type=int, default=4)
args.add_argument('--out', type=Path, default=Path('tune'))
args = args.parse_args()

words = args.film.split()
name = words[0] + words[1]
rate = 30 // int(next((w[6:] for w in words if w.startswith('every=')), 1))
player = args.player.resolve()
out = args.out.resolve()
out.mkdir(parents=True, exist_ok=True)
asked = out / 'asked.json'
asked.unlink(missing_ok=True)
logs = [out / f'player-{k + 1}.log' for k in range(args.players)]
running = []


def told(k):
    return logs[k].read_text(errors='replace') if logs[k].exists() else ''


def reached(state, refused=0):
    """Until every player says so, or one has turned down more than that many times. One that has stopped ends the session."""
    waiting = set(range(len(running)))
    while waiting:
        for k in list(waiting):
            said = told(k)
            if len(turned := re.findall('TUNE refused: (.*)', said)) > refused:
                return turned[-1]
            if f'TUNE {state}\n' in said:
                waiting.discard(k)
            elif running[k].poll() is not None:
                sys.exit(f'Player {k + 1} stopped:\n' + '\n'.join(said.splitlines()[-15:]))
        time.sleep(.05)


def pictures():
    return sorted(p for p in player.parent.glob(name + '*.jpg') if re.fullmatch(r'\d+', p.stem[len(name):]))


def film(*inputs):
    subprocess.run(['ffmpeg', '-y', '-loglevel', 'error', *map(str, inputs)], check=True)


# Whatever ends the session takes its players along.
atexit.register(lambda: [one.kill() for one in running])
signal.signal(signal.SIGTERM, lambda *_: sys.exit())
# Left alone, every player draws with as many threads as there are cores, and four of them take twice as long over a picture.
threads = max(1, os.cpu_count() // args.players)
drivers = next(Path('/usr/share/vulkan/icd.d').glob('lvp_icd*.json'))
for k, log in enumerate(logs):
    home = out / f'home-{k + 1}'
    home.mkdir(exist_ok=True)
    log.unlink(missing_ok=True)
    running.append(subprocess.Popen(
        [next(player.glob('*.x86_64')), '-batchmode', '-force-vulkan', '-force-device-index', '0', '-siltline-smoke', '-check-views',
         '-logFile', log, '-views', args.film, '-tune', asked, '-tune-share', f'{k + 1},{args.players}'],
        env=os.environ | {'HOME': str(home), 'VK_ICD_FILENAMES': str(drivers), 'LP_NUM_THREADS': str(threads)}, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL))
    # A player takes the most memory while it loads, so the next one waits until this one has a battle.
    while not re.search('^VIEW|TUNE', told(k), re.M) and running[k].poll() is None:
        time.sleep(.2)

take, refused, last, began = 1, 0, None, time.time()
while True:
    reached(f'{take} ready', refused)
    print(f'Ready for take {take}: save {args.numbers}', flush=True)
    while not args.numbers.exists() or (text := args.numbers.read_text()) == last:
        time.sleep(.05)
    last = text
    saved = max(args.numbers.stat().st_mtime, began)
    try:
        json.loads(text)
    except ValueError as error:
        print('Not taken:', error, flush=True)
        continue
    for old in pictures():
        old.unlink()
    # All players get the same numbers, whatever is saved meanwhile.
    fresh = asked.with_suffix('.new')
    fresh.write_text(text + ' ' * take)
    fresh.replace(asked)
    if refusal := reached(f'{take} drawn', refused):
        print('Not taken:', refusal, flush=True)
        refused += 1
        continue
    clip = out / f'{take:03}.mp4'
    drawn = len(pictures())
    if not drawn:
        sys.exit(f'No pictures called {name}0000.jpg beside {player}')
    film('-framerate', rate, '-pattern_type', 'glob', '-i', player.parent / (name + '[0-9]*.jpg'), '-c:v', 'libx264', '-preset', 'veryfast',
         '-crf', 17, '-pix_fmt', 'yuv420p', '-movflags', '+faststart', clip)
    clip.with_suffix('.json').write_text(text)
    print(f'{clip}: {drawn} pictures, {time.time() - saved:.1f} s after saving', flush=True)
    if take > 1:
        film('-i', out / '001.mp4', '-i', clip, '-filter_complex', 'hstack', '-c:v', 'libx264', '-preset', 'veryfast', '-crf', 18,
             '-pix_fmt', 'yuv420p', '-movflags', '+faststart', out / f'{take:03}-beside.mp4')
    take += 1
