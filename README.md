# Holdfast

An original RTS set in the Alder valley, surrounding uplands and Red Salt desert in 2027.
Play solo or with up to four players in desktop LAN co-op or versus.
[VISION.md](VISION.md) describes the wider game. Each battle is a live skirmish
between FOB Alder and FOB Thorn. Choose the objective before deploying.

## Play

Start with **Learn to play** on the title screen or open the [player manual](MANUAL.md).

On the development Mac, **Play Holdfast** opens `Builds/Local/Holdfast.app`.
**Play Siltline** still opens the earlier game.
To play from source, open the project in Unity **6000.7.0f1**, load
`Assets/Scenes/LowWater.unity` and press Play. The scene generates the field
at runtime. The imported art is included; you don't need Blender to play.

### Free Towns

Choose **Single player → Free Towns** in any mode. Solo play remembers your
choice. In LAN play the host picks the faction for FOB Alder. If Alder is
Free Towns, FOB Thorn fields Union.

The Free Towns start with an extra Dorna pickup and convert buildings 25% faster.
**Infantry** offers Volunteers, Rescue crew, Road workers, Town guard,
AT team, Survey crew and Rangers. Research **Heavy infantry** and
**Anti-armor** for AT teams to counter enemy tanks. **Aerial scouting**
opens the Recon branch and unlocks Survey crews.

**Vehicles** offers the utility pickup and excavator. **Support** offers
the supply truck, convoy upgrade and command bus.

Order a **Command bus** (Branik Command) from **Support**. It carries 90 stores and
speeds up messages within 50 m when parked. The mast folds while driving
or assigned to a supply route. You can assign the bus to a route yourself.
Automatic dispatch leaves it in place.

In Town Control the Free Towns start with a second squad of volunteers.
Open the map with **M** and choose **Ring the bell** beside a flag your
infantry hold uncontested. Six volunteers arrive on the next delivery.
The flag turns neutral and stops scoring unless you park a Branik Command
inside the circle first. With the bus there, choose **Ring & keep** to
continue scoring. Only infantry can hold the flag. Each town answers once
per battle.

### Mutual aid

As the Free Towns, press **K** to change one scheduled delivery. Choose
**More people** for 4 extra people and 80 fewer supplies, or **More supplies**
for 60 extra supplies and 3 fewer people. Compare the totals with **Standard**
before you book. Without a booking the regular truck brings the standard load.

On every map a district bus carries the extra people by road and a logging
truck carries the extra supplies. In Frostmill, select **Rail** for a passenger
coach or freight wagon. A shunter pulls the car and a truck covers the last
leg to the yard. Switching routes keeps the load and arrival time.

Change or cancel a booking until dispatch. Once a delivery is on the way,
**Aid** shows the next delivery you can book. Select **Locate** to see the
incoming vehicle on the map. Hover over a vehicle preview to see its
building, crew and kit. Field units still come from **Recruit**.

In LAN co-op, your partner can change the same booking. If they change it
first, review the new load before trying again. **Show** returns to the
booked vehicle without changing the order.

### LAN co-op and versus

