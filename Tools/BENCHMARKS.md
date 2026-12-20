# Siltline timings and benchmarks

Measured on 14 December 2026 on an Apple M4 Max with 14 cores and 36 GiB of RAM.
macOS 26.5.1 (25F80), arm64, Python 3.12.14, Git 2.55.0, Unity 6000.7.0f1
(ea2b73bb28cf), Unity's .NET SDK 10.0.303 and Roslyn 5.6.0-2.26377.103.
All times are elapsed wall time unless marked otherwise.

## Reproduce

Run from the repository root. The first Mac editor check or build creates
the Bee compiler settings. If they are missing, run
`python3 Tools/siltline.py check SpatialAudio` first.

```sh
SILTLINE_COMPILER_FIXTURE=1 SILTLINE_RELEASE_FIXTURE=1 python3 -B -m unittest discover -s Tools
python3 -B Tools/bench_stage.py
python3 -B Tools/bench_stage.py --compile
python3 -B Tools/bench_stage.py --edits
SILTLINE_PRIORITY=1 python3 -B Tools/bench_stage.py --watch
python3 -B Tools/bench_stage.py --loop
python3 -B Tools/bench_stage.py --mac
```

The default command uses disposable fixtures. The options use the real
project. Each command starts in a new Python process. The first time is
reported separately from the median and slowest repeat. A missed repeat
fails the benchmark.

* `--compile` uses temporary output under `Logs/ToolBenchmark` and counts
  Roslyn processes with a Python audit hook. It leaves the normal compile
  cache alone. Cold means empty output and digest caches. The OS file cache
  may already be warm. The final runner invokes Roslyn directly.
* `--edits` adds a temporary internal method and an editor consumer to the
  same project sources. It changes only the return value four times. With
  Unity's Mac reference assemblies each repeat should launch Roslyn twice.
  The benchmark then alternates undo and redo and requires zero launches.
  Neither source is written to `Assets`.
* `--watch` makes an APFS copy of the project inputs under `Logs`, uses
  this checkout's normal stage and restores its inputs afterward. Each
  atomic save changes a method in the game assembly. Art reports the
  return value and SpatialAudio exercises the map and Unity audio clips.
  The benchmark checks every revision, a compiler error, a thrown test
  exception and the corrected result. It then times the regular `check`
  command on three more edits. The session log is `Logs/watch-benchmark.log`.
* `--loop` runs SpatialAudio, Roster and Infantry three times. It checks
  that saved field materials still match the staged copies. It adds Art
  and forces a signed Mono build in the same editor, times player reuse
  with and without checks and verifies the signature. It owns only the
  test bundle under `Builds/QuickChecks` and never opens the game.
* `--mac` runs the guarded universal IL2CPP build and then packages it.
  It sets `SILTLINE_PRIORITY=1` and `SILTLINE_RELEASE_FOLDER=ToolBenchmark`,
  uses `--reuse` on both commands and never launches a player. The first
  invocation can also be a hit if a matching build exists. Check the output
  for `built` or `reused`. Keep the regular releases in their own folders.

## Simulation and frame measurements

Tick times, frame times, heap growth and vehicle stalls are advisory.
Compare runs on the same hardware with the same scenario, seed and priority.
Investigate regressions even when the check passes. Invalid game state, lost
orders, incomplete scenarios and missing measurements still fail the check.

Run `python3 Tools/siltline.py check Load,Soak` at full priority. Check
`~/Library/Caches/game.siltline.playguard/guard.log` for interruptions.
`Load` stages a battle at Salt Market. `Soak` runs seeds 20967, 317 and 911 and
starts a fresh battle after each win. To repeat one seed use `check Seed20967`,
`check Seed317` or `check Seed911`.

* The editor logs main-thread CPU time or the wall-clock fallback. Peak
  and p99 tick times exclude the first 100 ticks of each battle and ticks
  with a collection. Histogram buckets include their upper edge. The
  per-system breakdown includes every tick so excluded spikes remain visible.
* The worst 4x frame estimate is the largest sum of four consecutive
  eligible ticks. A new battle or excluded tick breaks the window. The
  check needs at least one complete window and a positive tick time.
