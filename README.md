# Siltline — Low Water

An original single-player base-building RTS set on the Alder River in 2027.
[VISION.md](VISION.md) describes the wider game. Each battle is a live skirmish
between two bases: your company at FOB Alder in the west and the resident force at
FOB Thorn in the east. Take every enemy FOB to win; lose every one of yours and the
battle is lost.

## Play

On the development Mac, launch `Builds/Siltline.app`. For the editable project,
open this folder in Unity Hub with Unity **6000.7.0f1**, open
`Assets/Scenes/LowWater.unity`, and press Play. The field is generated when the
scene runs. All imported assets are included; Blender is not needed to play.

**Start with one FOB, one four-person crew and two diggers.** The battle is live
from the first second; there is no start button. You have 100 supplies and no
unassigned personnel. The first truck unloads 15 seconds in, then every 45 seconds.
Each adds 90 supplies and 12 people. Trucks operate automatically, but deliveries
never spend your resources or dispatch troops.

**The resident force plays by the same rules.** It has its own FOB, crew, diggers
and trucks from the east edge of the map, and builds through the same placements
you use: a barracks, a trench line, an MG nest, a motor pool, sandbags, a bunker, a
forward base, a clinic and a watchtower. It recruits from what it has built, mans
its gun pits, holds a building near the crossroads, and marches on FOB Alder once
three groups are ready, falling back when the attack loses most of its strength.
Every unit walks out from a building; nothing appears on the field.

**An FOB falls** when enemies stand within 11 m of it for 20 seconds and none of its
own side are within 16 m. Both main FOBs are known from the start; any other
building shows only after one of your people has seen it. **O** frames FOB Thorn.

**The sidebar on the right is the command panel**: base name and comms, supplies,
people and the next truck, the district chart, and four tabs of cards (Base,
Defence, Infantry, Vehicles). Each card shows the rendered model, its price in
supplies and people, and why it can't be had right now. The roster of every unit
is at the top left; the selected unit's card is at the bottom left, with its fire
teams, each person's rank and what they are doing.

**Everything is built by hand, by anyone on foot.** Pick a building card (or press
**Z** and a number) and a translucent footprint follows the cursor, green where it
fits and red where it doesn't; **Q** and **E** turn it. Click to place it. The
selected units go and build it; with nobody selected, the nearest idle crew picks
it up. Engineers build at full speed and riflemen at under half. An excavator
levels a building's ground faster than a whole crew for the first part of the job,
and digs a trench two and a half times as fast as one. Anyone standing on a new site steps off it, and stays off while it
goes up.

**Work queues.** Hold **Shift** while placing to add the job after the selected
units' current one (and keep the tool for another). Right-click a planned job with
units selected to send them to help. **Delete** cancels the job under the cursor and
refunds what wasn't spent. Idle crews and excavators take planned work by themselves;
a unit you give another order waits to be asked.

**Lines are dragged.** Sandbags, wire, tank traps and trenches follow the path you
drag, around corners. A trench zigzags by itself in uneven bays of 3.4 to 5.8 m,
each line with its own rhythm, and joins any trench it starts or ends beside. Dug
trenches are revetted bay by bay with planks, corrugated sheet or woven stakes,
floored with duckboards, and sandbagged along the side facing the enemy.

| Building | Cost | What it does |
|---|---|---|
| Forward base | 125, 4 people | Musters engineers, scouts and medics; three more unit slots, its own supply road and truck; the first two improve company comms |
| Barracks | 90, 2 people | Trains light platoons and guards; two more unit slots |
| Motor pool | 110, 2 people | Builds armored carriers and excavators |
| Helipad | 100, 2 people | Launches quadrotors and the tiltrotor |
| Clinic | 65, 2 people | Casualties nearby recover far faster |
| Watchtower | 45 | Four people on a 4.6 m deck see much further |
| Bunker | 70 | A dug-in, roofed post for five, already at full fortification |
| MG nest | 35 | A sandbagged gun pit for three |
| Sandbag wall | 2/m, drag | Cover on both sides; people vault it, vehicles can't cross |
| Wire | 1/m, drag | Stops people on foot; vehicles roll over it |
| Tank traps | 3/m, drag | Stops vehicles; people walk through |
| Trench | 2/m, drag | Zigzags and joins nearby trenches; cover for anyone inside |

