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
Each adds 90 supplies, 12 people and up to 360 ammo. Deliveries never dispatch troops.

**Replacements.** An idle, depleted foot unit can take on a new recruit after
10 quiet seconds together at an active FOB. A satellite needs a working supply
link. The fallen member must have been recovered and reported first. Each arrival
uses one person and that role's per-member supply cost, rounded up. The recruit
starts at zero experience; the fallen member stays in the unit's history.

**The resident force plays by the same rules.** It has its own FOB, crew, diggers
and trucks from the east edge of the map, and builds through the same placements
you use: a barracks, a trench line, an MG nest, a motor pool, sandbags, a bunker, a
forward base, a clinic and a watchtower. It recruits from what it has built, mans
its gun pits, holds a building near the crossroads, and marches on FOB Alder once
three groups are ready, falling back when the attack loses most of its strength.
It counts outstanding orders when planning, budgets for major purchases, and can
prioritize specialists in response to recent reports, medical support after losses,
extra capacity when full and more deliveries when it has a surplus. Production
uses the same queues, buildings, times and prices for both sides.

**Buildings can change hands.** An uncontested capture takes 20 seconds. A
captured producer stops work and refunds its orders; retaking it restores service.
Losing every FOB ends the match. Both main FOBs are known from the start; any other
building shows only after one of your people has seen it. **O** frames FOB Thorn.

**The sidebar on the right is the command panel**: base name and comms, supplies,
people and the next truck, the district chart, and five tabs of cards (Base,
Defence, Inf, Ground, Air/Log). Each card shows the rendered model, its price in
supplies and people, and why it can't be had right now. The roster of every unit
is at the top left; the selected unit's card is at the bottom left, with its fire
teams, each person's rank and what they are doing.

**Everything is built by hand, by anyone on foot.** Pick a building card (or press
**Z** and a number) and a translucent footprint follows the cursor, green where it
fits and red where it doesn't. The arrow shows the front. **Q/E** turn by 15°,
**R** turns by 90°, or drag away from the placement point to choose a facing.
Release to place it. The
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

**Adapt a building:** Choose a Base card marked **ADAPT** and click a farmhouse,
mill, barn or hangar. On empty land the same card builds a new facility.
Hover first to see the conversion cost. A crew does the work on site; you can
still occupy or fortify the building. Each shell can host one service. Conversion
uses 55% of the normal labor, one person and half the supplies rounded up.
The clinic becomes a makeshift medbay for 33 supplies, the depot costs 40,
the radio station 30 and the bunkhouse 35. Losing the building disables its service.

| Building | Cost | What it does |
|---|---|---|
| Forward base | 125, 4 people | Musters engineers, scouts and medics; three more unit slots, its own supply road and truck; the first two improve company comms |
| Barracks | 90, 2 people | Trains light platoons, guards, AT and MANPADS teams; two more unit slots |
| Motor pool | 110, 2 people | Builds tanks, IFVs, AFVs, carriers, diggers and support trucks |
| Helipad | 100, 2 people | Launches quadrotors and the tiltrotor |
| Clinic | 65, 2 people | Casualties nearby recover far faster |
| Supply depot | 80, 2 people | Receives ammo by truck from the main yard; distributes it locally |
| Radio station | 60, 1 person | Speeds up messages for units within 65 m |
| Bunkhouse | 70, 2 people | Adds two unit slots without a training queue |
| Watchtower | 45 | Four people on a 4.6 m deck see much further |
| Bunker | 70 | A dug-in, roofed post for five, already at full fortification |
| MG nest | 35 | A sandbagged gun pit for three |
| Sandbag wall | 2/m, drag | Cover on both sides; people vault it, vehicles can't cross |
| Wire | 1/m, drag | Stops people on foot; vehicles roll over it |
| Tank traps | 3/m, drag | Stops vehicles; people walk through |
| Trench | 2/m, drag | Zigzags and joins nearby trenches; cover for anyone inside |

**Recruiting** uses the building that trains the unit: **R** raises the recruit keys
on the Inf tab (including AT and MANPADS). Press **R** twice for Ground or
three times for Air/Log. Then a number buys that card;
clicking a card does the same. Units muster beside the nearest building of that kind
and wait for orders unless you set a rally point with **G**. Click a FOB label or its
chart square to make it the active muster base.