* Per-tick bytes measure positive changes in the editor's managed heap.
  The editor reports roll-call array counts separately.
  `Load` compares the collected heap after one minute with the actual end,
  even on an early win. `Soak` takes its baseline after two minutes across
  all battles. A run ending at or before its baseline fails.
* Vehicle progress is checked throughout, including warm-up. The editor
  logs stalls for vehicles under orders and freight on active routes.
  The 30-second interval controls diagnostic logging. A detour can
  increase route length while the truck moves.
  Each side reports active truck-ticks. “No active trips observed” means
  the run provided no freight coverage for that side. Each soak battle
  logs its own counts with the scripted player's seed, duration, winner,
  ending and state hash before the next battle can mask a gap.
  `check Supply` runs the same progress checks with both routes active.
  It requires observed trips and stocked sites on both sides.

With a check player, `python3 Tools/siltline.py scenario --app "$app" load`
requires frame samples and positive simulation and view timings. The log
counts frames with more than 4 ms of view work and wall-clock intervals
over 150 ms. Both counts are advisory. Frame intervals include waits and
the screenshot readback. The flight recorder marks missing or repeated GPU
timings as unavailable and keeps the load interval out of stall triggers.
`check Bench` reports wall-clock timings separately.

### Terrain, movement and blast effects

On 20 December 2026, `python3 Tools/siltline.py check MixedTraffic` measured
the initial route grid and 32 detours around the same parked vehicle after
an untimed first detour. Each repeat had to match the first route.
A checkerboard of foot obstacles must isolate its interior from diagonal
neighbours, let wheels through, and reopen when the obstacles are removed.

| Editor revision | Initial grid | 32 detours | Expanded cells | Isolated pockets |
| --- | ---: | ---: | ---: | --- |
| `521afee1` | 44.938 ms | 2.495 ms | 3,616 | Failed |
| `60c73713` | 29.084 ms | 1.741 ms | 3,616 | Passed |
| `6e0a3518` | 13.824 ms | 1.913 ms | 3,616 | Passed |
| `12be54b5` | 11.718 ms | 1.537 ms | 3,616 | Passed |

Each row is one editor run. Grid times varied even with the same code.

Run `python3 Tools/siltline.py scenario --app "$app" fire -- -profile-vfx`
on a quiet host. The player warms each scene for 10 seconds and records
600 frames at 1440 × 900, 60 captured frames per game second and 1× speed.
`Vfx.csv` separates wall time, view time and the effects portion of that
view time. Check for one wave up close and nine in the field. Filter on
`waves == 9` to isolate the dense interval. The timings below measure
main-thread CPU time for effects. The last column counts field frames
where the whole view took over 4 ms of CPU time.

| Mac check player | Close waves | Field p99 | Nine waves p50 | Nine waves p99 | Field view over 4 ms |
| --- | ---: | ---: | ---: | ---: | ---: |
| Mono `2370e0f4` | 1 | 0.906 ms | 0.516 ms | 0.947 ms | 0 |
| Mono `6e0a3518` | 0 (failed) | 4.269 ms | 2.213 ms | 4.502 ms | 38 |
| Mono `94f8957f` | 1 | 1.438 ms | 1.068 ms | 1.635 ms | 2 |
| IL2CPP `94f8957f` | 1 | 0.302 ms | 0.254 ms | 0.446 ms | 0 |

The earlier `2370e0f4` scene predates physical crater contact. It had
2,297 peak sprites and different simulation hashes. The added terrain work
still costs more than the earlier scene. The two later Mono runs matched
simulation hashes at the start and end, with 2,157 peak field sprites and
124 frames at nine waves. On `6e0a3518` a repeat hit mistook the rim for
sandbags and lost the wave. On `94f8957f` impacts carry the surface
material and effects reuse the same half-metre terrain vertices as wheels
and fragments. Each row is a single run and host activity varied.

The native IL2CPP and Mono players produced different simulation hashes.
Compare timings within one backend. Four LAN seats on the same IL2CPP
build recovered to a matching state and the disconnected guest rejoined.
A separate native `load` run with 193 people recorded 3,600 frames. The
median and p99 wall intervals were 1.29 and 3.67 ms. The longest interval
was 15.66 ms including 13.84 ms for the screenshot. No interval exceeded
150 ms. These are headless results on the M4 Max.

