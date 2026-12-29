# Holdfast development

[Play Holdfast](../README.md) · [Player manual](../MANUAL.md) · [Project direction](../VISION.md)

Run commands from the repository root. Keep Unity checks, player builds and captures
with the verification team. Publishing requires separate approval.

- [Add or take out a unit, building, order, mode, effect or sound](ADDING.md)
- [Build and check the game](#check-and-build-on-macos)
- [Desktop updates](#desktop-updates) and [platform releases](#platform-releases)
- [Build the website](#website-and-brand-kit)
- [Vehicle library](#vehicle-library) and [reference sources](#vehicle-references)
- [Regenerate artwork](#regenerate-artwork) and [infantry art](#infantry-art)

## Check and build on macOS

Save edits and run from the project root. Install Mac Build Support
(IL2CPP) for the release build below. Omit `--release` for Mono.
[Tools/siltline.py](../Tools/siltline.py) waits while the game is in front.
It stages saved Unity files and removes deleted inputs automatically.
Mac checks use `Library/AlderBuild`. Windows and Web releases keep separate
imports in `Library/WindowsBuild` and `Library/WebBuild`. If an old stage
contains extra assets missing from both the checkout and its file list,
the runner moves them and their import settings to a sibling folder such
as `Library/AlderBuild-untracked-…` and prints its path. Generated materials
and their IDs stay in the project.

For a series of C# edits, start a foreground watch session after the first
Mac editor check. Leave it in a terminal while you save scripts.

```sh
python3 Tools/siltline.py watch Art,SpatialAudio
```

One windowless editor runs the named checks on startup and on each save.
An error stays visible until the next edit. A save during a run invalidates
that result and triggers a new run. The session holds this checkout's stage
and one Unity slot. It yields after a run when another command needs the
stage. Ctrl-C stops it. It closes after two idle minutes (`--idle` in seconds)
or 30 minutes total (`--timeout`). Restart for new or removed files, changes
to assets, importers, serialized data layouts, packages or project settings.

Use watch for feedback on editor code and game logic. It loads new game
and test assemblies into the existing editor, with the current Mac editor
defines and references. It skips Unity's import pipeline, analyzers, source
generators and player compilation on saves. Run `compile` for both targets
and `check` for normal editor validation, including budgets. A watch session
never publishes a player or records a build or compile cache hit.

For a quick pass, run the affected checks and make the player in one editor
session. A failed check stops the build. Local Mono players under `Builds/`
are reused when their contents, saved inputs and settings match. Requested
checks and scenarios always run, including on a player hit.

```sh
python3 Tools/siltline.py build --check Art,SpatialAudio --scenarios smoke,dispatch,drone,wreck
```

Use `build --force` to rebuild the check player. Use `check` alone for the
full editor suite. After the first Mac check or build, `compile` checks
scripts without opening Unity. With Unity's reference assemblies, changing
a method body can reuse the editor tools while recompiling both game DLLs.
The compiler keeps one previous successful version of each assembly for
undo and redo. It checks inputs and DLL contents before reuse.
`python3 Tools/bench_stage.py --help` times the tools themselves.

When collecting captures in a new folder under `Builds/`, a plain Mono build
can clone the last verified player with the same app name. This also works
with `--check`. The runner reruns the requested checks, revalidates the
inputs and verifies the copy and signature before publishing it.
After a failed local Mono rebuild, undoing the change lets the runner
recover the existing app if all inputs and outputs match and its signature
passes verification. Requested checks still run. A forced rebuild clears
that recovery record.
Development builds keep their symbols.
Paths outside `Builds/` and releases opt into reuse with `--reuse`. To test an
IL2CPP release directly and avoid switching backends, run

```sh
app="$PWD/Builds/Detail/Holdfast.app"
python3 Tools/siltline.py build --release --out "$app" --check all --reuse --scenarios smoke,dispatch
```

The absolute output path targets the reviewed app outside staging. Change
`app` to preserve an existing build. [FieldChecks.Build](../Assets/Editor/FieldChecks.cs)
adds both macOS Game Mode keys to `Info.plist`, then ad-hoc signs the bundle
and runs `codesign --verify --strict`. This is a local build, not a notarized
release. Keep logs and provenance files outside the signed bundle.

For Free Towns, the `free` and `flow` scenarios cover the opening delivery,
flag income, faction selection and recruitment. Use `scenario --app "$app" lan -- -lan-loopback`
for local co-op and a guest recruiting a squad on this Mac.

To check a Mac update offline, set `SILTLINE_RELEASE_FOLDER` to the folder under
`Builds` holding the published `Siltline-mac.zip`. Run
`python3 Tools/siltline.py scenario --app "$app" updates -- -update-metadata "$release_json"`
with an absolute path to a saved GitHub release response, including each asset's
`digest`. The check verifies the ZIP, stages a temporary app and cancels the install.
Without that flag the check requests the latest release from GitHub.

Compatible headless scenarios share one player and reload the scene between
checks. Grouped scenarios and batch editor checks decode Red Salt once
and copy its arrays on every load. Each scenario has its own log in
`Logs/siltline/`. Timing, startup, persistence,
and dedicated audio tests still launch separately. Older players and runs
with extra player flags after `--` use separate launches too. Use
`scenario --isolated smoke dispatch` to compare with a fresh process each time.
The runner waits for an available Unity slot across local checkouts before
launching. Set `SILTLINE_UNITY_SLOTS` consistently across sessions to change
the default of three. The foreground play guard listens for app switches
and rechecks the front window before resuming queued work.

`python3 Tools/siltline.py check Towns,Modes` covers town routes, scoring,
the rival and the base objectives. With a check player, run
`python3 Tools/siltline.py scenario --app "$app" towns` to exercise New battle,
town navigation and orders, scoring, contestation, the report and rematch.
Use `redsalt` for deployment and restart, `fortification` for reinforcing a house
and `trench` for dragging cover. Add `-- -capture-detail` to record movement
through Salt Market or a trench stroke. Run `fire -- -blast-replay -capture-detail`
for a shell impact at field zoom. Add `-cinematic` for the same shot up close.

Run the full checks in the editor via **Holdfast → Test FOB Alder**.
`python3 Tools/siltline.py check Battle` runs one test. The editor's
`check Bench` measures simulation ticks. The player camera benchmark opens
a window and waits for five minutes of inactivity first.

```sh
python3 Tools/siltline.py scenario --app "$app" squad flank
python3 Tools/siltline.py scenario --app "$app" bench
```

For a visual regression run, each replay saves PNGs beside the app.
`-capture-detail` also records 30 fps MJPEG streams in `Footage/`. Omit
it to skip recording. The optional last command builds
`Infantry.jpg`, `Fleet.jpg` and `Siltline-in-motion.mp4` with the art
environment below and `ffmpeg`/`ffprobe` on PATH.

```sh
(
  python3 Tools/siltline.py scenario --app "$app" \
    squad units poses casualties fire fleet enemy -- -capture-detail || exit 1
  .art-env/bin/python Tools/reel.py "$(dirname "$app")"
)
```

For every infantry pose of all four armies side by side, close and from above, run
`scenario --app "$app" --timeout 3600 poses -- -capture-detail -infantry-watch all`, then
`Tools/reel.py "$(dirname "$app")" --watch all`. One chapter's name in place of `all` repeats only that one.

The squad, rescue and enemy sequences run the simulation. The close-ups
step through scripted inputs using the same models and animation code.
`-check-flank` plays the resident force's fire and flank on FOB Alder at
normal speed and saves a frame every six seconds and `Flank.wav`, what the
speakers played, next to the app. It also logs the field's view work per
frame against its 4 ms budget. `-check-fire` also stages a tank and IFV duel
with an anti-tank team and fails unless cannon, autocannon and rockets all
fire (`Armor.wav`). With `-clip` it films the close firefight and the duel
for 12 s each at 30 frames a second (`Clip000.jpg`..., `Clip.wav`,
`Armor000.jpg`..., `Armor.wav`). Join a film with
`ffmpeg -framerate 30 -i Clip%03d.jpg -i Clip.wav -pix_fmt yuv420p clip.mp4`.
Use `-cinematic` in place of `-clip` for the same encounters at 1920 × 1080
with the HUD hidden. The camera pulls back from each group during the
exchange. The second scene shows the Badger in evening light. Add
`-impact-camera tank`, `-impact-camera ifv` or `-impact-camera at` to
hold the second shot on one unit. Both clips record the player mix,
including any command-line volume settings.
`-check-convoy` records four tanks driving past at mid zoom (`Convoy.wav`) and
`-check-masons` that nothing of the city is built while the camera stands still.
`-check-depot` a busy base with trucks and a trench under construction (`Depot.wav`).
`-check-radio` records an order and a casualty exchange in `RadioExchange.wav`
and saves the radio captions at desktop and compact sizes. Use `-combat-volume`,
`-effects-volume` and `-voice-volume` to adjust the mix for a run. Each accepts
a value from 0 to 1.

See `Scenarios` in [PlayerCheck.cs](../Assets/Scripts/Checks/PlayerCheck.cs) for the other scenarios. Each stands in the file of its subject beside it.

That folder is the assembly `Siltline.Checks`, which only check builds and the editor contain. It sees the rules and the game, and neither can name it.
What a scenario reads off the picture or the interface goes into `FieldWatch` or `HudWatch` there.

### Turning the picture's numbers without a build

Flashes, tracers, dust, soot and smoke take their numbers from `Assets/Resources/Field/Tuning.json`, and `Tuning.cs` says what each one is.
On a Linux film box, a check player reads them again while it runs:

```
python3 Tools/tune.py <player folder> "RedSalt Tune 630 534 40 army=Union size=1008x654 every=2 match=24,Union,FreeTowns,1778,3" numbers.json
```

`numbers.json` names only what differs, such as `{"FlashTime": 0.07}`. Every time it is saved, the same moment is filmed again from the
same start, as `tune/002.mp4`, and `tune/002-beside.mp4` has the first take on its left. Several players share the pictures and are ready for the
next take while you look at the last one. On a box with 16 cores those three seconds are there 37 s after saving, and the next take is ready half a
minute later. The first start takes three to four minutes. No more than four players: a fifth runs a box with 32 GB out of memory. When it looks right, put the numbers into `Tuning.json`. The normal player has no such switch.
Take a film that starts just before what you want to see: what already hangs in the air when it starts keeps its old numbers.

## Desktop updates

Mac and Windows builds check for newer public versions at launch and offer **View update** on the title screen. Open **Updates**
on the title screen to see the download size, pause or resume a download, or
turn on automatic downloads. The menu shows transfer speed, estimated time
remaining and automatic retries. If the connection stays down, resume later.
The updater checks for an existing verified download first. Otherwise it
chooses the fewest remaining bytes across a patch, the compressed full
game and the ZIP. The updater can request up to three parts
at a time from GitHub's download servers. It falls back to one stream if
the connection cannot handle separate ranges. A pause keeps the contiguous
part saved on disk. The complete download must match its SHA-256 digest.
If installed files have changed, choose **Download**
for a full copy. A local installation error leaves the verified download
ready to try again.
**Install and restart** checks the package again, backs up the current game
and starts the new version. Back cancels preparation.
Every computer in a LAN game needs the same desktop version. Mac 1.3.1 and
Windows 1.2.0 reject the redirect from the former repository address.
Those versions and earlier ones need one manual upgrade from the
[releases page](https://github.com/izadoesdev/Holdfast/releases/latest).

## Platform releases

### Mac patch

Use the clean verification checkout with Unity's Mac IL2CPP module and
GitHub CLI. Point the draft for the new version at the full commit SHA.
Run this command there, including after an interrupted upload.

```sh
python3 Tools/release_mac.py
```

The runner builds the signed universal app, checks the armies and
prepares the draft. Open **Holdfast-Mac.dmg** and check the upgrade from
the previous release before publishing. Keep the **Siltline-mac.zip** name
for existing players.

The runner uses `Builds/Release-v<version>`. It reuses passed checks only
for the same verified build and scenario list. A guide edit can reuse the
game. Changing the game reruns the checks. The ZIP uploads while the disk
image and update are prepared. Matching uploads stay in place. Inspect
the draft if an existing file has a different checksum.

The previous ZIP also tells the packager which files the installed updater
can rebuild. Starting with 1.3.1, the updater can reuse unchanged resource
files, engine, game library, audio and metadata. A missing or modified local file triggers
the full download before the app is replaced.

<details>
<summary>Local packages, Windows and Web</summary>

Install the Unity module for the target. For a local Mac package, run

```sh
python3 Tools/siltline.py build --release --platform mac --reuse &&
python3 Tools/siltline.py package mac --reuse --installer
```

Outputs go to `Builds/Platforms`. A failed rebuild leaves the last player
in place. Modified or untracked outputs are preserved in `.previous-*`
folders. For a smaller update add `--previous <published ZIP>` to the
package command, keeping the old ZIP outside the output folder.
`--small` also produces a digest-named `.tar.xz` for compatible clients.

For Windows use `windows` in both commands. The portable installer needs
`makensis` and `7zz` (Homebrew packages `makensis` and `sevenzip`). Keep
the executable, data and runtime folders together. For Web use `web`,
omit `--installer` and follow the [Web instructions](../Tools/Web-README.md).

</details>

## Website and brand kit

Use Node 24.12 or later. `node Site/build.ts` replaces the generated
`Builds/Site` directory. Serve it at the web root with `404.html` for misses.
Run it twice when retiring pages or assets. Only the files listed by the generator
belong in the output. Check visible text, captions, end frames and metadata
before adding new exports.

[The crest generator](../Art/hud.py) draws the app icon and three masks for the HUD.
Keep its four colours. [The vector crest](../Site/brand/insignia.svg) uses the same
coordinates in a 1024-unit square. The [wordmark](../Site/brand/wordmark.svg)
uses outlines from [Barlow Semi Condensed Bold](../Site/media/OFL.txt).
The [1280 × 640 cover](../Site/brand/cover.jpg) uses the Salt Market gameplay view.
The README shows [a battle from 1.5.0](../Site/media/battle.jpg).
Use the cover as the repository preview when a public release is authorized.

After changing an export, rebuild the [kit](../Site/brand/holdfast-brand.zip).
Sync the entries to the current artwork to exclude obsolete files.

```sh
zip -X -j -FS Site/brand/holdfast-brand.zip Site/brand/cover.jpg Site/brand/icon-*.png Site/brand/insignia.svg Site/brand/wordmark.svg Assets/Editor/Holdfast.png Site/media/OFL.txt
```

## Red Salt terrain

`Assets/Resources/Field/RedSalt.json` holds the survey layout. The expanded
towns add 25 streets and 157 enterable buildings. Six roadside settlements
add another 12 enterable buildings between the towns and Salt Market.
`RedSaltHeights.bytes` beside it stores elevations in signed `Int16`
centimetres. Keep both outputs together when regenerating the terrain.

## Vehicle library

[VehicleLibrary.cs](../Assets/Scripts/Simulation/VehicleLibrary.cs) owns field vehicle settings, weapon
handling, sound profiles and flight constants. `VehicleLibrary.Field`
lists the field chassis. Use `For(profile, faction)` with the original equipment
faction even after a capture, and
`Reference(model)` for the motion reference of an active chassis. Reference
speeds are in km/h. The game uses metres, seconds, degrees and 20 simulation ticks per
second. A missing reference value means the source did not resolve it for that variant.

The [national roster](ROSTER.md#tank-handling) records the tank handling settings.
Use the equipment build for the gun, drive and armour, including on a captured or interim model.
The IFV and carrier classes still share traverse rates. The relay station uses a game setting.
Chassis turn rate, maximum
road speed and turret slew describe different motions. Steering uses the game model’s
wheelbase and half-track to calculate the radius at the centre of the fixed axles.
A radius over mirrors, tyres or bumpers uses a different point on the vehicle.
`VehicleSpec.Pull(load)` takes the load in tonnes, for roster trucks and automatic supply runs alike.

The battlefield compresses travel and engagement distances. Direct fire combines angular
errors with the area a target presents, including the visible parts of open crews and riders.
Rangefinder precision and stabilization error alone cannot establish a hit probability.
Unarmed vehicles have no gun settings. Engine loops are synthesized. Pitch and load
follow the machine, track noise follows the belts, and the turret motor follows movement
relative to the hull. Each army uses its own supply truck for deliveries. The sound
follows the cab and the wheel noise stops during unloading. Published sound levels below use
different measurement conditions.

### Range and accuracy calibration

Red Salt is 1,280 by 1,024 m. The game divides infantry reference distances by
four and vehicle or guided missile distances by ten. The second scale keeps the longest guns from
covering both starting yards. These are design choices for the district. Local
distances such as door clearances and grenade throws still use literal metres.

| Direct weapon | Published analogue and distance | Game limit |
| --- | --- | ---: |
| Rifle | [M4A1](https://cpeground.army.mil/Equipment/Equipment-Portfolio/PM-SL-Portfolio/M4A1-Carbine/) 500 m | 125 m |
| Infantry machine gun | [M249](https://cpeground.army.mil/Equipment/Equipment-Portfolio/PM-SL-Portfolio/M249-Squad-Automatic-Weapon/) 600 m against a point target | 150 m |
| Fixed gun | [M240 on a tripod](https://rdl.train.army.mil/catalog-ws/view/100.ATSC/D3E3917D-68D2-47D2-A0DD-F423C9F5338F-1493731899844/tc3_22x240.pdf#page=21) 800 m against a point target | 200 m |
| Marksman | [M110](https://www.army.mil/article-amp/167711/soldiers_zero_in_on_sniper_training) 800 m | 200 m |
| RPG-7 | [Moving and stationary targets](https://www.govinfo.gov/content/pkg/GOVPUB-D214-PURL-LPS42016/pdf/GOVPUB-D214-PURL-LPS42016.pdf#page=203) 300 and 500 m | 75 m effective, 125 m maximum |
| PF-98 | [Company variant](https://cgsc.contentdm.oclc.org/digital/api/collection/p4013coll11/id/2089/download#page=61) 400–500 m | 100 m effective, 125 m maximum |
| Javelin | [Army training reference](https://rdl.train.army.mil/catalog-ws/view/100.ATSC/58016C43-60DA-41F3-8B76-72536FC5B799-1376939376712/tc_3-22x37.pdf#page=167) 2,500 m | 150 m effective, 250 m maximum |
| Kornet | [Export daylight reference](https://roe.ru/pdfs/pdf_1899.pdf#page=1) 5,500 m | 180 m effective, 300 m maximum within the vehicle missile envelope |
| Roof gun | [M2](https://rdl.train.army.mil/catalog-ws/view/100.ATSC/A736EED1-595B-4049-B7B5-1E0261D8E478-1495566423695/tc3_22x50.pdf#page=24) 1,829 m, rounded to 1,800 m | 180 m |
| IFV | [YPR-765 25 mm](https://date.army.gov.au/equipment/ypr-765-ifv) 1,500–2,000 m, upper end | 200 m |
| Tank | [120 mm M908, p. 124](https://www.cpeae.army.mil/Portals/94/MAS/Documents/MASHandbook_2025.pdf?ver=ldx6e69WnWk9ujK5iF55Eg%3D%3D#page=63) 3,000 m for this round | 300 m |

[Radcliffe, 2008, slide 6](https://ndia.dtic.mil/wp-content/uploads/2008/Intl/Radcliffe.pdf#page=6)
plots approximately 50, 18, 8, 5, 3 and 2% hits under stress at 100–600 m in 100 m steps.
[PEO Soldier, p. 14](https://api.army.mil/e2/c/downloads/215919.pdf#page=14) gives broader
estimates at three distances. The [shared shot pattern](FORMULAS.md#where-a-direct-round-lands)
fits all six plotted points to within 0.37 percentage points for the standing front
before individual modifiers. The longest point checks the tail beyond ordinary rifle range.
The game separately models aim time, experience, suppression, posture, cover, crossing
speed and burst control.

Vehicle shots use the same pattern over the projected silhouette. Mobile artillery keeps its existing
320 m calibration and spreads farther on longer missions. The district’s
protected starts constrain battery ranges. Foot mortars keep their separate
range-dependent dispersion. Support crews retain a 40 m self-defence limit.

Use `Encounters` for controlled first shots, `Combat` for live exposure and
cover, `Counters` for mirrored fights, `Batteries` and `BatteryPressure`
for single and staggered salvos, and `Balance` and `Pacing` for whole matches. `Soak` in turn is
`Seed20967`, `Seed317` and `Seed911`, one battle series each. A recorded hit and a casualty measure different
events.

`InfantryContact` plays 168 opening contacts. It records squad slots as bit masks,
with the lowest bit representing the first member.

### Vehicle references

Use the [national roster](ROSTER.md) for current variants, armament and dimensions.
Each vehicle generator cites its photographic and drawing references. The table below
records the original motion and performance references. Some are related vehicles
or earlier variants, such as the M1A1 data for the Abrams.

| Model key | Sources | Published figures and applicability |
| --- | --- | --- |
| `Tank` | [M1A1 Abrams](https://international.gdls.com/english/products/ABRAMS/M1A1.pdf#page=2) · [USMC](https://www.marines.mil/Portals/1/Publications/MCWP%203-12%20Marine%20Corps%20Tank%20Employment.pdf#page=120) · [AFV Database](https://www.afvdatabase.com/usa/m1abrams.html) · [Driving report](https://www.caranddriver.com/features/a15138577/m1a1-abrams-main-battle-tank-feature/) | 41.5 mph governed, 30 cross-country, 25 reverse. The 1,500 hp turbine has a high compressor note over the running gear. Secondary data puts turret travel at 40°/s. The rangefinder’s ±10 m figure describes distance measurement. |
| `RivalTank` | [T-72M1 Jaguar](https://bumar.gliwice.pl/en/strefa-militarna/o/czolg-t-72m1-jaguar) · [Armour Museum](https://www.saarmourmuseum.com/t-72-mi-main-battle-tank-poland) · [Stabilizer](https://thesovietarmourblog.blogspot.com/2015/05/t-72-soviet-progeny.html) · [Measured sound](https://publications.drdo.gov.in/ojs/index.php/dlsj/article/download/12911/6259#page=3) | 60 km/h on road and 40 in the field. The 574 kW V12 and gearbox have seven forward gears and one reverse. The stabilizer specifies at least 18°/s rapid traverse and 6°/s horizontal and 3.5°/s vertical fine aiming maxima. Idle measurements show strong 50–250 Hz energy. |
| `IFV` | [YPR-765 PRI](https://www.orbat85.nl/documents/Armamentaria%2043%20YPR-765.pdf) · [Turret](https://www.army-guide.com/eng/product1033.html) · [Australian Army](https://date.army.gov.au/equipment/ypr-765-ifv) | Five wheel stations and a front drive. 60 km/h, about 500 km road endurance, 6V-53T two-stroke diesel with a blower. The secondary source lists 60°/s on both axes. The 25 mm system’s listed effective range is 1,500–2,000 m. |
| `RivalIFV` | [Road speed](https://weaponsystems.net/system/329-BMP-2) · [Sights](https://www.globalsecurity.org/military/world/russia/bmp-2-design.htm) · [BVP-2](https://www.army.cz/assets/files/9368/Katalog_kolov__a_p_sov__techniky.pdf#page=188) · [Pass-by](https://freesound.org/people/JoniHeinonen/sounds/161881/) | 65 km/h on road, 10.6 in reverse. Centre radii of 7.063 m in planetary steering and 1.275 m with one track braked. The 2E36-1 semi-automatic limits are 30°/s horizontal and 35°/s vertical. Reverse speed, both radii and these limits: assumption, no open source found. Sight settings extend to 2 or 4 km by ammunition. The V6 and the tracks are distinct sound sources. |
| `AFV` | [Type 82 CCV](https://www.mod.go.jp/gsdf/neae/6d/equipment_detail_03.htm) · [JGSDF](https://sec.mod.go.jp/gsdf/neae/neafar/img3/20250807_soubihintenzi.pdf#page=1) · [Steering reference](https://www.army-guide.com/eng/product949.html) · [M2 family](https://cpeground.army.mil/Equipment/Equipment-Portfolio/PM-SL-Portfolio/M2-M2A1-50-Caliber-Machine-Gun/) | 100 km/h, 13.6 t and a 305 PS four-stroke V10 at 2,700 rpm. The secondary 8.4 m radius has no stated reference point. The model retains its front steering axle and a tandem rear bogie. |
| `RivalAFV` | [DURO IIIP](https://www.gdels.com/en/products/wheeled-vehicles/duro) · [GDELS shelter sheet](https://warwheels.net/images/Duro3ProtectedVehicleBrochureGDELS.pdf) | 100 km/h in high range, 55 in low, 600 km endurance. Wall-to-wall diameter 18 ± 0.5 m. Permanent 6×6 with a 180 kW Cummins six and five-speed automatic. The dish and powered pod are fictional. |
| `Mole` | [JCB HMEE-I](https://www.ihsystems.pl/wp-content/uploads/2020/12/HMEE.pdf#page=8) | 88.5 km/h, 14.1 t, 149 kW at 2,300 rpm, .17 m³ rear bucket, 5.25 m reach. More in [ROSTER.md](ROSTER.md#road-going-diggers). |
| `RivalMole` | UMG E195A on KamAZ-43118, sheet in [ROSTER.md](ROSTER.md#road-going-diggers) | 90 km/h, 19.6 t, 221 kW, .80 m³ bucket, 8.08 m reach. |
| `FreeMole` | JCB 3CX Plus, sheet in [ROSTER.md](ROSTER.md#road-going-diggers) | 41.8 km/h, 8.6 t, 81 kW, .17 m³ rear bucket, 5.37 m reach. |
| `ChinaMole` | [SANY SY155W](https://sanyglobal-img.sany.com.cn/product/picture_album/20220423/SY155W-155950.pdf#page=2) | 37 km/h, 13.5 t, 120 kW, .58 m³ bucket, 7.75 m reach. |
| `Hauler` | [M1085A1 Long Cargo](https://generalstaff.org/CDA/Veh/FMTV/FMTV_M1085.pdf) · [US Army dimensions](https://api.army.mil/e2/c/downloads/2025/08/28/938ee3d2/tb-55-46-1-2023.pdf) · [CTIS limits](https://trucks5ton.tpub.com/TM-9-2320-392-10-1/TM-9-2320-392-10-10358.htm) | 58 mph governed at gross weight. Payload 4,536 kg, 35° front steering, turning diameters 21.5 m curb and 23.3 m wall. The Cat C7 is rated at 330 hp at 2,400 rpm with a seven-speed automatic. |
| `RivalHauler` | [URAL-4320-50911-40](https://shop.uralaz.ru/upload/iblock/177/gbi0hzkra33fxegptx403q43t7harkm0.pdf#page=11) · [YaMZ engine](https://www.dizkom.ru/assets/files/techdocs/ymz236ne2.pdf#page=10) | 85 km/h on KAMA-1260 tyres, 75 on the alternative fit. Outer front tyre radius up to 13 m. Loaded stop from 60 km/h within 36.7 m. The 11.15 L turbo V6 idles at 650–700 rpm and drives a five-speed box. |
| `Ambulance` | [Unimog U 1300 L KrKw](https://www.bundeswehr.de/de/ausruestung-technik-bundeswehr/landsysteme-bundeswehr/lkw-2t-gl-unimog) · [Variant 4 manual](https://www.radtkenet.de/app/download/33354208/2320_057_12_LKW_2t_tmil_gl_Unimog_U1300L.pdf#page=236) | 80 km/h road, 19.3 km/h fastest reverse. The wheel-path diameter is 12.89 m. Portal axles, 8 forward gears, 4 reverse, 5.636 L diesel six at 700 rpm idle. Four lying or six seated patients. |
| `RivalAmbulance` | [AS-1 ambulance](https://www.kolesa.ru/article/avtomobili-iz-zony-riska-nezametnye-sanitarnye-mashiny-sovetskikh-vooruzhennykh-sil) · [GAZ-63 handbook](https://voentex.ru/storage/library-files/October2022/1948_%D0%90%D0%B2%D1%82%D0%BE%D0%BC%D0%BE%D0%B1%D0%B8%D0%BB%D1%8C_%D0%93%D0%90%D0%97-63_%D0%A0%D1%83%D0%BA%D0%BE%D0%B2%D0%BE%D0%B4%D1%81%D1%82%D0%B2%D0%BE%20%281%29_1667238033.pdf#page=11) · [Engine](https://voentex.ru/storage/library-files/October2022/1948_%D0%90%D0%B2%D1%82%D0%BE%D0%BC%D0%BE%D0%B1%D0%B8%D0%BB%D1%8C_%D0%93%D0%90%D0%97-63_%D0%A0%D1%83%D0%BA%D0%BE%D0%B2%D0%BE%D0%B4%D1%81%D1%82%D0%B2%D0%BE%20%281%29_1667238033.pdf#page=4) · [Brake test](https://gaz63.ru/myfiles/doki/katalog3.pdf#page=8) | Chassis proxy with a separate treatment box. 65 km/h loaded, 8.5 m outer wheel radius (assumption, no open source found), brake acceptance within 8 m from 30 km/h on dry level ground. The 3.48 L petrol six idles at 400–450 rpm. |
| `FreeWarden` | [Tatra 813 Kolos](https://www.muzeumtatra.cz/objekty-a-expozice/muzeum-nakladnich-automobilu-tatra/tatra-813) · [T930-3 operator](https://hasici.varnsdorf.cz/technika/cas-32-t813/) · [Sound report](https://www.stavebni-technika.cz/clanky/drtikolka-z-filmu-tatra-813-kolos-byl-armadni-klenot-vychodniho-bloku) | Approximately 80 km/h, 21 m minimum turning diameter. Two steering axles, wide singles and hub reductions. The air-cooled 17.64 L diesel V12 is rated at 184 kW. The powered weapon is a game addition. |
| `FreeHauler` | [KAMAZ-43118 AMC](https://kamaz.cz/en/catalogue/kamaz/kamaz-6x6-43118-flatbed) · [Cummins](https://www.cummins.com/en-eu/engines/products/isb67) · [Chassis limits](https://uzst.ru/poleznaya-informaciya/rukovodstvo-po-ekspluatacii-avtomobilej-kamaz/ekspluatacionnye-parametry) | 90 km/h limited, 21.6 t laden. The 6.7 L diesel six drives a nine-speed gearbox. The importer lists 83 dB(A) stationary at 1,725 rpm and 81.8 dB(A) pass-by. Family limits allow 35 s to 60 km/h and 36.7 m to stop from that speed. |
| `FreeFieldBus` | [Vicinity B30A test 1504](https://www.altoonabustest.psu.edu/bus-details.aspx?BN=1504) · [Cummins ISB](https://www.cummins.com/en-na/engines/products/isb67-2013?v=301) | The fitted bus reached 30 mph in a mean 15.41 s at seated load and stopped from 30 mph in 19.96 m dry at gross load. Stationary sound with accessories on rose from 65.7 to 77.8 dBA. The test did not establish maximum speed. The folding command mast is bespoke. |
| `Workshop` | [GAZ-33081 Sadko](https://gaz66avto.ru/data/documents/Rukovodstvo-po-ekspluatacii-GAZ-33081.pdf#page=12) · [Workshop body](https://www.ast-nn.ru/products/peredvizhnye-masterskie/peredvizhnaya-masterskaya-parm) · [Road test](https://www.gruzovikpress.ru/article/3984-polnoprivodniy-gruzovik-gaz-33081-sadko-iz-nijnego-novgoroda/) | 85–90 km/h laden and 11 m outer tyre radius. A separate 6,735 kg test truck reached 60 km/h in 25.8 s. The 4.75 L turbo four develops 413 N·m at 1,300–1,600 rpm. The game keeps an open bed. |
| `RivalWorkshop` | [GAZ-66 workshop](https://ilmatorjuntamuseo.fi/ilmatorjuntamuseo/kokoelman_helmet/gaz66/) · [GAZ-66-11 manual](https://ivms.mil.gov.ua/wp-content/uploads/2023/01/avtomobil-gaz-66-ta-jogo-modyfikacziyi.pdf#page=8) | The museum workshop is a 66-04. The related 66-11 chassis specifies at least 90 km/h, 9.5 m outside front wheel radius and a loaded 25 m stop from 50 km/h. Carbureted 4.25 L V8, 575–625 rpm idle. |
| `ScoutDrone` | [Mavic 3 Enterprise](https://enterprise.dji.com/mavic-3-enterprise/specs) · [Propeller chart](https://support.dji.com/help/content?customId=en-us03400006559&documentType=artical&lang=en&paperDocType=paper&re=US&spaceId=34) · [Acoustic proxy](https://www.mdpi.com/2076-3417/16/19/9527) | 15 m/s in normal mode, 30° normal pitch limit, 200°/s maximum yaw, 380.1 mm motor diagonal, 238.8 mm propellers. The rotor estimate of 86.5 rev/s comes from a two-blade 173 Hz pass frequency on the related 3M. |
| `Reaper` | [MQ-9A Block 5](https://www.ga-asi.com/images/products/aircraft_systems/pdf/2509_MQ-9A-BLK-5_E.pdf#page=2) · [USAF general MQ-9](https://www.25atkw.af.mil/Fact-Sheets/Article/4232320/mq-9-reaper-fact-sheet/) · [NASA drawing](https://ntrs.nasa.gov/api/citations/20110008311/downloads/20110008311.pdf#page=21) | The Block 5 sheet specifies 66 ft span, 36 ft length, 240 KTAS maximum and 26 h endurance with a TPE331-10 turboprop. The general USAF sheet gives approximately 200 kt cruise and 1,000 nmi range. The HUD orbit follows the sortie clock. |

## Regenerate artwork

Models have no fixed triangle, texture or detail-distance caps. Frame time, loading
and memory in a full battle decide what ships. See the
[rules for models, ground and light](../AGENTS.md#models-ground-and-light).

A full bake generates `Builds/Siltline.blend` locally with the intact models.
Use the Outliner to reveal construction stages, damage and distance variants.
Timeline markers name the infantry motions. The Python sources and exported
FBXs may be newer. A full bake replaces the Blender file, exported models
and textures. Preserve hand edits separately.

A vehicle is one row of `VEHICLES` in `Art/machines.py`: what it stands on, its moving parts,
seats, lights and sockets, and how a gun is raised on its card. Every other list comes from
the rows. The export stops when the master lacks a part of its row or holds one the row doesn't name.

Vehicle masters live in `Art/Vehicles/<model>.blend`. The FBX exporter reads
these masters and never writes them. Edit generated vehicles in their Python sources. Each collection is flat. Apply scale and bind
rotation, use metres, point the vehicle along Blender +Y and use local X for axles.
Keep the Paint UV layer, joint names and joint origins. Each hidden Hit cube supplies
the two corners of a part-local impact volume at export. A mark follows the turret,
cab, linkage or cargo that carried the plate. The simulation resolves hits and damage
independently of the artwork and camera.

A truck's `Freight` is two columns of cases on a pallet. The export adds `FreightRow`, the left
column in the middle of the bed (`aisle` in `Art/machines.py`), for a loaded truck with men on its benches.
Keep a column under 1 m wide, and never scale cases to fit.

Tracked machines store shoe pitch, rolling radius, suspension stroke and tooth count
on the collection. Edit a linked shoe in Edit Mode to change the run. Each side has
its own drive, idler, arms and rollers. Keep a complete `Running_LOD1` for distant views.
Pass a lighter moving shoe as `running_pad` to `Assembly.tracks` beside `running_wheel`.
All tracked masters use the same casting replacement and export path.

`Art/bake.py RivalTank` exports a vehicle and then breaks it, so its loss variants always
come from the same master. The resulting `.bytes` files contain changes to the live meshes and the new torn
surfaces. Preserve the original part names, including the shoe bones. Group
attached metal by its live joint and leave fallen parts on the ground. The
Vehicles check rebuilds every purchasable variant and checks both turret
landings, stopped paint and retained mounts at 0°, 60° and 150°.
In a match the view prepares them on order or first deployment. The selection
is cosmetic and leaves the simulation's obstacle unchanged.

On a wreck that burns, whatever the `_Mask` sheet paints over .95 rough and free of metal is rubber. Dried mud is as rough, but lies on metal. `Art/wrecks.py` shrinks it to a crust on the rim and stores how far the hull comes down. The player does both over the fire, with `_Unburnt`. `Melt.hlsl` shrinks the tyres in the colour, depth and shadow passes alike: depth is drawn first, so a pass with another shape leaves holes full of sky. `Burnt()` there gives every wreck its steel, rust, soot and ash.

Secondary guns use the same station names for the simulation and the visible rig.
A coaxial gun shares the main cradle. Each missile rail has its own cradle and
tip. A missile fired through an existing gun uses that gun's exit. Keep both
`SmokeL` and `SmokeR` on a vehicle with smoke banks.

The script that sculpts a vehicle stands in its row. The CTL-181A ambulance's six-wheel chassis shares the Mengshi's front armour and wheel fittings.
The patient box, stretcher and door positions are estimates from photographs.
The M997A3's four patient markers follow the upper and
lower litter racks, with a centre aisle and a hinged loading step.
The UAZ-396295 has a single side entrance on the right,
paired rear doors and a folding step below the loading sill.
The wide-body Hiace uses the 3.11 m wheelbase. Its side
door moves out before sliding aft. The rear hatch lifts over the stretcher.
The teal pulse identifies medical aid on every ambulance.

Run `Art/bake.py mortars --skip-portraits` to rebuild the foot mortars
from `Art/mortars.py`. Each army has a deployed `MortarTube` with an `Emitter`
at its muzzle. The first carrier takes `MortarBarrel` with the folded bipod.
The second takes `MortarPlate`. Both pieces bind to the chest and disappear
when the crew lays the mortar. The tube, barrel and plate use their own paint
cells on the shared `VehicleWorks` sheet. Rebuild all three together when a cell moves.

| Army | Scout drone | Air support |
| --- | --- | --- |
| U.S. | `ScoutDrone` · `Art/x2d.py` | `Reaper` · `Art/mq9.py` |
| Russia | `RivalScoutDrone` · `Art/mavic3e.py` | `RivalReaper` · `Art/orion.py` |
| Rebels | `FreeScoutDrone` · `Art/nazgul.py` | `FreeReaper` · `Art/shaheen.py` |
| China | `ChinaScoutDrone` · `Art/evo2.py` | `ChinaReaper` · `Art/gj2.py` |

Keep the scout's four rotor origins at the motor centres. The air support
models use a rear `Propeller` and the three reusable aircraft carry a separate
`Payload`. The FPV and one-way aircraft have fixed cameras. Each aircraft
has a `Gimbal` part even when the lens is fixed. `AirView` draws the shared
meshes at their original scale. The field badge and enemy mesh use the
same current observation and disappear together when sight is lost.

Rebuild the Abrams from its script with `Art/bake.py Tank --sculpt`, and any other vehicle likewise.
Add `--shape` to check the four orthographic views without exporting.
For changes to paint and wear alone, add `--repaint` with the matching
game master present. This checks the mesh, pivots and face order, reuses the
master's UVs and replaces only the colour and mask maps.
Use the full build for geometry, grain or bevel changes.
The full run writes an editable `TankHi.blend`, the game master `Tank.blend`
and three FinishTank maps. Both meshes use the same metre-scale paint graph.
The game mesh keeps the main plate bevels and bakes smaller edge relief, wear and
grime in its own UVs. The full source keeps cast details on each link. The game
master uses simpler linked shoes with the same pitch, treads and guide horns.
Solid stencil strokes sample a padded area of the same sheet and leave no shade
or relief on the paint, so nothing shows when a wreck sheds them. Keep base colour
in sRGB, the tangent normal in +Y and the occlusion, roughness and metallic channels
in linear RGB order. The model importer binds the running gear into one skinned
mesh per side. The view switches to the static run when one shoe spans less than
two pixels. After ten seconds out of close view it releases the two skinning buffers.
The pivots and impact markers remain available at both distances.

For wheeled cabs, pass the windscreen half-width, sill and top heights in metres
to `Assembly(screen=...)`. A fourth value sets the blade count for trucks with
three wipers. Use `glass` for windows and `optic` for coated lenses.
A separate `Glass` mesh lets the player see into a modelled cab. Name it after its joint (`Cab_Glass`)
when the cab turns. `Art/diggercab.py` cuts the hollow excavator cabs from their side profiles and fits the seat and controls. Place short runoff
marks at fittings in `drains` using field X, Y, Z and length in metres.
Place the cargo origin on the deck and the tailgate origin on its hinge. The
receiving lift uses the exported mesh bounds to place the skids and set its reach.

#### Joints of the road-going diggers

`Mole` (HMEE-I), `RivalMole` (E195A), `ChinaMole` (SY155W) and `FreeMole` (3CX) stand on `Wheel{side}{axle}`. All have
the same arm joints (`Cab`, `Boom`, `Stick`, `Bucket`, the three rams, `Teeth`). They differ in what turns:

| | SY155W | E195A | HMEE-I | 3CX |
|---|---|---|---|---|
| Origin | swing axis | middle of its length | middle of its length | middle of its length |
| `Cab` is | the house | the house on the truck | the post of the arm | the post of the arm |
| Arm in the file points | forwards | forwards, folded over the truck | backwards | backwards |
| On the road | as in the file | as in the file | as in the file | post .655 m to one side, arm turned 90° across the tail |
| Driver's glass | `Cab_Glass` | `Cab_Glass`, truck doors `CabDoorL/R` | `Glass`, fixed | `Glass`, fixed |
| Half length × half width of the wreck (m) | 3.42 × 1.27 | 4.31 × 1.29 | 5.07 × 1.26 | 2.88 × 1.24 |

- Backwards arms bend the other way about X. They swing up to 90° to each side of straight back.
- `Swivel_Detail` is the seat with its levers on the two JCBs. It faces the shovel on the road and turns 180° to dig.
- `SeatRoad` is the place behind the truck's wheel on the E195A. `SeatDriver` is in the cab that turns.
- `HitCab` and `HitEngine` turn with `Cab` only where there is a `Cab_Glass`. The E195A's engine box belongs to the truck
  and stays, and its `HitBed` is the house, which turns.
- The wreck sizes are `limit` in `Art/diggerwreck.py`. The rules need the same ones.
- A wreck brings `Cab`, `Boom`, `Stick`, `Bucket`, the six ram halves and `Swivel_Detail` as parts of their own
  (`joint` in `Art/diggerwreck.py`). `AttachWreck` finds the live joint of the same name and puts each part where it
  stood when the machine was hit. The arm may reach past the wreck size there, as it does while it digs.

The [vehicle data and drawings](https://www.afvdatabase.com/usa/m1abrams.html)
and [recognition views](https://id3486.securedata.net/fprado/armorsite/US-Field-Manuals/FM-17-15-Tank-Platoon.pdf#page=14)
guide the hull, suspension and gun. Compare the [Army upgrade trial](https://www.army.mil/article/222100/2_8_cav_tests_abrams_upgrades_demonstrates_increased_lethality),
[GDLS front quarter](https://esut.de/wp-content/uploads/2021/07/Abrams-M1A2-SEPv3_GDLS-46billionabramscontract.jpg),
[SEPv3 roof at Aberdeen](https://afvdatabase.com/usa/pics/m1abrams/m1a2sepv3blowoff.jpg),
[overhead](https://d1ldvf68ux039x.cloudfront.net/thumbs/photos/1612/3053089/1000w_q95.jpg)
and [rear](https://d1ldvf68ux039x.cloudfront.net/thumbs/photos/2301/7580748/1000w_q95.jpg).
The game combines the SEPv3 with the optional Trophy fit. Stowage, hull number
and surface wear represent one crew's vehicle.

Rebuild the fleet with `Art/bake.py machines rival_machines free_machines`. The
free_machines family includes district buildings. The bake validates each assembly
before replacing its FBX. After import, run the Art, Vehicles, Roster and LAN checks.

### Salt Market

The market uses original meshes and procedural surfaces except for the
[Merchant’s house trial](#scanned-house-exteriors). The earthen walls,
vaults and windcatchers draw on [UNESCO’s historic city of Yazd](https://whc.unesco.org/en/list/1544/).
[Oskar Lehner’s Yazd photographs](https://www.oskarlehnertravel.news/iran-yazd-and-shiraz-may-2022)
show the dome’s dark lattice and linked pale border.
[Marrakech street photographs](https://note.com/miu924/n/ncb7386115a8c) informed
the sagging shades, overhead wires and stock under the awnings.
The [East Jerusalem rooftop photographs](https://thesociologicalreview.org/magazine/june-2020/activism/dispossessed-and-dispensable-a-visual-reflection-on-covid-19-and-the-social-determinants-of-health-in-occupied-east-jerusalem/)
show the cistern ribs, fill caps and pipe runs used on the laundry court.
The [Unity material chart](https://docs.unity3d.com/ru/2020.2/Manual/BestPracticeMakingBelievableVisuals5.html)
provides a reference for diffuse colour and metal response. No pixels from
these references are used in the market textures.

`Art/district.py` bakes the shared Bazaar colour, tangent normal and linear
occlusion, roughness and metal channels. The village sheet could not give
glazed tiles and lime bedding separate finishes. The market keeps the same
glass slot and names for removable sashes. Rebuild the family together with
`Art/bake.py GrandBazaar SaltArcade Caravanserai MerchantHouse SaltExchange DryingHall CustomsHouse SaltDrapers Landmark --skip-portraits`.
The arcade's domes, stepped laundry court and single-dome skylit shop share
the same three surveyed roof wells. As buildings load, each uses the design
with the most space to its nearest copy. Check that `Masonry.json`,
`Architecture.json`, the prop layout and terrain heights stay unchanged
after cosmetic edits.

Both armies fight over the same market. Its southern half is the northern half
turned round the crossing, so change only the northern half: `half` in
`Art/red_salt.py` places the buildings, walls and stalls, and `TownBlocks.cs`
turns the outlines of the two northern blocks for the southern ones. The `Red Salt`
check compares the open ground within 40 metres of the crossing from both sides.

`Art/red_salt.py` bakes the crossing and approaches over 120 metres. Red carries the weathered
surface value, green the relief, blue the road sand and alpha the area of
exposed limestone. Sand fills the joints and depressed flags first. The same
relief feeds wet hollows and normals. The ground shader
filters by metres per pixel against the rut width and survey spacing.

Village keeps its six-by-five sheet at the source aspect. Rounding both
axes up to powers of two stretched the colour, normals and finish masks and
more than doubled their pixel count. Bazaar uses eight columns and four rows.
The draper uses the same floor plan on
both maps. Red Salt has a drying court and windcatcher, while Foundry keeps
its mansard. The arcades and merchant houses select one roof per lot. Each
variant shares its damaged roof and the original shot and walking surfaces.

Doors and glazing stay on the shell. Closed rooms follow the projected
height of a sash and opened rooms retain their cutaway. Terrain blends
into the baked canopy at the actual light range, with a separate
fade for trees between the camera and its subject.

High starts at 4096 pixels over 220 m. Ultra offers
8192 over 320 m on devices that support that texture size. [Unity's shadow resolution guide](https://docs.unity3d.com/6000.0/Documentation/Manual/urp/shadow-resolution-urp.html)
explains why extending the range alone would spread the same pixels over
more ground. Check both the 18 m and 42 m market views, a continuous zoom
past 76 m and its reversal, then measure load, memory and large battle frame
times with the same settings on each revision.

### Scanned house exteriors

Only the Kiln house in Foundry E4 (`Mill`, 797 447) and the Merchant’s house in Red Salt E3
(`MerchantHouse`, 647 526) opt in. [FieldView.DressWalls](../Assets/Scripts/View/FieldView.cs)
marks the standing shells and roofs with renderer bit 28, above the burn fields and below
the lamp bit. One active district supplies one footprint and roof style. A missing array
logs an error and leaves the renderer on its original material.

[Art/walls.py](../Art/walls.py) reads the [CC0 scans](../Assets/StreamingAssets/Texture%20credits.txt)
like `Art/ground.py`. For each ID below, take the `1k.jpg.url` entries under `Diffuse`, `nor_gl`
and `arm` from `https://api.polyhaven.com/files/<id>`. Save them in a fresh ignored folder
as `<id>_<channel>.jpg`. Run `.art-env/bin/python Art/walls.py Logs/polyhaven` after any change
to the scans, paint or surveyed openings. Only the four PNG strips and their import settings
ship. Unity splits each row into array layers on import. Check with
`python3 Tools/siltline.py check Art` on the verification machine. No model rebake is needed.

| Layer | Poly Haven ID | Square side | Swatch in Glazing | Raw Y | Paint Y |
|---|---|---:|---|---:|---:|
| 0 | red_brick_03 | 1 m | Village 3 | .110 | .106 |
| 1 | plastered_wall | 2 m | Bazaar 7 and 24 | .397 | .472 |
| 2 | concrete_wall_006 | 2 m | Village 10 and Bazaar 8 | .087 | .190 |
| 3 | clay_roof_tiles_02 | 2.5 m | Village 19, main tiled pitch | .130 | .131 |
| 4 | corrugated_iron_03 | 2 m | Village 19, dormer caps | .176 | .149 |
| 5 | old_planks_02 | 2 m | Bazaar 26 | .096 | .091 |
| 6 | peeling_painted_wall | 1.8 m | Bazaar 7 and 24, exposed render | .180 | .472 |
| 7 | green_metal_rust | 1 m | Sand paint on vehicles | .066 | .500 |

The Abrams, Bradley, MaxxPro, M1064, Humvee ambulance and the three armed Rebel pickups use the [one-metre steel scan](https://polyhaven.com/a/green_metal_rust)
on the hull and mounts. The Abrams' 2,048² body map covers 56.962 texels/m, measured as
2,048 × √(total UV area / total mesh area in m²) after UV scale equalisation.
The scan repeats 2,048 / 56.962 times across the same UVs, so moving parts carry
their grain. Subtract the local mean luminance (Gaussian σ of half a base texel)
and divide by the sum of the two luminances. Store the result centred on half
brightness and multiply by two on read. The filtered colour averages .499996 before
compression. Subtract the scan’s mean roughness of .504 before adding it to the paint.
The grain fades between four and two screen pixels per base texel.

The body map says how much dirt lies on the sand paint and where steel shows. The same scan, read
once more at 1/.23 of its frequency and turned, decides where the edge of the dirt runs, lays dry dust low on the
sides and in the corners of ledges, and wears latches and steps to steel inside a rim of primer
(`PlateScan` in `Glazing.shader`). That part fades between 1.1 and .5 screen pixels per base texel, so it still shows from 22 m.
How dark dirt is and how far it wears are set by eye.

Each vehicle has two measured figures in its row of `VehicleModel` (`Paint`): texels per metre as above, and the luminance of clean
paint, the upper quartile (weighted by area) of its sand-coloured parts in linear light. On the Abrams that quartile is .239. Dust is as bright as clean paint, so it
changes the colour of a roof without darkening it in blotches.

| Vehicle | Texels/m | Clean paint |
|---|---:|---:|
| Abrams | 56.96 | .240 |
| Bradley | 74.68 | .242 |
| MaxxPro | 68.22 | .334 |
| M1064 | 78.09 | .238 |
| Humvee ambulance | 76.28 | .299 |
| Rebel gun pickup | 86.23 | .212 |
| Rebel SPG-9 pickup | 83.85 | .221 |
| Rebel rocket pickup | 83.68 | .209 |

The M1085 truck (its canvas straps came out rusty) and HIMARS (hardly any difference) keep their sheets as painted. The
green and camouflaged armour below has its wear baked instead: there mud shows as a change of hue, and the scan softened the
Chinese pixel pattern. A wreck keeps the finish until it burns off.
`plate=old` in a film shows the paint without it.

The T-90M, BMP-3, Typhoon-K, T-62, MT-LB, ZTZ-99A, ZBL-08 and CSK181 pass `broken` to `build` in `Art/armour.py`. The mud line
then breaks into flakes, clods thrown up by the tracks thin out up to 2 m, and exposed corners lose their paint down to
primer and steel. These eight have a 4,096² colour sheet, about 8 mm to the texel, over 2,048² relief and finish;
`PreparePaint` allows exactly that step. By calculation it adds 16 MiB of texture memory per vehicle type in an 8-bit block
format with mip levels. How much mud there is and where it breaks are set by eye. Bake two at a time with `TMPDIR` on a disk
with room: a full one leaves the sheet black, which now stops the script.

For each house RGB channel in linear light, multiply the diffuse map by mean paint divided by
mean scan. Use the middle 86.4% of the swatch along each axis, excluding the UV padding.
Use cream for plaster, Village concrete for both decks and Village clay (33) for the
barrel tiles. Measured linear Rec.709 Y before lot tint, weather and lighting is .1063
for the baked brick and .4710 for the plaster. Compare with
[red brick .15 in CIE 150, table E.1](https://www.iteh.us/catalog/standards/sist/2416e375-77be-4015-8678-1129eed4069b/sist-ts-cen-ts-18182-2026)
and [rough white plaster .50 in table 2.4](https://gcris.iyte.edu.tr/bitstream/11147/6582/1/T001683.pdf#page=32).
These are approximate reflectances. Keep the darker industrial stock and warm cream
near the neighbouring paint until the combined daylight views have been compared.

[WallScan](../Assets/Resources/Field/Glazing.shader) projects house-space metres onto
the horizontal tangent and the uphill tangent. The four outer faces unwrap around the
footprint from the front corner. The brick scan has 14 courses per metre (71.4 mm).
Remap the recessed beds to the [nominal 10 mm joint](https://www.brick.org.uk/uploads/downloads/25.-Aesthetic-Brickwork.f1700252558.pdf#page=5).
Average the normal’s green channel across each row and measure the distance between
the opposing slopes at each bed. The mean falls from 14.4 mm to 10.3 mm after baking.
Shift two bricks at a bed every metre with derivatives taken before the shift. The
lot supplies the phase and existing dye. Indoor faces, curved plaster, frames, doors,
cloth, lamps and glazing keep their own UVs. The same projection fits the broken shell.
**Before a third house**, World must carry the scanned finish through collapse.
`Breakage.cs` assigns plain `Scenery` to the falling pieces, so the
two trial houses switch back to the old paint in flight. Preserve the opt-in bit
through the burn updates and add house-space rest position and face normal to
`Corner`. Pass those unchanged through `Shift`, rotate the projection tangent
with the piece and keep the original lot phase and weather coordinates.
The same rest coordinates would prevent slip during `Bend`. Settled heaps can project
in piece space. Rooms need their own inward-facing finish and no exterior weather.

The bands already exist in the diffuse sheets. Y in the top tenth, middle fifth and
bottom tenth is .075 / .115 / .060 on brick and .402 / .527 / .260 on cream.
`village_sheet` subtracts up to 26 and 44 colour levels on brick and applies exponential
runoff on cream. Filter the dry middle third separately before building a single
perimeter sheet per house. The first metre uses the old foot-to-dry ratio, and the
16 surveyed openings per house place runoff below sill ends and soot above heads.
The Kiln house adds lime runs, repairs aligned with the bond and soot below the rear
stack. The Merchant’s house blends the two plaster scans using one extra mask at the
foot, corners, sill ends and parapet. The red paint is remapped to lime using the
red channel for cracks and the difference between red and green for exposed render.
Rotate the second scan by atan(3/4) and undo that rotation on the tangent normal.
The mask locates damage. The 1.8 m scan supplies the sharp edges. Corners affect
flaking alone. Stain strength, mottling and sun bleaching are art choices.
Frames remain separate dark solids. Contact shading now measures the visible sky
at strength 1 before opaque lighting. It leaves direct sun, lamps and haze alone.

At full resolution on desktop, eight 1024² BC1 sRGB colours take 5.33 MiB with mips,
eight 512² linear BC7 normals and eight 512² BC5 occlusion/roughness pairs take 2.67 MiB each,
and three 1024 × 256 BC4 wear layers take 0.50 MiB together. The maps share these
arrays. Trilinear filtering with 8× anisotropy keeps XYZ mean length for URP’s
`TextureNormalFiltering`, then `GeometricNormalFiltering` accounts for screen-space
normal changes. Brick adds one texture sample and plaster adds five. No extra passes or keywords.
Add `weigh` to a view to check layer counts and texture payload. Measure loading,
full-battle frame time at 22, 55 and 120 m, and packaged size on the combined build.

### Infantry art

Every soldier is sculpted by script. Nothing in his gear is drawn by hand in Blender, so change the
code and bake again. The equipment follows the [roster](ROSTER.md).

* `Art/soldier.py` is the method: cloth draped over a body by Blender's cloth solver, heads, hands,
  boots and hard gear sculpted as distance fields, then thinned, unwrapped and baked.
* `Art/kit.py` is what each army wears and `Art/uniform.py` its dyes and camouflage. The weapons are at
  their real length: rifles and squad guns in `Art/arms.py`, the gun teams' machine guns in
  `Art/gunteams.py`, marksman rifles in `Art/marksmen.py`, launchers in `Art/launchers.py`.
  `Art/controllers.py` has the drone operators' controllers, `Art/crews.py` the vehicle crews.
* `Art/people.py` hangs the pieces on the skeleton for each role. `Art/wardrobe.py` holds the choices
  that make men differ: twelve heads, six uniforms, six packs, four loads and six extras in every file.
* `Art/rig.py` keeps the skeleton and the clips. The American file of each role carries that role's clips.
  The other armies' files hold only the uniform, on the same bones in the same order and rest pose.

[Soldiers](../Art/Soldiers.blend) is the store of finished pieces, each with its `_LOD1` for 48 m and
beyond. The sheet bake writes it, so edits made there are lost. A piece takes as much of the sheet as its
surface times its density squared, and every other piece gets coarser for it. Keep large plain things, a
launch tube or a bag, below one. Thinning folds loose strips of cloth, so a piece like the marksman's hood
brings both its game meshes, laid by hand: see `laid` in `Piece`.

Each army has one body per role: `Line` (riflemen, engineers, scouts and mortar crews), `Guard`, `Medic`,
`AntiArmor`, `AirDefense`, `Drone` and `Sniper`, with `Rival`, `China` or `Free` in front for the other three armies.
`GuardHeavy` is a second gunner with the gun team's machine gun and its ammunition pouches. The game gives
that figure to every man whose issued weapon is the `MachineGun` of his army's `InfantryKit`, and `Guard` to
the others. The Rebels' `Guard` has their gun team's RPD, so the RPK of their rifle squad is on a third one,
`FreeGuardLight`, with four long magazines instead of drums. `DistantPerson` stands in from 90 m, and `MedicBag` is the open bag beside a casualty. All of them
share the three 2048-pixel `FinishInfantry` sheets of their army.

The Rebels have no uniform, so their clothes come in three dyes (`DYES` in `Art/kit.py`). `FinishInfantry_FreeB` and
`FinishInfantry_FreeC` are a colour sheet each over the same relief and finish, with a material of the same name.
`Individual` deals dye, jacket and trousers by a man's number: no two of six men in a row share a jacket or trousers,
and neighbours differ in headgear as well. Give another army more dyes there, and the game finds its sheets by name.
No Rebel wears a steel helmet bare, because at the size of a portrait that is a regular soldier's head: faces 1
and 9 have mended mattress cloth tied over it, faces 5 and 9 a checked shawl wound round it.

The marksman's hood lies over his helmet and shoulders and moves with head, neck, chest and shoulders. It
is fitted to the helmets, so check it when one of them changes shape. Only `Line` has the long aerial, on
packs 2 and 5. The game gives those two to the man with the squad's radio (`Profile.RadioSlot`). The
marksman's small bag with a rolled mat wider than his back tells him from a rifleman when he lies down, so
he always carries it, as the medic does his.

`AirDefense` has the shoulder-fired missile: Stinger, Igla-S, QW-2 or FN-6. `CapsOff` hides the covers on
the ends of its tube and `MagazineOut` leaves only the grip in his hands. `AirDefenseMagazine` holds the
tube and its `Caps` as loose meshes: the spare on the second man's back at `Chest/SpareTube`, the empty one on the
ground. The points for his eye, cheek, shoulder and hands are described in `Art/missiles.py`.

One rifleman in every rifle squad carries an AT4, RPG-26, PF-89 or RPG-7. He keeps the `Line` body and
the launcher is a file of its own, `AntiArmorLight`, on his back until he fires. Its meshes
and points are described in `Art/rockets.py`. Every bake lays it against each cut of the army's own pack
(`Chest/Slung0` to `5`, `SlungBare` without a pack) and cuts the sling to match (`Strap0`...), so a new pack
needs a new bake of that army's `Line`. His own rifle hangs across his front
at `Chest/Rifle` while he works the launcher. The two halves of its sling (`Chest/SlingRear` and
`SlingFront`) pivot at the nape and follow the rifle to and from his hands. In the game `LightTube.cs` puts it on whoever `Person.IssuedTube` names, takes it to the place the
hands give it with `Hold`, and lets the empty fall when they let go. The RPG-7 goes back on his back.

What a man takes off his weapon is a file of its own: `LineMagazine`, `GuardMagazine`, `GuardHeavyMagazine`, `FreeGuardLightMagazine`,
`MedicMagazine`, `SniperMagazine` and `AntiArmorMagazine`. It holds the magazine, belt pouch or launcher
round under `Prop/MagazineSeat`, the left hand's hold at `HandL/MagazineGrip` and the place a full one comes
from at `Chest/MagazinePouch`, behind the left shoulder for a launcher. The body's `MagazineOut` shape hides
the one drawn in the weapon. `BipodOut` unfolds the legs of a machine gun, the Kornet and the PF-98. Their
feet stand at `Prop/BipodRest`. A belt enters its gun at `Prop/BeltTray`: from the right in the PKM and PKP,
from the left in all others. The eye belongs 7 to 8 cm behind `Prop/EyeCup`. That is the rear rim of an
eyepiece, and for open sights a spot on the line of sight (each weapon's row of `WEAPONS`). `Prop/LoadPull` stands on
the magazine or round, and its +Y points the way that leaves the weapon. A Kalashnikov, SVD, M76 or QBZ-191
magazine hooks in at the front, so its foot first swings 25° towards the muzzle about `Prop/MagazineHinge`.
Weapons without that mark let go in a straight line.

Spade and mallet are bones of every soldier. The other tools are rigid files of `Art/tools.py` for all four
armies: `Wrench`, `Stake`, the taller `Picket`, `Bag` and `Strand`, a length of the barbed wire for two hands. The game hangs one under his Chest while he works, as
it does the mortar loads, so a new tool needs no soldier's bake. The origin sits in the fist that holds it,
or in the middle of the bag, and +Y runs up the handle. That of `Strand` lies midway between the fists,
which close .23 to each side of it, and +X points to the left one. The wrench's jaw is .30 above the fist and turns
about Z. Export them with `Art/bake.py tools --skip-portraits`.

Vehicle crews are a figure of their own, `Crew`, `RivalCrew`, `ChinaCrew` and `FreeCrew`, from
`Art/crews.py` and [Crews](../Art/Crews.blend), with one 1024-pixel `FinishCrew` set per army. They wear a
helmet or tank cap, plain dark clothes and a mask, carry nothing on the back, and have the riflemen's bones
without clips. `CrewView.cs` seats them.

Special teams are a figure of their own too: `Specialist`, `RivalSpecialist`, `ChinaSpecialist` and
`FreeSpecialist`, from `Art/specials.py`. Each army has its own store of pieces, such as
[Teams_us](../Art/Teams_us.blend), and one 2048-pixel `FinishTeam` set. `Raid` holds what all teams share, and a
class per team what it wears. The sculptors for Russia, China and the Rebels are in `Art/specials_russia.py`,
`Art/specials_china.py` and `Art/specials_rebels.py`. Everything that tells them apart goes by the face
they are dealt: rolled sleeves, headset, glasses and make of goggles.

`Load1` folds the charge away on everybody except the man who carries it. `GogglesDown` turns the night goggles
from the helmet to the eyes. A man with another make has a shape with the number of his face, such as `GogglesDown6`,
that takes the place of the common one, and a leader's own set goes by `Lead` and `GogglesDownLead`. The Russian
marksman's VSS and the Rebels' thermal rifle make a second file, `RivalSpecialistHeavy` and `FreeSpecialistHeavy`. Bake with
`Art/bake.py Specialist --sculpt --skip-portraits`.

`CrewPost` is a man at an open gun, listed per vehicle in `FleetView.cs`. He stands in the hatch or on the bed of
a pickup, or sits, and turns with the gun's ring. The list names a `Bar` for each of his hands: its middle, its
direction and its radius, measured from the ring, the cradle or the gun itself. His fists close around these
bars and nothing else, so a new gun needs two real grips and their numbers there. How his arms get to them is
worked out from what strains a wrist and an elbow least. The ring joint belongs in the middle of the hatch, with
the grips .15 to .25 m in front of the man, and Vehicle Checks measures whether each hand can reach its grip.

`Rise` says how far he is up, from 0, where nobody outside can hit him, to 1, at his gun. It is the rule's own
clock, `Motion.CrewRise`, so a man can be hit exactly while he shows. The first .3 of it opens the lid. He goes
down under fire and while he loads the cannon, and comes up to shoot. In a seat he bows behind the ammunition
instead. On a pickup he kneels, and `Tray` holds the floor plan of its bed: the stand, the walls, the load and
the spare wheel that he has to keep clear of. Change it together with `Art/hzj79.py` and `Art/spg9.py`.

A squad on the pickup with the DShK sits on the side walls with its legs over the outside, so the gunner can go
round behind it. `Berth` is one of these places and `SeatRiders` gives every man aboard a second figure with his
own clothes and weapon, which `Performer.Ride` poses. They bow under fire and when the barrel comes over them.
When the truck brakes or turns harder than a man's seat can hold him, he takes his weapon in the right hand and the
rail in the left. The push is read from the truck's own pitch and roll, `Push` in `FleetView.cs`. A man who is hit falls
onto the bench behind the wall, with his knees over the rail, and stays there until the squad gets out. The gunner keeps
off that part of the bench.
`OpenSeat.Places` in `VehicleCrew.cs` lists every place in the open once, for the shot and for the picture. Its
heights are measured on the posed men, so measure again after changing a pose, a helmet or the bed.

`CabCrew` lists the men behind clear glass. They never move, so all cabs of one model and army share a still
mesh of them. A new cab with a `_Glass` part needs a row there.

A weapon is one row of `WEAPONS` in the file that sculpts it: how its magazine or belt comes out, where the eye
looks in, its sight, the middle of its muzzle's face and its legs. The bake writes these points into the file of
its magazine and the game reads them there. The Infantry check compares the muzzle with the posed model.

Bake on a build machine with at least 16 processors. `THREADS` sets how many Blender may use:

```sh
THREADS=16 .art-env/bin/python Art/bake.py RivalLine --sculpt
THREADS=16 .art-env/bin/python Art/bake.py rival_people
```

The first command sculpts whatever changed in that army's soldiers, writes their shared sheets and pieces and
exports the rifleman. The second exports all of them with their portraits and faces. The families are `people`,
`rival_people`, `china_people` and `free_people`. Bake one army at a time: they share `Soldiers.blend`, and a
sheet needs about 17 GB of memory while it is painted. For the vehicle crews use
`RivalCrew --sculpt --skip-portraits`. Check Art, Infantry and Livery after import.

A soldier's card must tell his job at 54 pixels, and most panels show only his bust. For the picture the
rifleman poses a second time as the mortar man with his army's barrel on his back, and the operator's drone
hovers by his head. The gunner lies behind his gun with its ammunition in view, and the marksman holds his
rifle upright (`POSES` in `Art/bake.py`). The gunner's card stands for the whole gun team, so it shows the
first man's weapon. `bust_frame` moves the camera so all of it stays in. A new role needs a sign of that
kind, not a mark on the uniform.

### Rebuilding the artwork

The Poly Haven ground and [house textures](#scanned-house-exteriors) are CC0. See the
[texture credits](../Assets/StreamingAssets/Texture%20credits.txt).

```sh
uv venv --python 3.11 .art-env
uv pip install --python .art-env/bin/python bpy==4.5.17 numpy==1.26.4 pillow==13.0.0 fonttools brotli scipy==1.16.3 manifold3d==4.0.0
npm install --prefix .art-tools --ignore-scripts --no-audit --no-fund @fontsource/barlow-semi-condensed@5.3.1 @fontsource/ibm-plex-sans@5.3.1 @fontsource/ibm-plex-mono@5.3.2
.art-env/bin/python Art/bake.py all
.art-env/bin/python Art/red_salt.py
.art-env/bin/python Art/icons.py
.art-env/bin/python Art/hud.py
.art-env/bin/python Art/sounds.py
```

On a farm with the art environment above, run `.art-env/bin/python Art/check_models.py`
before handing in model changes. It runs the full bake without portraits in a temporary
directory with no previous models. It compares each FBX mesh and shape against the
checkout for vertex and face counts, bounds and vertex positions at house survey
precision. In wrecks only displaced coordinates can differ by one grid step (1/4096 m).
Source keys, deleted points, paint, joints and extra faces must match exactly.
Review differences before replacing any exports. A house and its detached pieces
can be rebuilt together with `Art/bake.py Farm FarmFalls --skip-portraits`.

On 26 December 2026 the farm comparison passed for all 344 FBX files and all
90 wreck packs at `39ca19109e`. The clean Blender 4.5.17 bake supplied the FBXs.
After the material and precision fixes we regenerated all wrecks on both stacks.
With NumPy 1.26.4 on Blender 4.5.17, 69 packs matched byte for byte and 21
differed by one grid step. With NumPy 2.5.5 on Blender 5.3.1 the split was
83 and 7. Both produced identical Black Hawk and ZTZ-99A replacement packs.

The district surveys load directly. Run `.art-env/bin/python Art/hud.py --signs`
after editing `Art/Signals.svg`. This step uses resvg-py for the order symbols.
After exporting the model silhouettes, run `.art-env/bin/python Art/hud.py --units`.
The packer reads `Art/UnitSigns/index.csv` for the weapons, the supply diagrams and the aircraft portraits,
and preserves the square's optical centre. The one sign each kind of unit wears on its card, in the army, over the
field and on the map comes from `Art/UnitKinds.svg`, named by `Sign` in `Company.cs`. The editor check `Signs`
fails when a unit of any army has none, or when two jobs share one.
Both go into the single-channel `UnitSigns.png` sheet.
Keep the sheet and `Widths.json` together when committing a change.

Run `.art-env/bin/python Art/hud.py --verify` to check the full sheet, widths
and licenses without writing. Add any combination of `--signs`, `--units`, `--marks`,
`--icons`, `--portraits Command Depot` (omit names for all), `--squads`, `--muster` and
`--fonts` to check just those regions. Drop `--verify` to repack them.
The Holdfast crest, application icon, both weights of IBM Plex Sans and Barlow Semi Condensed share the
`--fonts` step. Only lettering needs the fonts (`--font-root` can point to another
`@fontsource` directory). Run `Art/icons.py` before `Art/hud.py --icons`
when changing the site symbols.

Use `Art/bake.py people machines` for the U.S. army and China's vehicles,
`Art/bake.py rival_people rival_machines` for Russia,
`Art/bake.py free_people free_machines` for the Rebels and
`Art/bake.py china_people` for China's soldiers.
Rebuild all four after changing shared joints.
Targeted bakes leave `Builds/Siltline.blend` unchanged. All four armies
share the BC7 `Print.png` atlas. New infantry faces update `Art/Muster.png`, twelve
for each army in U.S., Russian, Rebel and Chinese order, and their cells on the shared sheet.
`--skip-portraits` leaves the portraits, faces and sheet untouched.

An artillery vehicle is posed for its card after its FBX went out: launchers and guns raised, hatches open.
The FBX keeps its flat bind pose.

Run `.art-env/bin/python Art/bake.py squads` after changing infantry equipment,
poses, scout aircraft or helicopters. It uses each army’s own field models.
Each row of `Art/Squads.png` (U.S., Russian, Rebel and Chinese) has eleven
teams followed by a gunship and a transport helicopter. Keep the boots eight
pixels above the bottom of each transparent 400 × 240 cell and leave at least
four clear pixels on every edge. A broad front light brings out faces under
helmets on the translucent Recruit panel. The HUD packer lays out the cards
in `Teams.png` in `SQUAD_ROLES` order. Individual portraits stay separate.

Run `Art/hud.py --portraits --muster` for U.S., Russian and Chinese edits or
`Art/hud.py --free-towns --portraits` and `Art/hud.py --muster` for Rebel edits.
List new equipment portraits under `NATIONAL_PORTRAITS` in `Art/hud.py`. The packer checks
that the trimmed rows are transparent. Recruitment uses the buying army's picture.
Selection and supply use the equipment's original picture after capture.
A full `Art/hud.py` run also packs the lettering and crest masks in the single-channel R8 `Glyphs.png`
and writes the card and face locations alongside the glyph widths in `Widths.json`.
Run it after changes to the layout. `--sheet-only` leaves metrics, licenses and the app icon alone.
After updating the sheet, use **Holdfast → Refresh field materials** in Unity.

The four former aid vehicles and shunter remain in the art library.
Rebuild them with `Art/bake.py free_aid --skip-portraits`.

`Art/sounds.py` rebuilds the field bank under `Assets/Resources/Field/Sounds`
with NumPy and SciPy. The source tapes in `Art` are `Outdoor takes.wav`,
`Field responses.wav`, `Range.wav` and `Street.wav`. The two TSV indexes give
the frame counts in tape order. Street times are relative to the named
passage, with the original vehicle video offset in `passage_start_s`.
Keep the recording credits in `Assets/StreamingAssets/Sound credits.txt`
with the game and any exported sounds.

Use the original sample rate on import. Keep load type Decompress On Load
so BattleBus can read the samples. Turn off Preload Audio Data for numbered
takes except Radio. The mixer packs those clips one at a time. Continuous
loops and the radio stay ready to play.

`Art/voices.py` makes the radio voices from the script, the words and the cast
beside it, and keeps the takes that can be understood over the game's own radio.
[The radio page](RADIO.md) says how to record a line or give a role another
voice. The game plays the recordings offline.

Run `.art-env/bin/python Art/audition.py` to check the bank and make two
listening reels in `Builds`. In `Reports.wav`, each six-second pair starts
close and switches to the distant take after three seconds.
`GroundSoundscape.wav` is a stereo arrangement with passes and surfaces at
0:00, tracks at 0:05, tank at 0:07.5, launcher at 0:13.8 and mortars at 0:18.9.

To export the full audio pack, run `python3 Tools/siltline.py check Foley`, then
`.art-env/bin/python Art/audition.py --pack Library/AlderBuild/Logs/siltline`.
It writes `Builds/Siltline-Audio.zip` with the effects, the plain voice
recordings, their captions, the credits and two listening reels.

Listening references: [DICE on perspective and the mix](https://www.asoundeffect.com/battlefield-6-game-audio/),
[impact material families](https://www.gamemasteraudio.com/product/bullet-impact-sounds/)
and [mortar approaches and debris](https://sounddogs.com/search?category=Guns&subcategory=Explosions+Artillery+Mortar&RecordingTypeID=1).
No recordings from these sources are included.