**Recruiting** uses the building that trains the unit: **R** raises the recruit keys
on the Infantry tab (press **R** again for Vehicles), then a number buys that card;
clicking a card does the same. Units muster beside the nearest building of that kind
and wait for orders unless you set a rally point with **G**. Click a FOB label or its
chart square to make it the active muster base.

**Right-click a house, barn, mill, hangar, ruin, bunker, MG nest or watchtower** with
infantry selected to hold it. People walk in through the door to a post at each window; anyone over the
building's capacity takes cover outside. From a window they see further and are
harder to spot. With the engineer crew selected, the same right-click sandbags the
windows (35 supplies) and a second visit shores and boards them into a bunker; each
visit also repairs damage. Fire from anyone who can see an occupied building wears it
down, fortification slows that, and at zero it collapses and throws the people inside
out hurt. Any other order walks the garrison back out; wounded who cannot walk are
brought to the door. The opposing commander occupies buildings near its posts too.
A building's roof lifts while you point at it or have its garrison selected. Click a
held building to select its garrison. Zoomed out, a building shows a badge only when
it matters: blue with the number inside for yours, red **!** where the enemy was last
seen, one amber pip per level of fortification and a red bar for damage. Your own
garrisons come from their roll calls; the enemy's only from sightings.

**Zoomed out, each unit is one counter sitting on the unit**: its roster number and
role, a white outline when selected, an amber dot while an order is unconfirmed, a
red ring in contact, a strength bar and a red cross when someone is hurt. Units that
would overlap line up in a small grid by roster number. Hover a counter for the
unit's name and what it is doing. Click to select, Shift-click to add or remove,
double-click for every unit of that role on screen, or drag a box. Up close, the
counters turn into name labels that keep their place instead of hopping about; a
label only moves when another one truly needs the space. Enemy reports are red
markers whose ring empties as the report ages. Routes are drawn for the units you
have selected or point at, and for a few seconds after an order.

Press **M** for the command map or **backtick** to see the entire district.
The number at the left of a roster row matches the unit's counter and its
destination pin. Gold orders await confirmation. Green orders are underway.
Click a roster row twice to return to ground scale. The minimap's white outline
follows the camera, even when the field is rotated.

The command map is a record of received messages. A sighting stays at the location in
its report. Old observations turn into question marks and eventually disappear.
Your own sections also take time to check in. An order is not an acknowledgement.
The field animates friendly people continuously between simulation ticks. The
map and roster still show the last message received. Click a name on the unit card to
see the field as that person knows it (their most recent direct observation and what
they heard from colleagues); the camera looks once and stays yours. Press **I** to ride
along with them: the wheel then zooms on that person, and Esc, panning or the minimap
end it. Press **F** to return to the command view. The other command post's recent messages become
available only after the battle.

| Control | Action |
|---|---|
| Click / drag / Shift-click | Select, box-select or change the selection |
| Right-click or Cmd-click | Send an order; works on the map and mission labels |
| 1–9 / Tab | Select the corresponding roster row or all available groups |
| WASD / arrows / middle drag / Option-drag | Pan; the ground stays under the cursor |
| Wheel or + / − / Q / E | Zoom towards the cursor, one step per notch; rotate (Q / E turn a building while placing it) |
| Right-click a building | Hold it; with engineers, fortify it |
| I / F / F2 | Ride along with a person until you pan or press Esc; command view; hide overlays |
| M / L | Expand the field chart or review the radio log |
| Backtick / Home | District overview / main FOB |
| O | Frame the enemy's FOB Thorn |
| Z, then 1–7 | Build keys on the Base tab; Z again for Defence |
| T / B / H | Trench (drag), forward base, clinic |
| Shift while placing | Queue the job after the current one and keep the tool |
| Right-click a planned job | Send the selected units to help build it |
| Delete / Backspace | Cancel the planned job under the cursor, with a refund |
| R, then 1–5 | Recruit keys on the Infantry tab; R again for Vehicles |
| G / V | Set or clear a rally point, request the tiltrotor's relief team |
| X | Hold where you are and drop queued work; the job stays planned for others |
| Space / 1× button | Pause or resume; switch between normal and 4× speed |
| F1 / Escape | Briefing, cancel current tool, or restart |