Use `python3 Tools/siltline.py scenario --app "$app" foundry squad -- -capture-detail`
separately from timing. Inspect the near and far wheels across the rim in
`CraterCrossing`, the deck entry and exit in `FoundryBridge` and the change
from smoke to sprint in `SmokeRetreat`. The squad scenario also compares
cached ground visibility with fresh sight lines while the smoke moves.

## Local iteration

### Running focused checks on save

Run `python3 Tools/siltline.py watch Art,SpatialAudio` in a terminal.
The first run pays for the editor, imports and compiler. On a save the
compiler reuses parsed C# files and metadata, emits new game and test
assemblies and runs the selected checks in that editor. The runner verifies
the results for the current save only. It discards a run if another save
arrives during the checks. Each assembly stays loaded until the editor
exits, so the command closes on idle and yields to a queued build or check.

Two runs of `--watch` used the same already imported Mac stage. Each
series timed 12 new method bodies in a single editor followed by 3 more
edits with a fresh editor per `check`. Timing starts at the atomic save
and includes waiting for the result, including shutdown for `check`.

| Series | First watch result | Check median / worst | Warm watch median / worst | Median speedup |
| --- | ---: | ---: | ---: | ---: |
| First | 17.27 s | 8.92 / 11.74 s | 1.90 / 9.33 s | 4.69× |
| Repeat | 10.94 s | 15.94 / 27.66 s | 1.12 / 7.64 s | 14.21× |

The median across all 24 warm saves was 1.74 s. Host load varied and
the comparisons ran sequentially. The largest speedup depended partly
on slower editor launches. Use `check` for one edit. The two processes
together used up to 1.88 and 3.00 GiB of summed RSS sampled at results.
This can count shared pages twice and miss peaks between results.

Both sessions also caught a deliberate CS0103 error and a thrown Art
check exception, then passed the repair without restarting. Those three
saves are excluded from timings. In a separate comparison, watch and
regular checks passed SurveyIsolation, Art, SpatialAudio and both district
checks available at the time. Town distances and plot counts matched.

The original editor prepares the assets. Unity's JSON reader left nested
motion and scenery arrays empty when asked to deserialize them into newly
loaded types. The watcher reads those records through the imported types.
After each successful compile, Unity loads a new game assembly with its
own Red Salt survey cache. Checks in that run reuse the decoded survey.
The watcher keeps its outputs outside the normal compiler and player caches.

Watch is for local feedback on existing C# scripts. Regular checks still
exercise the complete Unity import and compilation pipeline. Only use
regular checks for performance measurements, importing assets, source generators
and changes to serialized data layouts. Player code needs `compile` or a
player build.

The helper's highest sampled resident memory fell from 928 to 459 MiB
across two ten-run sessions after switching the helper to workstation GC
and retaining only one map cache. Samples used `ps -o rss,time` at results,
so they exclude the editor and can miss peaks. The editor stays resident
while watching. Host load varied substantially. With the original compiler
settings under heavy contention, a watch session took 178 s to start and
14.21 s median for six further changes. The regular command took 49.03 s
median in that series. A later six-edit comparison with workstation GC
measured 2.08 s versus 16.89 s. Disabling tiered compilation measured
2.12 s across twelve edits and a 14.55 s worst case. A four-core trial
also had inconsistent results. Both experiments were reverted.

### Undo, redo and failed edits

Six paired runs compared the compiler in `9936b81` with the updated runner.
Both used all project scripts, a temporary internal method and an editor
consumer in isolated output folders. Each fresh Python process switched
between the same two method bodies. Runs alternated which version went
first. Measurements include Python startup, using `/usr/bin/time -l`.

| Undo or redo | Before | With one prior result per assembly |
| --- | ---: | ---: |
| Median wall time | 1.55 s | 0.06 s |
| Slowest wall time | 2.15 s | 0.07 s |
| Median CPU time | 9.34 s | 0.05 s |
| Median peak resident memory | 495 MiB | 28 MiB |
| Roslyn launches per edit | 2 | 0 |

The previous DLLs, reference assembly, symbols and compiler settings stay
under `Logs/siltline/compile`. A third distinct successful result evicts
the oldest for that target. Every hit still verifies the compiler, options,
source and dependency hashes, and output DLLs. A broken internal reference
failed with CS0117 and a deliberate compile error failed with CS1029.
Restoring the source took 80 ms in each case, previously 3.31 and 2.74 s.
Both recovery timings are individual samples.

