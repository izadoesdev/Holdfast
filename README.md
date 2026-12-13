# Siltline — Low Water

An original single-player base-building RTS set on the Alder River in 2027.
[VISION.md](VISION.md) describes the wider game. Free build is the default.
Low Water is a separate optional operation using the company you assembled.

## Play

On the development Mac, launch `Builds/Siltline.app`. For the editable project,
open this folder in Unity Hub with Unity **6000.7.0f1**, open
`Assets/Scenes/LowWater.unity`, and press Play. The field is generated when the
scene runs. All imported assets are included; Blender is not needed to play.

**Start with one FOB, one four-person crew and two diggers.** The company waits
for you. You have 100 supplies and no unassigned personnel. The first truck unloads
15 seconds in, then every 45 seconds. Each adds 90 supplies and 12 people. Trucks
operate automatically, but deliveries never spend your resources or dispatch troops.

**R** opens recruitment. A light platoon costs 100 supplies and 12 personnel.
The roster shows both prices for every purchase. Units muster at the chosen FOB
and stay there until ordered unless you explicitly set a rally point. The recruit
menu leaves deliveries running. Click a base label to make it the active muster
point and clear its rally order. The header and Home key only move the camera.
Press **G** again to clear a rally point without recalling anyone already en route.

**B** places a forward base for 125 supplies and four people. It opens three unit
slots and a new recruiting location. The first two new FOBs automatically upgrade
communications for the whole company, including future arrivals. **H** places a
clinic for 65 supplies and two people. **T** and drag assigns an idle digger at
two supplies per metre. The selected digger takes precedence. The yard access
lane and river crossings are kept clear.

**Right-click a house, barn, mill, hangar or ruin** with infantry selected to hold
it. People walk in through the door to a post at each window; anyone over the
building's capacity takes cover outside. From a window they see further and are
harder to spot. With the engineer crew selected, the same right-click sandbags the
windows (35 supplies) and a second visit shores and boards them into a bunker; each
visit also repairs damage. Fire from anyone who can see an occupied building wears it
down, fortification slows that, and at zero it collapses and throws the people inside
out hurt. Any other order walks the garrison back out; wounded who cannot walk are
brought to the door. The opposing commander occupies buildings near its posts too.
A building's roof lifts while you point at it or have its garrison selected. Click a
held building to select its garrison. Zoomed out, every building has a badge: blue
with the number inside for yours, red **!** where the enemy was last seen, one amber
pip per level of fortification and a red bar for damage. Your own garrisons come from
their roll calls; the enemy's only from sightings, so the badge shows how old that is.

**O** opens a briefing. Only pressing **Launch operation** starts the nine-minute
deadline and opposing commander. Send a ground unit to Orchard and Sawmill to
bring both missing parties home. Survivors start home when found. A party's
return marker follows its last reported straggler. Send help to anyone left behind.

Press **M** for the command map or **backtick** to see the entire district.
The number at the left of a roster row matches the badge on the unit and its
destination pin. Gold orders await confirmation. Green orders are underway.
Click a unit twice to return to ground scale. The minimap's white outline
follows the camera, even when the field is rotated.

The command map is a record of received messages. A sighting stays at the location in
its report. Old observations turn into question marks and eventually disappear.
Your own sections also take time to check in. An order is not an acknowledgement.
The field animates friendly people continuously between simulation ticks. The
map and roster still show the last message received. Click a name to follow a person and compare their most
recent direct observation with what they heard from colleagues. Press **F** to
return to the command view. The other command post's recent messages become
available only after the operation.

| Control | Action |
|---|---|
| Click / drag / Shift-click | Select, box-select or change the selection |
| Right-click or Cmd-click | Send an order; works on the map and mission labels |
| 1–9 / Tab | Select the corresponding roster row or all available groups |
| WASD / arrows / middle drag / Option-drag | Pan; the ground stays under the cursor |
| Wheel or + / − / Q / E | Zoom towards the cursor, one step per notch; rotate |
| Right-click a building | Hold it; with engineers, fortify it |
| I / F / F2 | Follow a person until you pan, reframe, hide or restore overlays |
| M / L | Expand the field chart or review the radio log |
| Backtick / Home | District overview / main FOB |
| O | Review the optional mission |
| Z / T + drag | Open the building menu / commission an excavation |
| B / H + click | Commission another FOB or a clinic |
| R / G / V | Recruit, set or clear a rally point, request the tiltrotor's relief team |
| X | Send a hold order; unfinished work is refunded when the order arrives |
| Space / 1× button | Pause or resume; switch between normal and 4× speed |
| F1 / Escape | Briefing, cancel current tool, or restart |

## What is simulated

The fixed-tick simulation lives in `Assets/Scripts/Simulation`. Each person has an
independent position, route, condition, fatigue, local observations and activity.
Nearby contact creates abstract strain; prolonged stress can lead to injury.
People have individual temperaments and gain experience from assistance and
completed work. Short fences can be vaulted on foot. A nearby teammate can
leave formation to move a casualty and stay with them; medics work faster.
This is not a ballistics or medical simulator. Recovery teams, people looking for
shelter and the opposing force all keep acting between player orders.

`CommandPost` holds dated copies of reports. `Commander` receives the mission
brief and one command post, not the world. The resident commander manages
district assignments, checks reports and relieves sections during Low Water.
There is no player-side automatic commander, external AI service, multiplayer
or persistence.

The number of working engineers determines construction progress. A finished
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
build takes about 1.7 ms (95th percentile 4–6 ms, worst 7–19 ms). Most of the gain is
rendering: one shadow cascade, depth priming so foliage is lit once per pixel, no SSAO,
SMAA instead of MSAA, and one instanced draw per plant type. Route planning rejects
unreachable goals without searching, and a platoon shares its leader's path.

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
pass no `-il2cpp` for a quicker Mono build while iterating. `-check-buildings`
with `-batchmode -siltline-smoke` saves screenshots of a held, hovered, fortified
and damaged farmhouse and of an enemy-held building.

Alternatively, with Unity open and the included Pipeline package active:

```sh
unity recompile . --strict
unity command script eval 'return Siltline.Editor.FieldChecks.CheckArt()+" "+Siltline.Editor.FieldChecks.Verify();'
unity command build run --target StandaloneOSX --output-path Builds/Siltline.app --confirm true
```

The simulation checks are also available under **Siltline → Test FOB Alder**.
They run on independent simulations. Player capture is limited to explicit
`-batchmode -siltline-smoke` runs, with optional `-check-overview` for the
command chart and frame samples, or `-check-motion` for the first platoon's
crossing. No player automation runs in a visible session.

## Original artwork

`Art/Siltline.blend` contains the editable, full-size models with packed textures.
Each foot role has one weighted mesh, a 13-bone armature and a Blender action
with 12 marked takes. Select a rig and scrub frames 0–496 to see them. The Unity
importer splits its FBX timeline using `Assets/Editor/Motions.json`.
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
