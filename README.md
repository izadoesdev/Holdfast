# Holdfast

An original RTS set in the Alder valley, surrounding uplands and Red Salt desert in 2027.
Play solo or with up to four players in desktop LAN co-op or versus.
[VISION.md](VISION.md) describes the wider game. Each battle is a live skirmish
between FOB Alder and FOB Thorn. Choose the objective before deploying.

## Play

Get the [latest public desktop downloads](https://github.com/izadoesdev/Siltline/releases/latest).
For 1.2.0, extract the ZIP for your platform and open **Siltline.app** or **Siltline.exe**.
Existing players can select **Updates** from the title screen.

The local 1.2.1 build has branded installers. On Mac, open **Holdfast-Mac.dmg**
and drag **Holdfast** to Applications. On Windows, run **Holdfast-Windows.exe**
and choose a new folder. Open **Holdfast.exe** in that folder to play again.

Choose **Learn to play** to lead your first squad to a flag in a guided solo battle.
**F1 → Training** lets you resume or retry skipped steps. See [Your first battle](MANUAL.md#your-first-battle).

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

Look for the single amber tie on the right arm. The Free Towns wear
knitted masks under a mix of hoods, caps and cloth wraps. The Rescue
crew keeps a white medical patch and the Survey crew carries a controller.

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
game and the ZIP. Starting with 1.2.1, the updater can fetch three parts
at a time from GitHub's download servers. It falls back to one stream if
the connection cannot handle separate ranges. A pause keeps the contiguous
part saved on disk. The complete download must match its SHA-256 digest.
If installed files have changed, choose **Download**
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
Select a squad to see its soldiers. Hover for a report or click any portrait
to inspect that person. Press **I** to follow them or **F** to frame the squad.
Click the unit name to expand its orders and supplies.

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
  With fog on, cooler shading shows where you lack a clear view of open ground.
  Finding a new enemy site still requires a scout within 80 m and a delivered report.
  The setting saves locally. Both sides keep their normal sight, targeting and radio reports.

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

Inspect a FOB and choose **Muster here** to switch where new recruits arrive.
Changing bases clears the rally point. Each FOB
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
and convoy trucks. A supply truck carries 360 stores. Use the separate convoy
card for scheduled deliveries. [Free Towns](#free-towns) have a smaller roster.
Union and Frontier have a Reaper Drone card that opens Recon research until
they unlock flights.

**Move infantry by vehicle.** Select your squads and right-click a parked
transport. The starting supply truck fits two full infantry squads.
Wait for **Aboard**, drive to cover, then press **Shift+U** to stop and unload.
[See passenger capacities and boarding controls](MANUAL.md#carrying-infantry).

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

Use `--installer` for the downloads linked from the release notes.
The Mac disk image uses the signed app and its built-in icon. The portable
Windows installer needs `makensis` and `7zz` (Homebrew packages `makensis`
and `sevenzip`). It extracts into a new folder without administrator access.
Keep the original ZIP names for games that already check for updates.

For repeat releases, use `--reuse` on both steps from the first run.

```sh
SILTLINE_PRIORITY=1 python3 Tools/siltline.py build --release --platform windows --reuse &&
python3 Tools/siltline.py package windows --reuse --installer
```

Substitute `mac` for the disk image. Omit `--installer` for `web`.
Matching inputs and player files skip Unity. A matching verified ZIP
skips compression too. If packaging reports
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
mkdir Small && aa archive -D Holdfast.app -a raw | aa extract -d Small -afsc lzfse -afsc-all
```

The copy in `Small` uses filesystem compression. Compare disk usage with
`du -sh Holdfast.app Small/Holdfast.app`. The file lengths stay the same.

For desktop updates, pass the previous published ZIP for the same platform
when packaging the new build. Keep that ZIP outside the output folder.

```sh
python3 Tools/siltline.py package mac --reuse --installer --small --previous Builds/Release120Final/Siltline-mac.zip
python3 Tools/siltline.py package windows --reuse --installer --small --previous Builds/Release120Final/Siltline-windows.zip
```

With `--reuse`, the packager can skip building the patch when both ZIPs
and the patch still match their recorded SHA-256 hashes. Replacing the
previous ZIP with a different build of the same version invalidates the patch.

Publish both Holdfast installers alongside the ZIPs, matching `.tar.xz`
files and any `.update` files. The updater checks the installed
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
drops out of sight loses the red ring immediately. The last pose holds
for a quarter second and fades away by 1.5 seconds of game time.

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

Right-click an ordinary building with infantry selected to send them inside.
Left-click for **Reinforce**, construction and repair options.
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

## Vehicle library

[VehicleLibrary.cs](Assets/Scripts/Simulation/VehicleLibrary.cs) owns field vehicle settings, weapon
handling, sound profiles, delivery geometry and the two drone profiles. `VehicleLibrary.Field`
lists the 20 field models. Use `For(profile, faction)` for a field unit, `Deliveries` for the
four load choices, each load's `Traction` for the vehicle that moves it, and
`Reference(model)` for any of the 27 model keys below. Reference
speeds are in km/h. The game uses metres, seconds, degrees and 20 simulation ticks per
second. A missing reference value means the source did not resolve it for that variant.

Union and Frontier keep matched performance within each role. The Union tank, IFV and
carrier supply the shared traverse rates. The relay station uses a game setting.
The three excavators use their own upper swing speeds. Chassis turn rate, maximum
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
relative to the hull. The district bus and logging truck use their own wheel positions.
At Frostmill the shunter supplies traction for either rail load. The sound follows the
cab and the wheel noise stops during unloading. Published sound levels below use
different measurement conditions.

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
| `Hauler` | [M1085A1 Long Cargo](https://generalstaff.org/CDA/Veh/FMTV/FMTV_M1085.pdf) · [US Army dimensions](https://api.army.mil/e2/c/downloads/2025/08/28/938ee3d2/tb-55-46-1-2023.pdf) · [CTIS limits](https://trucks5ton.tpub.com/TM-9-2320-392-10-1/TM-9-2320-392-10-10358.htm) | 58 mph governed at gross weight. Payload 4,536 kg, 35° front steering, turning diameters 21.5 m curb and 23.3 m wall. The Cat C7 is rated at 330 hp at 2,400 rpm with a seven-speed automatic. |
| `RivalHauler` | [URAL-4320-50911-40](https://shop.uralaz.ru/upload/iblock/177/gbi0hzkra33fxegptx403q43t7harkm0.pdf#page=11) · [YaMZ engine](https://www.dizkom.ru/assets/files/techdocs/ymz236ne2.pdf#page=10) | 85 km/h on KAMA-1260 tyres, 75 on the alternative fit. Outer front tyre radius up to 13 m. Loaded stop from 60 km/h within 36.7 m. The 11.15 L turbo V6 idles at 650–700 rpm and drives a five-speed box. |
| `Ambulance` | [Unimog U 1300 L KrKw](https://www.bundeswehr.de/de/ausruestung-technik-bundeswehr/landsysteme-bundeswehr/lkw-2t-gl-unimog) · [Variant 4 manual](https://www.radtkenet.de/app/download/33354208/2320_057_12_LKW_2t_tmil_gl_Unimog_U1300L.pdf#page=236) | 80 km/h road, 19.3 km/h fastest reverse. The wheel-path diameter is 12.89 m. Portal axles, 8 forward gears, 4 reverse, 5.636 L diesel six at 700 rpm idle. Four lying or six seated patients. |
| `RivalAmbulance` | [AS-1 ambulance](https://www.kolesa.ru/article/avtomobili-iz-zony-riska-nezametnye-sanitarnye-mashiny-sovetskikh-vooruzhennykh-sil) · [GAZ-63 handbook](https://ru.djvu.online/file/xuRdXN1K1Q9eh) · [Engine](https://voentex.ru/storage/library-files/October2022/1948_%D0%90%D0%B2%D1%82%D0%BE%D0%BC%D0%BE%D0%B1%D0%B8%D0%BB%D1%8C_%D0%93%D0%90%D0%97-63_%D0%A0%D1%83%D0%BA%D0%BE%D0%B2%D0%BE%D0%B4%D1%81%D1%82%D0%B2%D0%BE%20%281%29_1667238033.pdf#page=4) · [Brake test](https://gaz63.ru/myfiles/doki/katalog3.pdf#page=8) | Chassis proxy with a separate treatment box. 65 km/h loaded, 8.5 m outer wheel radius, brake acceptance within 8 m from 30 km/h on dry level ground. The 3.48 L petrol six idles at 400–450 rpm. |
| `Workshop` | [GAZ-33081 Sadko](https://gaz66avto.ru/data/documents/Rukovodstvo-po-ekspluatacii-GAZ-33081.pdf#page=12) · [Workshop body](https://www.ast-nn.ru/products/peredvizhnye-masterskie/peredvizhnaya-masterskaya-parm) · [Road test](https://www.gruzovikpress.ru/article/3984-polnoprivodniy-gruzovik-gaz-33081-sadko-iz-nijnego-novgoroda/) | 85–90 km/h laden and 11 m outer tyre radius. A separate 6,735 kg test truck reached 60 km/h in 25.8 s. The 4.75 L turbo four develops 413 N·m at 1,300–1,600 rpm. The game keeps an open bed. |
| `RivalWorkshop` | [GAZ-66 workshop](https://ilmatorjuntamuseo.fi/ilmatorjuntamuseo/kokoelman_helmet/gaz66/) · [GAZ-66-11 manual](https://ivms.mil.gov.ua/wp-content/uploads/2023/01/avtomobil-gaz-66-ta-jogo-modyfikacziyi.pdf#page=8) | The museum workshop is a 66-04. The related 66-11 chassis specifies at least 90 km/h, 9.5 m outside front wheel radius and a loaded 25 m stop from 50 km/h. Carbureted 4.25 L V8, 575–625 rpm idle. |
| `Mole` | [Cat 320 07H](https://s7d2.scene7.com/is/content/Caterpillar/CM20240927-2b818-9de9c) · [C4.4 engine](https://emc.cat.com/n/api/pubdirect?media_string_id=MSS-IND-18395606-) | 5.7 km/h, 22.6 t, upper swing 11.25 rpm, 9.86 m ground reach and 6.72 m dig depth. The 128.5 kW diesel drives two hydraulic pumps. Outside sound power 99 dB(A), in-cab pressure 70 dB(A). |
| `RivalMole` | [Hitachi ZX210LC-7](https://www.hitachicm.com/content/dam/hitachicm/gb/en/images/products/medium-excavators/zx210lc-7/ZX210-7-ZX225US-7-Brochure.pdf#page=24) · [Manufacturer](https://www.hitachicm.com/eu/en/machinery/excavators/medium-excavators/product.zx210lc-7%20zx210lcn-7/) | 3.5 and 5.5 km/h, independent hydraulic track motors, 11.4 rpm swing, 9.75 m ground reach and 6.67 m dig depth with the 2.91 m arm. 5.193 L Isuzu four, 128.4 kW, 70 dB(A) cab pressure. |
| `FreeWarden` | [Tatra 813 Kolos](https://www.muzeumtatra.cz/objekty-a-expozice/muzeum-nakladnich-automobilu-tatra/tatra-813) · [T930-3 operator](https://hasici.varnsdorf.cz/technika/cas-32-t813/) · [Sound report](https://www.stavebni-technika.cz/clanky/drtikolka-z-filmu-tatra-813-kolos-byl-armadni-klenot-vychodniho-bloku) | Approximately 80 km/h, 21 m minimum turning diameter. Two steering axles, wide singles and hub reductions. The air-cooled 17.64 L diesel V12 is rated at 184 kW. The powered weapon is a game addition. |
| `FreeHauler` | [KAMAZ-43118 AMC](https://kamaz.cz/en/catalogue/kamaz/kamaz-6x6-43118-flatbed) · [Cummins](https://www.cummins.com/en-eu/engines/products/isb67) · [Chassis limits](https://uzst.ru/poleznaya-informaciya/rukovodstvo-po-ekspluatacii-avtomobilej-kamaz/ekspluatacionnye-parametry) | 90 km/h limited, 21.6 t laden. The 6.7 L diesel six drives a nine-speed gearbox. The importer lists 83 dB(A) stationary at 1,725 rpm and 81.8 dB(A) pass-by. Family limits allow 35 s to 60 km/h and 36.7 m to stop from that speed. |
| `FreeMole` | [JCB JS220 LC](https://jcbcea.com.au/wp-content/uploads/2025/01/JS220-Australian-Spec-Brochure-1.pdf#page=14) · [Operating data](https://jcbcea.com.au/wp-content/uploads/2025/01/JS220-Australian-Spec-Brochure-1.pdf#page=6) | 2.3, 3.3 and 5.6 km/h, 12.9 rpm upper swing, 9.65 m ground reach and 6.70 m depth. The 4.8 L diesel drives two 224 L/min pumps. Listed sound levels are 72 dB(A) inside and 103 outside. |
| `FreeFieldBus` | [Vicinity B30A test 1504](https://www.altoonabustest.psu.edu/bus-details.aspx?BN=1504) · [Cummins ISB](https://www.cummins.com/en-na/engines/products/isb67-2013?v=301) | The fitted bus reached 30 mph in a mean 15.41 s at seated load and stopped from 30 mph in 19.96 m dry at gross load. Stationary sound with accessories on rose from 65.7 to 77.8 dBA. The test did not establish maximum speed. The folding command mast is bespoke. |
| `FreeDistrictBus` | [PAZ-4234-04](https://bus.ru/upload/iblock/9bc/1_4234_04ve.pdf#page=7) · [Body manual](https://bus.ru/upload/iblock/755/5_4234_04e.pdf#page=23) | 95 km/h on the 20-inch wheel fit, 9.3 m outer front wheel radius and 10 m over mirrors. The four-cylinder turbo diesel delivers 583 N·m at 1,300–1,600 rpm. Five-speed manual, air drums and engine retarder. |
| `FreeLogger` | [KAMAZ-65117 chassis](https://www.kamazindustrialservice.com/wp-content/uploads/2017/07/ENG-Kamaz-Trucks-and-Buses-minimal-size.pdf#page=36) · [Operator manual](https://avtoalfa.com/netcat_files/3387/7498/tehnicheskoe_rukovodstvo_kamaz_43253_43255_53229_55111_65115_65116_65117_6540.pdf#page=19) | V8 fit, 100 km/h solo, up to 45 s to 60 km/h loaded, brake limit 36.7 m from 60 km/h, 10.7 m outer bumper radius. Twin-turbo 11.76 L V8, nine-speed manual and equalising rear leaf springs. |
| `FreeShunter` | [TGM4B manufacturer](https://www.tikrf.org/wp-content/uploads/2015/05/Production-of-JSC-Sinara-Transport-Machines.pdf#page=7) · [Technical sheet](https://www.teplovoz-tgm.ru/publ/tekhnicheskaja_kharakteristika_na_tgm_4_4a_4b/1-1-0-4) · [Powertrain](https://eltroll2.ru/zd/teplovoz/TGM4B_M2.php) | 80 t, 599 kW diesel-hydraulic, 32 km/h shunting and 65 on line. Minimum curve 40 m. Two powered bogies. The engine, cooling fan and compressor belong to the locomotive. |
| `FreePassenger` | [Saxon BCC 716](https://www.schwarzbachbahn.de/fahrzeuge%20k427.htm) · [Preservation society](https://www.traditionsbahn-radebeul.de/vereinszeitung.html?file=tl_files%2Ftraditionsbahn%2Fvereinsarbeit%2Fvereinszeitung%2FHeft+37+%E2%80%93+Sommer+2001.pdf#page=12) · [Railway](https://dresden.vvo-online.de/de/freizeit/historische-fahrzeuge/loessnitzgrundbahn-194.cshtml) | Two bogies, 7.10 m between pivots, 1.30 m axle spacing, 10.60 m over buffers. The railway’s 25 km/h limit is a route reference. No verified coach maximum or independent propulsion. |
| `FreeFreight` | [DB Roos-t 645](https://gueterwagenkatalog.dbcargo.com/catalogue/by-wagon-category/r-bogie-flat-wagons-with-4-wheelsets/Roos-t-645-9120878) · [Drawing](https://gueterwagenkatalog.dbcargo.com/resource/blob/9120874/34ec55ccf6f4c9afdbe889a3dda3aaa1/Roos-t645_sketch-data.png) · [Rail noise](https://railroads.dot.gov/sites/fra.dot.gov/files/fra_net/15235/Control_Wheel_Rail_Noise_Vibration.pdf#page=22) | 100 km/h limit, 75 m minimum curve, 25 t mean tare. Four wheelsets and a load-sensitive pneumatic brake. The short game wagon keeps the coupling spacing of the district line. |
| `ScoutDrone` | [Mavic 3 Enterprise](https://enterprise.dji.com/mavic-3-enterprise/specs) · [Propeller chart](https://support.dji.com/help/content?customId=en-us03400006559&documentType=artical&lang=en&paperDocType=paper&re=US&spaceId=34) · [Acoustic proxy](https://www.mdpi.com/2076-3417/16/19/9527) | 15 m/s in normal mode, 30° normal pitch limit, 200°/s maximum yaw, 380.1 mm motor diagonal, 238.8 mm propellers. The rotor estimate of 86.5 rev/s comes from a two-blade 173 Hz pass frequency on the related 3M. |
| `Reaper` | [MQ-9A Block 5](https://www.ga-asi.com/images/products/aircraft_systems/pdf/2509_MQ-9A-BLK-5_E.pdf#page=2) · [USAF general MQ-9](https://www.25atkw.af.mil/Fact-Sheets/Article/4232320/mq-9-reaper-fact-sheet/) · [NASA drawing](https://ntrs.nasa.gov/api/citations/20110008311/downloads/20110008311.pdf#page=21) | The Block 5 sheet specifies 66 ft span, 36 ft length, 240 KTAS maximum and 26 h endurance with a TPE331-10 turboprop. The general USAF sheet gives approximately 200 kt cruise and 1,000 nmi range. The HUD orbit follows the sortie clock. |

## Regenerate artwork

`Art/Siltline.blend` opens on the intact models from the last full bake.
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
The civilian gallery still uses the tyre templates in `Art/RunningGear.blend`.

Bake a single model with `Art/bake.py --only RivalTank --skip-portraits`. Rebuild the
fleet with `Art/bake.py --only machines,rival_machines,free_machines,free_aid`. The
free_machines family includes district buildings. The bake validates each assembly
before replacing its FBX. After import, run the Art, Vehicles, Roster and LAN checks.

### Infantry art

Edit the meshes in Blender's Edit Mode. The bake reads local coordinates,
so you can rearrange objects in the library without moving the equipment in play.
Keep the object names, `Paint` UVs and matching `_LOD1` pieces.

* [Armory](Art/Armory.blend) groups weapons and controllers by faction.
  Each origin sits on the right glove's Prop joint. Keep the muzzle at
  the role's socket in both meshes. The bake checks the end face and
  ground clearance. Drone operators switch to their faction's Line rifle.
* [Resistance](Art/Resistance.blend) holds the Free Towns masks, hoods,
  caps, wraps, scarves and webbing. Head pieces pivot at Head. Torso
  pieces use the standing figure's coordinates. Change role combinations
  in [Workwear](Art/free_people.py). [Headwear](Art/Headwear.blend)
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