To repeat, run `python3 -B Tools/bench_stage.py --edits`. Under heavier
load the separate final run took 2.53 s median across four new edits
and 96.62 ms across six undo and redo repeats (106.77 ms worst).
The unchanged `--compile` series took 84.06 ms median and 101.10 ms worst
with no compiler launches in 12 repeats. Restricting each compiler to
seven cores looked faster in an initial trial, then increased median time
and memory in six more pairs. The runner leaves the CPU allocation alone.

The local Mono build keeps one verification record for recovery. A real
build with Art and SpatialAudio took 13.39 s. Adding a temporary `#error`
to an editor script failed in 3.19 s. After restoring that file, `build`
verified and reused the same signed executable in 241 ms. The next
unchanged hit took 76 ms. Smoke, placement, drone and wreck passed on the
recovered player. Repeating the request with `--check Art,SpatialAudio`
ran both checks. A changed bundle, bad signature, failed check or failed
forced rebuild blocked recovery in the regression tests. Platform
packages still require a completed release build.

### Warm editor checks

Run `/usr/bin/time -l python3 -B Tools/siltline.py check Art,SpatialAudio`
three times after warming the Mac stage. Compare the `Importing` lines for
materials in `Logs/siltline/check.log`. The previous runner restaged four
materials and Unity imported materials 11 times per invocation. Checking
the effective shader, textures, keywords and values before writing
eliminated all 11 imports in each of three warm runs.

| Art and SpatialAudio | Before | After |
| --- | ---: | ---: |
| Median wall time | 7.09 s | 5.50 s |
| Slowest wall time | 9.64 s | 7.11 s |
| Median CPU time | 17.12 s | 14.67 s |

These were consecutive series. Editor startup and exit times varied.
An extra run repaired deliberately altered settings in the staged
Company, Meadow and VehicleWorks_Rival materials. After staging again
all 12 field materials matched their sources. Eleven PNGs from the
signed player scored at least 0.999964 against the earlier captures
using FFmpeg's SSIM filter.

### Script edits

In four alternating pairs against `7fb8be5` each edit changed one integer
in an internal method. The table measures the compiler command inside one
Python process, excluding interpreter startup. CPU is child user plus system
time. The standalone `--edits` command above includes interpreter startup.

| Method edit | Before | With reference assembly |
| --- | ---: | ---: |
| Median wall time | 2.80 s | 1.92 s |
| Slowest wall time | 2.86 s | 2.03 s |
| Median compiler CPU | 13.00 s | 10.97 s |
| Roslyn launches | 3 | 2 |

Both player and editor game assemblies were rebuilt. The editor tools read
the new reference assembly, including visible internals. Renaming the
method failed with CS0117 in the editor consumer. Restoring it succeeded
and the unchanged repeat launched zero compilers. The real compiler fixture
also deletes and corrupts the reference and checks recovery. Older compiler
settings without that reference still use the full game assembly.

With the final scripts, the fresh-process `--edits` benchmark recorded
2.38 s median and 2.90 s slowest across four edits. The cold run took 4.10 s.
In a separate `--compile` series a cold run took 3.01 s, then all 12 repeats
launched zero compilers (71.43 ms median, 74.52 ms slowest).

### Repeated map loads

Batch editor checks and grouped player scenarios decode Red Salt once per
game assembly. Every load gets its own mutable survey arrays. Individual
player scenarios and regular games read the survey directly.

Run `python3 -B Tools/siltline.py check SurveyIsolation,Roster,Shelter,RedSalt,Roster`.
SurveyIsolation edits elevations and scenery, then checks the next load and
all public array references. Run it first to time the initial parse.

The original measurements used an earlier survey with 74,853 props and
328,833 elevation samples. Two editor sessions measured 70.89 and 80.60 ms
initially, then 2.33 and 2.47 ms per additional load (two copies each).

The historical player comparison used the same four-scenario command
for a signed Mono player from `7fb8be5` and the version with survey caching.
Three pairs used old/new, new/old and old/new order on the same Mac.

```sh
/usr/bin/time -l python3 -B Tools/siltline.py scenario --app Builds/LocalIteration/Siltline.app smoke training drone wreck
```