**Ground:** the heavy tank is slow and durable. The Badger IFV can distribute
its 120-point reserve while parked. The Swift AFV provides mobile radio support.
All three use the motor pool's production queue.

**Production** reserves supplies, staff and one unit slot at order time. Each
producer works through up to four orders in sequence; separate buildings work
in parallel. Orders take 9–38 seconds of game time. If there's no space to muster,
the finished unit waits. Right-click its purchase card to refund the last matching
order. Losing a producer refunds unfinished orders. A completed order blocked
by housing or exit space retries for 30 seconds and then refunds both resources.
New units wait at the producer
unless you've set a rally point.

**Supply truck or convoy truck?** A supply truck is a controllable field unit.
It carries 360 ammo and distributes it while parked; park at a stocked FOB to
refill it. Crew members draw from their section's reserve when close enough.
The unit panel shows remaining stock and each person's ammo. A forward FOB's
automatic truck carries up to 120 ammo from the main yard and credits it on arrival.
An ambulance provides mobile recovery, and a parked workshop speeds local
construction by 35% without stacking.

Convoy trucks join the permanent delivery schedule instead. Each takes 30 seconds
and three people. The three upgrades cost 150, 225 and 300 supplies and shorten
the interval from 45 to 36, 31 and finally 28 seconds. A truck already scheduled
still arrives on its original deadline. The fleet doesn't use field unit slots.

**Right-click a house, barn, mill, hangar, ruin, bunker, MG nest or watchtower** with
infantry selected to hold it. People walk in through the door to a post at each window; anyone over the
building's capacity takes cover outside. From a window they see further and are
harder to spot. Engineers also enter on ordinary right-click, without spending supplies.
With engineers selected, **Option/Alt + right-click** explicitly starts fortification.
The crew pauses work under pressure and resumes after a quiet interval.
The first visit costs 35 supplies and a second visit shores and boards the windows; each
visit also repairs damage. Fire from anyone who can see an occupied building wears it
down. Damage spreads from the initial break, closing spaces as integrity falls
below 75%, 50% and 25%. Occupants leave failing areas before final collapse.
There is no additional automatic injury for everyone in the building.
Any other order walks the garrison back out; wounded who cannot walk are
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
Casualties can be hurt, down or permanently dead. Severe or repeated injuries
can be fatal, and unattended downed people have a limited recovery window.
Medics can carry casualties to care and bring the fallen home without reviving them.
The roster and radio log use received reports, so loss counts can lag the scene.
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

`CommandPost` holds dated copies of reports. `Commander` plans routes on a copy
of the starting terrain. It uses its own stock, facilities and capture warnings,
public scenery damage and received reports. It learns of new opposing bases by
radio. A hidden construction plan cannot pull the other side's trench preview
toward it. The live world still validates placement and movement.
There is no player-side automatic commander,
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

Pan, drag or rotate to take over from a camera glide. Zoom and drag use the
terrain point beneath the pointer. Switching windows cancels camera input;
press held keys again after returning. The player log separates focus gaps
from active frames and records slow frames while steering.

`-siltline-bench` runs a scripted mid-game battle through four camera passes.
The separate simulation benchmark times 1,200 mid-game and 2,400 crowded ticks.
It reports net managed heap change, not allocations per tick. A tick does not
include rendering or input; these timings cannot establish playable frame rates.
Numbers from previous builds do not describe the current mixed-traffic simulation.

```sh
unity run . -- -nographics -executeMethod Siltline.Editor.FieldChecks.Run -check Bench
unity run . -- -nographics -executeMethod Siltline.Editor.RoadChecks.Run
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
`interior.py` furnishes the farmhouse, mill and barn: partitions, stairs and three
furnishings per floor (`<Model>_Rooms0..2`, one shown per building, drawn only with the
roof lifted or close up). Its floor plans mirror `Structure.Rooms()`, and the bake fails if
furniture blocks a soldier's way to a window or the spot beside it where they keep low.
Two-storey houses repeat their shell, glass, sandbags and boards as `<Model>_Upper_*` parts,
which the game cuts away to show the ground floor.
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