## What is simulated

The fixed-tick simulation lives in `Assets/Scripts/Simulation`. Each person has an
independent position, route, condition, fatigue, local observations and activity.
Nearby contact creates abstract strain; prolonged stress can lead to injury.
People who can see an enemy the command post already knows about kneel, go prone or
aim from their window and fire; the tracers and dust show that exchange, never a
position the player hasn't been told. Under fire they look for cover (trenches,
sandbags, walls) before they are hit, duck behind it, are suppressed by near misses,
throw grenades at enemies dug in close by, and dive away from grenades thrown at them. Vehicles roll along their own nose and turn in
arcs; tracked excavators can pivot.
People have individual temperaments and gain experience from assistance and
completed work. Short fences can be vaulted on foot. A nearby teammate can
leave formation to move a casualty and stay with them; medics work faster.
This is not a ballistics or medical simulator. Recovery teams, people looking for
shelter and the opposing force all keep acting between player orders.

`CommandPost` holds dated copies of reports. `Commander` receives its own side's
stock, buildings and one command post, not the world, and gives orders through
the same calls the player uses. There is no player-side automatic commander,
external AI service, multiplayer or persistence.

The number of working engineers determines construction progress. Each building
in `Blueprint.Catalog` (Company.cs) has its price, crew time, footprint and the
units it trains; sandbags, wire and tank traps change cover and who can pass. A finished
forward base receives a truck from the yard in addition to the regular main
convoy. Only completed deliveries add supplies. The river, three bridges, hill
elevations, roads, field boundaries and chart come from the same map generator.

`Assets/Scripts/View` renders the field and the single-sheet command HUD.
At distance, a shared 78-face Blender mesh represents each moving person
without scheduling individual skeletons. Excavation raises the mesh resolution
only for the touched patches of ground. The prototype uses the latest
personal and shared observations for the close view, not a continuous first-person
camera or an unlimited history. Vehicles are single simulated actors; full crews,
boarding, linked missions and a synchronized replay remain future work.

## Camera and performance

The camera moves only when you move it or ask it to (focus, overview, minimap).
Those requests glide; any pan, drag or rotation takes over at once. Its pivot follows
the ground, and every height change slides the look-at point along the line of sight,
so the picture never drifts or jolts over banks and bridges. Frames are presented on
the display's refresh (120 Hz on ProMotion) instead of a 60 fps timer.

`-siltline-bench` runs a scripted mid-game battle (12 units, 60 people, trenches,
a FOB, the opposing force) through four camera passes in a window and logs frame,
stage and GPU times. On the M4 Max at the default zoom, the previous Mono build took
6.9–10.4 ms per typical frame (95th percentile 15–18 ms, worst 27–54 ms); this IL2CPP
build takes about 1.7 ms (95th percentile 4–6 ms, worst 7–19 ms). With the detailed
models and new trenches, a typical frame takes 1.1–1.3 ms and the GPU 1.1–1.9 ms (3.8 ms
at 4× speed), well inside a 120 Hz frame. Most of the gain is
rendering: one shadow cascade, depth priming so foliage is lit once per pixel, no SSAO,
SMAA instead of MSAA, and one instanced draw per plant type. Route planning rejects
unreachable goals without searching, and a platoon shares its leader's path.
A simulation tick with both sides building and fighting costs about 0.2 ms.

```sh
"Builds/Siltline.app/Contents/MacOS/Siltline 2027" -siltline-bench -screen-fullscreen 0 \
  -screen-width 2016 -screen-height 1223 -logFile Logs/bench.log
grep BENCH Logs/bench.log
```

## Build and verify

Run commands in this folder. If `unity` is not on PATH, Unity Hub on macOS
includes it at `/Applications/Unity Hub.app/Contents/Resources/unity`.

With Unity closed:

```sh
unity run . -- -executeMethod Siltline.Editor.FieldChecks.Run
unity build . --target StandaloneOSX --output Builds/Siltline.app --provenance-path Logs/alder-build.json
```

With Unity open, stage just the build inputs and run windowless checks without
interrupting the editor. Keep the CLI provenance manifest outside the app bundle
so that it doesn't invalidate the macOS signature.