| Four scenarios | Before median | After median | Before worst | After worst |
| --- | ---: | ---: | ---: | ---: |
| Wall time | 9.18 s | 7.22 s | 10.43 s | 10.83 s |
| User + system CPU | 6.80 s | 5.23 s | 6.87 s | 5.69 s |
| Peak resident memory | 1,113 MiB | 1,082 MiB | 1,131 MiB | 1,086 MiB |

All 24 checks passed. Host load varied and one pair ran 0.40 s slower.
CPU fell in every pair. Peak memory was lower in two out of three pairs.
Six of ten final PNGs matched byte for byte. The other four scored at
least 0.999983 on FFmpeg's SSIM comparison.

### Building and capturing

For a new capture folder, `--check` can now reuse a verified local Mono
player. Both commands ran SurveyIsolation, SpatialAudio and Art. On this Mac
a forced build took 22.91 s (32.81 s CPU), followed by a verified copy in
8.31 s (20.39 s CPU). This is a single pair with different editor startup
times, 7.0 and 4.4 s. The copy avoided the 11.70 s player build. Both
passed deep, strict signature checks. The six scenarios then passed on
the copy in 17.3 s.

```sh
export SILTLINE_PRIORITY=1
tests=SurveyIsolation,SpatialAudio,Art
app=Builds/LocalIteration/Siltline.app
copy=Builds/LocalVerification/Siltline.app
/usr/bin/time -l python3 -B Tools/siltline.py build --out "$app" --check "$tests" --force
/usr/bin/time -l python3 -B Tools/siltline.py build --out "$copy" --check "$tests"
python3 -B Tools/siltline.py build --out "$copy" --scenarios placement,zoom,smoke,training,drone,wreck
```

Use a fresh copy directory to measure cloning. A subsequent request for the
same path verifies the existing player. Incomplete checks and changes to
inputs during the checks both stopped publication in the regression tests.
While the game is in front, the runner now listens for focus changes. A
notification wakes it to check the front window again. A real Mac listener
registered in 5 ms and received two changes in a minute. A missing event
still triggers a check after 15 s. Without listener support it polls every 2 s.

### Earlier local runs

Run these commands from the same checkout. Use new output folders for the
first build and copy, then repeat the last two commands in alternating order.
The default player and previous releases are left alone.

```sh
export SILTLINE_PRIORITY=1
app=Builds/IterationFinal/Siltline.app
python3 -B Tools/siltline.py build --out "$app" --check SpatialAudio,Art --scenarios smoke,training,drone,wreck
python3 -B Tools/siltline.py build --out Builds/IterationClone/Siltline.app
/usr/bin/time -l python3 -B Tools/siltline.py scenario --isolated --app "$app" smoke training drone wreck
/usr/bin/time -l python3 -B Tools/siltline.py scenario --app "$app" smoke training drone wreck
```

With other Unity jobs active the signed Mono build spent 55.6 s entering
the editor, 99 s running the checks and build and 5.3 s exiting. Its four
scenarios took another 17.5 s. A new output directory with the same app
name took 3.79 s to clone and verify, including a deep, strict signature
check. All four scenarios ran again on the copy. The default applies to
local Mono builds under `Builds/`. It leaves existing releases intact.

For unchanged inputs the median of five warm invocations after the first
was 88.9 ms for `compile` (all three assemblies reused) and 112.2 ms for
`build --out "$app"` (verified reuse). These calls launched no compiler,
editor or player. A request for checks or scenarios always runs them.

### Four headless checks in one player

The same signed arm64 Mono player ran smoke, training, drone and wreck in
that order. Three pairs used separate/shared, shared/separate and
separate/shared launches. The measurements include process startup and
shutdown. CPU time is user plus system time from `/usr/bin/time -l`. Peak
memory is its maximum resident set size, converted from bytes to MiB.

| Measure | Separate median | Shared median | Separate worst | Shared worst |
| --- | ---: | ---: | ---: | ---: |
| Wall time | 24.47 s | 16.13 s | 28.33 s | 39.04 s |
| CPU time | 12.13 s | 9.04 s | 14.71 s | 36.18 s |
| Peak memory | 895 MiB | 1,133 MiB | 898 MiB | 1,136 MiB |