Open **Local multiplayer** on the same desktop version on each computer. Games appear automatically on the local network. Press **F5** to rescan, or use **Copy address** in the host lobby and **Paste** on a guest computer.
The host assigns up to four players to FOB Alder or FOB Thorn. Play on one
side against the AI or split into opposing sides for versus.
See the [player manual](MANUAL.md#lan-co-op-and-versus) for hosting, joining,
choosing sides and reconnecting.

Allow Holdfast on your local network. Games use TCP port 47621 and discovery
uses UDP on the same port. Browser play is solo only.

### What's new

On desktop, the release notes open once per installed version. Choose **What's new** on the title screen or press **N** in **Updates**. Select a topic or use
the arrow keys to read the changes. **Esc** returns to the screen you came
from. The notes ship with the game and are available offline.

### Desktop updates

Mac and Windows builds check for newer public versions at launch and offer **View update** on the title screen. Open **Updates**
on the title screen to see the download size, pause or resume a download, or
turn on automatic downloads. The menu shows transfer speed, estimated time
remaining and automatic retries. If the connection stays down, resume later.
The updater checks for an existing verified download first. Otherwise it
chooses the fewest remaining bytes across a patch, the compressed full
game and the ZIP. If installed files have changed, choose **Download**
for a full copy. A local installation error leaves the verified download
ready to try again.
**Install and restart** checks the package again, backs up the current game
and starts the new version. Back cancels preparation.
Every computer in a LAN game needs the same build. Copies without
the Updates menu need one manual upgrade from the
[releases page](https://github.com/izadoesdev/Siltline/releases/latest).

### Solo play

Choose **Single player** to pick a district. Four measure 640 × 512 metres.
Red Salt covers four times that area. Both starting bases
have a 60 metre building radius. Leave the short supply road to the nearest
map edge open for deliveries. Every battle and rematch opens over FOB Alder
with the camera facing FOB Thorn.

- **Alder Reach** starts in the northwest. Six crossings link the west bank
  to orchards, farmland and the eastern mill. The rival starts in the southeast.
- **Frostmill** starts in the southwest. Four road bridges cross the reservoir
  narrows. The railway runs through Station and the freight yards. Its viaduct
  carries rail only. The rival starts in the northeast.
- **Dry Hollow** starts in the southwest. Oblique ridges divide the grassland,
  with a saddle in the middle and four enterable buildings across the district.
- **White Basin** starts on the north rim. Two passes and an outer road connect
  the snowy shelves around a low central bowl. Only two buildings are enterable.
- **Red Salt** measures 1,280 × 1,024 metres. West Wells and East Gate flank
  the salt flats. The outer roads lead to Quarry and Kilns. Several routes
  converge at Salt Market, the central objective in Town Control.

Dry Hollow and White Basin are open districts. All five flags stand outside
buildings. The contours on the chart show where the ground rises and dips.
Both main FOBs provide research and two extra unit slots from the start
(ten in total). Deliveries, staffing costs and the research tree stay the same.
Losing the main FOB removes those services until you retake it.

Set starting supplies for both sides (100, 200 or 300)
and, for timed modes, choose 5, 10, 15, 20 or 30 minutes. **Deploy** starts the clock.

- **Town Control** (default) — Hold flags and reach the [point goal](#town-control) with a lead. The default is 4,500 points. There is no time limit.
- **Conquest:** Take every enemy FOB. There is no deadline.
- **Holdout:** Keep FOB Alder until time expires, or take all enemy FOBs early.
  Losing Alder ends the battle even if you hold other bases.
- **Breakthrough:** Take FOB Thorn by the deadline, regardless of other enemy bases.

Infantry take an unopposed FOB in 20 seconds. With defenders present,
you need at least twice as many people in the yard. At exactly two to one
it takes a minute. A larger majority takes less time. Bringing back enough
defenders reverses progress. The same rules apply when retaking a base.
Other sites still require uncontested control. Town flags keep their own rules.

In the three base modes, losing all your FOBs is a defeat. Captures resolve before the clock;
a simultaneous loss of your required base takes priority. The result screen
shows why the battle ended, losses and both radio logs. Rematch repeats the setup.

**Esc** opens the pause menu. If a tool, panel or selection is active, Esc
cancels it first. **Menu** at the top right opens the pause menu
directly. Choose **Settings** or **Field guide**, then press Esc to return
to the menu. Esc again returns to the field and keeps any manual pause.
Use the up and down arrows to move through the main menu, pause menu or
settings categories. Enter opens the selected menu item. Restarting or
leaving a battle requires confirmation.

Use the buttons at top right to open **Units**, **Build**, **Recruit**,
**Support**, **Map**, **Research** or **Radio**. With the roster hidden,
**Home** replaces **Units**. To return to the field, select the highlighted
button again, use **Close** or press Esc.
Press **Z** to cycle building tabs. **R** cycles through **Infantry**,
**Vehicles** and **Support**, then closes the panel.
Use the numbers shown on the cards. While placing a building, **R** turns it
90 degrees. Press **Esc** to cancel placement before opening Recruit.
Open **Details** on a unit card to find **Focus** and **Follow**.
Select a name to inspect a person and **Unit** to return.

**Space** or the **Pause** button stops the clock for orders. Choose **0.5×,
1×, 2×, 3× or 4×** beside the clock, or press **[** to slow down
and **]** to speed up. While paused, the underline marks the speed you'll
resume at. Period returns to 1× or, from 1×, uses the saved fast
speed. New matches start at 1×. Open **Settings** from the title or pause menu.
Pick a category on the left and hover over any row for details. Changes save
locally. Reset only affects the named category. The last deployed setup is remembered separately.

**Settings → Effects → Lighting** defaults to **Day cycle**. A match opens at
07:00. Daylight lasts eight minutes and night lasts four at normal speed.
The local time beside the objective follows pause and match speed. Visibility and
combat rules stay the same. Choose **Moonlight**, **Afternoon**, **Overcast**
or **Golden hour** for a fixed look.

### Town Control

Choose 2,400, 3,600, 4,500 or 5,400 under **New battle → Point goal**. Holding three towns
without interruption takes 13:20, 20:00, 25:00 or 30:00 respectively, plus the time
to reach and capture them. The point goal is saved separately from time limits.

Both sides start with an extra six-person infantry squad. Each district has five flags,
including a central flag about the same walk from either base.
Open **Towns** or **Flags** beside the score, or press **M** for the map.
Click a name to look at it. Select a squad and right-click the name to send
it there. The circle on the ground shows the 20 m boundary. Check the flag
label for **Yours**, **Rival** or **Neutral**.

The forecast above the flags shows who would win and how soon if the
current scoring rates hold. It accounts for empty flags expiring. It
updates as control changes and makes no assumptions about incoming units.
Each flag counts down the current step, including neutralizing a rival
flag before capturing it. An unopposed takeover of one of your flags
raises an alert as soon as you stop earning points there.

- One mobile person on foot inside the circle is enough, including inside a
  house. Vehicles, incapacitated people and evacuees don't count. More people
  don't speed up capture.
- Hold a neutral town alone for 20 seconds. To take a rival town, first spend
  20 seconds neutralizing it, then 20 capturing it. When both sides are
  present, **Contested** freezes progress and stops scoring. An unfinished
  claim recedes one second per second when abandoned or pushed back.
- Each town pays one point per second starting the second after capture.
  An empty town scores for 45 more seconds before going neutral. Watch the
  amber countdown and send infantry back to renew it. An enemy in the circle
  stops scoring immediately. Both sides score together. If both reach the
  goal in the same second, the higher score wins; a tie plays on until
  someone leads.
- The two original FOBs always stay open for recruits. Other buildings can
  still fall, but only points win the match. Rematch resets all flags and points.

### Difficulty and settings

Choose **Easy**, **Regular** or **Veteran** under **Difficulty** in New battle.
The rival reviews its field plan every 10, 7.5 or 5 seconds and takes 2, 1 or 0
seconds to respond to reports. Both sides start with one excavator on every
difficulty. Radio reports, purchasing cadence, deliveries, prices and dispatch
times stay the same.

- **Video:** window mode, output resolution, refresh rate, frame cap or VSync,
  3D render scale and a performance overlay. Detailed mode averages FPS, frame
  time and simulation CPU time over half a second. Windowed and borderless modes
  use the desktop refresh rate (change it in macOS Displays). Selecting a
  hardware refresh rate requires Windows exclusive fullscreen.
- **Graphics:** Low, Medium, High and Ultra presets control texture quality,
  shadow resolution and distance, scenery draw distance, vegetation
  density and particles. Custom settings do not change gameplay or unit visibility.
- **Effects:** lighting, post-processing, bloom, brightness and contrast.
  Bloom and color adjustments require post-processing.
- **Audio** has mute and master volume, plus separate levels for combat, effects,
  radio voices, selection, orders, errors and battle cues.
- **Camera:** pan, rotation, zoom, Shift boost, scroll direction and zoom target.
- **Controls** covers double-click timing, box selection and Ctrl/Cmd-click orders.
- **Interface** covers HUD size, menu motion, opening tips, tooltips, roster,
  radio popups, message duration and elapsed time. Timed objectives keep the countdown.
- **Gameplay** controls start paused, pause on focus loss and fast-forward speed.
- **Settings → Gameplay → Fog of war** is on by default. In solo play, turn it off
  at the title or during a match to see enemy units and bases live on the field and map.
  This saves locally. Both sides keep their normal sight, targeting and radio reports.

**Start with one FOB, four engineers, one excavator and one loaded supply truck.** Town Control also
starts you with one six-person infantry squad. By default you have 100
supplies and no unassigned personnel. A separate convoy unloads 15 seconds in, then every 45 seconds.
The first delivery brings six people, enough for one rifle squad. On Alder Reach, Frostmill and Red Salt,
staffing a research lab leaves four available. Each later truck brings three people. Researching **Volunteers** adds one person per truck.
New units, building staff and casualty replacements draw from that same pool.
Each truck also brings 90 supplies and up to 360 ammo. Deliveries never dispatch troops automatically.

**Recruit infantry** — After the first delivery, press **R** then **1** on
the Infantry tab. The squad costs 85 supplies and 6 people. After 16 seconds the
six walk in from the edge of the map and gather near your starting FOB.

## Building and recruiting

Choose a FOB, then order infantry, ground vehicles or support units. Each FOB
handles four orders in sequence and works independently. **Scheduling**
raises that limit to five. A forward FOB adds three unit slots, or four
with **Base annex**, and sends teams out from its own perimeter. **G** sets
a rally point for new arrivals. Changing FOBs leaves existing orders at their
original base. Extra convoy trucks always come from the main FOB.

Each vehicle card orders one model. Click the card or press its number key.
For Union and Frontier, **Vehicles** lists the tank, infantry support vehicle,
radio relay, carrier and excavator. **Infantry support**
carries 120 stores and **Radio relay** speeds messages within 35 m.
Open **Support** beside **Recruit** for supply trucks, ambulances, workshops
and convoy trucks. The **Support** tab under **Recruit** opens
the same panel. A supply truck carries 360 stores. Use the separate convoy
card for scheduled deliveries. [Free Towns](#free-towns) have a smaller roster.
Union and Frontier have a Reaper Drone card that opens Recon research until
they unlock flights.

Field units reserve supplies, people and a unit slot. Convoy trucks use supplies
and people without taking a unit slot. Flights spend supplies on dispatch.
Right-click a unit card to cancel your last matching manual order.
Manage automatic staffing at the outpost or medbay that requested it.
Losing the dispatch FOB or destination outpost refunds
unfinished orders. If an exit is blocked or housing runs out, the FOB tries
again for 30 seconds before refunding the order.

**Base** offers a forward base, an outpost and a medbay. On Alder Reach,
Frostmill and Red Salt it also offers a research lab. **Defence** has four lines
you can draw on the ground. Trenches take only work time. Sandbags, wire
and tank traps cost supplies per metre. Click a house to fit a medbay, depot, radio station or
bunkhouse for one person and half the usual supplies, rounded up.
A research lab and a bunkhouse each add one unit slot before upgrades.
**Shelter frames** adds 30 percentage points to the work rate when converting
a building into a bunkhouse. It stacks with **Refitting**.

Green marks a valid order. Red shows what is blocking it. For a building,
look for a second, green outline nearby. Hold **C** to preview that site and
click while holding **C** to use it. Release **C** to return to the cursor.
**Find open ground** moves the camera without spending supplies.

The small map shows construction limits while you build. A lab or medbay
needs a base area. The main FOB reaches 60 m, another FOB 50 m, a depot or
outpost 28 m. Other work also fits within 30 m of a friendly unit. Nearby
FOBs and outposts connect to trenches where the ground allows. Hold **V**
to place the building alone. Press **T** and click two points or drag to
extend a trench.

An **outpost** has twelve seats in a trench ring. It starts empty.
Right-click the finished outpost with a team selected to send it there.
To order new teams, choose **Add** before or during construction, or
**Request** once the outpost opens. **Request & wait** saves the request
until the base can queue it. Each team costs one unit slot. The base
starts queuing planned teams five seconds after construction and charges
for each as it enters the queue.

An incapacitated occupant keeps their seat but cannot cover a shift.
If nobody in a requested team can serve, the base orders relief when
there are enough free seats. Recovery before dispatch refunds that order.
The base replaces requested teams at full cost. **Cancel request** ends
an unpaid request. **Stop & refund** cancels a queued team and returns the
people and supplies. **Stop cover** ends replacements and recalls the team the base sent.
It leaves teams you sent yourself in place. Giving a requested team another
order also ends replacements. Sending your own team of the same type
refunds a queued order. Hold keeps the seats and stops post duties.

A staffed outpost below its stock goal sends one runner to collect
supplies from an available base or depot within 260 m. A paused road
stops new automatic truck trips. Trucks already on the road finish
their trip. Runners can still walk a paused route.

A **medbay** treats wounded people inside its ring once they are out of fire.
Treatment pauses during a takeover. Open the medbay to see patient progress
and recoveries. **Send here** orders a whole group back for treatment.
Incapacitated people need someone to carry them.

**Request medic team** trains a squad at the FOB and sends it to the medbay.
The order waits through shortages and replaces lost teams at normal cost.
Cancel training for a refund. Cancelling a dispatch stops the trip, including
retries on a blocked route. A medic already treating someone finishes care.
Giving the squad a direct order ends automatic cover. A medbay works without
a dedicated squad.

## Map views

Pull back to the district view to see control fade in on the terrain and
minimap. It stays visible all the way out. Choose **Keep control visible**
to see it up close too.
The **Control** tab shows the same estimate. Mint marks friendly ground,
coral marks enemy ground and amber marks contested ground. Neutral ground
stays clear.

The estimate uses known bases, towns held by either side and the last
30 seconds of unit reports. Claims remain when a unit moves away. Live opposing reports contest the ground, and the last uncontested owner keeps it if both sides withdraw. Control extends farther along roads. Steep slopes
and trees limit its reach, and rivers block it except at bridges. Inside a
capture circle, the flag takes precedence, even when neutral. The overlay
has no effect on building placement, visibility or scoring.

Select **Control** or **Supply** below the minimap or press **M** and use
the tabs. In **Control**, hover to inspect reports within 60 m or click
a town to focus on it.

Field overlays appear only in select mode. **Keep control visible**
pins the colors as you zoom in. **Show supply on the field** replaces
control with supply routes. Choose **Unpin control** to restore automatic
zoom behavior. Use **Remove field overlay** to unpin supply routes.

Choose **Send truck** on a unit or outpost to start a repeating delivery.
**Freight 01** starts with 360 stores. A free truck and pickup are chosen
automatically. Click **Route** to inspect the trip. To send a specific truck,
select it and right-click a friendly team or supply destination on the field.
This replaces its current assignment. Trucks on Hold stay out of automatic picks.

Infantry cards count each mobile member's personal supply plus the shared
reserve, using the latest reports. The small bar on each soldier shows their
own share. The team draws from its reserve every half second when within reach.
Supplies on a truck stay separate until it parks and transfers them.

**Supply** opens on the most urgent shortage without a truck. Click
**Send** to start deliveries. The driver chooses where to load on each
trip and parks at a delivery bay to transfer stores. If the destination
is contested, the driver waits farther back. A team can walk back to
collect stores there. The truck resumes once the area stays quiet.

**Trucks** shows each vehicle's cargo, job and reason for waiting.
**Detach** ends the job and frees the truck once it stops. **Hold (X)**
ends the job and keeps the truck out of suggestions. Neither discards
its cargo. Select a held truck to send it out again.

Dashed lines show truck routes. Thicker ivory dashes and moving arrows
show the selected truck's route to its next stop. Solid lines show
automatic roads. An incoming load appears separately until it unloads
and the next report arrives. Construction supplies and recruits arrive
separately at the main FOB.

* **Track** follows the selected truck. Click the destination header or the
  arrow at the edge to see the whole trip.
* Scroll or use **+ / −** to zoom. Drag the ground or use **WASD** to pan.
  Click the district inset for the whole map or **Fit network** for your
  sites and groups. Closing Supply returns to your field camera.
* **Coverage** shows where stocked sites and loaded, parked trucks supply
  nearby units. **All labels** adds names and reserves for healthy groups.

## Research

Press **U** to browse **ten branches** with 77 studies for Free Towns
and 91 for Union and Frontier. Start with infantry,
medics, engineers, excavators and supply trucks. Free Towns can also recruit
Rangers and order a command bus without research. Choose a locked unit
to highlight its next study. With the lab idle, the tree shows the remaining
RP, study time and expected wait if you earn no more combat rewards.

Click the study you want to queue it and any missing prerequisites in order.
You can plan before you have a lab or enough points. **Auto** fills idle time
after your queue finishes, choosing the lowest RP cost and then the shortest
duration. Selecting a goal yourself always takes priority over the next auto pick.
Remove a queued step to drop the goals that need it. **Clear** removes waiting
work and turns off Auto while the current study continues.

On Dry Hollow and White Basin, the main FOB has a lab. On Alder Reach,
Frostmill and Red Salt, choose **Build research lab** inside a base area. It costs
90 supplies and two people. Each enemy killed earns **1 RP** and each enemy
vehicle destroyed earns **3 RP**, even before you have a lab. A working lab
earns **1 RP every 75 seconds** while you play, including during research.

The rival starts with zero RP and five basic unit types available.
It has to earn its own points, hold a lab and finish every prerequisite.
The post-match report shows each side’s completed studies and RP earned
and spent. The rival’s progress stays hidden during the match.

Both sides study **one project at a time**. You spend the RP when you start
and get the benefit when the timer ends. Close the tree to keep playing.
Reopen it to check progress or cancel for a full refund. Cancellation discards
the time spent, disables Auto and pauses unrelated queued studies until you
press **Resume queue**. Extra labs provide backup. Losing your last lab pauses both
clocks until you retake it or build another. Completed studies last all match.

**AT teams take two studies and 3 RP.** Heavy infantry takes 35 seconds
and Anti-armor takes 40. With RP banked, both finish in the same 75 seconds
as Carriers. Auto research now puts Anti-armor third.

**Union and Frontier can unlock heavy tanks in five studies for 21 RP.**
Follow Carriers (3 RP), Relay vehicles
(3), Tracked IFVs (4), Heavy haul (4) and Heavy armor (7). With the points banked,
these take 9 minutes 35 seconds. With lab income alone, starting each study
as soon as you can, carriers unlock after 5 minutes and tanks after 29 minutes
15 seconds. These times start when the lab opens. Order the unit separately
at a FOB and allow time for dispatch and travel.

| Branch | First study | What you can work toward |
|---|---|---|
| Infantry | Heavy infantry | AT teams, faster recruiting, extra unit slots and less fatigue. Union and Frontier also get mortars. |
| Armor | Carriers | Lower vehicle costs, faster dispatch and longer relay range. Union and Frontier also get relay vehicles, IFVs and tanks. |
| Recon | Aerial scouting for Free Towns, Snipers for Union and Frontier | Drone teams and quicker reports. Union and Frontier also get marksmen and the Reaper Drone. |
| Engineering | Field engineering | Faster digging and base construction. Union and Frontier also get workshops. |
| Logistics | Dispatch | More supplies, volunteers, bigger shipments and cheaper convoys |
| Medical | Triage | Faster treatment and replacements. Union and Frontier also get ambulances. |
| Personnel | Rest rotations | Better rest, training and lower recruiting costs |
| Signals | Signals | Wider radio coverage, faster orders and stock reports |
| Fieldworks | Bagging crews | Faster fortification, building conversions and site preparation |
| Bases | Scheduling | Larger queues, more housing and stronger supply roads |

## Automatic construction

Idle engineers handle both field defences and base buildings. Excavators take trenches
or help level sites. Dispatch checks queued work first and revisits availability
once a second while work remains. After a move, an idle crew can take automatic
work once 45 seconds have passed since the order. **Hold** lasts until you
give that crew another order. Other available crews can still take the plan.
Crews posted inside a building stay there after work until you reassign them.

**Hold (X)** clears queued work and ends a truck's assigned route. A stationary drone team continues
its local patrol. The roster shows **Holding** once the team confirms the
order and settles. Hover the team for its last reply.

New orders travel by radio. A team keeps doing its current job until the
replacement arrives. An older order still in transit cannot start after
you replace it. If a replacement falls through before the team accepts it,
the map shows the previous order and route again.

Shift-right-click a plan to queue it once. Cancelling the first plan
keeps the next job in line, even while the first order is still on the
radio. Press **X** to clear the whole queue and hold the crew in place.

If a crew can't reach a site, it reports the problem and leaves the plan
open for another crew. Automatic dispatch waits a minute before sending
the same crew back to that site. Each site has its own timer. You can
reassign or queue that crew sooner. If an excavator can't follow a trench,
another crew can finish the remaining stretch.

Passing traffic and new construction plans leave units on **Hold** in place.
If the ground under a unit becomes impassable, it moves to the nearest
open spot. Teams crossing a planned site keep their destination.
If work finishes or you cancel it, crews still on the way stop and
can take their next assignment.

A team waiting to retry a blocked route shows **Held up** and keeps
its route on the map. Pausing or detaching a truck stops these retries.
A truck that has to park short of its destination reports the remaining distance.

## Controls

See the [player manual for all controls](MANUAL.md#controls), or press **F1** and choose **Controls**.

## Platform releases

With the Mac IL2CPP, Windows Mono and Web modules installed, run
`SILTLINE_PRIORITY=1 python3 Tools/siltline.py build --release --platform mac`
and `python3 Tools/siltline.py package mac`. Repeat with `windows` and `web`.
`Builds/Platforms` contains the unpacked Mac, Windows and Web games and
`Siltline-<platform>.zip` archives. Keep the Windows executable with its
data and runtime folders. Run `python3 Builds/Platforms/Web/serve_web.py`
and open http://127.0.0.1:8080/ in a WebGL 2 desktop browser.

For repeat releases, use `--reuse` on both steps from the first run:

```sh
SILTLINE_PRIORITY=1 python3 Tools/siltline.py build --release --platform windows --reuse &&
python3 Tools/siltline.py package windows --reuse
```

Substitute `mac` or `web` as needed. Matching inputs and player files skip
Unity; a matching verified ZIP skips compression too. If packaging reports
stale files, rerun both steps. Rebuilds with `--reuse` keep the last player
in place until success. Modified or untracked old output is saved under
`Builds/Platforms/.previous-*` for manual removal after verification.

Add `--small` on the Mac to repack the same desktop game as a smaller
`.tar.xz`. With `--reuse`, unchanged archives skip compression. The
filename includes the first 16 characters of the ZIP's SHA-256 digest.
Keep it intact so the updater can match the two files.

On Mac, the updater tries filesystem compression for newly unpacked
game data. It keeps a compressed file only when its contents match and
it uses less disk space. For a manual install on APFS, you can also
store a compressed copy of the app.
From the folder containing the extracted app, choose an empty destination
and run the following with Apple's built-in archive tool.

```sh
mkdir Small && aa archive -D Siltline.app -a raw | aa extract -d Small -afsc lzfse -afsc-all
```

The copy in `Small` uses filesystem compression. Compare disk usage with
`du -sh Siltline.app Small/Siltline.app`. The file lengths stay the same.

For desktop updates, pass the previous published ZIP for the same platform
when packaging the new build. Keep that ZIP outside the output folder.

```sh
python3 Tools/siltline.py package mac --reuse --small --previous Builds/Release111Final/Siltline-mac.zip
python3 Tools/siltline.py package windows --reuse --small --previous Builds/Release111Final/Siltline-windows.zip
```

With `--reuse`, the packager can skip building the patch when both ZIPs
and the patch still match their recorded SHA-256 hashes. Replacing the
previous ZIP with a different build of the same version invalidates the patch.

Upload the ZIP, the matching `.tar.xz` and any `.update` reported by that
command to the same GitHub release. The updater checks the installed
version and the ZIP's digest, then verifies the selected file independently.
The packager omits unchanged resources and splits changed Unity resources
into blocks. It sends each missing block once, even when it occurs in several
places. The installer rebuilds both resources in staging and verifies their
SHA-256 hashes before replacing the game. The packager skips a patch
that would be as large as the ZIP. Clients through 1.1.0 use the ZIP.
Version 1.1.1 also understands patches. The new updater can use the
`.tar.xz` when the system supports it.

## Reports and decisions

The roster and command map show the last reports received. A gold order is
awaiting acknowledgement. Enemy markers stay where the sighting was made,
age into question marks and disappear. Click a name on a unit card to see
what that person has observed or heard from others.

Open **L** and choose **Show** beside a report to visit the recorded
location. **Older** and **Newer** browse the last 24 dispatches. The age
on a delayed sighting counts from the observation. Moving units may
have left the area by the time you look.

Press **N** repeatedly to cycle through urgent reports with locations.
A new alert takes priority on the next press. **Shift+N** returns to
the view and zoom you had before the first jump. These controls work
while paused and keep your selection and orders intact.

The resident commander groups important reports and reacts after the
[difficulty setting's delay](#difficulty-and-settings). It plans spending
and production every five seconds on all difficulties. The
commander in Town Control assigns squads to towns, leaves guards and responds
to challenges using the same public flags and its own reports. When the flags
stay quiet, it can request another squad through the regular queue. If everyone
is still tied to a scoring town, one squad can move on to a new objective.
The radio log calls out towns reclaimed after going neutral and scoring that
resumes after a sustained contest. In base modes
it expands through checkpoints and builds posts. Both sides
use the same construction, recruitment and delivery rules.

When the resident commander attacks with two groups, it fights by fire and
flank: one group goes to ground where it can see the objective, at rifle range,
and fires on it; the other swings round the outside to come in from the side,
out of the defenders' sight where the ground allows. Only then do both go in.

## Sight, fire and sound

In open ground, most units spot a standing character at about 130 m.
Vehicles see 145 m, the marksman's teammate 170 m, and the
marksman 220 m. The marksman's dashed ring shows the shorter 190 m
action range. Someone crouched, prone or dug in is seen only
closer, and anyone firing much further. Rifles reach 80 m and machine guns
100 m, but hits fall off steeply with distance, so long-range fire mostly
pins people down.
The field shows every enemy in plain sight of any of your people. Each of
your people still acts only on what they notice themselves. An enemy who
drops out of sight stays still at the last seen position for 1.25 seconds
and fades away by four seconds. The figure gives no updates on hidden movement.

Look for green woodland fabric, flared helmets and paired orange armbands
on the rival's infantry. Their vehicles have their own bodies and names.
Hover an individual enemy report to see which unit was spotted and when.
The Veles IFV and Sova relay fill the same roles as the Badger and Swift.
Look for the Sova's round dish and the Veles's low bow and twin rear doors.
The rival's supply trucks carry exposed crates behind slatted sides.

Select a drone team to see the patrol route around it in white dashes.
The solid circle moves with the drone and shows its 144 m
scouting radius. Small rings mark contacts in view. **Find drone**
frames the scouting circle.
**Find report** takes you to the last reported position. Check its age on
the card. Moving the team recalls the drone. It launches again when the
team stops outdoors.

Infantry pause to aim, then continue along their route. A **Run** order
keeps them moving. Vehicle turrets can track contacts while driving.

Select a vehicle to check the last load its crew reported. A tank starts
with 12 **Punch** and 12 **Blast** rounds. The crew chooses Punch against
vehicles and Blast against infantry, switching automatically if either runs
out. Other armed vehicles start with 180 rounds. An IFV's cargo is separate
from its own ammunition. The crew reports low and empty loads over the radio.

Park within reach of a stocked base or use **Send truck**. A tank round
costs six stores and other vehicle rounds cost one each. A tank refills
the smaller supply first. Its hull can take several light hits even when
a direct hit from a tank or AT team would finish it.

An AT team has one launcher, one gunner and one rifleman. Its specialist
starts with eight rounds and draws six stores from the shared reserve per refill. In open ground
the launcher operator kneels, takes one shot and moves back if there’s room.
A hold order keeps them in place. A marksman works with a rifleman.
A heavy squad has two gunners and three riflemen.

Select a marksman or AT team to see the specialist’s range. The ring
disappears if the specialist goes down or runs out of ammo. **Find report**
shows where the team last saw a target.

Visible rounds pan past the camera. A near pass, a report and an impact
can come from different places. Unseen fire gives away no direction to its
source: you hear the landing and a muted, late report. Zooming out quiets
small details. The toolbar's sound button mutes everything.

Fighting across town is audible even during a local exchange. There is no
background battle recording: each report, pass, impact and incoming whistle
comes from the match. As you move away or zoom out, each shot blends into
a matching distant take with a softer attack and longer echoes.
Visible flashes briefly light the nearby terrain, models and drifting smoke.
Nearby walls reflect the first sound back from their direction, followed by
a softer stereo tail. The distance and material of the wall affect the echo.
Unseen events have no directional cue. On desktop and Web the game mixes these
sounds into one stereo stream, measuring the combined peaks against a
−6 dBFS ceiling instead of cutting off quieter sounds to make room.

Each visible vehicle runs an engine loop with track clatter or tyre noise, whose pitch and
level follow their speed. A digging excavator adds its hydraulics, and a
tank or IFV watching for targets
traverses its turret now and then. Engines recede with distance.
Buildings that fall rumble, burning wrecks crackle, and a short squelch
marks a burst of radio messages.

**Squad radio** lets you hear Command send an order, the unit acknowledge it
and the team report back. Each unit keeps its voice for the match. Reports
from the field drive the conversation. A squad can call for help as it takes
casualties or gets surrounded. Medics and other nearby teams can answer.
Urgent traffic takes precedence between transmissions. The speaker and
spoken words appear under the objective. Open **L** for the dispatch log.
Adjust **Audio → Radio voices** independently of the battlefield mix.
**Interface → Radio popups** controls the captions.

Rockets take the longest to cross the screen. Tank rounds have a bright
leading edge and IFVs leave shorter, faster streaks. The flash and sound
of impact follow the round’s arrival. Tanks fire their main gun with a dust ring
round the muzzle and a rock of the hull; IFVs, armoured cars and carriers fire
quicker, smaller autocannon bursts; anti-tank teams fire rockets
with a backblast, a motor glow and a smoke trail. Armour that is hit sparks,
flashes and glows where it was struck; its own damage smoke and a burning
wreck follow. Heavy rounds into a building blow out brick and plaster.

Where a round lands it kicks up soil, clods and drifting dust, chips plaster off walls, sparks off bridges and armour, and
sometimes glances off as a ricochet. It leaves a pock in the ground or a hole
in the wall, which stays until the building falls. Grenades and tank rounds
push a ring of dust along the ground, throw soil and burning fragments, light
the ground, leave a scorch and hanging smoke, and jolt a close view. Loose
earth, masonry and vehicle fragments can hit a bank on the way up or drop
into a trench. Rubber rebounds farther than heavy sheet metal. Damp soil
softens the bounce, and pieces disappear at the water surface.

### Mortars

Union and Frontier can recruit mortars. Select the team to see its range,
activity and remaining rounds. **Show range** opens the district map.
The red dashes mark the 70 m area that's
too close. The gold arc marks the 750 m outer limit. When that limit
extends beyond every corner, the map says that everything outside the red
ring is in range. **Pick target** accepts a
click on the field or map. Escape cancels picking. A gold line connects
the team to its target. **Find target** centers the camera there. The card
distinguishes your orders from automatic reports. Hold (X) cancels the
assignment and pauses automatic orders until you move or pick a new target.

A three-person team costs 120 supplies at the selected FOB.

- It must halt and lay the tube first, about 30 seconds for a full crew.
- Each round leaves the tube at the lowest of five charges that reaches,
  between 45 and 85 degrees, and flies for 10 to 20 seconds.
- Rounds land a few metres apart across the line of fire and about three times
  that along it, more at longer range.
- Each round uses 8 of a crew member's ammunition, about 18 rounds a crew.
  The team restocks like any other unit.

A team fires on its own at the freshest group of enemies the command post has
heard of in range, never within 45 m of our own people. With Option/Alt +
right-click it fires where it is told. Either way the mission goes by radio and
follows the real procedure:
- The first round carries the error of the target's location, tens of metres.
- Whoever on that side can see the burst calls a correction ("Drop 50, left
  20"), and the team fires again.
- Once a round lands within 50 m of the target, six follow for effect at the
  burst rate of 30 a minute.
- An observer who sees the target but not the burst calls a large correction
  back toward it. With nobody watching, after two lost rounds the team fires
  for effect where the data says.

Those close to a round hear it in its last second and most throw themselves
flat, and their unit calls "Incoming". Fragments thin out with the square of
the distance: at 12 m about two in five people standing in the open are hit,
and far fewer lying flat. A trench stops all but a near-direct hit, and walls
stop them all unless the round comes through the roof. Everyone within 55 m
is shaken. A sharp whistle dives in pitch and grows louder as the round
arrives. The burst throws up earth and smoke, with a low ring of powder
and scattered clumps of snow on winter ground.

Each person has a route, condition and local observations. Medics carry
casualties to the nearest reachable clinic or FOB entrance. If the way
closes, they look for another entrance or an open service nearby. They
stay inside the trench on a protected carry. With no safe route they treat
the wounded in place and leave recovery of the fallen for a later attempt.
The field puts no label over the wounded. A unit's hurt count is on its counter and card, and
the radio log reports each unit's first casualties and its losses once per
report rather than each soldier. Medics can still report a recovery after
the unit's final roll call. Death is permanent. After recovery
and reporting, a depleted foot unit can take a replacement after 10 quiet
seconds together at an active, supplied FOB. **Relief crews** cuts this to
five seconds. A capture in progress or a recent enemy report near the FOB
interrupts the muster. A new assignment starts a fresh countdown. When a
replacement is next in line to lead, the acting leader stays in charge
until the two are within four metres for two quiet seconds.
Each replacement costs one person and the unit's per-member
supply cost rounded up. **Reserve cadre** discounts that cost by 20% and
**Induction** gives replacements 12 starting XP.

## Watching the units

At a distance the field shows role icons. A red frame shows contact, a heavy
bar shows a pinned group and a cross marks an injury or vehicle damage. A
short bar below the icon shows missing people. The amber dot means an order
is waiting for a reply. Hover to read a name and activity.

### Contested entrances

Select infantry, click an ordinary building and choose **Reinforce**.
The first person through the door claims the building. If the other side
arrives, one occupant walks back through the rooms to meet them. An amber
**!** marks the contest. Zoom in to see the balance above the doorway.
The marker moves right when your side gains ground and left when it
loses ground. The percentage shows how close one person is
to giving way. A building changes hands only after the last occupant leaves.

Fatigue, injuries, strain and teammates who have arrived can turn a contest.
An even match favours the occupant. Press **X** to stop trying to enter.
The team card reports each person's floor, stairs or doorway as news arrives.
The marker and card share that radio delay.

### Surrender

Enemy infantry can surrender as a group after losing an entrance or when
a depleted team stays under pressure. The survivors must be together,
outside and close enough for your infantry to witness the surrender.
Someone still inside, separated or receiving help can delay the decision.

The group immediately stops fighting and contesting ground. Once your team
reports it, a white flag marks the spot for eight seconds and the radio log
records the surrender. Survivors leave play without counting as deaths.

### Individual soldiers

Select a squad and press **I** to follow an individual. **J** finds the
member farthest from the group; **C** regroups around its main body. Infantry
roles have distinct kit, near and far models, and animations
for movement, work, injury and aid. Within a role, each recruit keeps a
face and headgear, clothing cut, pack, height and movement style. The
inspection card shows their face, even after you zoom away and come back.
Hover a name or press **I** to see the kit in their last report. Most
people wear the full set. Some leave the rucksack, belt or vest behind.
Medics, engineers and other specialists keep the bags their work requires.
Replacements bring their own gear.

Each new foot unit has one smoke grenade. Soldiers use it on their own
initiative when moving under heavy strain or helping someone under pressure.
Smoke drifts for 14 seconds and obscures both sides' view as it thickens.
It causes no damage. A field dressing gives a helper
a one-time head start on care. A thermos helps a tired soldier recover
during a quiet rest. Map cases and rope are personal details.

Watch the fingers open during a signal and the knee pads roll as the legs bend.
A fall starts from the current stride or prone pose. Eighteen linked points
move at 120 steps per game second, so the shoulders, wrists and toes can
land separately. The body settles against the slope, trench boards or
intact room walls. Hands and boots keep their last position when paused.
Wounded walkers leave intermittent drops. Blood spreads where a casualty
comes to rest and along a drag. A fatal blast can separate a forearm or
lower leg. The loose part falls and comes to rest independently. Anyone
who can still receive aid keeps all four limbs.

On Frostmill and White Basin, boots crunch through the crust. Knees,
crawling soldiers and falling bodies press into the snow and throw up
powder. Tyres and tracks leave distinct grooves with raised edges. Old
prints and bloodstains stay on the ground when you move the camera away.
Bootprints and tracks continue to form at overview zoom and off camera.
A new battle starts with fresh snow.

At Medium particle quality and above, nearby smoke and dust have depth.
Orbit the camera to see the eddies from the other side. Roofs and terrain
hide the smoke behind them. Low quality and distant views use sprites.
When a vehicle turns, the smoke it already released keeps drifting in
the wind. Losing sight of the vehicle breaks the trail.

When infantry and vehicles share a road, walkers already crossing can finish.
Those approaching the road wait for passing traffic or take an open shoulder.
Walkers slide along vehicle sides when a diagonal step would cut through a
corner. Both groups keep their move orders.

Free Towns have four field vehicles. Union and Frontier each have eight.
When you play as Union, your four-wheel carrier has an open ring.
The rival carrier has a long bonnet and a spare wheel
on its side. Your six-wheel relay carries a high aerial array that flexes
as it turns and brakes. Your tank has broad skirts over its tracks. The
rival tank has a rounded turret and six exposed wheels on each side.

Your IFV lowers a rear ramp to share supplies. The rival IFV lowers a
step and opens two doors. Excavators fold at the elbow and three pairs of
hydraulic parts follow the joints. The rival excavator has a straight
boom and the cab sits on the opposite side.

Your supply truck rolls back its canvas. The rival truck retracts a
cargo net. Both ambulances carry a pulse mark and lower a step for
loading. Your workshop has a crane and a fold-down workbench on its open
flatbed. The rival workshop has a short roof crane and its side panels
fold into benches.

The unit card shows the last **reported** hull condition. Destroyed units
release their slots immediately. Wrecks can block roads and delivery bays
for up to 75 seconds. Drivers look for a detour, and construction can
reclaim the ground earlier. A destroyed forward
delivery truck loses its cargo and is replaced after 30 seconds when the
yard is free. A full load delivered to a forward base earns 32 supplies. Partial loads earn
proportionally less. Trucks wait at the yard once their bases are stocked and linked.
If a wreck blocks the scheduled convoy at the main FOB, the delivery clock
shows **BLOCKED**. The countdown resumes when the road clears.

## Check and build on macOS

Save edits and run from the project root. Install Mac Build Support
(IL2CPP) for the release build below. Omit `--release` for Mono.
[Tools/siltline.py](Tools/siltline.py) waits while the game is in front.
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
python3 Tools/siltline.py build --check Art,SpatialAudio --scenarios smoke,research,drone,wreck
```

Use `build --force` to rebuild the check player. Use `check` alone for the
full editor suite. After the first Mac check or build, `compile` checks
scripts without opening Unity. With Unity's reference assemblies, changing
a method body can reuse the editor tools while recompiling both game DLLs.
The compiler keeps one previous successful version of each assembly for
undo and redo. It checks inputs and DLL contents before reuse.
See [timings and benchmarks](Tools/BENCHMARKS.md).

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
python3 Tools/siltline.py build --release --out "$app" --check all --reuse --scenarios smoke,research
```

The absolute output path targets the reviewed app outside staging. Change
`app` to preserve an existing build. [FieldChecks.Build](Assets/Editor/FieldChecks.cs)
adds both macOS Game Mode keys to `Info.plist`, then ad-hoc signs the bundle
and runs `codesign --verify --strict`. This is a local build, not a notarized
release. Keep logs and provenance files outside the signed bundle.

For Free Towns, the `free` and `flow` scenarios cover road and rail deliveries,
the volunteer call and faction selection. Run `scenario --app "$app" lan -- -lan-loopback`
for local co-op and a guest booking on this Mac.

To check a Mac update offline, set `SILTLINE_RELEASE_FOLDER` to the folder under
`Builds` holding the published `Siltline-mac.zip`. Run
`python3 Tools/siltline.py scenario --app "$app" updates -- -update-metadata "$release_json"`
with an absolute path to a saved GitHub release response, including each asset's
`digest`. The check verifies the ZIP, stages a temporary app and cancels the install.
Without that flag the check requests the latest release from GitHub.

Compatible headless scenarios share one player and reload the scene between
checks. Grouped scenarios and batch editor checks decode the Alder map once
and copy its arrays on every load. Each scenario has its own log in
`Logs/siltline/`. Timing, startup, persistence,
and dedicated audio tests still launch separately. Older players and runs
with extra player flags after `--` use separate launches too. Use
`scenario --isolated smoke research` to compare with a fresh process each time.
The runner waits for an available Unity slot across local checkouts before
launching. Set `SILTLINE_UNITY_SLOTS` consistently across sessions to change
the default of three. The foreground play guard listens for app switches
and rechecks the front window before resuming queued work.

`python3 Tools/siltline.py check Towns,Modes` covers town routes, scoring,
the rival and the base objectives. With a check player, run
`python3 Tools/siltline.py scenario --app "$app" towns` to exercise New battle,
town navigation and orders, scoring, contestation, the report and rematch.

Run the full checks in the editor via **Holdfast → Test FOB Alder**.
`python3 Tools/siltline.py check Battle` runs one test. The editor's
`check Bench` measures simulation ticks. The player camera benchmark opens
a window and waits for five minutes of inactivity first.

```sh
python3 Tools/siltline.py scenario --app "$app" squad flank
python3 Tools/siltline.py scenario --app "$app" bench
```

For a visual regression run, each replay saves PNGs beside the app.
`-capture-detail` also records 30 fps MJPEG streams in `Footage/`; omit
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
`Armor000.jpg`..., `Armor.wav`); join a film with
`ffmpeg -framerate 30 -i Clip%03d.jpg -i Clip.wav -pix_fmt yuv420p clip.mp4`.
Use `-cinematic` in place of `-clip` for the same encounters at 1920 × 1080
with the HUD hidden. The camera pulls back from each group during the
exchange. The second scene shows the Badger in evening light. Add
`-impact-camera tank`, `-impact-camera ifv` or `-impact-camera at` to
hold the second shot on one unit. Both clips record the player mix,
including any command-line volume settings.
`-check-convoy` records four tanks driving past at mid zoom (`Convoy.wav`) and
`-check-depot` a busy base with trucks and a digging excavator (`Depot.wav`).
`-check-radio` records an order and a casualty exchange in `RadioExchange.wav`
and saves the radio captions at desktop and compact sizes. Use `-combat-volume`,
`-effects-volume` and `-voice-volume` to adjust the mix for a run. Each accepts
a value from 0 to 1.

See [PlayerCheck.cs](Assets/Scripts/PlayerCheck.cs) for the other scenarios.

## Regenerate artwork

`Art/Siltline.blend` opens on the intact models from the last full bake.
Use the Outliner to reveal construction stages, damage and distance variants.
Timeline markers name the infantry motions. The Python sources and exported
FBXs may be newer. A full bake replaces the Blender file, exported models
and textures. Preserve hand edits separately.

Edit the Frontier Grom in `Art/Grom.blend`. The fleet bake reads the Grom
collection and leaves that file alone. Keep each moving part at its own
origin, with local X along the axle. Edit a linked shoe in Edit Mode to
change the other shoes. The collection holds the shoe pitch, rolling radius,
suspension stroke in metres and drive tooth count. Reveal the five hidden
cubes to edit the hull, turret, engine and track impact zones. These locate
visible scars. The simulation owns hits and damage. Rebuild with
`Art/bake.py --only RivalTank --skip-portraits` and check Vehicles after import.

Edit tyres and wheel centres in `Art/RunningGear.blend`. The Field casings
share mesh data. Edit one sector in Edit Mode and leave the radial arrays
live. The axle is local X, with a 0.60 m rolling radius and a 0.46 m section.
Keep the rim seam, object names and Paint UV map intact. The bake joins
the selected casing and centre at each chassis pivot and leaves this source alone.
For turret hatches use `Art/Hatch.blend`. Edit the lid and visor on `Lid`
and the close-up grip and hinge on `Fittings`. Both origins sit on the
turret roof, with Blender +Y pointing forward. The master radius is 0.438 m.
Edit helmets and caps in `Art/Headwear.blend` in Edit Mode. Each pair of
rows shows close and `_LOD1` meshes with origins at the Head joint. Keep
the vertex order, Paint UVs and names intact. Both helmet covers share
one shell and the Free Towns field caps switch with the wearer's face.

Ground textures are CC0 from Poly Haven; see the
[texture credits](Assets/StreamingAssets/Texture%20credits.txt).

```sh
uv venv --python 3.11 .art-env
uv pip install --python .art-env/bin/python bpy==4.5.17 numpy==1.26.4 pillow==13.0.0 fonttools brotli scipy==1.16.3
npm install --prefix .art-tools --ignore-scripts --no-audit --no-fund @fontsource/barlow-semi-condensed@5.3.1
.art-env/bin/python Art/bake.py
.art-env/bin/python Art/ground.py
.art-env/bin/python Art/frostmill.py
.art-env/bin/python Art/uplands.py
.art-env/bin/python Art/red_salt.py
.art-env/bin/python Art/icons.py
.art-env/bin/python Art/hud.py
.art-env/bin/python Art/sounds.py
```

Run `.art-env/bin/python Art/hud.py --verify` to check the full sheet, widths
and licenses without writing. Add any combination of `--maps`, `--marks`,
`--icons`, `--portraits Command Depot` (omit names for all), `--muster` and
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
`Art/bake.py --only Mole,RivalMole` rebuilds the excavator models for both sides.
Targeted bakes leave `Art/Siltline.blend` unchanged. A successful bake updates
the existing `Print.png` with just the portraits and busts it rendered. New
infantry faces update both `Art/Muster.png` and its region on the sheet.
`--skip-portraits` leaves the portraits, faces and sheet untouched.

Run `Art/hud.py --portraits --muster` after editing those images by hand.
A full `Art/hud.py` run rebuilds the sheet, including lettering. Add
`--sheet-only` to leave widths and licenses alone. After updating the sheet, use
**Holdfast → Refresh field materials** in Unity.

Rebuild the four aid vehicles and the shunter with
`Art/bake.py --only free_aid --skip-portraits`.
`Art/bake.py --free-towns` packs the separate `Art/FreeTowns.blend` collection
and renders previews under `Builds/FreeTowns/`. Run
`Art/hud.py --free-towns --aid` after those previews to repack the aid
portraits. `AidPortraits.txt` pairs each vehicle, building, crew and kit
with its slot on the Free Towns sheet.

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
