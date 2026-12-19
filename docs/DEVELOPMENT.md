# Holdfast development

[Play Holdfast](../README.md) · [Player manual](../MANUAL.md) · [Project direction](../VISION.md)

Run commands from the repository root. Keep Unity checks, player builds and captures
with the verification team. Publishing requires separate approval.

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
See [timings and benchmarks](../Tools/BENCHMARKS.md).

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
`-check-depot` a busy base with trucks and a trench under construction (`Depot.wav`).
`-check-radio` records an order and a casualty exchange in `RadioExchange.wav`
and saves the radio captions at desktop and compact sizes. Use `-combat-volume`,
`-effects-volume` and `-voice-volume` to adjust the mix for a run. Each accepts
a value from 0 to 1.

See [PlayerCheck.cs](../Assets/Scripts/PlayerCheck.cs) for the other scenarios.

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

The runner builds the signed universal app, checks all three factions and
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
handling, sound profiles, delivery geometry and the two drone profiles. `VehicleLibrary.Field`
covers 18 playable vehicles, including the Union `Mole`, Frontier `RivalMole`
and Free Towns `FreeMole` excavators. Use `For(profile, faction)` for a field unit, `Deliveries` for the
four load choices, each load's `Traction` for the vehicle that moves it, and
`Reference(model)` for any model key below. Reference
speeds are in km/h. The game uses metres, seconds, degrees and 20 simulation ticks per
second. A missing reference value means the source did not resolve it for that variant.

Union and Frontier keep matched performance within each role. The Union tank, IFV and
carrier supply the shared traverse rates. The relay station uses a game setting.
Chassis turn rate, maximum
road speed and turret slew describe different motions. Steering uses the game model’s
wheelbase and half-track to calculate the radius at the centre of the fixed axles.
A radius over mirrors, tyres or bumpers uses a different point on the vehicle.
`TruckAcceleration(load)` and `TruckBrake(load)` take a payload fraction from 0
to 1. The same load curves apply to roster trucks and automatic supply runs.

The battlefield compresses travel and engagement distances. Gun accuracy is a balance
coefficient that varies with motion, range, target, pressure and crew experience.
Rangefinder precision and stabilization error cannot establish a hit probability.
Unarmed vehicles have no gun settings. Engine loops are synthesized. Pitch and load
follow the machine, track noise follows the belts, and the turret motor follows movement
relative to the hull. Each army uses its own supply truck for deliveries. The sound
follows the cab and the wheel noise stops during unloading. Published sound levels below use
different measurement conditions.

### Range and accuracy calibration

Red Salt is 1,280 by 1,024 m. The game divides infantry reference distances by
four and vehicle distances by ten. The second scale keeps the longest guns from
covering both starting yards. These are design choices for the district. Local
distances such as door clearances and grenade throws still use literal metres.