Elapsed times were 28.33, 19.86 and 24.47 s for separate launches and
6.84, 39.04 and 16.13 s for shared launches. Concurrent editor work varied
substantially. The slow shared run made total CPU across all three runs
higher (49.69 vs 38.63 s) even though the median was lower. For lower
peak memory or fresh process state use `--isolated`. The cross-checkout
queue only coordinates launchers that implement it.

All 24 checks passed. Comparing ten PNGs from a separate and shared run
using FFmpeg's SSIM filter gave 0.99998 or better after aligning the
simulation phase on scene reload. The editor test compared mono playback
with identical stereo channels sample by sample. A separate distant-audio
run rendered 84 of 84 requested events, with 66 overlapping.

After correcting the separate zoom fixture, a lighter-load confirmation
pair took 18.10 s in individual players and 6.10 s in one player. CPU
time was 7.59 s and 4.02 s respectively. This pair used the final player
and its verified copy, which took 0.67 s to create. It is separate from
the three pairs above. Zoom passed both alone and after placement, with
all ten units selected and 0.00 px of drift after the focus change.

### Local Web transfers

The localhost helper sends regular files with the OS sendfile operation
where supported. Directory listings and hosts without sendfile retain the
buffered path. This keeps the existing Web export and avoids compressing it
again after each local build.

On the existing Web export, six alternating pairs of loopback HTTP requests
for `Web.wasm` and `Web.data` (287,240,652 bytes combined) took a median of
399 ms with the standard Python copy loop and 58 ms with sendfile. Combined
client and server CPU fell from 167 ms to 72 ms. These were warm transfers
under load, with one untimed SHA-256 comparison on each path, 1 MiB client
reads and no browser. These times exclude WebAssembly and shader compilation.

## Editor checks and builds

Run the following with a populated Mac Library. A forced build uses Unity's
incremental build pipeline. A reuse hit verifies the saved inputs, generated
files, build settings and player without running that pipeline. Requested
tests always run. Only the final scenario starts a player, in batch mode.

```sh
export SILTLINE_PRIORITY=1 SILTLINE_RELEASE_FOLDER=SpeedBench
python3 -B Tools/bench_stage.py --loop
python3 -B Tools/siltline.py build --release --platform mac --reuse
python3 -B Tools/siltline.py build --release --platform mac --force
python3 -B Tools/siltline.py build --release --platform mac --reuse
python3 -B Tools/siltline.py package mac --reuse
python3 -B Tools/siltline.py scenario --app Builds/SpeedBench/Mac/Siltline.app smoke
```

| Operation | Earlier run | Updated run |
| --- | ---: | ---: |
| SpatialAudio, Roster and Infantry | 67.37 s | 19.80 s median across five runs |
| Same checks plus Art and a warm Mono rebuild | Separate invocations | 12.64 s |
| Warm universal IL2CPP rebuild | 44.45 s | 11.78 s |
| Universal Mac package including signature and CRC checks | 17.91 s | 13.18 s |

The three checks took 7.86 and 8.36 s in the first series and 19.80,
52.08 and 39.61 s in a second series under heavier load. The 19.80 s run
restored the original inputs after the import test below. The slowest
run spent 17.8 s opening Unity, 5.3 s on the work and 28.3 s exiting.
The one-minute system load average exceeded 100 during this series.
The other rows show individual runs. The earlier checks on `8cd2e7f`
included 15.7 s spent shutting down. Before the editor
was ready it imported 30 models and 13 textures. Preparation triggered 60
more model imports and 34 more texture imports. The unchanged repeat had
zero of either kind. Material and project settings still refresh. The
universal player build itself took 3.94 s before and 3.89 s after. Editor
startup fell from 17.63 to 4.6 s and total work from 24.86 to 5.7 s.

The first switch from IL2CPP to Mono took 66.36 s with four checks. Switching
back to universal IL2CPP took 44.45 s. The second switch to Mono under load
took 2 min 47 s, including 70.43 s rebuilding scripts in Bee. The first check
after editing the importer took 87.82 s, including 38.14 s in a Bee script
build. A new checkout also needs its first import.