```sh
python3 Tools/stage.py
unity run "$PWD/Library/AlderBuild" -- -nographics -executeMethod Siltline.Editor.FieldChecks.Run
unity run "$PWD/Library/AlderBuild" -- -executeMethod Siltline.Editor.FieldChecks.Build -il2cpp -buildOutput "$PWD/Builds/Siltline.app"
codesign --verify --strict Builds/Siltline.app
```

The project builds with IL2CPP (Mac Build Support (IL2CPP) must be installed);
pass no `-il2cpp` for a quicker Mono build while iterating. With
`-batchmode -siltline-smoke`, `-check-buildings` saves screenshots of a held,
hovered, fortified and damaged farmhouse and of an enemy-held building;
`-check-base` of placing, raising and finishing a barracks and of a dug trench line
with a branch; `-check-enemy` of FOB Thorn's base and its first attack; and
`-check-fire` of a firefight with a grenade, a dive and a rescue; `-check-zoom` of
the unit counters at three zooms, with a measured jitter test, a zoom-out film and
picking by click, Shift-click, double-click and box.

Alternatively, with Unity open and the included Pipeline package active:

```sh
unity recompile . --strict
unity command script eval 'return Siltline.Editor.FieldChecks.CheckArt()+" "+Siltline.Editor.FieldChecks.Verify();'
unity command build run --target StandaloneOSX --output-path Builds/Siltline.app --confirm true
```

The simulation checks are also available under **Siltline → Test FOB Alder**.
They run on independent simulations; `-check <Name>` (for example `-check Battle`)
runs one. Player capture is limited to explicit
`-batchmode -siltline-smoke` runs, with optional `-check-overview` for the
command chart and frame samples, or `-check-motion` for the first platoon's
crossing. No player automation runs in a visible session.

## Original artwork

`Art/Siltline.blend` contains the editable, full-size models with packed textures.
Each foot role has one smoothly weighted mesh on a 21-bone body rig (plus prop bones)
and 25 takes: Stand, Walk, Run, Sprint, CrouchWalk, Limp, Crouch, Prone, Crawl, Aim,
KneelAim, ProneAim, Throw, Dive, Vault, Help, Carry, Drag, Down, Work, Dig, Build,
Signal, Scramble and Dead. The Unity importer splits the FBX timeline using
`Assets/Editor/Motions.json` (`"once": true` marks one-shot takes). Each art module
owns one family: `people.py` (soldiers, `rig.py`), `machines.py` (vehicles), `works.py`
(everything the company builds, each with `_Site` and `_Frame` construction stages),
`valley.py` (trees, brush, rocks) and `district.py` (houses, barns, bridge, fences).
Detail costs nothing from afar: close-up parts are separate meshes named `<Model>_Detail`
(buildings and vehicles show them below camera size 32, soldiers below 24) and plants
have a cheaper `<Model>_LOD1` used from size 24 out. Trenches are not a model: they are
built along each dug line at run time (`Assets/Scripts/View/Trenchworks.cs`).
`Art/bake.py --only <module>` rebuilds one family. An FBX material slot named N is
painted from `Models/N.png`, with `N_Rival.png` and `N_Neutral.png` for the other sides.
Ground textures are CC0 from Poly Haven; see `Assets/StreamingAssets/Texture credits.txt`.
`Art/` also contains the mesh, material, map, glyph and portrait generators.
The Unity project loads FBX files and PNGs under `Assets/Resources/Field`.
To regenerate the assets, use Python 3.11 with Blender's Python module:

```sh
uv venv --python 3.11 .art-env
uv pip install --python .art-env/bin/python bpy==4.5.17 numpy==1.26.4 pillow==13.0.0 fonttools brotli scipy==1.16.3
npm install --prefix .art-tools --ignore-scripts --no-audit --no-fund @fontsource/barlow-semi-condensed@5.3.1 @fontsource/ibm-plex-mono@5.3.2
.art-env/bin/python Art/bake.py
.art-env/bin/python Art/ground.py
.art-env/bin/python Art/icons.py
.art-env/bin/python Art/hud.py
```

Then run **Siltline → Refresh field materials** in Unity. Regeneration replaces
the generated Blender file, FBXs and textures, so preserve hand edits separately.