| Direct weapon | Published analogue and distance | Game limit |
| --- | --- | ---: |
| Rifle | [M4A1](https://cpeground.army.mil/Equipment/Equipment-Portfolio/PM-SL-Portfolio/M4A1-Carbine/) 500 m | 125 m |
| Infantry machine gun | [M249](https://cpeground.army.mil/Equipment/Equipment-Portfolio/PM-SL-Portfolio/M249-Squad-Automatic-Weapon/) 600 m against a point target | 150 m |
| Fixed gun | [M240 on a tripod](https://rdl.train.army.mil/catalog-ws/view/100.ATSC/D3E3917D-68D2-47D2-A0DD-F423C9F5338F-1493731899844/tc3_22x240.pdf#page=21) 800 m against a point target | 200 m |
| Marksman | [M110](https://www.army.mil/article-amp/167711/soldiers_zero_in_on_sniper_training) 800 m | 200 m |
| AT launcher | [M136, table 2-2](https://rdl.train.army.mil/catalog-ws/view/100.ATSC/540616D5-D063-4611-876F-8FB4F5188B97-1300783053878/3-23.25/tm3_23x25.pdf#page=54) 300 m effective, 500 m maximum engagement | 75 m effective, 125 m maximum |
| Roof gun | [M2](https://rdl.train.army.mil/catalog-ws/view/100.ATSC/A736EED1-595B-4049-B7B5-1E0261D8E478-1495566423695/tc3_22x50.pdf#page=24) 1,829 m, rounded to 1,800 m | 180 m |
| IFV | [YPR-765 25 mm](https://date.army.gov.au/equipment/ypr-765-ifv) 1,500–2,000 m, upper end | 200 m |
| Tank | [120 mm M908, p. 124](https://www.cpeae.army.mil/Portals/94/MAS/Documents/MASHandbook_2025.pdf?ver=ldx6e69WnWk9ujK5iF55Eg%3D%3D#page=63) 3,000 m for this round | 300 m |

[PEO Soldier, p. 14](https://api.army.mil/e2/c/downloads/215919.pdf#page=14)
estimates hit rates under stress below 20% at 200 m, around 10% at 300 m and
5% at 600 m. The smooth rifle curve gives 17.8%, 10.3% and 5.0% there before
individual modifiers. The last point constrains the tail beyond the ordinary
rifle limit. These estimates describe people under stress. They cannot predict
a particular squad’s results. The game separately models aim time, experience,
suppression, posture, cover, crossing speed and burst control.

The sight bonuses, vehicle probabilities and artillery scatter are game tuning.
Vehicle shots account for silhouette size. Mobile artillery keeps its existing
320 m calibration and spreads farther on longer missions. The district’s
protected starts constrain battery ranges. Foot mortars keep their separate
range-dependent dispersion. Support crews retain a 40 m self-defence limit.

Use `Encounters` for controlled first shots, `Combat` for live exposure and
cover, `Counters` for mirrored fights and `Batteries` and `BatteryPressure`
for single and staggered salvos. A recorded hit and a casualty measure different
events.

The [infantry and commander review](INFANTRY-AI.md) lists the range checks,
individual outcomes and remaining AI concerns. Run `InfantryContact` to
repeat the 168 opening contacts. It records squad slots as bit masks,
with the lowest bit representing the first member.

### Vehicle references

These are analogues for original machines. Numbers refer to the variant in the linked
source. A limit, test result or related chassis is identified where it matters.

| Model key | Sources | Published figures and applicability |
| --- | --- | --- |
| `Tank` | [M1A1 Abrams](https://international.gdls.com/english/products/ABRAMS/M1A1.pdf#page=2) · [USMC](https://www.marines.mil/Portals/1/Publications/MCWP%203-12%20Marine%20Corps%20Tank%20Employment.pdf#page=120) · [AFV Database](https://www.afvdatabase.com/usa/m1abrams.html) · [Driving report](https://www.caranddriver.com/features/a15138577/m1a1-abrams-main-battle-tank-feature/) | 41.5 mph governed, 30 cross-country, 25 reverse. The 1,500 hp turbine has a high compressor note over the running gear. Secondary data puts turret travel at 40°/s. The rangefinder’s ±10 m figure describes distance measurement. |
| `RivalTank` | [T-72M1 Jaguar](https://bumar.gliwice.pl/en/strefa-militarna/o/czolg-t-72m1-jaguar) · [Armour Museum](https://www.saarmourmuseum.com/t-72-mi-main-battle-tank-poland) · [2E28M manual](https://www.military-references.com/wp-content/uploads/books/tanks/ussr/t-72/Т-72_Стабилизаторы_2Э28М_Техническое_описание_1979.pdf#page=8) · [Measured sound](https://publications.drdo.gov.in/ojs/index.php/dlsj/article/download/12911/6259#page=3) | 60 km/h on road and 40 in the field. The 574 kW V12 and gearbox have seven forward gears and one reverse. The stabilizer specifies at least 18°/s rapid traverse and 6°/s horizontal and 3.5°/s vertical fine aiming maxima. Idle measurements show strong 50–250 Hz energy. |
| `IFV` | [YPR-765 PRI](https://www.orbat85.nl/documents/Armamentaria%2043%20YPR-765.pdf) · [Turret](https://www.army-guide.com/eng/product1033.html) · [Australian Army](https://date.army.gov.au/equipment/ypr-765-ifv) | Five wheel stations and a front drive. 60 km/h, about 500 km road endurance, 6V-53T two-stroke diesel with a blower. The secondary source lists 60°/s on both axes. The 25 mm system’s listed effective range is 1,500–2,000 m. |
| `RivalIFV` | [BMP-2 manual](https://military-references.com/wp-content/uploads/books/ifv/ussr/bmp-2/Боевая_машина_пехоты_БМП-2_Техническое_описание_и_инструкция_по_эксплуатации_Часть_1_1987.pdf#page=18) · [BVP-2](https://www.army.cz/assets/files/9368/Katalog_kolov__a_p_sov__techniky.pdf#page=188) · [Pass-by](https://freesound.org/people/JoniHeinonen/sounds/161881/) | 65 km/h on road, 10.6 in reverse. Centre radii of 7.063 m in planetary steering and 1.275 m with one track braked. The 2E36-1 semi-automatic limits are 30°/s horizontal and 35°/s vertical. Sight settings extend to 2 or 4 km by ammunition. The V6 and the tracks are distinct sound sources. |
| `Warden` | [M1151A1 B1](https://www.amgeneral.com/wp-content/uploads/2019/12/M1151.pdf) · [Procurement limits](https://govtribe.com/file/government-file/atpd-2099e-high-mobility-multipurpose-wheeled-vehicle-hmmwv-dot-pdf) · [ITDS](https://www.npcrobotics.com/bpmtu-to-itds-military-vehicle-turret-system/) · [M2 reference](https://asc.army.mil/docs/wsh2/2020-2021-wsh.pdf#page=345) | 113 km/h, 6.5 L turbo V8 and four-speed automatic. The specification requires 0–30 mph in at most 9.4 s and a curb radius up to 7.62 m. The optional powered ring reaches 8 rpm. The M2’s 1,829 m effective range applies to the gun. |
| `RivalWarden` | [ASN-233115](https://roe.ru/pdfs/pdf_1970.pdf) · [Engine manual](https://www.dizkom.ru/assets/files/techdocs/ymz5347.pdf) · [BRShM demonstrator](https://www.ato.ru/files/in_text_pictures/showobserver/army/2016/Show-Observer-Army-2016-2.pdf#page=24) | 110 km/h sustained on the stock chassis, 1,000 km cruising range. The 4.43 L turbo four produces 158 kW at 2,600 rpm. The demonstrator carries a different mount. No reliable measured slew rate for this fit. |
| `AFV` | [Type 82 CCV](https://www.mod.go.jp/gsdf/neae/6d/equipment_detail_03.htm) · [JGSDF](https://sec.mod.go.jp/gsdf/neae/neafar/img3/20250807_soubihintenzi.pdf#page=1) · [Steering reference](https://www.army-guide.com/eng/product949.html) · [M2 family](https://cpeground.army.mil/Equipment/Equipment-Portfolio/PM-SL-Portfolio/M2-M2A1-50-Caliber-Machine-Gun/) | 100 km/h, 13.6 t and a 305 PS four-stroke V10 at 2,700 rpm. The secondary 8.4 m radius has no stated reference point. The model retains its front steering axle and a tandem rear bogie. |
| `RivalAFV` | [DURO IIIP](https://www.gdels.com/en/products/wheeled-vehicles/duro) · [GDELS shelter sheet](https://warwheels.net/images/Duro3ProtectedVehicleBrochureGDELS.pdf) | 100 km/h in high range, 55 in low, 600 km endurance. Wall-to-wall diameter 18 ± 0.5 m. Permanent 6×6 with a 180 kW Cummins six and five-speed automatic. The dish and powered pod are fictional. |
| `Mole` | [Cat 320 07H](https://s7d2.scene7.com/is/content/Caterpillar/CM20240927-2b818-9de9c) · [C4.4 engine](https://emc.cat.com/n/api/pubdirect?media_string_id=MSS-IND-18395606-) | 5.7 km/h, 22.6 t, upper swing 11.25 rpm, 9.86 m ground reach and 6.72 m dig depth. The 128.5 kW diesel drives two hydraulic pumps. Outside sound power 99 dB(A), in-cab pressure 70 dB(A). |
| `RivalMole` | [Hitachi ZX210LC-7](https://www.hitachicm.com/content/dam/hitachicm/gb/en/images/products/medium-excavators/zx210lc-7/ZX210-7-ZX225US-7-Brochure.pdf#page=24) · [Manufacturer](https://www.hitachicm.com/eu/en/machinery/excavators/medium-excavators/product.zx210lc-7%20zx210lcn-7/) | 3.5 and 5.5 km/h, independent hydraulic track motors, 11.4 rpm swing, 9.75 m ground reach and 6.67 m dig depth with the 2.91 m arm. 5.193 L Isuzu four, 128.4 kW, 70 dB(A) cab pressure. |
| `FreeMole` | [JCB JS220 LC](https://jcbcea.com.au/wp-content/uploads/2025/01/JS220-Australian-Spec-Brochure-1.pdf#page=14) · [Operating data](https://jcbcea.com.au/wp-content/uploads/2025/01/JS220-Australian-Spec-Brochure-1.pdf#page=6) | 2.3, 3.3 and 5.6 km/h, 12.9 rpm upper swing, 9.65 m ground reach and 6.70 m depth. The 4.8 L diesel drives two 224 L/min pumps. Listed sound levels are 72 dB(A) inside and 103 outside. |
| `Hauler` | [M1085A1 Long Cargo](https://generalstaff.org/CDA/Veh/FMTV/FMTV_M1085.pdf) · [US Army dimensions](https://api.army.mil/e2/c/downloads/2025/08/28/938ee3d2/tb-55-46-1-2023.pdf) · [CTIS limits](https://trucks5ton.tpub.com/TM-9-2320-392-10-1/TM-9-2320-392-10-10358.htm) | 58 mph governed at gross weight. Payload 4,536 kg, 35° front steering, turning diameters 21.5 m curb and 23.3 m wall. The Cat C7 is rated at 330 hp at 2,400 rpm with a seven-speed automatic. |
| `RivalHauler` | [URAL-4320-50911-40](https://shop.uralaz.ru/upload/iblock/177/gbi0hzkra33fxegptx403q43t7harkm0.pdf#page=11) · [YaMZ engine](https://www.dizkom.ru/assets/files/techdocs/ymz236ne2.pdf#page=10) | 85 km/h on KAMA-1260 tyres, 75 on the alternative fit. Outer front tyre radius up to 13 m. Loaded stop from 60 km/h within 36.7 m. The 11.15 L turbo V6 idles at 650–700 rpm and drives a five-speed box. |
| `Ambulance` | [Unimog U 1300 L KrKw](https://www.bundeswehr.de/de/ausruestung-technik-bundeswehr/landsysteme-bundeswehr/lkw-2t-gl-unimog) · [Variant 4 manual](https://www.radtkenet.de/app/download/33354208/2320_057_12_LKW_2t_tmil_gl_Unimog_U1300L.pdf#page=236) | 80 km/h road, 19.3 km/h fastest reverse. The wheel-path diameter is 12.89 m. Portal axles, 8 forward gears, 4 reverse, 5.636 L diesel six at 700 rpm idle. Four lying or six seated patients. |
| `RivalAmbulance` | [AS-1 ambulance](https://www.kolesa.ru/article/avtomobili-iz-zony-riska-nezametnye-sanitarnye-mashiny-sovetskikh-vooruzhennykh-sil) · [GAZ-63 handbook](https://ru.djvu.online/file/xuRdXN1K1Q9eh) · [Engine](https://voentex.ru/storage/library-files/October2022/1948_%D0%90%D0%B2%D1%82%D0%BE%D0%BC%D0%BE%D0%B1%D0%B8%D0%BB%D1%8C_%D0%93%D0%90%D0%97-63_%D0%A0%D1%83%D0%BA%D0%BE%D0%B2%D0%BE%D0%B4%D1%81%D1%82%D0%B2%D0%BE%20%281%29_1667238033.pdf#page=4) · [Brake test](https://gaz63.ru/myfiles/doki/katalog3.pdf#page=8) | Chassis proxy with a separate treatment box. 65 km/h loaded, 8.5 m outer wheel radius, brake acceptance within 8 m from 30 km/h on dry level ground. The 3.48 L petrol six idles at 400–450 rpm. |
| `FreeWarden` | [Tatra 813 Kolos](https://www.muzeumtatra.cz/objekty-a-expozice/muzeum-nakladnich-automobilu-tatra/tatra-813) · [T930-3 operator](https://hasici.varnsdorf.cz/technika/cas-32-t813/) · [Sound report](https://www.stavebni-technika.cz/clanky/drtikolka-z-filmu-tatra-813-kolos-byl-armadni-klenot-vychodniho-bloku) | Approximately 80 km/h, 21 m minimum turning diameter. Two steering axles, wide singles and hub reductions. The air-cooled 17.64 L diesel V12 is rated at 184 kW. The powered weapon is a game addition. |
| `FreeHauler` | [KAMAZ-43118 AMC](https://kamaz.cz/en/catalogue/kamaz/kamaz-6x6-43118-flatbed) · [Cummins](https://www.cummins.com/en-eu/engines/products/isb67) · [Chassis limits](https://uzst.ru/poleznaya-informaciya/rukovodstvo-po-ekspluatacii-avtomobilej-kamaz/ekspluatacionnye-parametry) | 90 km/h limited, 21.6 t laden. The 6.7 L diesel six drives a nine-speed gearbox. The importer lists 83 dB(A) stationary at 1,725 rpm and 81.8 dB(A) pass-by. Family limits allow 35 s to 60 km/h and 36.7 m to stop from that speed. |
| `FreeFieldBus` | [Vicinity B30A test 1504](https://www.altoonabustest.psu.edu/bus-details.aspx?BN=1504) · [Cummins ISB](https://www.cummins.com/en-na/engines/products/isb67-2013?v=301) | The fitted bus reached 30 mph in a mean 15.41 s at seated load and stopped from 30 mph in 19.96 m dry at gross load. Stationary sound with accessories on rose from 65.7 to 77.8 dBA. The test did not establish maximum speed. The folding command mast is bespoke. |
| `ScoutDrone` | [Mavic 3 Enterprise](https://enterprise.dji.com/mavic-3-enterprise/specs) · [Propeller chart](https://support.dji.com/help/content?customId=en-us03400006559&documentType=artical&lang=en&paperDocType=paper&re=US&spaceId=34) · [Acoustic proxy](https://www.mdpi.com/2076-3417/16/19/9527) | 15 m/s in normal mode, 30° normal pitch limit, 200°/s maximum yaw, 380.1 mm motor diagonal, 238.8 mm propellers. The rotor estimate of 86.5 rev/s comes from a two-blade 173 Hz pass frequency on the related 3M. |
| `Reaper` | [MQ-9A Block 5](https://www.ga-asi.com/images/products/aircraft_systems/pdf/2509_MQ-9A-BLK-5_E.pdf#page=2) · [USAF general MQ-9](https://www.25atkw.af.mil/Fact-Sheets/Article/4232320/mq-9-reaper-fact-sheet/) · [NASA drawing](https://ntrs.nasa.gov/api/citations/20110008311/downloads/20110008311.pdf#page=21) | The Block 5 sheet specifies 66 ft span, 36 ft length, 240 KTAS maximum and 26 h endurance with a TPE331-10 turboprop. The general USAF sheet gives approximately 200 kt cruise and 1,000 nmi range. The HUD orbit follows the sortie clock. |

### Historical model references

These seven models are no longer playable. The two workshop profiles remain in
the original Red Salt vehicle data.

| Former model | Sources | Published figures and applicability |
| --- | --- | --- |
| `Workshop` | [GAZ-33081 Sadko](https://gaz66avto.ru/data/documents/Rukovodstvo-po-ekspluatacii-GAZ-33081.pdf#page=12) · [Workshop body](https://www.ast-nn.ru/products/peredvizhnye-masterskie/peredvizhnaya-masterskaya-parm) · [Road test](https://www.gruzovikpress.ru/article/3984-polnoprivodniy-gruzovik-gaz-33081-sadko-iz-nijnego-novgoroda/) | 85–90 km/h laden and 11 m outer tyre radius. A separate 6,735 kg test truck reached 60 km/h in 25.8 s. The 4.75 L turbo four develops 413 N·m at 1,300–1,600 rpm. The game keeps an open bed. |
| `RivalWorkshop` | [GAZ-66 workshop](https://ilmatorjuntamuseo.fi/ilmatorjuntamuseo/kokoelman_helmet/gaz66/) · [GAZ-66-11 manual](https://ivms.mil.gov.ua/wp-content/uploads/2023/01/avtomobil-gaz-66-ta-jogo-modyfikacziyi.pdf#page=8) | The museum workshop is a 66-04. The related 66-11 chassis specifies at least 90 km/h, 9.5 m outside front wheel radius and a loaded 25 m stop from 50 km/h. Carbureted 4.25 L V8, 575–625 rpm idle. |
| `FreeDistrictBus` | [PAZ-4234-04](https://bus.ru/upload/iblock/9bc/1_4234_04ve.pdf#page=7) · [Body manual](https://bus.ru/upload/iblock/755/5_4234_04e.pdf#page=23) | 95 km/h on the 20-inch wheel fit, 9.3 m outer front wheel radius and 10 m over mirrors. The four-cylinder turbo diesel delivers 583 N·m at 1,300–1,600 rpm. Five-speed manual, air drums and engine retarder. |
| `FreeLogger` | [KAMAZ-65117 chassis](https://www.kamazindustrialservice.com/wp-content/uploads/2017/07/ENG-Kamaz-Trucks-and-Buses-minimal-size.pdf#page=36) · [Operator manual](https://avtoalfa.com/netcat_files/3387/7498/tehnicheskoe_rukovodstvo_kamaz_43253_43255_53229_55111_65115_65116_65117_6540.pdf#page=19) | V8 fit, 100 km/h solo, up to 45 s to 60 km/h loaded, brake limit 36.7 m from 60 km/h, 10.7 m outer bumper radius. Twin-turbo 11.76 L V8, nine-speed manual and equalising rear leaf springs. |
| `FreeShunter` | [TGM4B manufacturer](https://www.tikrf.org/wp-content/uploads/2015/05/Production-of-JSC-Sinara-Transport-Machines.pdf#page=7) · [Technical sheet](https://www.teplovoz-tgm.ru/publ/tekhnicheskaja_kharakteristika_na_tgm_4_4a_4b/1-1-0-4) · [Powertrain](https://eltroll2.ru/zd/teplovoz/TGM4B_M2.php) | 80 t, 599 kW diesel-hydraulic, 32 km/h shunting and 65 on line. Minimum curve 40 m. Two powered bogies. The engine, cooling fan and compressor belong to the locomotive. |
| `FreePassenger` | [Saxon BCC 716](https://www.schwarzbachbahn.de/fahrzeuge%20k427.htm) · [Preservation society](https://www.traditionsbahn-radebeul.de/vereinszeitung.html?file=tl_files%2Ftraditionsbahn%2Fvereinsarbeit%2Fvereinszeitung%2FHeft+37+%E2%80%93+Sommer+2001.pdf#page=12) · [Railway](https://dresden.vvo-online.de/de/freizeit/historische-fahrzeuge/loessnitzgrundbahn-194.cshtml) | Two bogies, 7.10 m between pivots, 1.30 m axle spacing, 10.60 m over buffers. The railway’s 25 km/h limit is a route reference. No verified coach maximum or independent propulsion. |
| `FreeFreight` | [DB Roos-t 645](https://gueterwagenkatalog.dbcargo.com/catalogue/by-wagon-category/r-bogie-flat-wagons-with-4-wheelsets/Roos-t-645-9120878) · [Drawing](https://gueterwagenkatalog.dbcargo.com/resource/blob/9120874/34ec55ccf6f4c9afdbe889a3dda3aaa1/Roos-t645_sketch-data.png) · [Rail noise](https://railroads.dot.gov/sites/fra.dot.gov/files/fra_net/15235/Control_Wheel_Rail_Noise_Vibration.pdf#page=22) | 100 km/h limit, 75 m minimum curve, 25 t mean tare. Four wheelsets and a load-sensitive pneumatic brake. The short game wagon keeps the coupling spacing of the district line. |

## Regenerate artwork

A full bake generates `Builds/Siltline.blend` locally with the intact models.
Use the Outliner to reveal construction stages, damage and distance variants.
Timeline markers name the infantry motions. The Python sources and exported
FBXs may be newer. A full bake replaces the Blender file, exported models
and textures. Preserve hand edits separately.

Edit the field and delivery vehicles in `Art/Vehicles/<model>.blend`. The Frontier
Grom keeps its original `Art/Grom.blend` and collection name. The Python bake reads
these masters and never writes them. Each collection is flat. Apply scale and bind
rotation, use metres, point the vehicle along Blender +Y and use local X for axles.
Keep the Paint UV layer, joint names and joint origins. Each hidden Hit cube supplies
the two corners of a part-local impact volume at export. A mark follows the turret,
cab, linkage or cargo that carried the plate. The simulation resolves hits and damage
independently of the artwork and camera.

Tracked machines store shoe pitch, rolling radius, suspension stroke and tooth count
on the collection. Edit a linked shoe in Edit Mode to change the run. Each side has
its own drive, idler, arms and rollers. Keep a complete `Running_LOD1` for distant views.

Bake a single model with `Art/bake.py --only RivalTank --skip-portraits`. Rebuild the
fleet with `Art/bake.py --only machines,rival_machines,free_machines`. The
free_machines family includes district buildings. The bake validates each assembly
before replacing its FBX. After import, run the Art, Vehicles, Roster and LAN checks.

### Infantry art

Edit the meshes in Blender's Edit Mode. The bake reads local coordinates,
so you can rearrange objects in the library without moving the equipment in play.
Keep the object names, `Paint` UVs and matching `_LOD1` pieces.

* [Armory](../Art/Armory.blend) groups weapons and controllers by faction.
  Each origin sits on the right glove's Prop joint. Keep the muzzle at
  the role's socket in both meshes. The bake checks the end face and
  ground clearance. Drone operators switch to their faction's Line rifle.
* [Resistance](../Art/Resistance.blend) holds the Free Towns masks, hoods,
  caps, wraps, scarves and webbing. Head pieces pivot at Head. Torso
  pieces use the standing figure's coordinates. Change role combinations
  in [Workwear](../Art/free_people.py). [Headwear](../Art/Headwear.blend)
  holds the regular helmets and caps.

Run `.art-env/bin/python Art/bake.py --only people,rival_people,free_people`
to rebuild the skins, portraits and rosters. Check Art, Infantry and Livery
after import. The animated Union rig drives both alternative sets of skins.
The distant crowd shares one silhouette.

The equipment combines visual references to fit the shared poses.
The Union profiles draw on the [M4A1](https://cpeground.army.mil/Equipment/Equipment-Portfolio/PM-SL-Portfolio/M4A1-Carbine/)
and [M110](https://cpeground.army.mil/Equipment/Equipment-Portfolio/PM-SL-Portfolio/M110-Semi-Automatic-Sniper-System/).
For Frontier, compare the [Type 56](https://collection.awm.gov.au/C1190648),
[PKM](https://www.awm.gov.au/collection/C1018175) and
[RPG-7](https://www.awm.gov.au/collection/C1190636).
Free Towns silhouettes borrow the wood furniture of the
[SKS](https://www.awm.gov.au/collection/C1190635) and the top magazine of the
[Bren](https://collection.awm.gov.au/C236000). The
[knitted mask](https://www.awm.gov.au/collection/C2702661) and
[canvas chest rig](https://www.awm.gov.au/collection/C153520) informed the
cloth coverage and toggle closures. The markings are fictional.
The [screen controller](https://enterprise.dji.com/mavic-3-enterprise/faq)
is common to all three factions. Combat values stay in the simulation.

### Rebuilding the artwork

The Poly Haven ground textures are CC0. See the
[texture credits](../Assets/StreamingAssets/Texture%20credits.txt).

```sh
uv venv --python 3.11 .art-env
uv pip install --python .art-env/bin/python bpy==4.5.17 numpy==1.26.4 pillow==13.0.0 fonttools brotli scipy==1.16.3
npm install --prefix .art-tools --ignore-scripts --no-audit --no-fund @fontsource/barlow-semi-condensed@5.3.1
.art-env/bin/python Art/bake.py
.art-env/bin/python Art/red_salt.py
.art-env/bin/python Art/icons.py
.art-env/bin/python Art/hud.py
.art-env/bin/python Art/sounds.py
```

After changing Red Salt, run `.art-env/bin/python Art/hud.py --maps` to refresh
the chart on the shared `Print.png` atlas.

Run `.art-env/bin/python Art/hud.py --verify` to check the full sheet, widths
and licenses without writing. Add any combination of `--maps`, `--marks`,
`--icons`, `--portraits Command Depot` (omit names for all), `--squads`, `--muster` and
`--fonts` to check just those regions. Drop `--verify` to repack them.
The Holdfast crest, application icon and Barlow Semi Condensed lettering share the
`--fonts` step. Only lettering needs the fonts (`--font-root` can point to another
`@fontsource` directory). Run `Art/icons.py` before `Art/hud.py --icons`
when changing the site symbols.

Use `Art/bake.py --only people,machines` for Union,
`Art/bake.py --only rival_people,rival_machines` for Frontier and
`Art/bake.py --only free_people,free_machines` for Free Towns.
Rebuild all three after changing shared joints. Each alternate uniform uses its
role's animation clips and has its own two meshes and wardrobe shapes.
Targeted bakes leave `Builds/Siltline.blend` unchanged. All three factions
share the BC7 `Print.png` atlas. New infantry faces update the corresponding `Art/Muster.png` or
`Art/FreeMuster.png` source and its cells on the shared sheet.
`--skip-portraits` leaves the portraits, faces and sheet untouched.

Run `.art-env/bin/python Art/bake.py --batteries` after changing the artillery mounts or their
chassis. This renders the deployed weapons on the existing vehicle models and updates the four
smaller portraits at the end of the last row in `Print.png`. It leaves the vehicle FBXs alone.

Run `.art-env/bin/python Art/bake.py --squads` after changing infantry equipment or poses.
It renders the seven recruitment teams for each faction into `Art/Squads.png` and packs
them beside the icons in `Print.png`. Individual portraits stay separate.

Run `Art/hud.py --portraits --muster` for Union and Frontier edits or
`Art/hud.py --free-towns --portraits --muster` for Free Towns edits.
A full `Art/hud.py` run also packs the lettering and crest masks in the single-channel R8 `Glyphs.png`
and writes the card and face locations alongside the glyph widths in `Widths.json`.
Run it after changes to the layout. `--sheet-only` leaves metrics, licenses and the app icon alone.
After updating the sheet, use **Holdfast → Refresh field materials** in Unity.

The four former aid vehicles and shunter remain in the art library.
Rebuild them with `Art/bake.py --only free_aid --skip-portraits`.
`Art/bake.py --free-towns` packs the separate `Art/FreeTowns.blend`
collection and renders previews under `Builds/FreeTowns/`. These previews
stay outside the shared HUD atlas.

`Art/sounds.py` layers edited recordings in `Art/Field takes.wav` with synthetic
effects and writes the bank to `Assets/Resources/Field/Sounds` using NumPy and
SciPy. Keep the recording credits in `Assets/StreamingAssets/Sound credits.txt`
with the game and any exported sounds.
`Art/voices.py` renders the synthetic radio voices locally with Kokoro and writes
the matching caption table. The game plays the bundled clips offline.

Desktop players can load optional recordings from `LocalRadio.silt` in Unity's
per-user data directory. Keep personal recordings outside the project and
distributed packages. Missing lines use the built-in voices. Batch checks use
only the built-in voices unless `SILTLINE_RADIO_PACK` names a file. The radio
scenario logs the data directory and how many lines used local recordings.
Run `.art-env/bin/python Art/audition.py` to check the bank and make two
listening reels in `Builds`. In `Reports.wav`, each six-second pair starts
close and switches to the distant take after three seconds.
`GroundSoundscape.wav` is a stereo arrangement with passes and surfaces at
0:00, tracks at 0:05, tank at 0:07.5, launcher at 0:13.8 and mortars at 0:18.9.

To export the full audio pack, leave `SILTLINE_RADIO_PACK` unset and run
`python3 Tools/siltline.py check Foley,RadioNet`, then
`.art-env/bin/python Art/audition.py --pack Library/AlderBuild/Logs/siltline`.
The export needs FFmpeg and writes `Builds/Siltline-Audio.zip` with the
effects, bundled voices, captions, credits and four listening reels.

Listening references: [DICE on perspective and the mix](https://www.asoundeffect.com/battlefield-6-game-audio/),
[impact material families](https://www.gamemasteraudio.com/product/bullet-impact-sounds/)
and [mortar approaches and debris](https://sounddogs.com/search?category=Guns&subcategory=Explosions+Artillery+Mortar&RecordingTypeID=1).
No recordings from these sources are included.