| Verified repeat | Repeats | Median | Slowest |
| --- | ---: | ---: | ---: |
| Mono player | 24 | 83.19 ms | 97.01 ms |
| Mac universal player | 7 | 75.66 ms | 77.30 ms |
| Mac package | 7 | 286.45 ms | 321.86 ms |

Each series excludes its first lookup. Mono combines two series of 12
repeats. Adding `--check Art,SpatialAudio,Roster,Infantry` to the same Mono
reuse request ran all four checks in 10.83 and 9.99 s, including editor
startup and shutdown. The package command runs deep,
strict signature verification on every hit. In a separate comparison on
the same 741 MiB app, `ditto` with default compression plus ZIP verification
took 25.94 s. Level 1 took 7.35 s and increased the archive from 282.76 to
299.93 MiB. All 102 entries matched by name, uncompressed size, permissions
and CRC. Both extracted apps passed deep, strict signature verification.
The new universal build and its extracted copy contained arm64 and x86_64.
The Mono and universal players both passed headless smoke checks.

For a negative control, a disposable input copy changed mesh readability,
one animation end frame and normal map compression. The editor corrected
and reimported exactly those two models and one texture. Art and Infantry
passed. Asking for an unknown check after Art prevented the build from
starting and preserved the signed player. The immediate retry completed
after the previous editor's import worker exited.

## Earlier compile and release measurements

The final runner (`e4d5691`, including `bbec92a`) skipped all compiler launches
on 60 unchanged checks. The median repeat took 69 ms, about 35 times faster
than compiling the same scripts into an empty output directory.

| Command | First run or cache miss | Hits | Median hit | Slowest hit |
| --- | ---: | ---: | ---: | ---: |
| Mac script compile | 2.374 s median, 2.435 s worst | 60 | 68.57 ms | 192.77 ms |
| Mac universal release | 44.453 s | 15 | 69.55 ms | 74.03 ms |
| Mac ZIP with signature check | 17.905 s | 15 | 217.05 ms | 337.82 ms |

Run `--compile` five times to get five cold samples and 60 repeats.
Each cold run launched three compilers. Run `--mac` twice with identical
inputs to get one build and package, then seven hits in the first series
and eight in the second. The table pools every hit, including the second
series' first call.

The Mac player passed a guarded headless smoke run in 8.7 s. Its build
used existing Unity imports and spent 17.63 s opening the editor, 24.86 s
doing work and 0.72 s exiting. Of that work, Unity reported 3.94 s in the
player build itself. The rest includes asset preparation and signing.

### Compiler checks

There were 78 game scripts and 26 editor scripts. On the old runner
(`3b7df51`), three checks invoked Roslyn three times each (5.262, 9.478
and 3.834 s, median 5.262 s).
The first run of `bbec92a` and its unchanged repeat also launched three
compilers each (7.839 and 10.614 s). The separate Web smoke test was
running during those measurements.

Unity supplied `/RuntimeMetadataVersion:v4.0.30319` in every editor response
file. The cache rejected the unfamiliar switch. Numeric versions now form
part of the key. Unknown inputs still disable reuse. With only that fix,
the existing Web-targeted settings took 1.790 s cold and 105.37 / 168.94 ms
median / worst over 12 hits. After switching back to Mac, Unity reused an
older Mac response file while the Web one still had the newest timestamp.
The Mac check now requires both response files from the same Mac editor graph.

With the right graph but a shared compiler (`743c14d`), five cold runs took
6.336 s median and 32.862 s worst. Sixty repeats took 114 / 195 ms median /
worst. In a follow-up comparison with the same inputs, shared invocations
took 42.989 and 11.934 s. Direct invocations took 2.379, 2.509, 2.407 and
2.565 s. Only misses use the changed invocation. Machine load varied
between series, so the warm timing difference cannot be credited to Roslyn.

As a negative control, an isolated copy of an editor script was replaced
with a real C# error while preserving byte count and modification time.
Only the editor tools compiled. Roslyn returned CS1029 in 200 ms.
Restoring the source rebuilt that one assembly in 964 ms. The next check
started zero compilers. The shared compiler took 20.2 and 20.9 s for the
same failure and recovery.

### Mac build and package

The first Mac benchmark at `2e4b573` switched the existing stage from Web to
Mac. The play guard moved Unity to background priority during play. The
144.03 s build included 75.40 s ready, 65.00 s work and 1.41 s exit.
Packaging took 23.30 s. Seven repeats each took 197 / 264 ms for build
and 316 / 507 ms for package (median / worst).

