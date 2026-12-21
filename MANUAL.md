# Holdfast player manual

[First battle](#your-first-battle) · [Controls](#controls) · [LAN setup](#lan-co-op-and-versus) · [Troubleshooting](#troubleshooting)

This manual covers the current development build. The [1.4.0 downloads](README.md#play) predate [Foundry](#finding-your-way-across-foundry), the four-faction roster and [field orders](#field-orders).

| I want to… | Start here |
| --- | --- |
| Win a battle | [Objectives](#objectives-and-modes) · [Town scoring](#town-control) · [Capture a base](#base-capture) |
| Give an order | [Select and move](#selecting-and-moving) · [Field orders](#field-orders) · [Fire](#fire-orders) · [Mortars](#mortars) · [Mobile artillery](#mobile-artillery) · [Reaper Drone](#reaper-drone) |
| Find someone | [Camera](#camera) · [Squad reports](#watching-the-units) · [Transport](#carrying-infantry) |
| Spend a delivery | [Factions](#factions) · [Recruit](#recruiting) · [Prices](#unit-prices) · [Order a supply truck](#supply) · [Send a truck](#truck-routes) |
| Hold ground | [Trenches](#building-and-digging) · [Outposts](#outposts) · [Building entrances](#contested-entrances) · [Medbays](#medbays-and-replacements) |
| Understand a delay | [Orders and reports](#reports-and-the-radio-log) · [Rival commander](#reports-and-decisions) · [Control map](#map-views) |
| Adjust the game | [Settings](#settings) · [Diagnostics](#match-diagnostics) · [Update](#desktop-updates) |

## Starting out

Choose **Learn to play** for a guided solo battle.
**Play** starts the battle shown on the title screen. Choose **Change battle**
to set faction, mode, supplies and difficulty.
Choose **Deploy** or press **Enter**. After a battle, **Enter** starts a
rematch. **New battle** opens setup. **Local multiplayer** supports up to
four desktop players on the same build.

### Desktop updates

**Mac 1.4.0** — Open [Holdfast-Mac.dmg](https://github.com/izadoesdev/Holdfast/releases/download/v1.4.0/Holdfast-Mac.dmg), drag **Holdfast** to Applications and open it there. Mac versions through 1.3.1 need a manual upgrade. Quit the old game and replace it with this copy. Use **Updates** for future versions.

**Windows x64** — Run [Holdfast-Windows.exe](https://github.com/izadoesdev/Holdfast/releases/download/v1.4.0/Holdfast-Windows.exe), choose an empty folder and open **Holdfast.exe**. For a portable copy, extract the [complete ZIP](https://github.com/izadoesdev/Holdfast/releases/download/v1.4.0/Siltline-windows.zip) and open **Siltline.exe**. Keep the game files together. Install 1.4.0 manually if you have 1.2.0 or earlier.

**LAN** — Everyone needs the same build. The development build uses a newer LAN protocol than 1.4.0.

**Web** — Extract the [browser build](https://github.com/izadoesdev/Holdfast/releases/download/v1.4.0/Siltline-web.zip) and follow the [web instructions](Tools/Web-README.md). The browser build supports solo play. Download a new ZIP for each release.

**Updates** — When a new version is available, the title screen offers **View update** or **Later**. Choose **Download**, then **Install and restart** when ready.
You can leave the menu while the download continues, or pause and resume it
later. The game retries short interruptions automatically. If it pauses,
choose **Resume download** when you're back online. The updater counts what
you've already downloaded and picks the option with the least left to fetch.
Some updates also reuse installed files. If the installer reports a folder or disk space
problem, fix it and choose **Install and restart** again. If the installed
data has changed, choose **Download** for the full game.

An **Unread** label marks new notes until you open them. Choose **What's new** on the title screen or press **N** in **Updates**. Select a topic or use
the arrow keys to read the changes. **Esc** returns to the screen you came
from. The notes ship with the game and are available offline.

## Factions

Choose your flag in **Change battle**. In solo play the U.S. faces Russia.
The other three factions face the U.S. In LAN the host can give each army
its own faction, even when the AI runs it. Flags identify factions on the
scoreboard. Use the army names to tell two sides with the same flag apart.

- **U.S.** crews build 35% faster within 20 m of a stocked, uncontested base,
  depot or outpost. Trenches take the same time for everyone. Converting a
  building to a supply depot gives the U.S. an extra unit slot.
- **Russia** can use a loaded supply truck as a radio and first aid station.
  Detach it from deliveries and park off road. Moving or running out of
  supplies ends both services. An ambulance treats patients faster.
- **Rebels** can carry three full squads on a command bus. They pay 20% less
  for mines, IEDs, alarms and decoys. Their roadblocks and camouflage nets
  also cost less.
- **China** can recruit both the Badger M81 for short-range fire and smoke
  and the Sokol 122 for heavier bombardment. China and the Rebels pay 65
  supplies for an observation post, down from 75.

### Rebels

In Town Control you start with two squads of Volunteers, a loaded Branik flatbed and an excavator.
Send both squads to West Wells on Red Salt or South Works on Foundry. They take separate streets.
The first delivery brings enough people for another squad.

Open **Infantry** or **Vehicles** for the usual units, including mortars,
marksmen, tanks and IFVs. Press **3** under **Vehicles** for a Dorna pickup.

**Branik Command** is a bus with 18 passenger seats and 90 stores. Order
it under **Support**. Park it to relay messages within 50 m. Use **Hold**
to keep it available for passengers when other trucks are making deliveries.

Look for a single amber tie on the right arm. Rescue crews wear a white
medical patch and Survey crews carry a controller.

## Your first battle

The quick roster below the speed controls uses up to two rows. Click the
extra count, such as **+21**, to open the full roster. If the roster is
empty, **Open Infantry** takes you straight to recruitment.

Check supplies, people, unit slots and the next delivery at the top right.
The map and radio are beside those counters. Build and recruit from the
row below. For shortcuts, press **F1** and choose **Controls**. On small
screens, click a topic or use the up and down arrows.

**Learn to play** starts Town Control on Easy. You have two six-person squads,
a loaded supply truck and an excavator. The Rebels call their squads **Volunteers**.
On Foundry, use South Works wherever the steps below name West Wells.

1. **Look around.** Pan with **WASD** and zoom with the wheel or **+ / −**. **Home** returns to base.
2. **Pick a squad.** Click a squad badge. **Find squad** brings one into view without selecting it.
3. **Move.** Right-click **West Wells** beside the score. A left-click only moves the camera. You can also right-click a town name on the map (**M**).
4. **Recruit.** Click **Infantry** and press **1**. If you need people, let the first truck arrive. The step counts when the squad enters the queue.
5. **Draw a trench.** Press **T** and drag a short line on clear ground near home. Release on green. The nearest idle excavator comes to dig. Your squad can keep moving.
6. **Check the radio.** Press **L**. Click a report with a grid reference to visit it.
7. **Control a town.** Send your second squad to **West Wells** too. It takes a different block. Keep at least two fit members of each squad there for 20 seconds. A fight on one street leaves the other blocks in play.

**Space** pauses for orders. Press it again for movement, deliveries, work
and capture. **Esc** cancels the current tool. You can finish steps early.
If the first squad went elsewhere, send both squads to the same town.

**F1 → Training** shows your progress. You can train in any solo battle.
In Holdout the last step is your first delivery, in Breakthrough it is opening
a route, and in Conquest it is taking the rival headquarters. **Resume training**
returns to the current lesson. From the title it starts a fresh battle.

On the field, choose **Skip step** or **End training**. Close the map with
**M** to see both. After the last step, **Retry skipped** in **F1 → Training**
keeps the steps you finished. **Replay training** resets the checklist.

## Objectives and modes

Choose **Red Salt** or **Foundry** in **New battle**. The host chooses the
district for a LAN match. A restart keeps the district.

Set starting supplies to 100, 200, 300, 500 or 1,000. Holdout and Breakthrough
run for 5, 10, 15, 20, 30, 45, 60 or 90 minutes.
Select the objective to find destinations.
Left-click a name to look there. Right-click to order selected units there.

### Town Control

Click a town beside the score to look there. Select two
infantry squads and right-click the town to send them down different streets.
For a second way into each block, hold **Alt** and right-click the town
name. The rings mark the outer rally points. Right-click the ground to pick
an exact spot. Leave mortars and artillery out of the selection for this
order, since they use Alt to fire.
Open the score for standings. The town flag and points are public.
Each block has a post. You need eyes on that post to see its owner,
capture progress or vacancy timer. A dash means the street is unobserved.
The instant you lose sight, the map drops that street's color and your
next town order stops using its capture status.

A squad holds one block with at least two fit members on foot. A house or
trench counts. Infantry, gunners, AT teams and marksmen can take blocks.
Medics, mortar crews, drone crews, engineers and recon teams can contest a
street or relieve your guards. They need a combat squad to take it.
Hold a neutral block for **20 seconds**. Enemy blocks take
20 seconds to neutralize first. A contested block stops paying. Defenders
who come back and fight erase one second of attack progress each second.
If the attackers leave, their progress fades even when two other armies fight there.

An empty block can keep paying for **45 seconds**. Returning guards stop
the countdown. Each full second they guard it uncontested earns one second
back, up to 45. After 40 seconds away, a squad that guards for 10 seconds
can leave for another 15. The block label shows the remaining grace time.

Each town earns **one point per second**.
**One block** is enough when friendly ground surrounds the entire town.
Hold **two blocks and the lead** if any approach is unclaimed, if a rival
holds or challenges another block, or if enemy or contested ground reaches
within 30 m of the town. Check **Map → Control** for the approaches.
A rival can stop the income without revealing which street they took.

If the front reaches a town you hold with one block, you keep that block
but stop scoring. Take a second block or secure the approaches to resume.

A 2–1 lead pays even during a fight on the fourth street.
At 2–2, send another squad to contest a rival block. Reach the point goal
with a lead to win. The default is 4,500. A tie plays on.

A squad split between blocks counts where it has the most fit soldiers.
Extra squads in one block cannot speed capture. A claim recedes by a second
for each second it goes unguarded. Points begin the second after capture.
With fog on, the forecast uses current income. With fog off it can also
account for empty blocks about to expire.

Choose 2,400, 3,600, 4,500 or 5,400 under **New battle → Point goal**. Holding three towns
without interruption takes 13:20, 20:00, 25:00 or 30:00 respectively, plus the time
to reach and capture them. The point goal is saved separately from time limits.

### Conquest

Conquest ends when only one army still has command. Send infantry to
the enemy headquarters. An undefended yard takes 20 seconds to seize.
Recruitment stalls during the raid. Keep a second FOB and you have 90 seconds
to retake headquarters if it falls. Lose every FOB and that chance ends.

### Holdout

Each third of the match has one pickup window. Stop a regular supply truck
and a fit guard on foot inside West Wells on Red Salt or South Works on
Foundry. The truck must have no delivery
assignment, passengers or squads boarding. Wait for the pickup report, then
stop within 20 m of FOB Alder to drop off the group. Deliver **two groups** before time runs out.
Thorn can intercept the truck on either leg. A truck already carrying a
group can finish a trip after its pickup window closes.

If the truck is lost, get another one to the pickup before the window
closes. Thorn wins as soon as two deliveries are impossible.

### Breakthrough

Breakthrough starts with three Alder squads. On Red Salt, leave one
to take a block in Quarry, Salt Market or Kilns and send the other two
to East Gate. On Foundry, hold a block in North Park, Union Square or
Rail Yard and send two squads to Heights. Get both squads into the eastern
streets on foot while that route is open. Each needs at least
two fit members across at the same time. Thorn can cut the route behind them
or hold the gate until time runs out.

### Base capture

To take or retake a base, right-click it with infantry, gunners, an AT team
or marksmen selected. Support teams can defend the yard. A raid
halts recruitment there while capture progresses. An unopposed FOB falls in
20 seconds. With defenders present, attackers need at least twice as many
people in the yard. Exactly two to one takes a minute. More attackers take
less time. Bring defenders back to reverse the capture and resume training.
A lost site refunds its queued orders. Other sites require uncontested control.

The starting headquarters are protected outside Conquest. In solo and co-op
you command Alder. In versus, check your assigned army in the lobby.

### Finding your way across Red Salt

[Red Salt](Art/RedSalt.png) spans 1,280 × 1,024 metres. Press **M** and
move the pointer over the map. The highlighted letter and number give
your grid reference. Each column covers 160 metres. Use the 50 m scale to judge shorter distances.

From FOB Alder in the southwest, follow the main road through
**West Wells (B5)** and **Salt Market** to **East Gate (G2)** near FOB Thorn.
The market sits at the centre of the map, on the northwest corner of **E4**.
To bypass it, follow the northern road through **Quarry (C2)** or the
southern road through **Kilns (F5)**.

You can enter 91 buildings within 135 m of the market centre. Look for the
domed salt exchange to the north, the drying hall to the south and the customs
house overlooking the east road. Only positions inside the four marked blocks
count toward town control.
Right-click a town name to spread your squads across its blocks. Right-click
a spot on the ground for a precise destination.

### Finding your way across Foundry

In Town Control, one rifle squad starts on the approach to your nearest
town. The other starts at headquarters with the truck and excavator.
You can order the forward squad straight into a block while the second
one takes a different street.

From **South Works**, follow the main road through **Union Square** to
**Heights**, or go around the centre through **North Park** or **Rail Yard**.
Vehicles can cross the tracks. A tower can hide a whole street from a
spotter across the square.

## Camera

Pan with the keys or drag with the middle mouse button. Scroll over the
field to zoom. **Q** and **E** turn the view unless you're placing a
building. **Backtick** shows the whole district. Click or drag on the
small map to move the view.

Select a squad to see each soldier’s name and status. Hover over a portrait
or a soldier up close to read their report. Click a portrait to see that
soldier’s local picture. Click another to switch. Orders still go to the squad.

Press **I** to follow the inspected soldier or the squad leader, then **I**
again to cycle. Pan to stop following. **Esc** leaves the personal view
and **F** centers on your selection.

## Selecting and moving

Click a unit or drag a box around several. **Shift** lets you change the
selection. Double-click a unit on the field to select its visible peers.
Click a unit in a mixed selection to pick it alone. **Tab** selects mobile
units without assigned duties, leaving posted and reserved teams in place.
Click empty ground to clear the selection.

**Save a group.** Select units and press **Ctrl+1-9** or **Cmd+1-9**.
Add to the group with **Shift+Ctrl** or **Shift+Cmd** and the same number.
Save an empty selection to clear it. Groups are yours alone for this battle.

Press the number to recall the group, or tap it twice to frame the units.
While a squad is aboard, the number selects its transport. After unloading
it selects the squad again. Visible numbered order cards take priority.
An unused number selects the matching roster unit.

On the squad card, **Locate** (**J**) finds a separated soldier and
**Regroup** (**C**) brings the squad together. Choose **Stand**, **Crouch**
or **Prone** for a stance, or **Auto** to let each soldier decide.
**Suppress** and the fire orders are on the selection. **Details** opens
the full unit report. Click a member to inspect them without changing
orders. Choose **Follow** (**I**) to ride along or **Back to squad** (**F**)
to restore the squad controls.

Right-click the ground or map to move. To choose the direction on arrival,
hold the right button at the destination on the field, drag in the desired
direction and release. Press **Esc** before releasing to cancel.
**Shift** makes infantry run on that move. A normal move restores walking.
Repeating the same move while it travels by radio keeps its place in line.
Changing the destination, pace or facing sends a new order.

To cover a junction, stop two squads on opposite corners without dragging
a facing order. Resting soldiers consider friendly watches within 32 m,
including sentries in separate trenches. They favor open approaches
away from their own base. An isolated squad can keep one rear guard
after a march.

When an infantryman outside calls out a close contact, a squad leader
or trench sentry within 20 m can turn to check the bearing if the caller
is in view. They still need to spot the target themselves. **Hold fire**
stays in force.

Right-click a finished trench to occupy the available posts. Soldiers
already in place keep their posts first. If the trench is short, the rest
look for cover nearby. Drag from the trench to set the facing. The squad
card counts arrivals as radio reports come in. If it shows **unassigned**,
right-click a longer stretch to give everyone a post. When you send a
squad elsewhere, its old posts stay reserved until the change is confirmed
and the soldiers clear the ground.

If a post closes while a soldier is approaching, they wait and retry the
same post. The squad card shows **Held up** beside the arrival count.
Troops already in the trench stay inside if a passage closes.

A blocked medic leaves the casualty available to another helper. If they're already
together, the medic can treat them in place. If you change a recovering
soldier's trench post under fire, they stay low until the pressure eases
and then head for the latest post. Moving between separate
trenches can take troops across open ground. To leave a trench,
start the move on open ground. To enter an ordinary house, select
infantry and right-click the house. Left-click it for building options.
Press **X** to hold position. This cancels the
move without interrupting recovery. A new order releases the unit.
See [squad reports](#watching-the-units) and [contested entrances](#contested-entrances).

### Carrying infantry

Select one or more squads and **right-click a friendly transport** on
the field, on the map or in the roster. A moving or turning vehicle stops
for the whole group. Squads wait in cover until the driver stops, then
board in selection order as space allows. The vehicle card shows occupied
and reserved seats.

Finish casualty care first. Boarding cannot interrupt a delivery in motion,
an evacuation or unloading. Moving a squad cancels its reservation.
Sending the driver away cancels all pending pickups.

| Vehicle | Passenger seats |
|---|---:|
| Rebel command bus | 18 |
| Supply truck | 12 |
| Infantry support vehicle | 8 |
| MRAP or Dorna pickup | 6 |
| Ambulance | 4 |

Tanks have no passenger seats. A parked supply truck can take passengers
without losing its route. It waits for boarding before continuing deliveries.
Wait for **Aboard** before driving away. Click a passenger
squad in the roster to select its vehicle. Passengers cannot fire, spot
enemies or capture ground from inside.

Drive to cover and choose **Unload** or press **Shift+U**. The driver
stops first. Each squad needs space at the rear or sides. If a squad
stays aboard, move to open ground and try again. Survivors of a wreck
try to get out under suppression.

## Field orders

Select one squad to use **Smoke**, **Stealth** or **Fall back** on its card.
Infantry and Gunners also have **Suppress area**. Press **K** or click
**Orders** to see the unit’s other tools and their costs below the minimap.
For orders that need a target, left-click the field or map. Check the
pointer for range or a reason the order can't start. **Esc** or right-click
cancels targeting. All four factions have access to these orders.

### Slip past a patrol or break contact

Select one or more squads on foot and press **Shift+K** to toggle stealth.
For one squad you can also click **Stealth** or **Leave stealth**.
Give a normal move or building order. The squad slows down, keeps low and
avoids unnecessary shots. Scouts and snipers are especially hard to spot
from the side or near cover. A doorway can help hide the approach, but
nearby guards, flares, exposed windows and gunfire can give the squad away.
Use **Hold fire** for complete silence.

Press **Shift+X** to break contact. Each squad runs away from its nearest
recent report, preferring a clear path to cover. With no fresh report it
heads toward its base. The order travels by radio. When it arrives, stealth
ends and fit soldiers can sprint. A squad under fire can spend its rescue
smoke. Hold fire stays in effect and the chosen posture resumes after the
run. A plain **X** still orders a halt.

### Defend a road

Stop Infantry, Volunteers or Combat engineers within 18 m of open ground.
Keep your own units clear while setting a field. It takes four seconds.
Moving away before it finishes returns the supplies.

| Field | Supplies | Effect |
|---|---:|---|
| AP | 45 | Threatens troops on foot. |
| AT | 90 | Damages a vehicle and slows it for eight seconds. |
| IED | 65 | Select **Trigger** and click your marker with a command link. Everyone nearby gets two seconds to move clear. |
| Alarm | 20 | Reports a crossing by an enemy, then expires. |
| Decoy | 15 | Looks like an AP field to an opponent. Does no damage. |

The Rebels pay 20% less. A field neither holds a block nor captures ground.
Units try to avoid known hazards. **Ordering a move directly onto a mine
marker can trigger it**, even if your own team laid it. Keep the exit clear
before sending another squad through.

Engineers and recon teams can spot a field within 24 m. Ordinary infantry
need to stop or lower their stance within 12 m. All need a clear view.
The army shares sightings. Enemy markers turn amber after ten seconds
without confirmation and expire after a minute. A distant clearance stays
unknown until someone checks the ground again. Choose **Clear field** on
a confirmed marker. Engineers take three seconds and infantry ten.

The same teams can deploy equipment within 8 m. A **roadblock** stops
vehicles but lets troops through. Leave a fit soldier resting within 4 m of
an **observation post** to staff it. **Camouflage netting** hides friendly
units within 4 m from aerial observation. Ground observers can still see them.

### Open a route

- Stop Infantry, Volunteers, engineers or an excavator within 7.5 m to cut
  wire (5 supplies), remove tank traps or a roadblock (15), or clear rubble
  (25). Ordinary infantry take twice as long. U.S. crews take 20% less time.
  A green mark shows where a passage opened.
- To demolish a bridge, stop a fit infantry soldier or engineer within 6 m
  and click the deck. It costs 60 supplies. Move clear within five seconds.
- To open a marked gap or replace a ruined bridge, select an excavator or
  engineers and click the crossing. Allow 100 supplies and 18 seconds for
  the excavator or 24 seconds for engineers, plus time to reach the bank.
  Once open, any army can cross.

### Recover vehicles

| What you see | Who to select | What to do |
|---|---|---|
| Damaged friendly vehicle | Supply truck or excavator | Park both within 30 m, unload passengers and clear the path. Pull the vehicle up to 10 m. A new move releases the cable. |
| Damaged hull or injured crew | Engineers or excavator | Park beside it out of combat. Each [paid repair](#supply) restores hull strength and treats one injured crew member. |
| Abandoned vehicle | Infantry, gunners or engineers | Click a visible hull your faction can recruit. Two fit soldiers need eight seconds beside it. Reserve a slot, the usual crew and a quarter of its supply cost. You pay on success. |
| Wreck | Engineers or excavator | Stop beside the wreck and salvage it for eight seconds to recover 30 supplies once. The wreck can still block traffic. |

### Scout and stay in contact

- Stop a **Recon team** and choose a direction to watch a 50° sector up
  to 240 m away. Smoke, terrain and buildings still block sight.
- Between 18:00 and 06:00, infantry can launch a **flare** up to 120 m
  for 20 supplies. The light lasts 20 seconds and helps **both sides**
  see exposed troops. Your army can launch one every 45 seconds.
- Park an MRAP or Dorna pickup and choose a point within 45 m to jam enemy
  radio support and scouting drones in a 100 m radius. Deployment costs
  60 supplies and takes two seconds. Moving ends the 30-second effect early.
- For a **field telephone**, stop engineers or a [capture squad](#base-capture)
  within 5 m of a friendly base, relay, outpost or held fortification.
  Click another within 150 m.
  A line costs 30 supplies and keeps its endpoints connected under jamming.
  A blast can cut the cable. Replace it after securing both ends.

## Building and digging

**Your excavator builds and digs.** Press **Z**, choose a card and point at
the ground. Check the cost, work time and facing. Click when the outline is green.
The nearest idle excavator drives to the site. Select one before placing
the order to use that machine. Travel takes extra time.
For a red outline, read the reason and move the plan. **Find open ground**
moves the camera without placing anything. Leave the delivery road clear.

Drag to set a building’s facing, turn with **Q** or **E**, or press **R** for
a quarter turn. **Shift+wheel** turns the plan in smaller steps. Hold **V** for free placement. Use **C** for the suggested
clear site or turn on **Fit nearby**.

**Inspect a job.** Click its marker to find the crew and see progress,
time left on site and the current refund. When work stops, the same panel
shows why. An outpost opens its staffing plan.

**Send help.** Select any infantry squad and right-click the unfinished
site. The order goes by radio. Each soldier at work adds 10% speed, up to
60%. If the excavator leaves, the crew waits. Select another excavator
and right-click the job to resume work.
Order a replacement under **Vehicles → 4**.

**Draw a trench.** Press **T** and drag. **As drawn** follows your hand,
**Straight** joins the ends and **Zigzag** adds bends. Check the joins and
the whole line before you release. If a section is red, shorten the line
or try clearer ground. A standalone trench needs at least 3 m. Bends add
digging time. Trenches cost no supplies.

You can also click the start and end. In **As drawn**, the default,
press **V** to pin a bend at the pointer before placing the trench.
**Backspace** or **Undo point** removes one point. Hold **Shift** or use
**Repeat** to keep placing. With clicks, the last end becomes the next start.
**Right-click** undoes a bend or cancels the current stroke first. **Esc** exits. To cancel work already
placed, leave the tool, point at the unfinished work and press **Delete**
or **Backspace**.

Each excavator digs one trench at a time at 2 m per second before help.
Choose **Dig in** on the squad card, then click the ground for a short
trench or drag to draw one.
For a finished trench, use **Occupy** or right-click it with infantry selected.

**Extend from cover.** Select a rifle or guard squad inside a finished
trench, choose **Extend** and drag from the trench to dig by hand.
At a staffed outpost, choose **By hand**. An excavator digs faster.

**Build defences.** Open **Defence** for a three-person **MG nest** or
five-person **Bunker**. Snap its rear entrance to a trench or an outpost
to give the crew a covered way in. The fan follows the ground and shows
where terrain or buildings cut off the shot.

**Upgrade a nest.** Click the nest to see its firing arc. Hover over
**Upgrade to bunker** to compare the narrower arc before you commit.
You can also point the Bunker plan at a friendly nest. Hold **V** to
place a separate bunker. Allow room on both sides for the wider walls.

The upgrade adds a roof and two posts for **60 supplies**. It takes
14 seconds on site before bonuses or help. The crew keeps firing from
the original nest until the roof is ready. Facing, crew and the trench
entrance carry over. Cancelling leaves the nest and returns the unspent
part of the upgrade. **Repair nest** keeps the open gun and its wider arc.

Sandbags, wire and tank traps need at least half a metre. Press **C** to pin a corner.
Hold **V** to bypass snapping. **Backspace** removes the last corner.

**Repair, fortify or adapt.** Click a building and choose **Fortify** or
**Repair and fortify** for 60 supplies. Deselect mortars and artillery before using
**Alt+right-click** to fortify a house. Even one in a mixed selection
makes that shortcut a fire order. Choose **Adapt** to fit an eligible building
with a medbay, depot, radio station or bunkhouse for one staff member and
half the supply cost, rounded up. The same job repairs damage as long as
the building is still standing. Choose **Hold building** or right-click with
infantry to occupy it. If friendly squads have reported in, the panel shows
open posts and how many of the selected soldiers would stay outside.
An unreported building may still have defenders. For an empty gun, request a team from its panel.

Trenches cost only digging time. Wire, sandbags and tank traps cost 2, 4
and 6 supplies per metre respectively, with lengths rounded up. An MG nest
costs 80 supplies, an outpost 135 and a bunker 140. Bring your own crew.
A radio station costs 95 supplies and one person. A medbay costs 110
supplies and a supply depot 130, each with two people.

Place a bunkhouse or medbay
inside a base area. Place trenches, defences and forward bases within 30 m
of a friendly unit or inside a base area. The unit can then move on.
A nearby enemy report blocks new work for 10 seconds after the last sighting.
Keep control of a building while repairing or adapting it. If work stops,
the marker shows why and counts down to cancellation after 30 seconds.
Unused supplies return to you. Finished trench sections stay in place.

### Where you can build

The main base reaches 60 m, a forward base 50 m and a depot or outpost
28 m. A depot holds 480 stores and refills trucks. An outpost holds
240 and gives troops first aid and twelve trench positions.
Use the small map to check the boundary. Nearby bases and outposts
can connect to trenches when the ground allows. Hold **V** to place
the building alone.

### Outposts

An **outpost** has twelve seats in a trench ring. Choose **Outpost** and
click the ground to build it empty. Staffing is optional and costs extra.
Right-click the finished outpost with a team selected to send it there.
To order new teams, choose **Add** before or during construction, or
**Request** once the outpost opens. **Request & wait** saves the request
until the base can queue it. Each team costs one unit slot. The base
starts queuing planned teams five seconds after construction and charges
for each as it enters the queue.

An incapacitated occupant keeps their seat but cannot cover a shift.
If nobody in a requested team can serve, the base orders relief when
there are enough free seats. If the team recovers before help leaves the base,
you get a refund.
The base replaces requested teams at full cost. **Cancel request** ends
an unpaid request. **Stop & refund** cancels a queued team and returns the
people and supplies. **Stop replacements**
ends replacements and recalls the team the base sent.
It leaves teams you sent yourself in place. Giving a requested team another
order also ends replacements. Sending your own team of the same type
refunds a queued order. Hold keeps the seats and stops post duties.

Choose **Runner** to [hire a courier](#supply) for 40 supplies and one person.
The runner uses no unit slot. Your garrison stays in place.

### Medbays and replacements

On a wounded squad, **Send to medbay** moves the whole squad to the
nearest available medbay. To choose a different medbay, open it and use
**Send here**. Its patient list shows treatment and recoveries. Treatment
starts inside the ring, out of fire, and pauses during a takeover.
Incapacitated people need someone to carry them.

**Request medic team** trains a squad at the FOB and sends it to the medbay.
The order waits through shortages and replaces lost teams at normal cost.
Cancel training for a refund. Once the medics leave, cancelling stops the
trip and any attempts to find another route. Medics finish any treatment in progress.
Choose **Release team** to stop
automatic replacements and free the squad for other orders. Giving the
squad a direct order also stops replacements. A medbay works without a dedicated squad.

Each person has a route, condition and local observations. Medics carry
casualties to the nearest reachable clinic or FOB entrance. If the way
closes, they look for another entrance or an open service nearby. They
stay inside the trench on a protected carry. With no safe route they treat
the wounded in place and leave recovery of the fallen for a later attempt.
A cross marks the unit. Its card shows how many are hurt.
The radio log groups casualty reports by unit. Medics can still report a recovery after
the unit's final roll call. Death is permanent.

**Replace a fallen soldier.** Once the squad reports the death, it can
take a recruit even if the body is out of reach. Stop within 20 m of a
friendly FOB, bunkhouse or stocked outpost, or within 15 m of a loaded
supply truck or IFV parked without a delivery assignment. Keep the squad
out of combat for six seconds per recruit. Finish work and casualty care first.
The recruit needs a clear way in and a free post if the squad is garrisoned.

When a replacement is next in line to lead, the acting leader stays in charge
until the two are within four metres for two quiet seconds.
Each replacement costs one person and the unit's per-member
supply cost rounded up. Replacing one member of an infantry squad costs 30 supplies.

## Recruiting

Choose **Base**, **Defence**, **Infantry**, **Vehicles** or **Support**
directly below your resources. Click the active tab again or press **Esc** to close it.
**Z** cycles through construction and **R** cycles through recruitment and support.
Click a card or press its number on the open tab. Hover to check the cost.

| Number | Infantry | Vehicles | Support |
|---|---|---|---|
| 1 | Infantry / Volunteers | Tank | Supply truck |
| 2 | Medics / Rescue crew | Infantry support | Ambulance |
| 3 | Gunners / Town guard | MRAP / Dorna pickup | Command bus (Rebels) |
| 4 | AT team | Excavator | |
| 5 | Mortars | [Mobile artillery](#mobile-artillery) | |
| 6 | Marksmen | Katyusha (Russia) / Sokol 122 (China) | |
| 7 | Drones / Survey crew | | |
| 8 | Combat engineers | | |
| 9 | Recon team | | |

Field units reserve supplies, people and a unit slot immediately. Convoy
trucks use supplies and people but leave unit slots free.

A squad costs 180 supplies and six people. Training takes 16 seconds
plus travel time. The Rebels use the second name in the Infantry column
where two are listed.
See the [Rebel roster](#rebels).

The U.S. and China field the **Swift MRAP**. Russia uses the **Sova MRAP**
and the Rebels use the **Dorna pickup**. Each carries six passengers and 120 stores.
Park one or an IFV within 15 m of a squad to share supplies.
The crew keeps its own ammunition separate. The MRAP’s raised floor protects
against low blasts directly underneath. Explosions beside the wheels or at
cab height can still damage the vehicle.

Right-click a recruit card to cancel the last matching manual order.
Cancel automatic staffing at the outpost or medbay that requested it. Press **G**
and click land to set a rally point for arrivals. Press **G** again to
clear it.

Each forward operating base (FOB) can queue 12 orders. It prepares one
at a time. Other bases can work at the same time. Click a friendly FOB and
choose [**Deploy new units here**](#supply) to change where new units
start. Switching clears the rally point. Queued units
still deploy at their original base. If an exit stays blocked or housing runs out,
the base retries for 30 seconds, then refunds the order. A captured base
refunds unfinished orders.

With standard settings you start with 100 supplies and no free people.
Two squads, a loaded supply truck and an excavator leave eight of your
12 unit slots free. The attacker in Breakthrough starts with a third squad.

The first truck arrives at 15 seconds, bringing you to 220 supplies and
six people. You can order infantry, gunners or an AT team right away.
Infantry uses all six people and leaves 40 supplies. An AT team leaves
three people but only 25 supplies. The next delivery pays for medics.

A **Bunkhouse** costs 120 supplies and two people and adds four slots.
Converting a house costs 60 supplies and one person for the same capacity.
A **Forward base** costs 300 supplies and four people. It adds four slots,
its own order queue and a supply road. Each outpost adds one slot.

If you lose your last excavator at capacity, you can still order one under
**Vehicles → 4** for 150 supplies and one person. It counts toward
your total. Build housing to reopen regular recruitment.

## Unit prices

**Infantry**, **Vehicles** and **Support** show the full roster for your faction from the start.
Shared units cost the same for everyone. Only the Rebels can order the command bus.

| Unit | Supplies | People |
|---|---:|---:|
| Outpost runner | 40 | 1 |
| Medics / Rescue crew | 105 | 3 |
| Recon team | 135 | 3 |
| Supply truck or Rebel command bus | 150 | 2 |
| Excavator | 150 | 1 |
| Combat engineers | 160 | 3 |
| Infantry / Volunteers | 180 | 6 |
| Drones / Survey crew | 180 | 2 |
| Ambulance | 180 | 3 |
| AT team | 195 | 3 |
| Gunners / Town guard | 200 | 5 |
| Dorna pickup (Rebels) | 240 | 2 |
| Mortars | 270 | 3 |
| Marksmen | 280 | 2 |
| U.S., Russian or Chinese MRAP | 280 | 2 |
| Infantry support vehicle | 390 | 3 |
| Badger M81 (U.S., China) | 425 | 4 |
| Branik Four (Rebels) | 490 | 3 |
| Sokol 122 (Russia, China) | 545 | 5 |
| Tank | 580 | 4 |
| Katyusha (Russia) | 760 | 6 |

With 100 starting supplies, an open road and no spending, you have 340 at
1:00, 460 at 1:45 and 610 at 2:30. A tank takes another 48 seconds to
prepare, plus travel. Two AT teams cost 390 together. You can order the
first at 0:15 and the second at 1:45. They use two slots and six people.
Use separate firing angles to hit side armour.

Click **Delivery** to open headquarters, then choose **Upgrade convoy**.
Each extra convoy truck costs three people and takes 30 seconds to prepare.
The second truck costs 240 supplies. Each further truck costs 30 more,
up to eight trucks in all. You can queue several upgrades. Cancelling one
also refunds the price difference on later upgrades in the queue.

The second truck cuts the interval to 36 seconds, the third to 31.
Each truck after that saves another second, down to 26 seconds with eight.
Upgrades leave the current trip unchanged. Convoy trucks
and runners use no unit slots. With room for every recruit, the second
truck adds 40 supplies and one person per minute. It takes six minutes of
that faster service to earn back its supply price.

## Reports and the radio log

The minimap stays under the navigation buttons while the field is open.
**Units** and **Map** show the latest reports. A gold order is waiting
for a reply. **Fall back order sent** means the message is on its way.
**Breaking contact** means the squad has reported movement. A refused or
blocked order shows the reason on the squad card. At wide zoom, nearby reports share a marker. Hover over it
to see how many are still in sight.

Press **N** to visit the next urgent report. **Shift+N** returns to your
original view and zoom. Both work while paused and keep the current selection.
Click an alert to visit its reported position. The alert clears when a new
report resolves it or the event expires. A sighting’s age runs from when
someone saw it. **Radio** (**L**) filters the latest 24 dispatches and
skips routine acknowledgements.

### Reports and decisions

The resident commander groups important reports and reacts after the
[difficulty setting's delay](#difficulty-and-settings). It plans spending
and production every five seconds on all difficulties. The
commander in Town Control sends guards to different blocks, moves a third
squad to break ties and waits for relief before leaving a defended street.
It uses public flags and recent reports from troops on the street to
choose a block. In Holdout it can intercept the evacuation truck. In Breakthrough
it can contest a route or defend the crossing. All armies use the same
construction, recruitment and delivery rules.

When the resident commander attacks with two groups, it fights by fire and
flank. One group goes to ground where it can see the objective, at rifle range,
and fires on it. The other swings round the outside to come in from the side,
out of the defenders' sight where the ground allows. Only then do both go in.

### Map views

Press **M** for the district map. Scroll over **Map** or **Control** to zoom
toward the pointer. Use **+ / −** to zoom around the center. Drag the zoomed
map or use **WASD** to pan. **Backtick** fits the whole district again.
When zoomed in, click the small district map in the sidebar to jump to
another street at the same scale. The gold frame shows the area in view.
Hover a roof to highlight its entrance and check its last report. On
**Control**, point at a block to see its name and status in the sidebar.
Map and Control keep the same view when you switch.

The bright roads connect the towns. Fine
contours mark three metres of elevation. Point at the map to read the grid,
elevation and straight-line range from your first selected unit. Friendly
circles mark infantry and squares mark vehicles. Hover a unit on the map
or in the roster to trace its route. Select it to keep the route visible. The roster
lets you pick units that share a position. Hover a town for block boundaries
or open **Control** to see all of them. The minimap's left edge has shortcuts
to your base, the rival base, Control and Supply.

Pull back to the district view to see estimated control on the terrain
and minimap. The colors stay visible at the widest zoom. Reported ground
stays claimed when a unit leaves. If both sides leave a contested area,
the last uncontested owner keeps it. **Map → Control** shows the same estimate. Mint
marks friendly ground, coral marks enemy ground and amber marks contested
ground. Neutral ground has no control color. An unobserved block also
has no color. Point at it to check which applies.

Field overlays appear only in select mode. Use **Keep control visible**
to pin the colors. Pinning **Supply** replaces them with supply routes.
Click the highlighted flag beside the minimap to unpin control.
The estimate combines known bases, visible blocks and the last 30 seconds
of unit reports. Patrols that overlap an active headquarters can cover
up to twice their usual reach. Roads help connect them. Trees and slopes
restrict the link. Distant patrols and old claims cannot extend that bonus.
Hover in **Control** to inspect reports within 60 m. Town Control uses
your command post’s picture even when the overlay is hidden. Switching
views never changes placement, spotting or scoring.

## Supply

**To keep a forward base supplied**, click its name and choose **Add supply truck**.
The FOB supplying that road prepares a truck for 150 supplies,
two people and one unit slot. It delivers to the base you clicked, waits when
the base is full and makes more trips as stores run low. Your deployment base
and rally point stay the same. Right-click the row to refund the last truck
still queued for that base.

**Send truck** assigns a truck you already own. At the main base, choose
**Upgrade convoy** for more frequent deliveries from the map edge.

**For a truck you direct yourself**, choose **Support → Supply truck** or open
**Support** and press **1**. It starts at your active base and follows your
rally point. To change that base, choose **Deploy new units here**.

Under the speed controls, click a numbered unit icon to select it. Click again
to locate it, or Shift-click to add it to your selection.

At the top right, click the crate for the supply map, the people to recruit,
the unit count for the roster or the truck to open headquarters.
Hover over the truck to see what the next delivery brings.

Click a friendly **FOB** or **outpost** name in the field to see its
reported stores and deliveries. Each order shows the supplies and
people it needs. Hover over the row for details.
Press **Esc** to close the panel.

**Delivery** shows the countdown, supplies and recruits on the next truck. After the first delivery,
trucks arrive every 45 seconds until you [upgrade the convoy](#unit-prices).
They bring up to three recruits to refill your reserve of 12. People
reserved for training and unfinished buildings still count until the unit
deploys or the building opens. A truck carries 120 supplies plus 10 for
each empty seat. With 10 people in reserve you get two recruits and
130 supplies. With 12 you get 150 supplies and no recruits. Once the truck
departs, its load is fixed. Each truck also brings up to 360 ammo.
Losing headquarters in Conquest pauses deliveries from the map edge.
Your trucks can still move stores from a surviving FOB through linked depots.

At an **outpost**, choose **Runner** to hire a dedicated courier for
40 supplies and one person. Each post can hire one runner, who uses no
slot and leaves your garrison on duty. Each trip brings back up to 60 stores from a
stocked FOB or depot within 260 m. The runner weighs the walk against
the available load and uses connected trenches in both directions.
Small top-ups wait until a pack is needed. Low stock and urgent reports
send the runner sooner. The runner row shows the current pack and the
total delivered by runners to this post. **Find** shows the last reported position.
A lost pack never reaches the post. Hire a replacement if the runner dies.

Click a team at the outpost to request it. The post will order
replacements at full cost until you cancel the request. **Find** shows
you where the team is. Choose **Supply** to see the site on the map.

**Keep soldiers supplied.** The solid outer ring marks where each soldier
can refill from a friendly FOB, depot or outpost, up to 35 m away.
The squad leader can be farther away. Empty weapons get the first
rounds. Bring vehicles or the squad leader inside the dashed 20 m ring to refill
vehicles or shared reserves. Parked trucks leave one eighth of a forward
site's target stock for the troops. When local demand drains the shelf
to a quarter or empties it, the site requests supplies over the radio.
An outpost reports stock within 150 m of a friendly base or radio station.
A Russian field station can also carry the signal within 15 m. Check
**Stock radio** for the link and **Stores** for the age of the last report.
After a cut, the link can return before the next count arrives. A hired
runner can carry the report while the radio is down.

**Repair a vehicle.** Park within 20 m of a friendly FOB or depot, or
within 15 m of a loaded supply truck parked without a delivery assignment.
Finish any work and stay out of combat. Repairs can start four seconds
after the last hit. Each point of hull strength costs supplies, treats one
wounded crew member and takes four seconds. Russian field repair teams
finish each point in three seconds. Wrecks cannot be repaired.

Open **Map → Supply**. Right-clicks here issue no field orders. Click a
depot label to inspect it without changing deliveries.
The first row shows the most urgent request
without a truck. Choose **Send** to assign an available truck. Select
**Trucks** to see what each vehicle carries, where it is going and why
it stopped. Select a truck to see its current route.

A truck waits while its team has enough supplies. If the team moves, the
truck meets it where it stops. When a destination is in a fight, the
truck waits farther back. Move the team to the truck for supplies or
wait for the area to clear. If the truck is lost, an available truck can
take over. The dispatcher leaves trucks on Hold or under other orders alone.

Two trucks can share a narrow entrance. A truck leaving the site may back
up to give an arriving truck room to turn. Its route stays active.

Each trip picks a loading site automatically. Trucks can draw from FOBs,
depots and outposts with spare stores. Use **Detach** to free a truck
or **Hold (X)** to stop it and keep it out of future assignments. Both end
the route and keep any cargo aboard. Pausing a road stops new automatic
deliveries. Trucks already on the road finish their trip. Hired runners
can still use a paused route.

### Truck routes

Choose **Send truck** on a unit, forward base or outpost to start a repeating
delivery. If the driver needs to wait, choose **Assign truck** to reserve the truck now. Click the assigned truck’s name
to inspect the route. Your supply truck starts
with 360 stores. The base chooses a free truck and pickup automatically.
To send a specific truck, select it and right-click a friendly team or
supply destination on the field.
This replaces its current assignment. Trucks on Hold stay out of automatic picks.

Infantry cards count each mobile member's personal supply plus the shared
reserve, using the latest reports. The small bar on each soldier shows their
own share. Every half second, soldiers within 35 m of a stocked friendly
FOB, depot or outpost can draw ammunition directly, even when their leader
is elsewhere. Empty weapons get priority over top-ups and idle truck cargo.
The inner 20 m ring serves vehicles and shared reserves.
Away from a site, park a loaded supply truck or infantry support vehicle
within 15 m of the squad leader or vehicle that needs ammunition.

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

### Holding position

**Hold (X)** stops a unit and ends a truck's assigned route. A stationary
drone team continues its local patrol. The roster shows **Holding** once
the team confirms the order and settles. Hover over the team for its last reply.

New orders travel by radio. A team keeps doing its current job until the
replacement arrives. An older order still in transit cannot start after
you replace it. If a replacement falls through before the team accepts it,
the map shows the previous order and route again.

Passing traffic and new construction plans leave units on **Hold** in place.
If the ground under a unit becomes impassable, it moves to the nearest
open spot. Teams crossing a planned site keep their destination.

A team waiting to retry a blocked route shows **Held up** and keeps
its route on the map. Pausing or detaching a truck stops these retries.
A truck that has to park short of its destination reports the remaining distance.

## Radio chatter

**Waiting** counts up from the moment you sent the order. **Last report
took** measures the time between the squad sending its last report and
your receiving it. Hover over the signal bars to check the squad’s radios,
nearby relays and the leader’s condition.

Toggle **Radio range** on the squad card or in **Map**. Solid blue rings
mark faster messages. Broken rings show planned or inactive coverage.
Headquarters reaches 40 m, a linked forward base 52 m, a radio station
65 m, a parked command bus 50 m and a Russian field
station 15 m. [Outpost stock reports](#supply) use a separate network.

**Settings → Audio → Radio chatter** defaults to **Reduced**. Choose
**Urgent only** for fewer spoken interruptions or **Full** for more
conversation. Reduced skips routine radio clicks and many replies from
command. Urgent calls still come through. The written log stays the same.

Open **Radio** with **L**. Choose **All**, **Alerts** or **Losses**, then
scroll or click the scrollbar. Click a row with a grid reference to visit
that position. A spoken subtitle takes you to the speaker’s last report.
**Shift+N** returns to your original view and zoom.
See [what the rival knows](#reports-and-decisions).

## Sight and fire

### Fire orders

To cover a crossing, select Infantry or Gunners and click **Suppress area** on the squad card.
Click ground the squad can see. They fire bursts for up to eight seconds,
using their own ammunition. **Hold fire** stops the bursts. Troops check
their line of fire before shooting, but someone crossing after a shot
leaves the muzzle can still get hit.

Riflemen carry 30-round magazines, marksmen use 10 rounds and machine
guns use 60-round belts. Reloads take 2.4, 3 and 5 seconds respectively.
At close range, infantry can fire rapidly at the cost of accuracy. A
relief gunner takes over the remaining belt at a fixed gun.

On **Fire at will**, a soldier who sees someone shoot at them gives that
enemy extra attention for about a second. A closer enemy or a specialist
can still take priority. If a target ducks below a window, the soldier
can engage another visible enemy while the first one stays down.

Select one or more units and **right-click a visible enemy soldier or vehicle**
to make it their only target. For a precise pick, press **P** or choose
**Force target**, then left-click. A miss in this mode keeps the picker open
and leaves your route alone. **Esc** or right-click cancels the picker.

The card shows the order and the latest report. In a mixed selection, only
units with suitable weapons take the order. Troops keep their current route
and can switch windows for an angle. Each shooter still needs ammunition,
range and a clear shot. AT launchers are most effective within 75 m and can
attempt a shot out to 125 m. Ordinary infantry need grenades to attack
armour at 8–24 m.

**Escorts only** means the launcher cannot engage the marked infantry.
**No direct sighting reported** means nobody able to take the shot has
reported seeing the target recently. Another squad may still see it.
**Awaiting aim** means a shooter saw the target but hasn't reported
tracking it. **Tracking** means at least one shooter has picked that
target. They may still be steadying their aim or reloading.

Against a full-strength tank, AT teams need three rocket hits from the
front or two from the side or rear. A Dorna pickup, infantry support vehicle
or MRAP can survive one rocket to the front. A direct side or rear
hit destroys it. The hull's facing at impact counts.
Launchers duck behind window sills to reload, then come back up to
find their target. A rooftop offers no such protection.

If contact breaks, the mark stays at the last sighting for about four seconds
of battle time. Nobody fires at the marker. Units resume automatic fire when
the sighting expires or the target is visibly down. Moving, holding position
or entering a building keeps the mark. Work and supply orders clear it.

- **Hold fire** (**/**) pauses weapons, including mortars and mobile artillery.
  Troops keep moving and observing. In a mixed selection, **/** puts
  everyone on hold. If all are already on hold, it resumes fire instead.
  Rounds in flight still land.
- **Fire at will** (**Shift+P**) clears the target, hold fire or suppression
  and lets units choose their own targets again. A paused battery resumes
  its mission. **X** holds position and cancels the mission.
- A new target releases hold fire. Mobile artillery takes a point on the
  map instead of a moving target. Use **Alt+right-click** on open ground
  for a mortar or artillery mission.

### Spotting and range

Units observe and fire on their own. The map can lag behind events.
Bright ground shows where your troops could see a standing
person in the open. A light haze marks [friendly ground](#map-views)
that nobody can see. Unwatched ground darkens when it becomes contested
or changes hands. The Reaper camera
uses its own view. Cover can still hide enemies or block a shot on bright ground.
While an enemy is in sight, its marker follows it. When sight breaks,
the marker returns to the last radio report and ages into a question mark.
A red frame on a unit means contact.

Select a team and open the district map with **M** to see its reach.

- [Mortars](#mortars) can fire at positions 70–750 m away.
- **Marksmen** and **AT teams** have dashed rings at 200 m and 125 m respectively.
  A report can appear beyond the ring or behind cover.
- **Drones** (**Survey crew** for the Rebels) survey a 144 m radius around
  the aircraft. White dashes show the patrol route. **Find drone** centers
  the view on the moving circle.
  Once airborne, press **U** or choose **Set patrol**. Click the field or map
  to fly a 42 m orbit around a point within 180 m of the crew. **Shift+click**
  holds the aircraft over the point instead. You can redirect it in flight.
  Sight follows the aircraft as it travels. Moving the crew recalls it.

  For a one-way attack, choose **Dive** and click a marked enemy soldier or
  vehicle on the field or map. **Esc** cancels before you click. Committing
  costs 75 supplies and ends scouting. A warning about nearby friendlies
  still lets you attack. The blast can hurt your own troops.
  A direct hit destroys a truck or takes 7 of a tank’s 20 health.
  The drone tracks just that target for up to 12 seconds. If it loses sight
  or the crew has to take cover, it dives at the last seen position.
  Medical teams and enemies in protected starting yards cannot be targeted.
  The crew gets a replacement 60 seconds after impact. An unpinned operator
  can launch while stopped outside or resting in cover away from fire.
  In a garrison, wait for the team to reach its posts. One operator needs
  an open rooftop or a friendly outpost ring.

Choose **Infantry** and order a **Survey crew** for the Rebels
or **Drones** for any other faction. The two-person team costs 180 supplies.

### Weapons and ammunition

A unit can spot an enemy beyond its weapon’s reach. These are the distances
in the district for a standing target in daylight. Crouching, going prone
and taking cover make people harder to see. Firing gives them away.

| Weapon | Maximum shot | Open sight |
|---|---:|---:|
| Rifle | 125 m | 130 m |
| Infantry machine gun | 150 m | 160 m |
| AT launcher against vehicles | 125 m | 130 m |
| Marksman’s rifle | 200 m | 220 m |
| Fixed machine gun | 200 m | 200 m before the post’s sight bonus |
| Dorna or MRAP roof gun | 180 m | 195 m |
| IFV autocannon | 200 m | 215 m |
| Tank gun | 300 m | 315 m |

The marksman’s companion sees 170 m and carries an ordinary rifle.
Medics, drone crews and mortar crews use their rifles for defence within 40 m.

Holding the same target in sight improves aim. Turning to a new target or
moving breaks that focus. A target crossing the sight is harder to hit than
one running straight towards it. Riflemen usually switch to single shots
beyond half their range. Longer bursts spread out, especially on the move.

On a normal move, riflemen pause longer for a distant first shot. When a
rifle or gun squad advances in two groups, one soldier can stop early to
watch the target while the others move up. **Hold fire** still applies
during the switch. A soldier can take cover again if a new threat appears
farther along the route.

Use **Run** to cross an exposed stretch. Fit soldiers keep going under
light fire. Pinning, injury or exhaustion can still interrupt the crossing.
A normal move lets them break for cover again. Vehicle turrets can track
contacts while driving.

Select a vehicle to check the last load its crew reported. A tank starts
with 12 **Punch** and 12 **Blast** rounds. The crew chooses Punch against
vehicles and Blast against infantry, switching automatically if either runs
out. IFVs start with 180 autocannon rounds. Dorna pickups
carry 240 machine gun rounds. MRAPs carry 300. Each 60-round belt takes
five seconds to replace. Crews report low and empty loads over the radio.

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

### Mortars

All four factions can recruit mortars. Select the team to see its range,
activity and remaining rounds. **Show range** opens the district map.
The red dashes mark the 70 m area that's
too close. The gold arc marks the 750 m outer limit. When that limit
extends beyond every corner, the map says that everything outside the red
ring is in range. **Pick target** accepts a
click on the field or map. Escape cancels picking. A gold line connects
the team to its target. **Find target** centers the camera there. After
the last shot the card counts down to impact. You can still find the
target until that shell lands or you give a new order. Hold (X) cancels the
assignment and pauses automatic orders until you move or pick a new target.
Crews can fire and turn from the trench ring of a friendly outpost.
Leave other buildings before assigning a mission.

A three-person team costs 270 supplies at the selected FOB. A full crew
needs 30 seconds to set up after moving. From West Wells it can cover Salt
Market, about 433 m away. A shell takes about 12 seconds to fly that far,
plus time for the radio order and for the crew to turn the tube.

Use **Option/Alt + right-click** on open ground to order fire directly.
The crew keeps aiming at the point you chose even if the enemy moves.
Pick a position you expect them to hold. The card shows how many rounds
the crew has ready, up to 18. The team draws from its shared reserve
between shots and can restock at a depot or supply truck.

- The crew fires one ranging round. A friendly soldier, scouting drone or Reaper
  watching the burst can correct the aim. A spotted hit within 20 m starts the volley.
  A wider miss can require another ranging round.
- If nobody sees the burst, the crew proceeds with your order after the
  first round. Six more shots follow about 2.5 to 3 seconds apart. They
  cover a wider area around your mark without an observer. The spread
  grows with distance, especially along the line of fire.
- Without a direct order, crews choose recent reports of enemy groups.
  They skip targets within 45 m of friendly troops and cancel after two
  ranging rounds with neither the target nor the burst in sight.
  Direct orders bypass that friendly distance check.

Troops near the impact hear the shell coming. Their unit calls "Incoming"
and most throw themselves flat. At 12 m about two in five people standing
in the open are hit, and far fewer lying flat. Trenches and walls provide
cover, but a shell can land in a trench or come through a roof. The blast
can shake troops up to 55 m away. A sharp whistle drops in pitch and
grows louder as the round arrives. The burst throws up earth and smoke
with a low ring of dust.

### Mobile artillery

Open **Vehicles** and press **5** for your faction’s gun or
**6** for Russia’s Katyusha or China’s Sokol 122. Select the vehicle and
use **Pick target** or **Alt+right-click** to fire at a point. You can
order a shot through a friendly-fire warning. The rounds can hit your own troops.

| Vehicle | Range | Set up / pack | Rounds carried | Salvo | Stores to replace a salvo | Wait after salvo |
|---|---:|---:|---:|---:|---:|---:|
| Badger M81 (U.S., China) | 90–440 m | 12 / 7 s | 24 | 4 | 40 | 35 s |
| Sokol 122 (Russia, China) | 230–450 m | 16 / 8 s | 12 | 3 | 60 | 50 s |
| Katyusha (Russia) | 240–410 m | 18 / 10 s | 16 | 16 | 320 | 150 s |
| Branik Four (Rebels) | 215–435 m | 7 / 4 s | 4 | 4 | 120 | 95 s |

Shots spread farther from their aim points on longer missions. A spotter
can correct the Badger or Sokol. Rockets still cover the marked area, with
each rocket scattering around its own point in the pattern.

With standard deliveries and no other purchases, the first Badger can
finish setup at **2:32**, the Branik at **3:17**, the Sokol at **3:30**
and the Katyusha at **4:29**.
Add travel and radio time. Two AT teams cost 390 supplies and can both
leave the yard by **2:03**. A foot mortar can finish setup at **1:50**.

- **Badger** can screen a crossing. With **Pick target** active,
  **Shift+click** to lay smoke. Or use **Alt+Shift+right-click** directly.
  The Badger fires four smoke rounds in 3.6 seconds, then packs up
  automatically in seven seconds. Foot mortars fire three smoke rounds.
  Other guns skip the order. Each cloud blocks sight for both sides for 14 seconds.
  The Badger's open roof leaves it vulnerable to blasts until it finishes packing.
- **Sokol** hits buildings hardest. Keep a spotter watching the impact
  so the crew can correct later shots.
- **Katyusha** fires 16 rockets over nine seconds across the marked 64 × 32 m
  area. The first eight sweep the near half, then the next eight sweep back
  across the far half. Press **X** to save the rest when the street clears.
  Each rocket costs 20 stores to replace. A full rack takes 320 of a
  supply truck’s 360 stores. Automatic fire needs at least three nearby reports.
- **Branik** fires two pairs across the marked 32 × 12 m area. Aim across
  a crossing just ahead of moving troops. It can fire all four rockets in
  4.2 seconds and pack in four more. Move back to a truck during the long
  reload. A full 360-store truck can replace three complete salvos.

Turning over 25° from the original aim costs all three trucks another
pack and setup cycle, even in small steps. The Badger can turn 90° either way.
Choose **Hold fire** to pause the mission and **Resume** to continue.
**X** breaks off the mission. Rounds already airborne still land.
Changing targets or reloading keeps the firing interval. Automatic fire
requires a cluster of reports. The crew checks for friendlies before each
launch and stops if they enter the danger area.

The selected gun shows rounds left as it fires. The supply map uses the last
radio report. **On report** means you can assign a truck now. It waits for
the crew to report spent rounds before leaving.

To retake a block, spread out on the outer streets when you hear the
incoming warning. Send a team inside the gun's minimum range while it packs.
Vehicles cannot capture a block. Each mobile gun aiming into Salt Market must move
outside its starting yard's Reaper protection first.

### Battlefield sound and impacts

Visible rounds pan past the camera. A near pass, a report and an impact
can come from different places. Unseen fire gives away no direction to its
source. You hear the landing and a muted, late report. Zooming out quiets
small details. Use **Settings → Audio → Mute all sounds** to silence the game.

Fighting across town is audible even during a local exchange. Each report, pass, impact and incoming whistle
comes from the match. As you move away or zoom out, each shot blends into
a matching distant take with a softer attack and longer echoes.
Visible flashes briefly light the nearby terrain, models and drifting smoke.
Nearby walls reflect the first sound back from their direction, followed by
a softer stereo tail. The distance and material of the wall affect the echo.
Unseen events have no directional cue. On desktop and Web the game mixes these
sounds into one stereo stream, measuring the combined peaks against a
−6 dBFS ceiling instead of cutting off quieter sounds to make room.

Each visible vehicle runs an engine loop with track clatter or tyre noise, whose pitch and
level follow their speed. A tank or IFV watching for targets traverses its
turret now and then. Engines recede with distance.
Buildings that fall rumble, burning wrecks crackle, and a short squelch
marks urgent radio messages. Full chatter also marks routine messages.

Rockets take the longest to cross the screen. Tank rounds have a bright
leading edge and IFVs leave shorter, faster streaks. The flash and sound
of impact follow the round’s arrival. Tanks fire their main gun with a dust ring
round the muzzle and a rock of the hull. IFVs fire explosive autocannon bursts.
The Dorna and MRAP roof guns both reach 180 m.
They use shorter bursts at long range and shoot more accurately at a halt.
Use them against infantry and unarmoured vehicles. Armour stops their bullets.
Anti-tank teams fire rockets
with a backblast, a motor glow and a smoke trail. Armour that is hit sparks,
flashes and glows where it was struck. Its own damage smoke and a burning
wreck follow. Heavy rounds into a building blow out brick and plaster.
On open ground, heavy impacts can dig shell holes. Move infantry into
a crater for cover, or let them seek shelter there under fire. The rim can
stop a low shot. A shell landing inside the same hole can still reach them.
Wheeled vehicles slow more than tracks when crossing the broken ground.
Your map and gun previews show only the holes your side has seen.

Rifle and machine gun rounds can skim steel or chip off hard masonry. Watch
for a short streak and listen for the sound moving away from the strike.
A solid tank round can glance off armour too. The spent round can wound
someone on either side before the next piece of cover stops it. A rocket
that barely clips armour can tumble away without exploding.

A strike kicks up soil, chips plaster or sparks off armour. It leaves a pock in the ground or a hole
in the wall, which stays until a full repair or collapse. Grenades and tank rounds
push a ring of dust along the ground, throw soil and burning fragments, light
the ground, leave a scorch and hanging smoke, and jolt a close view. Loose
earth, masonry and vehicle fragments can hit a bank on the way up or drop
into a trench. Rubber rebounds farther than heavy sheet metal.

## Watching the units

At a distance the field shows role icons. A red frame shows contact, a heavy
bar shows a pinned group and a cross marks an injury or vehicle damage. A
short bar below the icon shows missing people. The amber dot means an order
is waiting for a reply. Hover to read a name and activity.

### Cover inside buildings

Select a squad inside an apartment block to cut away the tower. Soldiers
use the two lower floors. The upper flats still stop shots. A squad with
good views of every approach can stay put. Watch the windows when a shot
hits nearby. A guard can duck, warn the others and walk to another opening
on the same floor. A new report can change the route at a hallway junction.
Each soldier needs their own clear sighting to fire.

Repeated heavy hits on the same piece of wall can open a firing lane.
A round can still hit the far wall. Breaking a sill can cost the garrison
that firing position. A fit guard looks for a free window on the same floor
before leaving. **Hold Fire** still applies during the move. Crews can
restore damaged masonry with a full repair before the building falls.
A breach lets shots through, but soldiers still use the door. A collapsed
building cannot take another squad.

Heavy hits can start a fire that spreads between windows. Guards move
away from burning positions. Smoke drifting out of the building blocks
sight for both sides. Start repairs, reinforcement or conversion while the
building is standing. Crews must actually reach it and work to cool it.

### Contested entrances

Right-click an ordinary building with infantry selected to send them inside.
Left-click for **Hold building**, **Fortify**, **Repair and fortify** or **Adapt**.
An empty gun needs an explicit team request.
The first person through the door claims the building. If the other side
arrives, one occupant walks back through the rooms to meet them. An amber
**!** marks the contest. Zoom in to see the balance above the doorway.
The marker moves right when your side gains ground and left when it
loses ground. The percentage shows how close one person is
to giving way. A building changes hands only after the last occupant leaves.
Only one attacking army contests the door at a time. Other armies wait
and start their own contest from scratch.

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
member farthest from the group. **C** regroups around its main body. Infantry
roles have distinct kit, near and far models, and animations
for movement, work, injury and aid. Within a role, each recruit keeps a
face and headgear, clothing cut, pack, height and movement style. The
inspection card shows their face, even after you zoom away and come back.
Hover a name or press **I** to see the kit in their last report. Most
people wear the full set. Some leave the rucksack, belt or vest behind.
Medics and other specialists keep the bags their work requires.
Replacements bring their own gear and start with no experience. Soldiers
gain experience from useful contact reports and field work. Nearby
squadmates can share the credit for a report. Look for rank chevrons
on the unit and hover for details.

Each new foot unit has one smoke grenade. Use **Smoke** on the squad card to throw it
within 24 m of its carrier, or save it for an automatic withdrawal or rescue.
A throw interrupted before release leaves the grenade with the soldier.
Smoke drifts for 14 seconds and obscures both sides' view as it thickens.
It causes no damage. A field dressing gives a helper
a one-time head start on care. A thermos helps a tired soldier recover
during a quiet rest. Map cases and rope are personal details.

### Vehicles on the road

When infantry and vehicles share a road, walkers already crossing can finish.
Those approaching the road wait for passing traffic or take an open shoulder.
Walkers slide along vehicle sides when a diagonal step would cut through a
corner. Both groups keep their move orders.

The Rebels field a light Dorna pickup and can also use a command bus
for transport, supplies and radio coverage.
Both six-wheel MRAPs have flexible bumper guides. The Swift
has a rear engine and the Sova carries its engine up front.
Your tank has broad skirts over its tracks. The
rival tank has a rounded turret and six exposed wheels on each side.

Your IFV lowers a rear ramp to share supplies. The rival IFV lowers a
step and opens two doors. Your supply truck rolls back its canvas. The
rival truck retracts a cargo net. Both ambulances carry a pulse mark and
lower a step for loading.

Open **Details** to check the last crew report. A wounded driver slows the
vehicle. A hurt gunner turns the weapon more slowly and loses accuracy.
Losing hands can also slow reloading. Each paid point of hull repair treats
one injured crew member, starting with the driver. If everyone goes down
while the hull survives, [another squad can take it over](#recover-vehicles).

The unit card shows the last **reported** hull condition. Destroyed units
release their slots immediately. Wrecks can block roads and delivery bays
for up to 75 seconds. Drivers look for a detour, and construction can
reclaim the ground earlier. A destroyed forward
delivery truck loses its cargo and is replaced after 30 seconds when the
yard is free. An automatic delivery of 120 stores to a forward base earns
20 supplies. Partial loads earn proportionally less. Filling an empty
720-store base this way earns 120 supplies. Extra trucks you order or
assign carry stores without a supply payout. Trucks wait at the yard once their bases are stocked and linked.
If a wreck blocks the scheduled convoy at the main FOB, the delivery clock
shows **BLOCKED**. The countdown resumes when the road clears.

## Reaper Drone

All four factions can choose **Reaper Drone** in **Support** or press **Y**.
The dashed circle previews the observation area. The red boundary protects the enemy’s
starting FOB. You cannot place a station or order a strike inside it.
**Esc** cancels placement for free. Clicking valid ground spends
**750 supplies**.

The clock beside **Support** counts down the **30 seconds** to arrival,
then **105 seconds** on station. Choose **Open view**
in **Support** or press **Y** when it arrives. Each flight includes one strike.
A direct Hellfire hit destroys even a tank.
The blast can knock down exposed troops within 14 m and send fragments
up to 45 m. Walls and vehicle wrecks can shield nearby troops.
**Esc** returns to the field and **Y** reopens the picture at no extra cost.
The clock runs in game time, including time on the field. Pausing stops it.
**Recall** cancels the flight and any pending strike without a refund.
After departure or recall the company must wait **two minutes** for refit.

The Reaper can track enemies within 240 m of the station, including troops
in buildings, behind cover or in smoke. Camouflage nets hide units beneath
them from the feed. These tracks stay in the Reaper view. Your squads
still need their own sight or radio reports.
Wrecks appear on the feed but cannot be selected.
The feed opens in **infrared** each time. Press **I** to switch to optical or back.

The overview on the right shows the whole station. Click it to jump to a spot.
On the picture, diamonds mark vehicles and dots mark people. Click either
count under the overview to follow a contact of that type. **Tab** cycles all
contacts, even outside the picture. Hold **Shift** to cycle backwards.
Click a contact again or press **F** to follow it. Press **F** again or pan
to release the camera. Tracking stays available after the strike.

Drag with the middle mouse button or use **WASD** to pan. Scroll over
the part of the scene you want to inspect. The wheel follows your
zoom preference, and the **+ / −** buttons zoom around the center.
Zoom from **1×** for the full patrol circle to **72×** for close inspection.
**Home** or **Center** restores the original framing. Field sounds follow
the aerial view. **Effects volume** controls the soft hum and **Unit selection**
controls the lens click.

Click a marked enemy for a strike that follows it. To hit a fixed point,
click the ground or a roof inside the patrol circle. Right-click to clear
the mark before firing. Press **Enter** or choose **Strike** to commit.
**Friendlies nearby** warns you when your troops are within 45 m.
You can fire immediately. The blast can hurt your own troops.
You cannot target medical units or the enemy’s protected starting yard.
The strike takes three seconds and is spent on acceptance. A tracking
strike stops if the target leaves the circle, enters the protected area
or drops off the feed. A fixed strike lands where you clicked even if
the enemy moves. Observation continues until departure.

## Settings

Open **Settings** on the title screen or through **Menu** in battle.
Hover over a row for help. Changes save locally. Reset affects the current
category. **Settings → Camera & controls** also links to the Field guide shortcuts.

- **Interface** adjusts battle HUD size, tooltips, radio subtitles and the unit roster.
- **Camera & controls** changes movement speed, zoom direction, zoom target, double-click timing, box selection and Ctrl or Cmd click.
- **Gameplay** sets the starting pause, focus behavior, fast speed and fog of war.
- **Audio** adjusts voices, effects and order sounds separately. **Video**, **Graphics** and **Effects** control display, detail and lighting.

### Difficulty and settings

Choose **Easy**, **Regular** or **Veteran** under **Difficulty** in New battle.
The rival reviews its field plan every 10, 7.5 or 5 seconds and takes 2, 1 or 0
seconds to respond to reports. Radio reports, purchasing cadence, deliveries, prices and dispatch
times stay the same.

**Settings → Effects → Lighting** defaults to **Day cycle**. A match opens at
07:00. Daylight lasts eight minutes and night lasts four at normal speed.
The local time beside the objective follows pause and match speed. Visibility and
combat rules stay the same. Choose **Moonlight**, **Afternoon**, **Overcast**
or **Golden hour** for a fixed look.

- **Settings → Gameplay → Fog of war** is on by default. In solo play, turn it off
  at the title or during a match to see enemy units and bases live on the field and map.
  With fog on, cooler shading marks ground outside your [field of view](#spotting-and-range).
  Friendly territory outside your view keeps a light haze.
  Finding a new enemy site still requires a sighting within 80 m and a delivered report.
  The setting saves locally. Both sides keep their normal sight, targeting and radio reports.

Windowed and borderless modes use your desktop refresh rate. To change
it inside the game you need exclusive fullscreen on Windows. Post-processing
must be on for bloom, brightness and contrast.

**Menu** opens the pause menu directly. **Esc** cancels the current tool,
panel or selection first. In solo play, **Space** pauses the clock for orders.
Use the speed buttons or brackets to set 0.5× through 4×. A paused game
resumes at the underlined speed. Period switches between 1× and your saved fast speed.
Restart and leave both ask for confirmation.

## Match diagnostics

Open **Settings → Gameplay → Diagnostics**. If your browser signals Global
Privacy Control or Do Not Track, only Local and Off are available.

- **Share** is the default. It keeps local logs and sends a summary to
  Databuddy when a match ends or you leave it through the menu. The summary
  includes the game version, platform, match settings, result, duration,
  performance and event counts. It excludes names, player IDs, chat, network
  addresses, file paths and the detailed log.
- **Local** stops sharing and keeps logs only on this device.
- **Off** stops both and drops the current match report.

Click the Databuddy notice on the title screen to go straight to this setting.
Resetting gameplay leaves your choice alone. With logging on, press **F8**
to mark a problem in the local event log. It records slow frames, stalled
units, order failures, unattended objectives, radio activity and LAN issues.
The local player log includes performance timings and short camera and
control traces around marked problems and stalls. These stay on the device.

The **Diagnostics** folder in the game's local data contains **summary.txt**,
**matches.ndjson** and rotating **events-*.ndjson** files. The game keeps up
to 200 match summaries and cleans up logs older than 14 days. Switching to
Off leaves existing files in place. Start with
`-siltline-clear-diagnostics` to remove the saved diagnostics.

## LAN co-op and versus

For **1v1v1v1**, connect four computers, choose **Free-for-all** and check that each player has a different army. Each army has its own base, supplies, orders and scouting reports.

1. Use the same desktop build on 2–4 computers on the local network. Training is solo only.
2. The host opens **Local multiplayer → Set up game**, chooses the rules and AI difficulty, then selects **Host game**.
3. Guests open **Local multiplayer** and select the game. **Scan again** (F5) refreshes the list. For a direct connection, the host can **Copy address** for guests to paste or type before choosing **Join**.
4. Pick **Co-op** to command one army together, **Split teams** to alternate players between two armies, or **Free-for-all** for a separate army per player. For a custom match choose **2**, **3** or **4** under **Armies**. Click your team name to switch. The host can move any player.
5. The host clicks each faction to cycle through **U.S.**, **Russia**, **Rebels** and **China**. Multiple armies can play the same faction. Follow the army names on the score bar and map to tell them apart.
6. Check the **Control** column. AI runs every army with no players. For two friends against two independent AI opponents, choose three armies and put both players on Alder. For 2v1vAI, move one of three players to Thorn and leave Birch empty.
7. Guests press **Ready**. Changes to the roster or settings can clear readiness. Once everyone is ready, the host selects **Start battle**.

**Town Control** awards each army its own points. A tie for first at the target plays on until one army leads. In **Conquest** the last army in command wins. **Holdout** and **Breakthrough** use two armies. Adding a third switches those modes to Town Control.

For guests, the move marker appears immediately. The confirmation tone waits
for the host. A group move gets one result showing how many orders were
accepted. Squads still report by radio as orders reach them.

If the host sees **This computer only**, connect the host to the same network
as the guests. The lobby checks for an address every five seconds. If it
changes, give guests joining directly the new address.

Teammates share orders, supplies and personnel. Each player has a separate
camera, selection and panels. The battle keeps running when anyone opens a
menu, switches apps or minimizes the game, including the host. Guests can
leave or reconnect without stopping play. An agreed pause stays in effect.
When you leave a local menu, field sounds resume at the current point
in the battle. LAN battles start running even if you use **Start paused** in solo play.

Press **Space** or **Pause** to propose a pause. Guests can also propose
resuming with **Space** or changing speed with the clock controls, **[**,
**]** or the **period key**. The host can resume or set the speed immediately.
Changing speed while paused sets the speed for when play resumes.

Choose **Yes** or **No** on the field within 20 seconds. The player who
called the vote counts as **Yes**. Both players must agree in a two-player
game. With three players, two must agree. With four, three must agree.
All connected players vote together. If someone leaves or finishes reconnecting during
a vote, start a fresh vote with the new group.

If the last player on an army disconnects, AI takes command until a player returns.
A disconnected guest can choose **Reconnect** to try the same host again or **Find other games** to return to the list. If the host
leaves, the battle ends.

### Network details

Allow Holdfast to use the local network. Connections use TCP port 47621.
Discovery uses UDP on the same port. Browser play is solo only.

## Controls

Click and drag use the left button unless marked otherwise. On Mac, Alt
means Option and Cmd means Command. Use the top number row for units and
cards. **Num** means the numeric keypad.

| Input | Where | Action |
|---|---|---|
| WASD / Arrows | Camera | Pan the view. |
| Shift | Camera | Hold while panning with keys to move faster. |
| Middle-drag / Alt+Drag | Camera | Drag the ground to pan. |
| Wheel / = / - | Camera | Zoom with the wheel, trackpad or keyboard. |
| Num+ / Num- | Camera | Zoom in or out. |
| Q / E | Camera | Rotate the view. |
| Home / O | Camera | Home shows your starting base. O cycles through rival starting bases. |
| Backtick | Camera | Show the whole district, north up. |
| Click / Right-click | Flag by the score | Look there or send squads to separate blocks. |
| Click | Supplies / People / Slots / Delivery | Open supply map, Infantry, enabled roster or main base view. |
| Click / Drag | Map | Center the view or move it across the map. |
| Click / Drag | Field | Select one unit or draw a selection box. |
| Shift+Click / Shift+Drag | Field | Toggle a unit or add a box of units. |
| Double-click | Field | Select visible units of the same role. |
| Ctrl+1-9 / Cmd+1-9 | Field | Save or replace a group. Save an empty selection to clear it. |
| Shift+Ctrl+1-9 / Shift+Cmd+1-9 | Field | Add the selected units to a group. |
| 1-9 | Field | Recall a group or select the matching roster unit. Tap twice to frame the group. Visible numbered cards take priority. |
| Tab | Field | Select mobile units without posted or reserved duties. |
| F / I | Selection | Return to the squad or follow the inspected soldier. Repeat I to cycle. |
| J / C | Selection | Locate a separated member or regroup infantry. |
| K | One unit selected | Open [field orders](#field-orders). |
| Shift+K | Infantry selected | Toggle stealth for the selected squads. |
| Shift+X | Infantry selected | Break contact and run toward cover. |
| X | Selection | Hold position. |
| Right-click | Ground or house | Move or enter cover. |
| Right-click | Visible enemy | Force selected units to target that soldier or vehicle. |
| P then Click | Armed units | Pick a visible enemy. Esc cancels the picker. |
| / | Armed units and batteries | Hold fire for the whole selection or resume if all are on hold. |
| Shift+P | Armed units and batteries | Clear fire orders and resume automatic fire or a paused mission. |
| Right-click | One supply truck selected | Choose a friendly team or site to keep it supplied. |
| Right-click | Infantry selected | Stop a friendly transport for pickup and board it. |
| Click | Construction marker | Check progress, find the crew or cancel for the refund shown. Outposts open staffing. |
| Right-click | Unfinished work | Send a selected excavator to build or radio selected infantry to help. |
| Shift+U | Transport selected | Stop and unload passengers. |
| Right-drag | Open ground or trench | Set the direction on arrival. |
| Ctrl+Click / Cmd+Click | Field | Give a right-click order if enabled in Controls. |
| Shift+Right-click | Ground or map | Run to the destination. |
| Alt+Right-click | Mortars or artillery selected | Fire at a point, building or town. |
| Alt+Shift+Right-click | Foot mortar or Badger M81 | Lay a smoke screen. |
| Alt+Right-click | Infantry without mortars or artillery | Use the outer streets on a town name, or fortify a house. |
| Click | Building | Check reported capacity, hold the building, repair, fortify or adapt. |
| V | House | Switch floors in a two-storey building under the pointer or occupied by the selection. |
| G | Field | Set a rally point with a click, or clear the current point. |
| Z | Build | Open Base, advance to Defence, then close. |
| R | Recruit | Open Infantry, advance to Vehicles, then Support, then close. |
| 1-9 | Build, Recruit or Support | Choose a card by its displayed number. |
| Right-click | Recruit card | Cancel the last matching order. |
| B / H | Build | Place a forward base or medbay. |
| T | Build | Drag a trench or click both ends. Release on green. |
| V | As drawn | Pin a point at the pointer before placing the trench. |
| Backspace / Right-click | Drawing a line | Undo the last corner or stroke. |
| Esc | Placement | Cancel the preview. |
| Q / E / Drag | Placing a building | Hold a key to rotate or drag to set the direction. |
| R | Placing a building | Turn 90 degrees. |
| C | Placement preview | Pin a defence corner or use the suggested building site. |
| Shift+Wheel | Placing a building | Turn in smaller steps. |
| V | Placement preview | Hold for free building placement. |
| Shift | Placing work | Repeat the plan. Clicked trench ends chain together. |
| Delete / Backspace | Outside placement | Cancel unfinished work under the pointer. |
| Y | Field | Choose a station for the Reaper Drone or reopen its view. |
| U | Survey crew | Click to orbit a point or Shift+click to hover. |
| Tab / Shift+Tab | Reaper Drone | Follow the next or previous contact. |
| F | Reaper Drone | Start or stop following the selected contact. |
| WASD / Arrows / Wheel / = / - | Reaper Drone | Pan with keys and zoom with the wheel or zoom keys. |
| Middle-drag / Home | Reaper Drone | Drag the picture or return to the station and its starting zoom. |
| I | Reaper Drone | Toggle infrared. |
| Click / Right-click | Reaper Drone | Mark a contact, ground or roof, or clear the mark. |
| Enter / Num Enter | Reaper Drone | Confirm a strike on the marked target or point. |
| Esc / Y | Reaper Drone | Return to the field without recalling the drone. |
| M / L | Field | Open or close Map or Radio. |
| N / Shift+N | Field | Visit the next urgent report or return to the original view. |
| Space | Field | Pause or resume. In LAN, call a vote. The host can resume directly. |
| [ / ] | Field | Step through 0.5×, 1×, 2×, 3× and 4×. LAN guests propose a vote. |
| . | Field | Switch between 1× and your saved fast speed. LAN guests propose a vote. |
| Esc | Field | Cancel the current action, close panels, clear selection, then open Menu. |
| F1 / F2 | Field | Open the Field guide or hide and restore the HUD. |
| F1 | Title or pause menu | Open the Field guide. Press again in the guide to go back. |
| Arrows / Tab | Field guide | Left or Right changes page. Tab advances. |
| Arrows | Menus | Up or Down selects an item or settings category. Left or Right switches solo and LAN on the desktop title screen. Any arrow changes the topic in What's new. |
| Enter / Num Enter | Menus | Open the selected item, deploy, or start a solo rematch from the result screen. |
| Enter / Num Enter | LAN or Updates | Confirm the current lobby choice or use the main update action. |
| 0-9 / . / Num 0-9 / Num . | LAN address | Type the host's IPv4 address. |
| F5 | Local multiplayer | Scan again for nearby games. |
| Ctrl+V / Cmd+V | LAN address | Paste an IPv4 address. On Mac, use the left Command key. |
| Backspace / Delete | LAN address | Remove the last character or clear the whole address. |
| N | Updates | Open What's new. |
| Esc / Right-click | Menus | Go back. |
| F8 | Diagnostics | Mark a problem in the local log when logging is on. |

## Troubleshooting

- **The field is still.** Close the guide or menu. Check the pause indicator and press **Space** to resume. Changing speed alone keeps the game paused.
- **A number picks the wrong thing.** Close the order tabs with **Esc**. Saved groups come before roster units. To clear a group, press **Ctrl** or **Cmd** and its number with nothing selected.
- **R turns a building.** Press **Esc** to leave placement, then **R** to recruit.
- **I can't add a supply truck.** Choose **Resume road** if the route is paused. Check the supplying FOB’s queue, supplies, people and unit slots. [See truck orders](#supply).
- **A squad won't arrive.** Check free people, supplies, unit slots and the order queue. Let the clock run and keep the base exit clear.
- **The interface disappeared.** Press **F2**. If only **Units** is missing, turn on **Settings → Interface → Unit roster**.
- **The host is missing.** Check the version and local network access on every computer. Enter the address shown on the host's screen and choose **Join**.