The intermediate runner (`743c14d`) took 63.86 s to build and 43.54 s to
package. System load rose above 60. Across 15 hits each, build times were
196 / 3,065 ms median / worst and ZIP times were 495 / 837 ms. This includes
the slowest run, even though the files were unchanged.

* In 20 alternating pairs on the same machine, foreground detection fell
  from 73.31 to 32.82 ms median (119.87 to 50.43 ms worst). Every pair
  agreed. The one-off check asks for the front process, with a full scan
  as fallback. The running guard still checks the entire process tree.
* In a separate seven-hit profile of the final runner, the median build
  check took 28.83 ms excluding Python startup. Foreground detection took
  13.43 ms and input checks took 9.40 ms. Strict deep signature verification
  took 143.53 ms of a 170.31 ms median package call. Under heavy load on
  the intermediate runner, it took 868 ms of 944 ms. Every package hit ran
  `codesign`. The app executable and ZIP retained their inode, size and
  modification time. Python reused the recorded file digests.
* The universal app passed `codesign --verify --deep --strict` before and
  after extraction with `ditto -x -k`. ZIP CRCs passed. Both executables
  contained arm64 and x86_64. The signature is ad hoc.

## Three-platform release baseline

These were real release runs before merging the tooling, with an existing
Unity Library shared between targets. Desktop used `3b7df51`. Web used
`f483ee6`, which changed only Web audio stream identification. Each row
represents one successful run. Times in seconds include the guard and staging.

| Target | Build | Ready | Work | Exit | Package | ZIP MiB |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Mac universal IL2CPP | 91.95 | 17.10 | 73.36 | 0.85 | 18.46 | 282.76 |
| Windows x64 Mono | 80.35 | 30.30 | 48.35 | 0.84 | 15.08 | 261.36 |
| Web IL2CPP | 225.67 | 15.64 | 208.76 | 0.82 | 9.63 | 209.06 |

Ready ends at `Initial Refresh End`. Work ends at `Batchmode quit successfully
invoked`. Exit runs to the last timestamp. Python startup and time outside
Unity account for the remainder. The play guard lowered priority during part
of the Web build. An earlier Web compile failure took 37.57 s separately.
Mac packaging overlapped the end of the player checks.

```sh
export SILTLINE_PRIORITY=1 SILTLINE_RELEASE_FOLDER=ToolBaseline
for platform in mac windows web; do
  /usr/bin/time -p python3 Tools/siltline.py build --release --platform "$platform" &&
  /usr/bin/time -p python3 Tools/siltline.py package "$platform" || exit 1
done
```

Use the baseline revisions for historical comparisons. The current runner
separates Windows and Web staging, so a first platform import costs extra.
The Mac editor checks for Roster, Logistics, Load, SpatialAudio, Vehicles
and Mortars took 41.16 s (17.77 ready, 22.38 work, 0.59 exit). The nine
headless release scenarios took 44.47 s. The signed app occupied 741 MiB,
Windows 667 MiB and Web 275 MiB. Saved inputs totaled 155,835,364 bytes
across 816 files. The staged copy totaled 155,846,214 bytes across 817
files after Unity rewrote import settings and added one project setting.
The populated Mac Library occupied about 11 GiB.

## Fixtures

The default staging benchmark copies the 816 inputs into temporary trees.
It compares `9fb7472` with the current runner. Scenario discovery reads a
synthetic 1 MiB assembly with 79 flag lookups. Times are milliseconds.

| Operation | Samples | Previous median / worst | Current median / worst |
| --- | ---: | ---: | ---: |
| Empty stage | 1 | 319.44 | 298.36 |
| Unchanged stage | 20 | 31.20 / 40.00 | 8.27 / 9.94 |
| One changed script | 10 | 36.65 / 39.33 | 9.05 / 10.44 |
| Scenario lookup | 10 | 9.78 / 10.33 | 4.57 / 4.69 |

The optional release fixture simulated the player build and wrote a real
ZIP. It took 210 ms for the first build and 853 ms to package, then
4 ms and 25 ms on repeat. It exercises file handling without Unity or signing.
