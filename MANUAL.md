# Holdfast player manual

[First battle](#your-first-battle) · [Controls](#controls) · [LAN setup](#lan-co-op-and-versus) · [Troubleshooting](#troubleshooting)

This manual covers Holdfast 1.6.0. [Download it](README.md#play) for Mac or Windows. The browser version stays at 1.4.0.

| I want to… | Start here |
| --- | --- |
| Win a battle | [Objectives](#objectives-and-modes) · [Town scoring](#town-control) · [Capture a base](#base-capture) |
| Give an order | [Select and move](#selecting-and-moving) · [Field orders](#field-orders) · [Fire](#fire-orders) · [Mortars](#mortars) · [Mobile artillery](#mobile-artillery) · [Air support](#air-support) |
| Find someone | [Camera](#camera) · [Squad reports](#watching-the-units) · [Transport](#carrying-infantry) |
| Spend a delivery | [Factions](#factions) · [Recruit](#recruiting) · [Prices](#unit-prices) · [Order a supply truck](#supply) · [Send a truck](#truck-routes) |
| Hold ground | [Trenches](#building-and-digging) · [Outposts](#outposts) · [Building entrances](#contested-entrances) · [Medbays](#medbays-and-replacements) |
| Understand a delay | [Orders and reports](#reports-and-the-radio-log) · [Rival commander](#reports-and-decisions) · [Control map](#map-views) |
| Adjust the game | [Settings](#settings) · [Diagnostics](#match-diagnostics) · [Update](#desktop-updates) |

## Starting out

Choose **Learn to play** for a guided solo battle.
**Play** starts the battle shown on the title screen. Choose **Change** for
another army, map, mode, enemy, length, supplies or difficulty, then
**Deploy** or press **Enter**. While a battle is open, **Continue** goes on
with it and **New battle** sets up another. **Multiplayer** supports up to
four desktop players on the same build.

After a battle, the report says who won, what decided it and by how much.
The winner camps where it was decided. Press any key or click to be there
at once. Then press **Enter** for a rematch or choose **New battle** to
change the setup. A solo battle that is lost can be ended with **Give up**
on the pause page. It counts as a defeat and has its report and film.

The number of your fallen leads to them in the full roll, each with face,
squad, what hit him and where. Click a man to see that moment. **Losses &
towns** says for each lost unit where the shot came from and whether the
shooter was on your map.

In Town Control, the strip at the bottom shows how the points ran. Each
letter is a town that changed hands for at least a minute: filled for the
army that took it, hollow where nobody held it. The white line marks the
turning point, the last gain that found the winner as far behind as it ever
was. Hover over a letter to see the town and the time. In the other modes
the strip shows headquarters, groups, or the route and the exits instead.
In Conquest and Holdout **Turning point** leads to the minute that cost the
loser the most against the winner.

Click a letter, or the name above the strip, to go back to that place. You
see the minute before it changed hands at eight times the speed, with every
unit where it stood. An enemy sign filled with red wasn't on your map at the
time. Drag along the strip for any other moment. **Space** pauses and
**Enter** returns to the report.

**Fight from here** hands you a solo battle back at the moment on screen, to
try another idea. Drag to the start to fight the whole of it again. The
finished battle, your veterans and your saved battle stay as they were. A
battle taken over this way isn't saved, and Short War battles can only be
watched.

The best soldier and the best vehicle of an army are those with the most
enemy kills, destroyed vehicles and people saved together. Hover over a
picture to see which vehicles were destroyed.

### Desktop updates

**Mac 1.6.0** — Open [Holdfast-Mac.dmg](https://github.com/izadoesdev/Holdfast/releases/download/v1.6.0/Holdfast-Mac.dmg), drag **Holdfast** to Applications and open it there. From 1.4.0 or later, use **Updates** in the game. Mac versions through 1.3.1 need a manual upgrade. Quit the old game and replace it with this copy.

**Windows x64** — Run [Holdfast-Windows.exe](https://github.com/izadoesdev/Holdfast/releases/download/v1.6.0/Holdfast-Windows.exe), choose an empty folder and open **Holdfast.exe**. For a portable copy, extract the [complete ZIP](https://github.com/izadoesdev/Holdfast/releases/download/v1.6.0/Siltline-windows.zip) and open **Siltline.exe**. Keep the game files together. If an update from 1.5.1 or earlier asks for the ZIP, run the new installer once. Install 1.6.0 manually if you have 1.2.0 or earlier.

**LAN** — Everyone needs the same version. 1.6.0 cannot join a 1.5.1 game, and battles saved in 1.5.1 don't continue. Your settings, armies and veterans stay.

**Web** — The browser version stays at 1.4.0. Extract the [browser build](https://github.com/izadoesdev/Holdfast/releases/download/v1.4.0/Siltline-web.zip) and follow the [web instructions](Tools/Web-README.md). It supports solo play.

**Updates** — When a new version is available, **Update** stands at the top right of the title screen. Open it and choose **Download**, then **Install and restart** when ready.
You can leave the menu while the download continues, or pause and resume it
later. The game retries short interruptions automatically. If it pauses,
choose **Resume download** when you're back online. The updater counts what
you've already downloaded and picks the option with the least left to fetch.
Some updates also reuse installed files. If the installer reports a folder or disk space
problem, fix it and choose **Install and restart** again. If the installed
data has changed, choose **Download** for the full game.

The version number on the title screen opens **What's new**. A dot beside it marks new notes until you open them. You can also press **N** in **Updates**. Select a topic or use
the arrow keys to read the changes. **Esc** returns to the screen you came
from. The notes ship with the game and are available offline.

## Factions

Choose your flag in **New battle**. Under **Against**, pick any solo
opponent, including your own faction. **Any** draws an army at the start
of each battle, including rematches. In LAN the host can give each army
its own faction, even when the AI runs it. Flags identify factions on the
scoreboard. In a mirror match, look at the icons on the field and map.
Hover for the army name. Captured vehicles keep their original paint,
armament and remaining stores. The icon follows the new crew.

- **U.S.** crews build 35% faster within 20 m of a stocked, uncontested base,
  depot or outpost. That leaves out digging, where the bucket sets the pace
  and theirs is the biggest.
- **Russia** fields a supply truck with a radio and first aid station.
  Detach it from deliveries and park off road. Moving or running out of
  supplies ends both services. The station stays with the truck if it
  changes hands. An ambulance treats patients faster.
- **Rebels** can carry three full squads on a command bus. They pay 20% less
  for mines, IEDs, alarms and decoys. Their roadblocks and camouflage nets
  also cost less.
- **China** can recruit both the Mortar APC for short-range fire and smoke
  and the Gun Truck for heavier bombardment. China and the Rebels pay 65
  supplies for an observation post, down from 75.

### Rebels

In Town Control you start with two squads of Volunteers, a loaded KamAZ and a digger.
Right-click the same town with both squads selected to send them down separate streets.
The first delivery brings enough people for another squad.

Open **Infantry** or **Vehicles** for the usual units, including mortars,
marksmen, tanks and IFVs. Press **3** under **Vehicles** for a Technical.

The **Command bus** comes with 18 passenger seats and 90 stores. Order
it under **Support**. Park it to relay messages within 50 m. While it covers
other units, automatic deliveries leave it in place. You can still board
passengers or select the bus yourself for a delivery.

Rebels have no uniform. Look for work jackets, jeans, knitted masks and
surplus webbing. Rescue crews wear a red patch with a white cross and
Survey crews carry a controller.

## Your first battle

The quick roster below the speed controls uses up to two rows. Click the
extra count, such as **+21**, to open the full roster. If the roster is
empty, **Open Infantry** takes you straight to recruitment.

Check supplies, people and the next delivery at the top right.
The map and radio are beside those counters. Build and recruit from the
row below. **F1** opens the field guide: one page with the mouse and the marks.

**Learn to play** is a battle of its own: Town Control on Easy, on the map
and with the army you chose last. You have two six-person squads, a supply
truck and a digger. The card gives you one task at a time and gold corners
mark where to click. What happens in the battle finishes a lesson.

1. **Move the view.** Pan with **WASD** and zoom with the wheel or **+ / −**. **H** or **Home** returns to headquarters.
2. **Select a squad.** Click its badge, or drag a box around several.
3. **Take a town.** Right-click **West Wells** on Red Salt or **South Works** on Foundry. Two squads, each in a street of its own, take it in 20 seconds. On the way they see an enemy tank far down the road. The next two lessons answer it.
4. **Order an AT team.** AT means anti-tank. Open **Infantry** and click its card. The first truck brings the supplies you still need.
5. **Use a house.** Click the team and right-click the marked house. Another house counts as well if its windows see the enemy's road.
6. **Read the score.** Click it at the top. Each town gives 1 point a second. Lead at 2,400 and hold the most towns to win. Without the most towns the battle goes on. Headquarters calls when another side is on course to win, and the last moment to turn it.
7. **Stop a tank.** It sets off once the team is at the windows. The team fires by itself, as long as none of your own people stand in the line of fire.
8. **Call supplies.** Point at the sign over the house, click the team, then click the ammunition on its card. A truck drives there from HQ.

**Show me** moves the view to the place. While a lesson only waits, **Fast forward**
runs the battle at four times the speed until the wait is over. **Skip** goes
on to the next one that doesn't need it. **End training** takes the card
away and the battle goes on.

**F1 → Learn to play** shows your progress and goes back to any lesson of this
battle. On the title screen, **Learn to play** starts a new battle at the lesson
you reached. Once you have finished all eight, it begins again.

**Space** pauses for orders. Press it again for movement, deliveries, work
and capture. **Esc** cancels the current tool.

## Objectives and modes

Choose **Red Salt**, **Foundry**, **Fallujah** or **Rimewater** in **New battle**. The host chooses the
district for a LAN match. A restart keeps the district.

Start with anything from 100 to 10,000 supplies and play for up to four hours. Holdout defaults to
20 minutes and Breakthrough to 15. You can change the time in **New battle**.
Select the objective to find destinations.
Left-click a name to look there. Right-click to order selected units there.

### Town Control

In a two-army battle you start at headquarters with both rifle squads, an IFV,
your truck and your digger, on Foundry an AT team too. **Union Square** or
**Salt Market** lies halfway. Push for the crossing together or turn back to
secure your nearest town.

The first convoy leaves your production queue free. The third funds a tank
and adds it to the normal queue with its crew. Cancel the order to use those
supplies and people elsewhere. A blocked convoy delays the order too.

An Easy computer opens with one rifle squad and no IFV or AT team. Beside its
squads and truck a computer brings what its commander favours, such as armour,
scouts or heavy weapons. It gets no more for it than you, and keeps any
change in its stores. In **Learn
to play** and in battles with more than two armies, no army starts with an IFV or
a free tank, so you order your own armour from the outset.

Click a town beside the score to look there. Select two
infantry squads and right-click the town to send them down different streets.
To hold the edge of a town instead, choose **More**, then **Town edge**,
and click the town. The rings mark the outer posts. Right-click the ground to pick
an exact spot.
Open the score for standings. The town flag and points are public.
Each block has a post. You need eyes on it to see current control,
capture progress or the vacancy timer. When you lose sight, the map
keeps the last reported color with a dashed outline. Hover over the block
to see how old the report is.

Whoever stands in a block with a working weapon takes and holds it: at least two
fit people on foot, in the street, a house or a trench, or a vehicle with two of its crew
still able and a gun that fires. A truck without a weapon holds nothing.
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
The town label shows your scoring blocks and the requirement you can see.
**Enemy unseen** means some streets are out of sight. A rival can stop
the income without revealing which street they took.

If the front reaches a town you hold with one block, you keep that block
but stop scoring. Take a second block or secure the approaches to resume.

A 2–1 lead pays even during a fight on the fourth street.
At 2–2, send another squad to contest a rival block.

You win at the point goal if you lead and hold more towns than any other
side. Until somebody does both, the battle goes on. If the enemy has reached
the goal, holding as many towns as they do keeps you in it: catch up on points
and take one more town, and you win.

A split squad counts in its assigned block as soon as two fit members
are there on foot. Until then, or without a move or garrison order, it
counts in the leader's block if two fit members are there. If he stands
outside or alone, it counts where most of the others are, at least two.
Extra squads in one block cannot speed capture. A claim recedes by a second
for each second it goes unguarded. Points begin the second after capture.
With fog on, the forecast uses current income. With fog off it can also
account for empty blocks about to expire.

Choose the length under **New battle → Points**. More armies share
the same five towns, so each choice takes fewer points to win.

| Armies | Short (default) | Medium | Standard | Long |
| --- | ---: | ---: | ---: | ---: |
| 2 | 2,400 | 3,600 | 4,500 | 5,400 |
| 3 | 1,840 | 2,760 | 3,450 | 4,140 |
| 4 | 1,280 | 1,920 | 2,400 | 2,880 |

With two armies, holding three towns without interruption takes 13:20,
20:00, 25:00 or 30:00 respectively, plus the time to reach and capture them.
Changing the number of armies keeps your choice. Time limits are saved separately.

### Conquest

Conquest ends when only one army still has command. Send infantry to
the enemy headquarters. An undefended yard takes 20 seconds to seize.
Recruitment stalls during the raid. Keep a second FOB and you have 90 seconds
to retake headquarters if it falls. Lose every FOB and that chance ends.

### Playground

Nobody wins in the playground and placement is free. The standard battle
opens paused on empty ground and shows both sides. The pages for infantry,
vehicles and support on the right are free. Choose **Yours** or **Enemy** and a flag
at the top of the page, click a unit and then the ground, as often as you like. Any
army can fight on either side. **Move** puts a fresh unit in the new spot.
Unload passengers first. **Remove** takes a unit and its passengers off the field.

Press **Go** to let them fight. The computer leads the enemy units and never
orders more. **Pause** at any time to add, move or remove somebody, then press
**Go** again. **Reset** brings back the setup you first pressed **Go** on.
The playground is for one player and two sides.

It is kept apart from your battle: **Continue** still offers the open battle,
and **Open playground** goes on where you left the playground. Another map,
army, enemy, difficulty or start begins a new one, as does **Restart**.

All solo battles offer the same starts. **Storm** opens in a dust wall or, on
Foundry and Rimewater, in morning fog, new each time. **Gunships** gives each army its own
attack helicopter. **2× artillery** gives each two batteries. **Last stand**
empties the starting reserves until supplies arrive and puts one rifle squad
on each side of an empty playground. **Standard** clears the choice.

### Holdout

Each third of the match has one pickup window. Stop a regular supply truck
and a fit guard on foot inside West Wells on Red Salt or South Works on
Foundry. The truck must have no delivery
assignment, passengers or squads boarding. Wait for the pickup report, then
stop within 20 m of FOB Alder to drop off the group. Deliver **two groups** before time runs out.
Nobody boards while Thorn holds the town. Take streets from Thorn until it
no longer does. A town nobody holds, fought over or not, still lets the group out.
Thorn can intercept the truck on either leg. A truck already carrying a
group can finish a trip after its pickup window closes.

If the truck is lost, get another one to the pickup before the window
closes. Thorn wins as soon as two deliveries are impossible.

### Breakthrough

At full strength, Alder starts with three rifle squads.
Thorn starts with a rifle squad and an AT team on the gate approach.
The second rifle squad starts with the truck at headquarters.
Both start with the same supplies and get the same convoy schedule. On Red Salt, leave one squad
to take a block in Quarry, Salt Market or Kilns and send the other two
to East Gate. On Foundry, hold a block in North Park, Union Square or
Rail Yard and send two squads to Heights.

You win as soon as you hold one of the two eastern streets of that town, the
exits, while a route is open. An exit is taken like any street: two fit
soldiers of one combat squad alone in it for 20 seconds. Defenders in the exit
stop the clock. An exit Thorn owns takes 20 seconds to clear and 20 more to
take. An exit nobody stands in doesn't win, and vehicles hold nothing. Thorn
can cut the route, stand in the exits or hold out until time runs out.

### Base capture

To take or retake a base, right-click it with anyone who has a working weapon,
on foot or in a vehicle. A raid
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

You can enter 124 buildings within 135 m of the market centre. Look for the
domed salt exchange to the north, the drying hall to the south and the customs
houses over the east and west roads. Both armies find the same streets and
walls on their side of the crossing. Only positions inside the four marked
blocks count toward town control.
Right-click a town name to spread your squads across its blocks. Right-click
a spot on the ground for a precise destination.

### Finding your way across Foundry

From **South Works**, follow the main road through **Union Square** to
**Heights**, or go around the centre through **North Park** or **Rail Yard**.
Vehicles can cross the tracks. A tower can hide a whole street from a
spotter across the square.

## Camera

Every battle opens over your troops. When the nearest objective you
haven’t taken is out of view, click its letter at the edge of the screen
to look there. The minimap shows all the town letters. Press **J**
with nothing selected to see the route to your first objective. In
Conquest this shows the ground between your headquarters and the
opposing headquarters. With a unit selected, **J** takes you to that
unit. **H** or **Home** finds your headquarters in any mode.

Pan with the keys or drag with the middle mouse button. Scroll over the
field to zoom. **Q** and **E** turn the view unless you're placing a
building. **Backtick** shows the whole district. Click or drag on the
small map to move the view.

Select a squad to see each soldier’s name and status. Hover over a portrait
or a soldier up close to read their report. Click a portrait to see that
soldier’s local picture. Click another to switch. Orders still go to the squad.

Press **I** to ride beside a vehicle, helicopter or squad leader. If you
inspected a soldier, you start beside him. Drag to orbit and scroll to
change the distance. The arrow keys switch soldiers. Right-click the ground,
an enemy or a house to give the order from there. When he climbs aboard, the view
goes with the helicopter or truck and is back beside him when he gets out. Scroll
all the way in on the way to look at him in his seat. From a helicopter you look
down at the town, and a drag up or down tilts the view.

To see through a soldier’s eyes, scroll in until the camera stops, pause,
then scroll in once more. Drag to look around and release to look where
he looks. He follows the squad’s orders. Scroll out to return beside him.
The camera stays outside a building, looking at a window or door.
Press **I** or **Esc**, or pan with **WASD**, to return to your previous
view. **J** takes you back to the squad.

## Selecting and moving

Click a unit or drag a box around several. **Shift** lets you change the
selection. Double-click a unit on the field to select its visible peers.
Click a unit in a mixed selection to pick it alone. **Tab** selects mobile
units without assigned duties, leaving posted and reserved teams in place.
Click empty ground to clear the selection.

**Save a group.** Select units and press **Ctrl+1-9** or **Cmd+1-9**.
Add to the group with **Shift+Ctrl** or **Shift+Cmd** and the same number.
Save an empty selection to clear it. Groups are yours alone for this battle.
With the mouse, click the **+** that appears at the end of the army strip while
several units are selected. The group gets a tile of its own there: click it to
select them, twice to go there. The cross beside it dissolves the selected group.

Press the number to recall the group, or tap it twice to frame the units.
The number keeps selecting the same squads while they ride. Visible
numbered order cards take priority.
An unused number selects the matching roster unit.

Under **More**, choose **Stand**, **Crouch** or **Prone** for a stance, or
**Auto** to let each soldier decide. Above it stands how they go: **Auto**,
**Fast** or **Quiet**. **Fast fire** is there too. **Details** opens
the full unit report. Click a member to inspect them without changing
orders. Choose **Follow** (**I**) to ride along. The **Squad** button (**J**), **I**
or **Esc** brings back the squad controls.

**Drive** (**U**) puts you at the wheel and the gun of the selected vehicle,
with or without a squad aboard.
The row at the bottom shows everything you can do there. Point to aim, click to
fire and right-click to drive to a place while you keep shooting. **W A S D** steers and
ends that trip. The view turns when the pointer is near the left or
right edge. The small ring shows where the gun points now, the arc how
far the next round is loaded. **Give back** or **Esc** returns the vehicle to its crew.

In a flying attack helicopter you take the gun, and the pilot keeps the order he has. Click its picture to
fly along, then choose **Take gun** (**U**). Click an enemy or the ground to
fire, or hold the button to keep firing. Rockets and missiles need an enemy under the pointer, and the pilot has to line them up. Right-click
sends the helicopter somewhere else.

Right-click the ground or map to move. To choose the direction on arrival,
hold the right button at the destination on the field, drag in the desired
direction and release. To have a look without sending anybody, go back onto
your own unit before you let go, or click left. **Esc** works as well.
In **Auto** infantry walks, and runs where it is dangerous. If it meets an enemy who hasn't noticed it, it comes closer low and quietly and opens fire together. The card says **Creeping up**, then **Taking aim**. **Fast** (**P**) makes it run wherever you send it, until you click it again.
Right-click the same spot twice, or hold **Shift** with the right-click, to run for one move. A small sign on the squad's tile shows whether it runs or goes quietly.
Repeating the same move while it travels by radio keeps its place in line.
Changing the destination, pace or facing sends a new order.

On a normal move, an available ambulance or supply truck stops where
it’s safe to treat nearby wounded or restock a short squad, then drives on.
Drag to set a facing or order a reverse move to drive straight through.

With several units selected, hold the right button to see an outline at
each unit’s destination and a cream arrow pointing forward. For a line of
squads, press at its centre and pull in the direction they should face.
Pull farther to spread them to either side, or back to tighten the line.
The dots mark the line and the soldiers show where cover will take them. A cream dot means exposed. A green ring and
shield show cover towards a reported enemy, or towards the arrow when
no enemy has been reported.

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

Soldiers at a trench bank or a sandbag wall stand up to watch and fire over
it. They get down behind it to rest or when they are pinned, and can't fire
back from there. A dug-in rifle squad beats two that walk straight at it,
and three clear it only about half the time. Drop mortar fire on it first
or send one squad in from the side.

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
Drag from the house before you let go and they take the windows that look that
way and keep watching there; a reported enemy still comes first. A recon team
in a house can be shown where to look in the same way.
While their door is being stormed, **Leave the house**, or an order to a place
beside or behind it, sends them out over the sill of a back window until the enemy
gets in. A wounded man, or a house without such a window, waits until it is over.
Point at a house you hold to see which way each man inside can fire. Click its
name to look at the floors.
While infantry is selected, the houses near the pointer that have room light up
at the roof edge and the door and say how many places are free. The one under the pointer
also shows the way in and how long it takes. The pieces of that way that a reported
enemy can fire on are red.
A move over open ground shows the same before you order it. Hold the right button
and the first selected unit's way to its place appears with its time and the red
pieces. Resting the pointer on the spot shows them for a single unit when
something can fire on the way. The way it has been ordered on keeps the red pieces.
While you place infantry, a small arrowhead at a reported enemy soldier means
that spot sees him with nothing of the ground between: his wall or crater does
not face it. Enemies inside houses get no mark.
Press **X** to hold position. This cancels the
move without interrupting recovery. A new order releases the unit.
See [squad reports](#watching-the-units) and [contested entrances](#contested-entrances).

### Carrying infantry

Select squads and ground transports together and **right-click the destination**.
A squad rides if everyone fits and it will arrive sooner, including the time to
board and get out. If the times are close, it walks.
Hold the right button to see which vehicle each squad will take. Each driver
waits for boarding, then drops those squads off to walk to their own places.
Other passengers stay aboard. **Shift-right-click** makes the infantry run instead.
Once the driver has a drop-off, you can select the riders and give them a
different destination or house. They still get out at the planned stop.

You need not select the transport. Where a truck or carrier standing idle would
get a squad there sooner, the order takes it: hold the right button to see **Via**
and its name. Orders aimed at the ground ask this way; map and sign orders, and
orders given while riding along, do not. It stays where it lets them out. A vehicle that is held, busy, on
supply work, handing out ammunition, being driven or in contact is left alone, as is one that reports put in enemy fire
on the way. Right-click again to run and it stays behind.

Select one or more squads and **right-click a friendly transport** on
the field, on the map or in the roster. A moving or turning vehicle stops
for the whole group, and goes on where you sent it once they are in. Squads
wait in cover until the driver stops, then
board in selection order as space allows. The vehicle card shows occupied
and reserved seats.

A squad with a wounded man keeps its seats, sees to him and then boards. It
takes him aboard once he can walk. Boarding cannot interrupt a delivery in
motion, an evacuation or unloading. Moving a squad cancels its reservation.
Give the driver a destination during boarding and the vehicle waits for
the last squad. **Hold** cancels departure. A second move sends it away.

| Vehicle | Passenger seats |
|---|---:|
| Rebel command bus | 18 |
| Supply truck | 12 |
| Typhoon or Mengshi | 8 |
| Bradley, BMP-3 or ZBL-08 | 7 |
| MT-LB, MaxxPro or Technical | 6 |
| Ambulance | 4 |

Tanks have no passenger seats. A parked supply truck can take passengers
without losing its route. It waits for boarding before continuing deliveries.
Once aboard, click **Aboard** on the vehicle card to select
all passengers, or click one squad to select just that squad.

To drive and unload in one order, press the right mouse button on open ground
where the vehicle should stop. Drag to where the selected squads should walk
and release. Release over a building to send them inside.

A right-click without dragging sets a destination for after unloading.
A second order replaces the first. **Hold** cancels it. Choose the vehicle on
the squad card to give orders to the driver.

Passengers cannot spot enemies or capture ground from inside. Two can
operate the BMP-3’s forward guns.

Drive to cover and choose **Unload** or press **V**. The driver
stops first. Each squad needs space at the rear or sides. If a squad
stays aboard, move to open ground and try again. Survivors of a wreck
try to get out under suppression. Once it has been quiet for ten seconds they
start for home on foot, unless a weapon your side knows of covers the straight
way there; a squad or a vehicle can still fetch them.

## Field orders

**Hold**, **Attack**, **Smoke**, **Retreat** and **Hold fire** stand in the row of
orders. Press **K** or click **More** at its end for the rest: how the unit moves
and fights, and what it can do at a place, with the costs. Only what makes sense
now is there. Roadblocks, lookouts, camouflage and mines are in the
**Defence** tab beside the trenches and walls.
For orders that need a target, left-click the field or map. Check the
pointer for range or a reason the order can't start. **Esc** or right-click
cancels targeting. All four factions have access to these orders.

Select one available crew and a single extra order may appear at the end
of the row. Point at it to see the place, work time and supplies, then click
once to send the crew. A reported scout can prompt a jammer or a net,
traffic a roadblock, a long detour a bridge, a cut post a phone line,
and a visible wreck a salvage job. You can still choose a different place
through the usual orders.

### Slip past a patrol or break contact

Select one or more squads on foot and click **More → Quiet**.
**Auto** ends it.
Give a normal move or building order. The squad slows down, keeps low and
avoids unnecessary shots. It picks a way out of sight of the enemies you
know of, and a guard needs time to make it out. Scouts, snipers and raid
teams are especially hard to spot from the side or near cover. A doorway can
help hide the approach, but nearby guards, flares, exposed windows and
gunfire can give the squad away. A tank's thermal sight finds people by
night too, so come from behind a wall or a house.
Use **Hold fire** for complete silence.

Click **Retreat** or press **R** to break contact. Each squad runs away from its nearest
recent report, preferring a clear path to cover. With no fresh report it
heads toward its base. The order travels by radio. When it arrives, stealth
ends and fit soldiers can sprint. A squad under fire can spend its rescue
smoke. Hold fire stays in effect and the chosen posture resumes after the
run. A plain **X** still orders a halt.

A vehicle backs away with its front to them. If there is a place on the way
to base where they can't see it, it goes there.

A squad in front of a tank it can't hurt gets out of its sight by itself.
While it is running where you sent it, on a **Retreat** or a run order, it
keeps to your order and looks for that cover only once it is there.

A squad waiting out of a tank's sight, a casualty nobody can reach and the
medic who waits for him say so on their cards and in the radio log. When the
map no longer marks that tank, a faint broken ring shows where it was last
seen. Destroy it, go round it or order the squad on.

### Defend a road

Open **Defence**, choose **Infantry mines** or **Vehicle mines** and click open ground, however far.
The squad you selected walks there, or the nearest free one if nobody is selected. **IED**, **Alarm** and **Decoy** are under a squad's **More**. They walk there and set the field from 18 m away. Keep your own units clear while setting a field. It takes four seconds.
Moving away before it finishes returns the supplies.

| Field | Supplies | Effect |
|---|---:|---|
| Infantry mines | 45 | Threatens troops on foot. |
| Vehicle mines | 90 | Damages the vehicle and breaks a track or wheel. Repair it before moving again. |
| IED | 65 | Select **Trigger** and click your marker with a command link. Everyone nearby gets two seconds to move clear. A charge under a vehicle can also break a track or wheel. |
| Alarm | 20 | Reports a crossing by an enemy, then expires. |
| Decoy | 15 | Looks like a minefield to an opponent. Does no damage. |

The Rebels pay 20% less. A field neither holds a block nor captures ground.
Units try to avoid known hazards. **Ordering a move directly onto a mine
marker can trigger it**, even if your own team laid it. Keep the exit clear
before sending another squad through.

Engineers and recon teams can spot a field within 24 m. Ordinary infantry
need to stop or lower their stance within 12 m. All need a clear view.
The army shares sightings. Enemy markers turn amber after ten seconds
without confirmation and expire after a minute. A distant clearance stays
unknown until someone checks the ground again. Choose **Clear field** on
a confirmed marker. Three engineers clear a minefield in 35 seconds,
a full rifle squad in 39. Laying one takes them 13 and ten. A squad that
lost people takes longer. An IED or an alarm goes in three seconds, or ten
for infantry.

**Work that is interrupted isn't lost.** A half-laid field, a half-built
roadblock or bridge and a half-cut wire stay as they are, and the marker shows
how far they got. Give any squad the same order there and it goes on, without paying
again. Nobody works under fire or with an enemy close in sight. A half-laid
field is harmless. A half-cleared one is as dangerous as before. To give up
something you haven't finished, use **Clear field** or **Clear path** on it.
You get back the supplies for the part that isn't built.

The same teams put out the equipment in **Defence**. Click the place and they go there. A **roadblock** stops
vehicles but lets troops through. Leave a fit soldier resting within 4 m of
a **lookout** to staff it. **Camouflage** hides friendly
units within 4 m from aerial observation. Ground observers can still see them.
Three engineers close a road in 13 seconds, a full rifle squad in ten.
The engineers hang a net in 12 seconds and raise a lookout in eight.
The rifle squad takes nine and 16 seconds respectively. A squad that lost people takes longer.

### Open a route

- Send Infantry, Volunteers, engineers or a digger to cut
  wire (5 supplies), remove a wall, tank traps or a roadblock (15), or clear rubble
  (25). Ordinary infantry take twice as long. U.S. crews take 20% less time.
  A green mark shows where a passage opened.
- To demolish a bridge, select infantry or engineers and click the deck. A fit
  soldier goes to within 6 m of it. It costs 60 supplies. Move clear within five seconds.
- To open a marked gap or replace a ruined bridge, select a digger or
  engineers and click the crossing. Allow 100 supplies and 18 seconds for
  the digger or 24 seconds for three engineers, plus time to reach the bank.
  Fewer engineers take longer. If the crew leaves early, another one can go on
  from the bank where the bridge was begun. If an enemy opens the crossing
  first, you get all supplies back. Once open, any army can cross.

### Recover vehicles

| What you see | Who to select | What to do |
|---|---|---|
| Damaged friendly vehicle | Supply truck or digger | Unload passengers and click the vehicle. The truck drives up to within 30 m. Allow six seconds to hook up, then it pulls the vehicle in beside itself, as far as the lane is clear and about 20 m at most. To bring it farther, move and hook up again. A new move releases the cable. |
| Damaged hull or injured crew | Engineers or digger | Click it. They drive or walk there and start when they have a safe place to work, and wait while the vehicle is firing or under fire. They take eight seconds to unpack. The same crew can resume within a minute without starting over. Each [paid repair](#supply) restores hull strength and treats one injured crew member. |
| Abandoned vehicle | Infantry, gunners or engineers | Click a visible hull your faction can recruit. They go there, and two fit soldiers need 12 seconds beside a truck, 20 beside a carrier or 30 beside a tank. They pause under fire and keep their progress. It takes the usual crew and a quarter of its supply cost, paid on success. |
| Wreck | Engineers or digger | Point at a visible wreck for time and supplies left. Click to send the crew. Three fitters take about 27 seconds for a truck, 53 for a carrier and 90 for a tank. A digger is faster. Supplies come back as the ring fills. Another crew can finish the job. The stripped hull blocks the road for ten more seconds. |

### Scout and stay in contact

- Stop a **Recon team** and choose a direction to watch a 50° sector up
  to 240 m away. Smoke, terrain and buildings still block sight.
- Between 18:00 and 06:00, infantry can launch a **flare**
  for 20 supplies. It carries 120 m; for a point further off they move up first. The light lasts 20 seconds and helps **both sides**
  see exposed troops. Your army can launch one every 45 seconds.
- Select an MRAP or Technical and choose a point to jam enemy
  radio support and scouting drones in a 100 m radius. Deployment costs
  60 supplies and takes two seconds once it stands within 45 m. Moving ends the 30-second effect early.
- For a **field telephone**, select engineers or infantry and click
  a friendly base, relay, outpost or held fortification.
  They go there first. Click another within 150 m.
  Allow three seconds to connect the line plus time to lay the cable at walking speed.
  It costs 30 supplies once, even if interrupted, and keeps both ends connected under jamming.
  A blast can cut the cable. Replace it after securing both ends.

## Building and digging

**Your digger builds and digs.** Press **Z**, choose a card and point at
the ground. Check the cost, work time and facing. With a squad selected, you
see how long the digger takes alone and how long with that squad.
Click when the outline is green.
The nearest idle digger drives to the site. Select one before placing
the order to use that machine. Travel takes extra time.
For a red outline, read the reason and move the plan. **Find site**
moves the camera without placing anything. Leave the delivery road clear.

Press where it should stand, drag to turn it and let go to build. **Right-click**
stops. When the ground at the pointer is taken and a free place is close by, the
plan moves there by itself. **Q**, **E** and **R** turn it too, and holding **V**
keeps it exactly at the pointer.

**Inspect a job.** Click its marker to find the crew and see progress,
time left on site and the current refund. When work stops, the same panel
shows why. An outpost opens its staffing plan.

**Send help.** Select any infantry squad and right-click the unfinished
site. The order goes by radio. Once the supplies and staff are there, the
squad starts by hand. The digger joins when it arrives. The time saved
includes the squad’s walk and the assigned digger’s drive. If the machine
leaves, the squad keeps working. Select another digger and right-click the
job to send it there.
Order a replacement under **Vehicles → 4**.

**Draw a trench.** Press **T** and drag. **As drawn** follows your hand,
**Straight** joins the ends and **Zigzag** adds bends. Check the joins and
the whole line before you release. If a section is red, shorten the line
or try clearer ground. A standalone trench needs at least 3 m. Bends add
digging time. Trenches cost no supplies.

You can also click the start and end. In **As drawn**, the default,
press **C** to pin a bend at the pointer before placing the trench.
**Right-click** or **Backspace** removes one point. Hold **Shift** or use
**Repeat** to keep placing. With clicks, the last end becomes the next start.
**Right-click** undoes a bend or cancels the current stroke first. **Esc** exits. To cancel work already
placed, leave the tool, point at the unfinished work and press **Delete**
or **Backspace**.

Each digger digs one trench at a time and crawls along the line as it
digs, about 1.6 m per second in every army.
With a squad selected, choose **Trench** and click the ground: they dig in
right there, the line shifting a few metres or turning to lie clear of rocks and
walls. Drag to draw a longer trench, which stays as drawn. **Dig in** in the strip turns this
off, and the digger digs instead.
For a finished trench, right-click it with infantry selected.

**Extend from cover.** Select a rifle or guard squad inside a finished
trench, choose **Extend** and drag from the trench to dig by hand.
At a staffed outpost, choose **By hand**. It is slow work, for places a
digger can't reach. One man needs 25 seconds for a metre, and a second
joins him after two. Four metres take over a minute, twelve metres three.

**Build defences.** Open **Defence** for a three-person **MG nest** or
five-person **Bunker**. Snap its rear entrance to a trench or an outpost
to give the crew a covered way in. The fan follows the ground and shows
where terrain or buildings cut off the shot.

**Upgrade a nest.** Click the nest to see its firing arc. Hover over
**Upgrade to bunker** to compare the narrower arc before you commit.
You can also point the Bunker plan at a friendly nest. Hold **V** to
place a separate bunker. Allow room on both sides for the wider walls.

The upgrade adds a roof and two posts for **60 supplies**. The driver alone
needs a minute and a half. Three gunners in the nest lend a hand while no
enemy is in sight, and then it takes under half a minute. The crew keeps firing
from the original nest until the roof is ready. Facing, crew and the trench
entrance carry over. Cancelling leaves the nest and returns the unspent
part of the upgrade. **Repair nest** keeps the open gun and its wider arc.

**Lay a wall.** Drag sandbags, wire, tank traps or an earth barrier. The plan
shows every bag, coil and cell where it will stand. Bright bands mark the
ground on both sides that gets cover. Each line needs at least half a metre.
Press **C** to pin a corner. **Backspace** removes it.

Start or end on a wall you own to join it. Ends meet ends, and a line drawn
to the side of a wall closes against it without a gap. Hold **V** to bypass
snapping.

**Build by hand.** Select one squad before you choose the card, and it lays
sandbags, wire, an earth barrier, an MG nest, a bunker or an outpost itself.
Engineers also set tank traps. You don't need a digger. For bags and wire it
is no faster than one man: six riflemen lay a nest in 14 seconds and a metre
of sandbag wall in two. Earth is slow work by spade, so check the time first.
An engineer does the work of one and a half men. The squad stays exposed while
it works.

**Earth barrier.** Your digger, or a squad with spades, unfolds a row of wire
cells and fills them with earth. It costs more than sandbags and stops everything but a heavy hit
on the cell itself. A standing soldier can still fire over the top.

**Shells break walls.** A mortar bomb, explosive tank shell or artillery rocket
opens a gap in sandbags and wire. Solid shot, ground-launched guided missiles,
drones and autocannon don't. A direct hit from a howitzer, heavy rocket or
helicopter missile knocks out an earth cell or a tank trap.
Draw a new line across the gap to close it.

**Repair, fortify or adapt.** Click a building and choose **Fortify** or
**Repair and fortify** for 60 supplies. Soldiers inside fill and stack the bags
themselves while no enemy is in sight. Six need half a minute for a farmhouse, a
digger driver alone almost three. Choose **Adapt** to fit an eligible building
with a medbay, depot, radio station or bunkhouse for one staff member and
half the supply cost, rounded up. **Take down** removes a service you no longer
want and returns its staff, without a refund. The same job repairs damage as long as
the building is still standing. Choose **Hold building** or right-click with
infantry to occupy it. If friendly squads have reported in, the panel shows
open posts and how many of the selected soldiers would stay outside.
An unreported building may still have defenders. For an empty gun, request a team from its panel.

Trenches cost only digging time. Wire costs 1 supply per metre, sandbags 2,
and tank traps and earth barriers 5, with lengths rounded up. An MG nest
costs 80 supplies, an outpost 135 and a bunker 140. Bring your own crew.
A radio station costs 95 supplies and one person. A medbay costs 110
supplies and a supply depot 130, each with two people.

Build anywhere the ground allows, near a base or far out. Before you click, the
marker shows how long the crew needs to get there and warns of an enemy reported nearby.
If the supplies or people aren't there yet, the crew drives out and waits for the
next trucks. The marker counts down to them.
Work under way pauses while an armed enemy is seen close by, for 15 seconds
at most after the last sighting. A pause never cancels it. Keep control of a
building while repairing or adapting it. If you lose it, the job is cancelled
and the unused supplies come back. **Cancel** returns the unused supplies too.
Finished trench sections stay in place.

### Where you can build

The main base reaches 60 m, a forward base 50 m and a depot or outpost
28 m. You can build outside them too. A depot holds 480 stores and refills trucks. An outpost holds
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
until the base can queue it. The base
starts queuing planned teams five seconds after construction and charges
for each as it enters the queue.

An incapacitated occupant keeps their seat but cannot cover a shift.
If nobody in a requested team can serve, the base orders relief when
there are enough free seats. If the team recovers before help leaves the base,
you get a refund.
The base replaces requested teams at full cost, once no enemy is reported at the
outpost or where the last team fell. **Cancel request** ends
an unpaid request. **Stop & refund** cancels a queued team and returns the
people and supplies. **Stop replacements**
ends replacements and recalls the team the base sent.
It leaves teams you sent yourself in place. Giving a requested team another
order also ends replacements. Sending your own team of the same type
refunds a queued order. Hold keeps the seats and stops post duties.

Choose **Runner** to [hire a courier](#supply) for 40 supplies and one person.
Your garrison stays in place.

### Medbays and replacements

On a wounded squad, **Send to medbay** moves the whole squad to the
nearest available medbay. To choose a different medbay, open it and use
**Send here**. Its patient list shows treatment and recoveries. Treatment
starts inside the ring, out of fire, and pauses during a takeover.
A walking casualty moves at about 58% of normal pace. Anyone who falls
needs help where they lie or someone to carry them.

**Get help there early.** Without help a fallen soldier loses consciousness
after about 47–96 seconds and dies after 59–120 seconds. A carry pauses the
clock. In place, a medic needs just under two seconds to control the bleeding,
a squadmate just under four. If they break off before the wound is secure,
the clock runs again. An unconscious soldier can still be saved.

Treatment gets a soldier back into the fight, but every wound counts for the
rest of the battle. From the second on, a wound that fells him is likelier to
kill, and the fourth always does.

A soldier hit in an arm or leg stops the bleeding himself in 10 to 20 seconds
once the fire at him pauses, then lies there until somebody helps him up. One
who had to crawl out of a gun's sight gets back up by himself.

A medic, medbay or parked ambulance gets a soldier with an arm or leg wound
walking again in about 8 or 18 seconds. A squadmate takes about 11 or 20.
A wound that needs packing takes about 75 seconds either way. These times
include the initial pressure. A walking casualty needs another 12 seconds
for a dressing with medical help or 16 with ordinary help, including at a
base or field truck. A soldier with a field dressing can also tend a
walking wound alone in about 29 quiet seconds.

**Request medic team** trains a squad at the FOB and sends it to the medbay.
The order waits through shortages and replaces lost teams at normal cost,
once no enemy is reported at the medbay or where the last team fell.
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
A cross marks the unit. Its card shows how many are hurt. **Aid within** is the
time left at the last report. It can be shorter by the time you read it.
The medbay puts the shortest reported time first. A carry or steady pressure
replaces the time on the card with aid progress. **Bleeding stopped** means
he has no time limit left.

A squad looks after its own wounded. When someone can no longer walk and the
fire has lifted, the nearest squadmate goes to them, in a house through the
rooms and up the stairs, or out to somebody who lies at the door. The others
carry on with your order. Both catch up afterwards or go back to their windows.
Nobody turns back from a charge or walks out where a reported enemy can fire.

**Go and get him.** Right-click a wounded soldier with a squad, medics,
engineers or an ambulance selected. The pointer shows the aid sign. One of the
nearest squad goes, drags him into cover and treats him while the others cover.
From further off they close up first. An ambulance drives up beside him. You
decide the risk: he goes even where the enemy can fire. With no cover near he
treats him where he lies, and another one goes only when he is hit. Where they wouldn't go
by themselves because of a reported enemy, the sign turns red with an alarm
beside it. A gun nobody has reported doesn't show. The next order ends it.
Once they are done with him, a squad that was marching goes on, and one that
left a house goes back to it.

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
supply cost rounded up. A rifle squad replacement costs 34 supplies for the U.S., Russia and
China and 29 for the Rebels.

## Recruiting

Choose **Base**, **Defence**, **Infantry**, **Vehicles** or **Support**
directly below your resources. Click the active tab again or press **Esc** to close it.
In a window with room for it, a battle begins with **Infantry** open. The number
keys still call your groups there until you turn to a page yourself.
**Z** cycles through construction and **B** cycles through recruitment and support.
Click a card or press its number on the open tab. Hover to read its range,
seats and weapons.

| Number | Infantry | Vehicles | Support |
|---|---|---|---|
| 1 | Infantry / Volunteers | Tank | Truck |
| 2 | Medics / Rescue crew | Infantry support | Ambulance |
| 3 | Gunners / Town guard | MRAP / Technical | Attack helicopter (Rebels: Bus) |
| 4 | AT team | Digger | Transport helicopter (Rebels: attack helicopter) |
| 5 | Mortars | [Mobile artillery](#mobile-artillery) | Transport helicopter (Rebels) |
| 6 | Marksmen | HIMARS (U.S.) / Grad (Russia) / Gun Truck (China) / SPG-9 (Rebels) | |
| 7 | Drones / Survey crew | TOS (Russia) / Missile APC (China) | |
| 8 | Combat engineers | | |
| 9 | Recon team | | |
| 0 | SEALs / Spetsnaz / Sea Dragons / Raiders | | |
| Click | Air defence | | |

**Spec ops.** Press **0** in Infantry. Eight elite soldiers, trained in 43 seconds, made to go behind the enemy and take something apart: two carry a light anti-tank launcher, one an air missile, one a charge, and there is a marksman and a machine gunner. They fire a launcher by themselves at a vehicle within 125 m or a helicopter within reach of the missile, never at people on foot. Hit tanks from the side. With **Hold fire** they shoulder the launchers and wait, and when you let them they fire together. The charge opens a held door, or use **More → Demolish** beside a stationary enemy vehicle or depot and move clear within five seconds. A parked truck or a depot replaces launchers, missile and charge. They need eight seats: a transport helicopter or a truck takes them all, and ropes put them on a roof.

The small arrow on the cards for infantry and gunners chooses **one or two machine guns**. The card keeps your choice.

Order as many units as you like. What limits you is supplies, people and the time a base
needs for each. An order you can't pay for yet waits, and shows when the trucks will
have brought the rest.

**Vehicles → 2** orders a fighting vehicle with its crew. Choose **With infantry**
on the lower half of the card to add a six-person squad. That price includes
both units. They arrive together on the vehicle's clock.
Use **Unload** to put the squad on foot. Cancelling refunds the entire order.

A rifle squad uses six people and takes 16 seconds to train, plus travel time.
[Recruit prices](#unit-prices) depend on the army.
See the [Rebel roster](#rebels).

The shop, unit plates and radio use the same short names. **Truck**,
**Ambulance** and **Digger** refer to the models below. The digger’s card
also identifies its make and model. The Rebel
command vehicle is **Bus**.

| Army | Light transport | Truck | Ambulance | Digger |
|---|---|---|---|---|
| U.S. | MaxxPro | FMTV | Humvee | HMEE-I |
| Russia | Typhoon | Ural | UAZ | E195A |
| China | Mengshi | Dongfeng | CTL-181 | SY155W |
| Rebels | Technical | KamAZ | Hiace | 3CX |

The MaxxPro and Technical seat six passengers. The Typhoon and Mengshi
seat eight. Each light transport carries 120 stores.
Park one or an IFV within 15 m of a squad to share supplies.
The crew keeps its own ammunition separate. The MRAP’s raised floor protects
against low blasts directly underneath. Explosions beside the wheels or at
cab height can still damage the vehicle.

Click the time on a paid unit’s card, then click where it goes: open ground, a
town, or a house for infantry. The card then shows the town’s letter or a sign
for the place. With several on order, each click chooses for the next one.
With a loaded IFV, Shift-click to drop the squad off there or press **V** to
unload on arrival. **Hold fire** (**C**) doesn’t change the route.
The **×** beside the time cancels the last one. You get everything back.

Right-click a recruit card to cancel the last matching manual order.
Cancel automatic staffing at the outpost or medbay that requested it. Click the flag
under the recruit cards and then the ground to set a rally point for arrivals. Click
the rally point to clear it.

Each forward operating base (FOB) prepares one order at a time, however long its queue. Other bases can work at the same time. Click a friendly FOB and
choose [**Deploy new units here**](#supply) to change where new units
start. Switching clears the rally point. Queued units
still deploy at their original base. If an exit stays blocked,
the base retries for 30 seconds, then refunds the order. A captured base
refunds unfinished orders.

In Town Control, Conquest and Holdout you normally start with 100 supplies and no free people.
You have two squads, a loaded supply truck and a digger, and in
[Town Control](#town-control) an IFV, on Foundry an AT team too. At full strength in Breakthrough, the attacker gets a third
rifle squad. The defender gets an AT team at the gate.

The first truck arrives at 15 seconds with 120 supplies and six people.
You can order infantry, gunners or an AT team right away.
Infantry uses all six people. An AT team leaves three. With an empty queue
and a clear exit, the AT team can take orders at 0:33 and a Rebel technical
at 0:47.

People sleep at headquarters until they have a unit. It has twelve beds, and every
truck brings three people while beds are free. A **Bunkhouse** adds eight beds and
two more people on every truck. It costs 120 supplies and two people, or 60 supplies
and one person in a converted house.
A **Forward base** costs 305 supplies and four people. It has
its own order queue and a supply road.

If you lose your last digger, order another under
**Vehicles → 4** for 150 supplies and one person.

## Unit prices

**Infantry**, **Vehicles** and **Support** show the full roster for your faction from the start.
A captured vehicle keeps its own seats and crew requirement. Only the Rebels can order the command bus.

| Unit | U.S. | Russia | China | Rebels | People |
|---|---:|---:|---:|---:|---:|
| Infantry / Volunteers | 200 | 200 | 200 | 170 | 6 |
| Infantry with two machine guns | 235 | 235 | 245 | 210 | 6 |
| Gunners / Town guard | 210 | 210 | 220 | 190 | 5 |
| Gunners with one machine gun | 175 | 175 | 175 | 150 | 5 |
| AT team | 220 | 215 | 195 | 165 | 3 |
| Air defence | 220 | 215 | 195 | 165 | 2 |
| Air strike | 750 | 750 | 750 | 600 | — |
| Mortars | 260 | 280 | 280 | 300 | 3 |
| Marksmen | 280 | 270 | 255 | 230 | 2 |
| Spec ops | 360 | 350 | 340 | 310 | 8 |
| MRAP / Technical | 280 | 310 | 270 | 140 | 2 |

| Unit | Supplies | People |
|---|---:|---:|
| Outpost runner | 40 | 1 |
| Medics / Rescue crew | 105 | 3 |
| Recon team | 135 | 3 |
| Truck or Rebel Bus | 150 | 2 |
| Digger | 150 | 1 |
| Combat engineers | 160 | 3 |
| Drones / Survey crew | 180 | 2 |
| Ambulance | 180 | 3 |
| MT-LB (Rebels), alone / with squad | 210 / 380 | 4 / 10 |
| SPG-9 (Rebels) | 265 | 3 |
| T-62 (Rebels) | 350 | 4 |
| ZBL-08 (China), alone / with squad | 390 / 590 | 3 / 9 |
| Bradley (U.S.), alone / with squad | 420 / 620 | 3 / 9 |
| BMP-3 (Russia), alone / with squad | 430 / 630 | 3 / 9 |
| Mortar Track (M1064, U.S.) | 425 | 4 |
| Mortar APC (PLL-05, China) | 450 | 4 |
| Rocket Truck (Type 63, Rebels) | 490 | 3 |
| Gvozdika (Russia) | 545 | 4 |
| Gun Truck (PCL-181, China) | 580 | 6 |
| Type 99 (China) | 580 | 3 |
| T-90M (Russia) | 600 | 3 |
| Missile APC (AFT-10, China) | 635 | 3 |
| Abrams (U.S.) | 650 | 4 |
| TOS (TOS-1A, Russia) | 695 | 3 |
| Grad (Russia) | 760 | 3 |
| HIMARS (U.S.) | 825 | 3 |
| Attack helicopter | 1,070 | 2 |
| Transport helicopter | 420 | 3–4 |

With 100 starting supplies, an open road and no spending, you have 340 at
1:00, 460 at 1:45, 610 at 2:30 and 760 at 3:15. The Rebels can order a T-62
on the third delivery, Russia and China their tanks on the fourth, and the
U.S. an Abrams on the fifth. Add 48 seconds to prepare a tank, plus travel.

Two AT teams use six people. With no other purchases, order
the first at 0:15 and the second at 1:00 for the Rebels or 1:45 for the other
armies. Use separate firing angles to hit side armour.

Click **Delivery** to open headquarters, then choose **Upgrade convoy**.
Each extra convoy truck costs three people and takes 30 seconds to prepare.
The second truck costs 240 supplies. Each further truck costs 30 more. You can queue several upgrades. Cancelling one
also refunds the price difference on later upgrades in the queue.

The second truck cuts the interval to 36 seconds, the third to 31.
Each truck after that saves another second, down to 26 seconds with eight.
Starting with the fourth truck, each upgrade also adds 10 supplies to every
load. An eight-truck convoy carries 50 extra supplies per trip.
Upgrades leave the current trip unchanged. With a bed for every recruit, the second
truck adds 40 supplies and one person per minute. It takes six minutes of
that faster service to earn back its supply price. The third takes about
eight minutes and each later truck about eleven.

## Reports and the radio log

The minimap stays under the navigation buttons while the field is open.
**Units** and **Map** show the latest reports. A gold order is waiting
for a reply. **Retreat order sent** means the message is on its way.
**Retreating** means the squad has reported movement. A refused or
blocked order shows the reason on the squad card. At wide zoom, nearby reports share a marker. Hover over it
to see how many are still in sight.

Press **N** to visit the next urgent report. **Return** takes you to your
original view and zoom. Both work while paused and keep the current selection.
Click an alert to visit its reported position. After a live call about a vehicle the view goes on with it until
you move the camera; zooming does not stop it. The alert clears when a new
report resolves it or the event expires. Several units in one fight share a row.
A lost or stopped vehicle, a lost squad, site or town keeps a gold mark on the field and the
map until you look at the place. If the shooter was seen, a line points to the place for
three seconds. The report in the log names the weapon, side, distance and ground. A sighting’s age runs from when
someone saw it. **Log** (**L**) filters the latest 24 dispatches and
skips routine acknowledgements.

### Reports and decisions

The resident commander groups important reports and reviews them every
five seconds, when it also plans spending and production, on every
[difficulty](#difficulty-and-settings). The
commander in Town Control sends guards to different blocks, moves a third
squad to break ties and waits for relief before leaving a defended street.
It uses public flags and recent reports from troops on the street to
choose a block. In Holdout it sends every fresh squad to the pickup town, keeps
its trucks out of a town the enemy holds and can intercept the evacuation truck. In Breakthrough
it can contest a route or defend the exits. All armies use the same
construction, recruitment and delivery rules.

When the resident commander attacks with two groups, it fights by fire and
flank. One group goes to ground where it can see the objective, at rifle range,
and fires on it. The other swings round the outside to come in from the side,
out of the defenders' sight where the ground allows, and keeping clear on the way
of weapons it has had reported. Only then do both go in.

### Map views

Press **M** for the district map. The block at its top right switches between
**Map**, **Control** and **Supply**, opens **Details** and closes the map again.
Scroll over **Map** or **Control** to zoom toward the pointer. Use **+ / −** to zoom around the center. Drag the zoomed
map or use **WASD** to pan. **Backtick** fits the whole district again.
When zoomed in, click the small district map at the lower right to jump to
another street at the same scale. The gold frame shows the area in view.
Hover a roof to highlight its entrance and check its last report. On
**Control**, zoom in and point at a block to see its name and status.
Map and Control keep the same view when you switch.

The bright roads connect the towns. Fine
contours mark three metres of elevation. Point at the map to read the grid,
elevation and straight-line range from your first selected unit. Friendly
circles mark infantry and squares mark vehicles. Hover a unit on the map
or in the roster to trace its route. Select it to keep the route visible. The roster
lets you pick units that share a position. Hover a town for block boundaries
or open **Control** to see all of them. The layers button on the minimap holds
**Headquarters**, **Enemy base**, **Control**, **Supply** and **Radio range**.
Zoom in far enough on **Map** and you are back on the field at that spot.

**Map → Control** shows estimated control. Reported ground
stays claimed when a unit leaves. If both sides leave a contested area,
the last uncontested owner keeps it. The estimate lies on
grey land with the share of each side beside it. Blue marks friendly ground, red marks
enemy ground and amber stripes mark contested ground. Neutral ground has no control color. An unobserved block also
has no color. Point at it to check which applies.

The field shows these colors only while you pin them, in select mode. Choose
**Show it on the ground too** on the map. Pinning **Supply** replaces them with
supply routes. **Unpin Control** in the minimap's layers button removes them.
The estimate combines known bases, visible blocks and the last 30 seconds
of unit reports. Patrols that overlap an active headquarters can cover
up to twice their usual reach. Roads help connect them. Trees and slopes
restrict the link. Distant patrols and old claims cannot extend that bonus.
Hover over a town in Town Control to see when it would give you the lead.
Hover in **Control** to inspect reports within 60 m. Town Control uses
your command post’s picture even when the overlay is hidden. Switching
views never changes placement, spotting or scoring.

## Supply

**To keep a forward base supplied**, click its name and choose **Add supply truck**.
The FOB supplying that road prepares a truck for 150 supplies
and two people. It delivers to the base you clicked, waits when
the base is full and makes more trips as stores run low. Your deployment base
and rally point stay the same. Right-click the row to refund the last truck
still queued for that base.

**Send truck** assigns a truck you already own. At the main base, choose
**Upgrade convoy** for more frequent deliveries from the map edge.

**For a truck you direct yourself**, choose **Support → Supply truck** or open
**Support** and press **1**. It starts at your active base and follows your
rally point. To change that base, choose **Deploy new units here**.
A full load takes nine and a half seconds to load and as long to unload.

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
each empty seat, plus the extra stores of a [larger convoy](#unit-prices).
With three trucks or fewer and 10 people in reserve you get two recruits and
130 supplies. With 12 you get 150 supplies and no recruits. Once the truck
departs, its load is fixed. Each truck also brings up to 360 ammo.
Losing headquarters in Conquest pauses deliveries from the map edge.
Your trucks can still move stores from a surviving FOB through linked depots.

At an **outpost**, choose **Runner** to hire a dedicated courier for
40 supplies and one person. Each post can hire one runner, who
leaves your garrison on duty. Each trip brings back up to 60 stores from a
stocked FOB or depot within 260 m. The runner weighs the walk against
the available load and uses connected trenches in both directions.
Small top-ups wait until a pack is needed. Low stock and urgent reports
send the runner sooner. The runner row shows the current pack and the
total delivered by runners to this post. **Find** shows the last reported position.
A lost pack never reaches the post. Hire a replacement if the runner dies.

An outpost with no runner whose stock falls below half gets one truck load by
itself from a base or depot, if a supply truck is free and no squad is waiting
for one. The truck drives back afterwards. Otherwise the panel says **No ammo
on the way**.

Click a team at the outpost to request it. The post will order
replacements at full cost until you cancel the request. **Find** shows
you where the team is. Choose **Supply** to see the site on the map.

**Keep soldiers supplied.** The solid outer ring marks where each soldier
can refill from a friendly FOB, depot or outpost, up to 35 m away.
The squad leader can be farther away. Empty weapons get the first
rounds. Bring vehicles or the squad leader inside the dashed 20 m ring to refill
vehicles or shared reserves. A squad with empty rifles that no truck is coming
for walks to the nearest stores, fills up and goes back to its spot. One in
contact, told to **Hold**, posted in a house or trench, taking a base or alone on
a town block stays. Parked trucks leave one eighth of a forward
site's target stock for the troops. When local demand drains the shelf
to a quarter or empties it, the site requests supplies over the radio.
An enemy depot, base or outpost you have overrun serves you while they are not
taking it back. Your soldiers fill up from it, and a parked truck with room loads
the rest. Drive it home to add it to your stores.
An outpost reports stock within 150 m of a friendly base or radio station.
A Russian field station can also carry the signal within 15 m. The
panel shows the age of the last report and says when the radio is jammed.
After a cut, the link can return before the next count arrives. A hired
runner can carry the report while the radio is down.

**Disabled vehicles.** Small arms can wound a driver and slow the vehicle.
Further hits leave it stopped and marked **Disabled**. A van takes three
hits, a Humvee or command bus four, a supply truck five, a digger
six and a CTL-181 seven. Unload passengers before towing. A disabled
truck cannot supply or repair units, and a disabled ambulance cannot
treat casualties. A paid repair restores the cab and treats the driver.
Enemy infantry can capture an unguarded vehicle. They must repair it
before driving. Heavy weapons can still
destroy it outright.

**Take a supply truck.** A truck you capture sets off home by itself with
its load. At your headquarters or an FOB the load goes into the depot, and
you get up to 20 supplies for a full one. Give it any order and it follows
that instead, but the load still counts once you bring it in.

**Repair a vehicle.** Park within 20 m of a friendly FOB or depot, or
within 15 m of a loaded supply truck parked without a delivery assignment.
Finish any work and stay out of combat. Repairs can start four seconds
after the last hit. Each point of hull strength costs supplies and treats one
wounded crew member. The crew does the work, so more fit people finish sooner:
about four seconds a point for a crew of two, two for a crew of four. Engineers
beside the hull help, Russian ones a third more. Wrecks cannot be repaired.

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
deliveries, and a truck you add waits until you resume it. Trucks already on the road finish their trip. Hired runners
can still use a paused route.

### Truck routes

Choose **Send truck** on a unit, forward base or outpost to start a repeating
delivery. If the driver needs to wait, choose **Assign truck** to reserve the truck now. Click the assigned truck’s name
to inspect the route. Your supply truck starts
with 360 stores. The base chooses a free truck and pickup automatically.
To send a specific truck, select it and right-click a friendly team or
supply destination on the field.
This replaces its current assignment. Trucks on Hold stay out of automatic picks.

Trucks, ambulances and excavators have no armour. Driven off by fire, they wait
in cover while the enemy covers where you sent them. Driven off that place
itself, they stay where they hid until you send them somewhere again.
A driver on an errand of his own goes round where there is a way round. With no
way for as long as walking there would take, he says so and takes another job.

After armour or an aircraft destroys a truck, nobody follows it into the same
guns. While one is still reported covering the road, the base is sent no new
truck and a truck that took over the route waits where it loads. Both go once
none has been reported there for as long as the drive takes. A truck you send
yourself is not held for this.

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
  Click the district inset for the whole map or **Fit all** for your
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
Where water, wire or a ruined bridge shuts the way, a move goes as near as the
ground allows and says **no way through**. A vehicle drives on by itself once
the way opens.

## Radio chatter

**Waiting** counts up from the moment you sent the order. **Last report
took** measures the time between the squad sending its last report and
your receiving it. Hover over the signal bars to check the squad’s radios,
nearby relays and the leader’s condition.

Toggle **Signal** on the squad card or in **Map**. Solid blue rings
mark faster messages. Broken rings show planned or inactive coverage.
Headquarters reaches 40 m, a linked forward base 52 m, a radio station
65 m, a parked command bus 50 m and a Russian field
station 15 m. [Outpost stock reports](#supply) use a separate network.

**Settings → Audio → Radio chatter** defaults to **Full**. Choose
**Reduced** or **Urgent only** for fewer spoken interruptions.
Reduced skips many replies from command. Urgent calls still
come through. The written log and interface sounds stay the same.

Close in, you also hear the enemy: a shout that a man is down, that they are
pinned, flanked or falling back. It carries only while one of your soldiers is
within earshot of them.

Open **Log** with **L**. Choose **All**, **Alerts** or **Losses**, then
scroll or click the scrollbar. Rows and cards name places by town, street or
bearing, or by grid square where the words don't fit. Click a row with a place
to visit it. A spoken subtitle takes you to the speaker’s last report.
**Return** takes you to your original view and zoom.
See [what the rival knows](#reports-and-decisions).

## Sight and fire

Hedges and thorn bushes hide. From well away a man behind one is seen late
or not at all, while whoever is right at the leaves looks out through them.
They stop no bullet. Drive over a hedge or clear it and it hides nothing.
A squad ordered to attack somebody behind leaves goes nearer until it has
him in sight.

### Fire orders

To cover a crossing, select Infantry or Gunners, choose **Attack** (**F**)
and click ground or a house the squad can see. They fire hard for eight seconds,
then in steady bursts until you give a new order, **Hold fire** or
**Fire at will**. Smoke in between doesn't stop them. At a house they work
along the windows in front of them. A window on another side needs a squad
on that side. Anyone with a comrade in the way kneels to fire over them or
moves up beside them, and a squad inside a house goes to the windows that
face the target. They stop on their own with a third of their ammunition
left, or once your men hold the spot. Anyone may still turn on an enemy who
comes close or shoots at them from elsewhere. Troops check their line of
fire before shooting, but someone crossing after a shot leaves the muzzle
can still get hit.

U.S. squads carry five M7 rifles with 20-round magazines and one M250
with 100- or 50-round belts. Russian squads carry five AK-12s and an
RPK-74M with a 45-round magazine. Chinese squads carry five QBZ-191s
and a QJB-201. With fewer than 100 rounds left, the QJB gunner switches
from a belt to a rifle magazine. Rebel volunteers carry five AKMs and an RPK.

A rifle squad has five riflemen and a squad gunner. Recruit an **AT team**
to engage armoured vehicles with a launcher.

A squad gunner spots as far as the riflemen beside him, 130 m in the
open. He can follow a target or check a fresh call out to 150 m, provided
he has a clear shot. A dedicated gun team spots out to 160 m.

The AK-12, QBZ-191 and AKM take 30 rounds. Changing a magazine takes
3 seconds, including for marksmen. The M110
holds 20 rounds, the QBU-191 holds 30, and the SVD and Zastava M76
hold 10. Gun teams carry 100-round belts.
A fixed gun has a 60-round belt and a relief gunner
takes over the rounds left in it. A belt change takes 7 seconds. When
a barrel also needs attention, the crew takes another 3 seconds. Rapid
fire brings that stop forward. At close range, infantry can fire rapidly
at the cost of accuracy.

On **Fire at will**, a soldier who sees someone shoot at them gives that
enemy extra attention for about a second. A closer enemy or a specialist
can still take priority. If a target ducks below a window, the soldier
can engage another visible enemy while the first one stays down.

Select one or more units and **right-click a visible enemy soldier or vehicle**
to make it their only target. For a precise pick, press **F** or choose
**Attack**, then left-click. A miss keeps the picker open
and leaves your route alone. **Esc** or right-click cancels the picker.

With several units including combat infantry, press **F** and drag
the left button from the approach into a reported enemy house or town.
The arrow shows where to go in. The lines show who goes first, where
the others cover them and where the squad plans to throw smoke if available.
Change the angle to choose a different approach, or drag across a town
in the opposite direction to reverse the order of the reported positions.
Release to attack. An empty arrow sends nobody forward.

The card shows the order and the latest report. In a mixed selection, only
units with suitable weapons take the order. Troops keep their current route
and can switch windows for an angle. Each shooter still needs ammunition,
range and a clear shot. Select the AT team to see its launcher’s reach.
Ordinary infantry need grenades to attack armour at 8–24 m.

**Only the riflemen can fire** means the launcher cannot engage the marked infantry.
**Can't see the target** means nobody able to take the shot has
reported seeing the target recently. Another squad may still see it.
**Taking aim** means a shooter saw the target but hasn't reported
tracking it. **Tracking** means at least one shooter has picked that
target. They may still be steadying their aim or reloading.

Three penetrating frontal rockets will stop a fresh modern tank. Two hits
will do it from the rear or through the roof. Side hits take two, or three
against a T-90M. Two can defeat a T-62 head-on. An IFV or MRAP survives
one frontal rocket. The Rebel AT team’s RPG-7 needs two hits from any angle.
The first wounds a crew member or breaks a track.
A Javelin, Kornet or PF-98 in the side, rear or roof destroys it at once.
The face the shot actually hits counts. Trophy can intercept a missile.
Launchers duck behind window sills to reload, then come back up to
find their target. A rooftop offers no such protection.

If contact breaks, the mark stays at the last sighting for about four seconds
of battle time. Nobody fires at the marker. Units resume automatic fire when
the sighting expires or the target is visibly down. Moving, holding position
or entering a building keeps the mark. Work and supply orders clear it.

- **Hold fire** (**C**) pauses weapons, including mortars and mobile artillery.
  Troops keep moving and observing. In a mixed selection, **C** puts
  everyone on hold. If all are already on hold, it resumes fire instead.
  Rounds in flight still land.
- **Clear fire order** clears the target, hold fire or suppression
  and lets units choose their own targets again. A paused battery resumes
  its mission. **X** holds position and cancels the mission.
- A new target releases hold fire. Mortars and artillery shell the place where
  the enemy stood when you gave the order. A right-click never makes them fire close to
  your own people. **Shell** does, after a warning.

### Spotting and range

Units observe and fire on their own. The map can lag behind events.
Bright ground shows where your troops could see a standing
person in the open. A light haze marks [friendly ground](#map-views)
that nobody can see. Unwatched ground darkens when it becomes contested
or changes hands. The air support camera
uses its own view. Cover can still hide enemies or block a shot on bright ground.
While an enemy is in sight, its marker follows it. When sight breaks,
the marker returns to the last radio report and ages into a question mark.
A red frame on a unit means contact.
When a drone looks into a spot outdoors and sees nobody within 30 m, the old
report there is dropped, so trucks and medics set off sooner. It cannot see
whoever hides behind something.

Select a team and open the district map with **M** to see its reach.

- [Mortar range](#mortars) depends on which army you command.
- **Marksmen** have a dashed ring at 200 m. **AT teams** show a ring for the
  launcher they carry. A report can appear beyond the ring or behind cover.
- **Drones** (**Survey crew** for the Rebels) survey a 144 m radius around
  the aircraft. White dashes show the patrol route. Click the drone line on
  the card, or press **J**, to go to the drone.
  Press **U** or choose **Patrol**. A marching crew stops and launches the
  drone when you give it a destination. Click the field or map
  to fly a 42 m orbit around that point. Past the 180 m radio range the crew
  moves closer first, and the drone launches when it gets there. Choose **Hover**
  to hold the aircraft over its current position. You can redirect it in flight.
  Sight follows the aircraft as it travels. Moving the crew recalls it.
  On patrol, **Drone view** on the card looks through its camera: the field
  from above with what your side sees there. Scroll to zoom,
  and press Escape or pan to come back.
  After a break, a dive or jamming it flies back to that point by itself,
  until the crew gets another order.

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
  an open rooftop or a friendly outpost ring, and climbs up without an order.

Choose **Infantry** and order a **Survey crew** for the Rebels
or **Drones** for any other faction. The two-person team costs 180 supplies.

### Weapons and ammunition

A unit can spot an enemy beyond its weapon’s reach. These are the distances
in the district for a standing target in daylight. Crouching, going prone
and taking cover make people harder to see. Firing gives them away.

| Weapon | Maximum shot | Open sight |
|---|---:|---:|
| Rifle | 125 m | 130 m |
| Rifle squad machine gun | 150 m | 130 m |
| Dedicated gun team machine gun | 150 m | 160 m |
| RPG-7 or PF-98 | 125 m | 130 m |
| Javelin | 250 m | 220 m |
| Kornet | 300 m | 220 m |
| Marksman’s rifle | 200 m | 220 m |
| Fixed machine gun | 200 m | 200 m before the post’s sight bonus |
| Technical or MRAP roof gun | 180 m | 195 m |
| MT-LB twin 23 mm guns | 200 m | 215 m |
| Bradley, BMP-3 or ZBL-08 autocannon | 200 m | 315 m |
| Tank or IFV guided missile | 300 m | 315 m |
| SPG-9 | 80 m | 95 m |
| Missile APC | 200–800 m | 130 m |
| Tank gun | 300 m | 315 m |

Stop the **SPG-9** near a flank. It carries six armour-piercing
rounds and six fragmentation rounds, and takes 11 seconds to reload.
The gunner and loader work in the open. A hit can stop the pickup.

Keep the **Missile APC** behind cover and send a separate unit to watch the
vehicle. The launcher needs a recent report and a spotter with a clear
view to fire. The missile then watches the hull from above. The carrier
has eight missiles and no close weapon.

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

Use **Fast** to cross an exposed stretch. Fit soldiers keep going under
light fire. Pinning, injury or exhaustion can still interrupt the crossing.
**Auto** lets them break for cover again. Vehicle turrets can track
contacts while driving.

Select a vehicle to check the last load its crew reported. The Abrams carries
42 shells, the T-90M 37 plus three missiles, the Type 99 carries 41
and the T-62 carries 40. Half the shells are **Blast**, with any odd round
going to **Punch**. Loading takes longer once the ready rack runs out. The crew chooses Punch against
vehicles and Blast against infantry, switching automatically if either runs
out. Between autocannon bursts the crew waits for the last round to land,
calls the result and settles the gun. A longer shot takes more time.
The Bradley has 300 rounds ready out of 900. The MT-LB fires up to 13 rounds
per burst from two 50-round belts, with another 400 rounds in reserve.
Both vehicles pause 45 seconds to reload. The BMP-3 and ZBL-08 start with
180 autocannon rounds. The Technical carries
240 machine gun rounds. MRAPs carry 300. Each 60-round belt takes
seven seconds to replace. Crews report low and empty loads over the radio.

Park within reach of a stocked base or use **Send truck**. Tank rounds, BMP-3 100 mm shells and guided missiles each cost six stores.
Autocannon and machine gun rounds cost one each. A tank refills
the smaller supply first. Its hull can take several light hits even when
a direct hit from a tank or AT team would finish it.

A marksman works with a rifleman. A heavy squad has two gunners and three
riflemen. An AT team has one launcher, a gunner and a rifleman. The launcher
starts with eight rounds and draws six stores per replacement round. The
gunner also carries a rifle. He takes it for infantry while no vehicle is
reported near, and changing weapons takes 2.6 seconds.
In the open the operator kneels to fire and falls back when free to move.
A hold order keeps them in place.

A gold AT mark above a spotted gunner warns that he is aiming at a friendly
vehicle. An unseen gunner gives no warning. A crew that sees him can call
out the threat and turn its guns on him. Suppression doubles preparation
time. Pinning him cancels the shot and he must aim again.

| Launcher | Preparation | Reload | How it works |
|---|---:|---:|---|
| U.S. Javelin | 2.6 s | 19 s | Smoke interrupts the lock. After launch the operator can leave. The missile climbs to attack from above, or flies directly from a window. |
| Russian Kornet | 2 s | 25 s | Stay still and keep the vehicle in sight until impact. Moving, pinning or smoke breaks guidance. |
| Chinese PF-98 | 0.9 s | 12 s | Unguided. Most effective within 100 m. |
| Rebel RPG-7 | 0.6 s | 12 s | Unguided. Most effective within 75 m. |

Range alone does not spoil a guided shot. About one in fifteen guided
missiles that strike a vehicle fails to detonate. A missile that loses
guidance keeps flying along its last line. The Javelin and Missile APC
track from the missile itself. If smoke hides the hull before the final
third of flight, they continue to its last visible position. A screen
well in front of you can leave the roof visible. Reverse out of the line
or get behind solid cover. A vehicle that stays there can still be hit.

Select a marksman or AT team to see the specialist’s range. The ring
disappears if the specialist goes down or runs out of ammo. **Find report**
shows where the team last saw a target.

### Mortars

All four factions can recruit mortars. Select the team to see its range,
activity and remaining rounds. **Show range** opens the district map.
The U.S. team reaches 17–872 m, Russia 20–1,068 m, China 70–1,175 m
and the Rebels 25–775 m. Inside the red dashes a target is too close.
Click a target out of range or too close and the team or vehicle moves first, then fires.
The gold arc marks the outer limit. When that limit
extends beyond every corner, the map says that everything outside the red
ring is in range. **Shell** accepts a
click on the field or map. Escape cancels picking. A gold line connects
the team to its target. **Find target** centers the camera there. After
the last shot the card counts down to impact. You can still find the
target until that shell lands or you give a new order. Hold (X) cancels the
assignment and pauses automatic orders until you move or pick a new target.
Crews can fire and turn from the trench ring of a friendly outpost.
Leave other buildings before assigning a mission.

A three-person team costs [260 to 300 supplies](#unit-prices) at the selected FOB. A full crew
needs 30 seconds to set up after moving. From West Wells it can cover Salt
Market, about 433 m away. A shell takes about 12 seconds to fly that far,
plus time for the radio order and for the crew to turn the tube.

Choose **Shell** and click the ground or the map to pick the target yourself.
The crew keeps aiming at the point you chose even if the enemy moves.
Pick a position you expect them to hold. The card shows how many rounds
the crew has ready, up to 18. The team draws from its shared reserve
between shots and can restock at a depot or supply truck.

- The crew fires one ranging round. A friendly soldier, scouting drone or aircraft
  watching the burst can correct the aim. A spotted hit within 20 m starts the volley.
  A wider miss can require another ranging round.
- If nobody sees the burst, the crew proceeds with your order after the
  first round. Six more shots follow about 2.5 to 3 seconds apart. They
  cover a wider area around your mark without an observer. The spread
  grows with distance, especially along the line of fire.
- Without a direct order, crews choose recent reports of enemy groups.
  A house on the map gets the full volley even if nobody sees it land.
  In the open they cancel after two ranging rounds with neither the
  target nor the burst in sight.
- They skip targets too close to friendly troops: 45 m in the open, 11 m
  inside a house, 7 m in a trench. Direct orders bypass that check.

Troops near the impact hear the shell coming. Their unit calls "Incoming"
and most throw themselves flat. At 12 m about two in five people standing
in the open are hit, and far fewer lying flat. Trenches and walls provide
cover, but a shell can land in a trench or break a hole in a roof. The
same burst can reach the room through that hole. A later shell can fall
through to the floor below. Fortification makes a breach harder to open,
and a full repair closes it. The blast can shake troops up to 55 m away.
A sharp whistle drops in pitch and grows louder as the round arrives.
The burst throws up earth and smoke with a low ring of dust.

### Mobile artillery

Open **Vehicles** and press **5** for your faction’s gun or
**6** for the U.S. HIMARS, Russia’s Grad or China’s Gun Truck.
Russia also has the TOS on **7**. Select the vehicle and
use **Shell** to fire at a point. You can
order a shot through a friendly-fire warning. The rounds can hit your own troops.

| Vehicle | Range | Set up / pack | Rounds carried | Salvo | Stores to replace a salvo | Wait after salvo |
|---|---:|---:|---:|---:|---:|---:|
| Mortar Track (U.S.) / Mortar APC (China) | 90–440 m | 12 / 7 s | 69 / 24 | 4 | 40 | 35 s |
| Gvozdika (Russia) / Gun Truck (China) | 230–450 m | 16 / 8 s | 12 | 3 | 60 | 50 s |
| Grad (Russia) | 240–410 m | 18 / 10 s | 40 | 16 | 320 | 150 s |
| HIMARS (U.S.) | 260–450 m | 12 / 6 s | 6 | 2 | 150 | 110 s |
| TOS (Russia) | 90–210 m | 16 / 8 s | 24 | 8 | 240 | 100 s |
| Rocket Truck (Rebels) | 215–435 m | 7 / 4 s | 12 | 4 | 120 | 95 s |

Unguided shots spread farther from their aim points on longer missions. A spotter
can correct the mortar carrier or howitzer. The crew keeps that correction for later
salvos within 20 m of the same mark, until it packs up. Unguided rockets cover
the marked area, with each rocket scattering around its own point in the pattern.

With standard deliveries and no other purchases, the first mortar carrier can
finish setup at **2:32**, the rocket pickup at **3:17**, the howitzer at **3:30**
and the Grad at **4:29**.
Add travel and radio time. The second of two AT teams can enter at **1:18**
for the Rebels or **2:03** for the other armies. A foot mortar can finish
setup at **1:50**.

- **Mortar fire** hurts the most troops for its stores and can screen a crossing.
  Choose **Smoke** and click where it should land.
  The Mortar Track fires every 3.75 seconds and the Mortar APC every six.
  Both pack up in seven seconds after the fourth smoke round. Foot mortars
  fire three smoke rounds.
  Other guns skip the order. Each cloud blocks sight for both sides for 14 seconds.
  An unpacked mortar carrier is vulnerable to blast damage.
- **Howitzers** fire every 12 seconds. They hit buildings hardest and hurt more troops than a
  mortar bomb. Keep a spotter watching the impact so the crew can correct
  later shots. A watched howitzer brings a house down sooner than a mortar carrier.
- **HIMARS** strikes one fixed point twice, 7.5 seconds apart. The rockets
  keep their aim if the spotter moves away. A moving unit can escape.
- **TOS** spreads eight rockets across 18 × 10 m in 3.5 seconds.
  The blast reaches through openings and over low cover. The short range
  puts the launcher within reach of anti-tank teams. Its smoke launchers
  face forward on the hull.
- **Grad** fires 16 rockets over 7.5 seconds across the marked 64 × 32 m
  area. The first eight sweep the near half, then the next eight sweep back
  across the far half. A salvo can hit half the troops caught in the open
  there and pin the rest. Trenches and spread-out squads waste most of it.
  Press **X** to save the rest when the street clears.
  Each rocket costs 20 stores to replace. One full salvo takes 320 of a
  supply truck’s 360 stores. Automatic fire needs at least three nearby reports.
- **The rocket pickup** fires two pairs of heavy rockets across the marked 32 × 12 m area.
  Aim across a crossing just ahead of moving troops. It can fire all four rockets in
  4.2 seconds and pack in four more. Move back to a truck during the long
  reload. A full 360-store truck can replace three complete salvos.

Turning over 25° from the original aim costs the rocket launchers and howitzers another
pack and setup cycle, even in small steps. The mortar carrier can turn 90° either way.
Choose **Hold fire** to pause the mission and **Fire at will** to continue.
**X** breaks off the mission. Rounds already airborne still land.
Changing targets or reloading keeps the firing interval. Automatic fire
requires a cluster of reports. The crew checks for friendlies before each
launch and stops if they enter the danger area.

The selected gun shows rounds left as it fires. The supply map uses the last
radio report. **On report** means you can assign a truck now. It waits for
the crew to report spent rounds before leaving.

To retake a block, spread out on the outer streets when you hear the
incoming warning. Send a team inside the gun's minimum range while it packs.
Each mobile gun aiming into Salt Market must move
outside its starting yard's air protection first.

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
level follow their speed. A tank or IFV turns its turret toward the enemy it
watches for. Engines recede with distance.
Buildings that fall rumble and burning wrecks crackle.

Listen for a single key press when you send an order. A short rising pip
from the squad's direction means its reply reached you. A low buzz
means the order failed. Adjust **Orders** and **Invalid orders**
separately in **Settings → Audio**.

A squad that holds a town alone, under fire from more enemies than it has
people, gets an amber mark on its sign. Point at the mark to see which squad is
nearest and free, and click it to send that squad. The mark turns blue while it
walks, and you are told when it is there. Nobody fights better for it, and a
squad far away may come too late.

**Field alerts** follow the reported position. For squads outside your view,
three quick pips warn of incoming fire and two falling ones signal a casualty.
Each alert quiets others for 15 seconds. A casualty interrupts a fire warning.
One fight sounds once. It sounds again when it gets worse or flares up after 30
seconds of quiet. A ring on the unit and on the map shows where the tone came from.
A vehicle your people see knocked out, stopped or abandoned has its own tone, and a
mortar or howitzer crew hears where its salvo fell if somebody could see it.
A longer, lower pair always announces a lost town. Set **Field alerts**
to 0% to silence these warnings. Use **Battle cues** to adjust the rising pair
for a town secured and the mechanical clack for a building finished.

Rockets take the longest to cross the screen. Tank rounds have a bright
leading edge and IFVs leave shorter, faster streaks. The flash and sound
of impact follow the round’s arrival. Tanks fire their main gun with a dust ring
round the muzzle and a rock of the hull. IFVs fire explosive autocannon bursts.
A tank can keep firing its roof gun while its cannon reloads. The coaxial
machine gun follows the main barrel. It can hit infantry in that line while
the cannon stays on a tank. A separate roof gun can turn to another target.
An exposed loader ducks to reload the cannon. Small arms can wound an exposed
gunner without damaging the hull. A remote station keeps the operator inside.
Park for repairs to treat a wounded crew member. Hover over ammunition for
belt rounds, missiles and other weapons on the last crew report.

The Abrams reloads in 6–7 seconds and can aim farther down a slope than
the other tanks. The T-62 takes 15–16 seconds. On either tank the loader
needs an extra second to return from the hatch gun. A wounded loader adds
half the normal time instead. The Type 99 cycles in 6.8 seconds and accelerates
fastest. The T-90M takes 7.5 seconds, has extra side protection against
missiles and backs out of tight spaces slowly. Both use automatic loaders.

The Bradley has two ready missiles and five spares. Its crew needs 53.2 seconds
at a halt to refill an empty launcher. The ZBL-08 has two ready missiles
and no spares. The BMP-3 carries eight guided rounds and needs 26.6 seconds to
reload. The T-90M carries three and needs 10.65 seconds. Movement pauses
loading. The BMP-3 shares its 100 mm barrel between
missiles and high explosive. Beyond 200 m the T-90M can load a missile
after its opening tank round. Both types share the barrel’s reload time.

Stop and keep sight of the target to guide a missile. Driving away, losing
the gunner or losing sight leaves it on its last course. Move behind smoke
to get clear. For a tank, IFV or artillery crew to take ammunition from
another vehicle, park both in supply range. After 10 seconds clear of fire,
the crews need 45 seconds together before the first load crosses. Moving
or exchanging fire interrupts the handover. Stocked bases can issue rounds
immediately. A vehicle cannot reload its own guns from its cargo.

Autocannons cannot penetrate a tank’s front. The T-62’s steel bow is less
resistant to modern tank shells. Its 115 mm gun does more damage against
the side or rear of a modern tank. Hull direction at impact decides the hit.

**Hold fire** stops all stations. The carriers’ main roof guns reach 180 m.
They fire faster on an area order and shoot more accurately at a halt.
Use them against infantry and unarmoured vehicles. Armour stops their bullets.
Anti-tank teams fire rockets
with a backblast, a motor glow and a smoke trail. Armour that is hit sparks,
flashes and glows where it was struck. Its own damage smoke and a burning
wreck follow. Heavy rounds into a building blow out brick and plaster.
On open ground, heavy impacts can dig shell holes. Move infantry into
a crater for cover, or let them seek shelter there under fire. The rim can
stop a low shot. A shell landing inside the same hole can still reach them,
and so can the blast of a tank round or missile a few metres from the rim.
A trench protects against both.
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
use the two lower floors. The upper flats still stop shots.

Each soldier takes the window that shows the squad the most ground nobody
else is watching. The side facing the enemy comes first, and later arrivals
double up there and spread over the floors. Then the squad stays put. If
someone falls, another soldier closes the gap. If an enemy is reported where
nobody is looking, one soldier goes to look and a second follows if the
squad can spare them. People go through the door one at a time, and nobody
starts up a staircase while someone is coming down. A flight of stairs takes
about four seconds, a little less on the way down.

A flat roof shows more of the streets, but nothing up there stops a shell.
One soldier in three goes up at most while there are windows left. If every
window is taken, the others use the roof too. Nobody goes up on a badly
cracked roof. A recon, marksman or drone team sends one of its people up. So
does a Javelin team, because only from the open can its missile climb and dive
on a tank. When a heavy round lands on the roof, everyone who finds a free
window comes down for a minute.

Watch the windows when a shot hits nearby. A guard can duck, warn the
others and walk to another opening on the same floor. A new report can
change the route at a hallway junction. Each soldier needs their own clear
sighting to fire.

A squad that hears a running engine through a wall can report its rough
position, and a guard may move to a window to look.
A launcher team at a window beats a carrier it can see far more often than
one standing in the street. A dead engine makes no sound.

A moving enemy vehicle you have not made out still raises dust over walls and
ridges. In daylight your squads call its direction, and the trail shows where
it is. A light vehicle on a paved street raises too little to tell.

Repeated heavy hits on the same piece of wall can open a firing lane.
A round can still hit the far wall. Breaking a sill can cost the garrison
that firing position. A fit guard takes the nearest free window on the same
floor or below before leaving. **Hold Fire** still applies during the move.
Crews can restore damaged masonry with a full repair before the building
falls. A breach lets shots through, but soldiers still use the door. A
collapsed building cannot take another squad.

Heavy artillery brings down a small house with three or four direct hits and
a medium one with six to eight. Large blocks take more, mortars need two to
three times as many. Once a house is down to half its strength, the next
shell drives the squad out. It takes cover nearby and goes back in when the
shelling stops. Press **X** if it must hold the house whatever comes.

Heavy hits can start a fire that spreads between windows. Guards move
away from burning positions. Smoke drifting out of the building blocks
sight for both sides. Start repairs, reinforcement or conversion while the
building is standing. Crews must actually reach it and work to cool it.

### Contested entrances

Right-click an ordinary building with infantry selected to send them inside.
Left-click for **Hold building**, **Fortify**, **Repair and fortify** or **Adapt**.
An empty gun needs an explicit team request.
The first person through the door claims the building. If the other side
holds it, there is a fight from room to room. Your squad lines up beside the
door and throws a grenade in. One person goes in alone and the others follow.
They clear the ground floor, then the stairs. Everyone inside sees and
shoots as they would outside, and nobody holds fire at an enemy in the same
room. An amber **!** marks the fight. Zoom in to see the meter above the
doorway. It shows how much of the house the attackers have searched.

A squad goes back out once half of those who got in are down, or two people are
down in the doorway or on the stairs. Defenders who are outnumbered two to one
give up the ground floor and hold the stairs. Outnumbered attackers seldom win.
The windows decide it before that. A squad that walks up to a held house with
nobody covering hardly ever gets in. Against a squad of six it takes the house
about once in six times with one squad covering, four in ten with two and
half the time with three. Against two people it is six times in ten with one
squad covering. A tank covering does as much as one and a half to three
squads, an IFV a little more than one.
The note beside the order gives these odds. If it says **1 seen. Expect more**,
it counts the whole squad that person belongs to. It also says how many
armed vehicles are known to have the door in their sights. One of them usually
makes the odds poor. Over a roof it names everyone known to have it in their
sights, and a rifle there counts as much as one inside.
If other squads cover an attack, the one going in stays where it is until the
defenders are under fire, and only then walks up. If that takes too long,
the attack is called off.
Allies can attack a house together. Press **X** to stop trying to enter.
The team card and the marker share the radio delay.

Helicopters come in at a helipad. While one is on order or being built, a
helicopter you buy waits for it and shows **Waits for the helipad**. It costs
nothing until the pad stands, so your other orders go ahead meanwhile. A
helipad placed together with its helicopter is one order: cancel either of
them and both go, and you get back what the unfinished pad still holds. Once
the pad stands they are two separate things.

A gunship attacks in runs. Order it to attack, or send it past people it can
see, and it comes in fast with gun and rockets, turns away before it is over
them and comes round again from another side. It goes on until they are dead,
it has nothing left to fire or you send it elsewhere. At armour it fires a
guided missile from far out and turns away at once. **Hold** keeps it where it is.

Missile teams reach a helicopter from farthest away, and an IFV's cannon is
next. Rifles and machine guns fire at one that comes within their own reach.
They seldom bring it down and don't drive it off. A cannon, a missile or real
damage does, and one with a badly hit aircraft flies to a helipad for repairs.
The computer's gunship flies the same way. A missile sends it home for new
flares, and it stays out of reach of a missile team or an IFV it knows of. A
squad below a gunship that it can't reach gets out of its sight, using the
smoke it carries, and goes on when the gunship has left.
In Town Control the computer first buys something against a tank in one of its
towns, and saves on for the gunship after that.

A helicopter throws flares by itself when its crew sees a missile leave or
somebody on your side does. You hear **Incoming missile**. It carries five
bursts and gets new ones on a helipad. Turn away then: flares work best when it flies
away from them at speed, better still behind houses, and hardly at all when it
hovers. A launch that nobody sees, two missiles at once, a shot from close by or an empty
store still bring it down, and guns and cannon take no notice. The enemy's
helicopters carry the same.

A helicopter out of ammunition, low on fuel or with a dead engine flies to a
helipad and keeps its order. Once filled up and sound it goes back by itself.
When another helicopter needs the helipad, one that stands there with nothing to
do comes down beside it. Press **Hold** to keep it on the helipad.
Without a helipad it lands near the yard and waits for one. It also waits
while your side has air defence reported within reach of its post. The roster
gives the reason. When your side spots an enemy team with air defence
missiles, the report says **Enemy air defence** and shows where. An enemy
helicopter is reported as **Enemy helicopter** in the same way. On the way to the pad it flies round air defence your side
has reported, or low behind ground and buildings. If no way is clear, it lands
out of reach and waits until one is. Send it to the pad yourself and it flies
straight there. A new order ends the wait. **Hold** in the air lands it
right there, even without ammunition.

**Pick up troops in the field.** Select a transport helicopter and right-click
a squad, or select the squad and right-click the helicopter. You don't need a
helipad. The circle marks the rotor and the arrow shows where the squad walks.
The helicopter's sign shows who's aboard and how many seats are free.

With troops aboard, right-click the ground to drop them off. Right-drag from
the landing spot to tell them where to walk next. A solid circle means the
helicopter will land. A dashed circle means the troops will use ropes.
When the crew needs another spot, the preview marks it in amber.

The buttons do the same with a left click. **Pick up**, then the squad.
**Set down**, then the place, or press it again to let them out right there.
**Return** (**R**) flies back to the nearest free helipad, or to the base
without one. An attack helicopter also has **Circle**: click a place, and it
circles there and fires at what it finds until you send it elsewhere.

Before you click, the pointer says how long the flight takes, how much fuel is
left and how long it can stay. If somebody has reported a weapon that can hit
it on the way, its name stands there in red and its sign where that begins. If
the crew would turn back, it says why and marks where. When fog or a storm keeps it on the
ground, the time counts the wait and the pointer says so.

While a helicopter has something to do, a row above its panel shows what comes
after that. **Next** (the plus) adds a stop. It flies through a plain stop in a
turn and goes straight on to the next. Click a stop in the row or its
sign on the ground to take it out. Click the picture of the helicopter to fly
along.

To land and wait with everyone aboard, choose **Land** and
click the field or map. The button then says **Land now**: click it again to
come down where the helicopter is.

A helicopter can lower a squad onto a flat roof with a way down, even
if the enemy holds the house. Shoot anyone on the roof first. Nobody
ropes down while an enemy up there can still fight. The squad then clears the
house from the top. Extra people help less than at the door because the
stairs take them one at a time. If they lose, they rope off the roof.
Call the helicopter away while men are on the ropes and it lets the whole
squad down first, then leaves.

### Surrender

Enemy infantry can surrender as a group after losing an entrance or when
a depleted team stays under pressure. The survivors must be together,
outside and close enough for your infantry to witness the surrender.
Someone still inside, separated or receiving help can delay the decision.

The group immediately stops fighting and contesting ground. Once your team
reports it, a white flag marks the spot for eight seconds and the radio log
records the surrender. Survivors leave play without counting as deaths.

### Individual soldiers

Select a squad and press **I** to follow an individual. Infantry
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
It causes no damage. A field dressing lets a squadmate finish treating a
walking wound about a second sooner, or lets its owner treat their own.
It can only be used once. A thermos helps a tired soldier recover
during a quiet rest. Map cases and rope are personal details.

On vehicles with smoke launchers, **Smoke** shows the salvos on the last crew
report. Pick ground 6–24 m ahead of the turret, or ahead of the hull on
the TOS. Both banks fire together to lay an arc of smoke. Walls can
stop individual grenades short. You have two salvos, eight seconds apart.
The crew can fire on its own after a hit or when it spots an incoming
rocket. The screen also blocks your own gunners. Stop near a supply truck
or stocked base to refill each spent salvo for six stores.

The U.S. Abrams carries two Trophy interceptors. The first missile on
course to hit spends one. Another can get through in the next three seconds.
Tank shells bypass Trophy. A replacement costs twelve stores. A captured
tank keeps its remaining interceptors and the time until it can fire again.

### Vehicles on the road

When infantry and vehicles share a road, walkers already crossing can finish.
Those approaching the road wait for passing traffic or take an open shoulder.
Walkers slide along vehicle sides when a diagonal step would cut through a
corner. Both groups keep their move orders.

The Rebels field a Technical and can also use a command bus
for transport, supplies and radio coverage.
Check the icon to tell who controls a vehicle. Two armies can use the
same equipment. A captured vehicle keeps its designation when it changes hands.

Open **Details** to check the last crew report. A wounded driver slows the
vehicle. A hurt gunner turns the weapon more slowly and loses accuracy.
Losing hands can also slow reloading. Each paid point of hull repair treats
one injured crew member, starting with the driver. If everyone goes down
while the hull survives, [another squad can take it over](#recover-vehicles).

The unit card shows the last **reported** hull condition. Wrecks can block roads and delivery bays
for up to 75 seconds. Drivers look for a detour, those on wheels set out
round the wrecks their army has already seen, and construction can
reclaim the ground earlier. A destroyed forward
delivery truck loses its cargo and is replaced after 30 seconds when the
yard is free, or later while armour or an aircraft still covers its road. An automatic delivery of 120 stores to a forward base earns
20 supplies. Partial loads earn proportionally less. Filling an empty
720-store base this way earns 120 supplies. Extra trucks you order or
assign carry stores without a supply payout. Trucks wait at the yard once their bases are stocked and linked.
If a wreck blocks the scheduled convoy at the main FOB, the delivery clock
shows **BLOCKED**. The countdown resumes when the road clears.

## Air support

Choose your aircraft in **Support** or press **Y**.
The U.S. **Reaper**, Russian **Orion** and Chinese **GJ-2** cost
**750 supplies** and keep watching after a strike. The Rebels’ **Shaheen**
costs **600 supplies**. Its camera shuts off as soon as the strike hits
or loses its target, including when a target enters a protected yard.

The dashed circle previews the observation area. The red boundary protects the enemy’s
starting FOB. You cannot place a station or order a strike inside it.
**Esc** cancels placement for free. Clicking valid ground pays for the flight.

The clock beside **Support** counts down the **30 seconds** to arrival,
then **105 seconds** on station. Choose **Open view**
in **Support** or press **Y** when it arrives. Each flight includes one strike.
A direct air strike destroys even a tank.
The blast can knock down exposed troops within 14 m and send fragments
up to 45 m. Walls and vehicle wrecks can shield nearby troops.
**Esc** returns to the field and **Y** reopens the picture at no extra cost.
The clock runs in game time, including time on the field. Pausing stops it.
**Recall** cancels the flight and any pending strike without a refund.
After departure or recall the company must wait **two minutes** for refit.

An aircraft can track enemies within 240 m of the station, including troops
in buildings, behind cover or in smoke. Camouflage nets hide units beneath
them from the feed. These tracks stay in the air view. Your squads
still need their own sight or radio reports.
Wrecks appear on the feed but cannot be selected.
The feed opens in **infrared** each time. Press **I** to switch to optical or back.

The overview on the right shows the whole station. Click it to jump to a spot.
On the picture, diamonds mark vehicles and dots mark people. Click either
count under the overview to follow a contact of that type. **Tab** cycles all
contacts, even outside the picture. Hold **Shift** to cycle backwards.
Click a contact again or press **F** to follow it. Press **F** again or pan
to release the camera.

Drag with the middle mouse button or use **WASD** to pan. Scroll over
the part of the scene you want to inspect. The wheel follows your
zoom preference, and the **+ / −** buttons zoom around the center.
Zoom from **1×** for the full patrol circle to **72×** for close inspection.
**H**, **Home** or **Center** restores the original framing. Field sounds follow
the aerial view. **Effects volume** controls the soft hum and **Interface**
controls the lens click.

Click a marked enemy for a strike that follows it. To hit a fixed point,
click the ground or a roof inside the patrol circle. Right-click to clear
the mark before firing. Press **Enter** or choose **Strike** to commit.
**Friendlies nearby** warns you when your troops are within 45 m in the
open, 11 m inside a house or 7 m in a trench.
You can fire immediately. The blast can hurt your own troops.
You cannot target medical units or the enemy’s protected starting yard.
The strike takes three seconds and is spent on acceptance. A tracking
strike stops if the target leaves the circle, enters the protected area
or drops off the feed. A fixed strike lands where you clicked even if
the enemy moves.

## Settings

Open **Settings** on the title screen or through **Menu** in battle.
Hover over a row for help. Changes save locally. Reset affects the current
category. **Settings → Controls → Change keys** lists every key.

- **Interface** adjusts battle HUD size, tooltips, radio subtitles and the unit roster.
- **Camera & controls** changes movement speed, zoom direction, zoom target, double-click timing, box selection and Ctrl or Cmd click.
- **Gameplay** sets the starting pause, focus behavior, fast speed and fog of war.
- **Audio** adjusts voices, effects and order sounds separately. **Video**, **Graphics** and **Effects** control display, detail and lighting.

### Difficulty and settings

Choose **Easy**, **Regular** or **Veteran** under **Difficulty** in New battle.
Your first battle defaults to **Regular**. The tutorial uses **Easy**.
Under **Weather**, **Random** brings dust or fog to one battle in four,
**Clear** to none, and **Dust** (Red Salt and Fallujah) or **Fog** (Foundry and
Rimewater) to this one for certain. A dust wall is reported a minute before it
arrives. Fog stands for four minutes before it lifts.

Both sides get their first delivery after 15 seconds. Your next convoys start
45 seconds apart. Upgrading a fleet shortens the gap for that side.

| Difficulty | Enemy convoys start | Enemy rifle squads in Town Control | Enemy defenders in Holdout and Breakthrough |
|---|---|---|---|
| Easy | 145 seconds apart | One | One squad |
| Regular | 71 seconds apart | Two with two armies, otherwise one | One squad |
| Veteran | 45 seconds apart | Two | Two squads |

The enemy's convoys come at 31%, 63% or 100% of your rate. Neither side has a unit limit.

The enemy starts with full supplies on every level.
In Conquest it always starts with two rifle squads. A computer attacking in
Breakthrough starts with one squad on Easy, two on Regular and three on Veteran.
A computer defending in Breakthrough gets the AT team and reserve squad on Veteran.
Difficulty leaves convoy loads, prices, weapons, sight and the enemy's
response to reports unchanged.

**Settings → Effects → Lighting** defaults to **Day cycle**. A match opens at
07:00. Daylight lasts eight minutes and night lasts four at normal speed.
The local time beside the objective follows pause and match speed. Visibility and
combat rules stay the same. Choose **Moonlight**, **Afternoon**, **Overcast**
or **Golden hour** for a fixed look.
A notice comes a minute before dusk and before dawn. While the dark shortens
sight, an eye on a squad's tile and card marks night-vision goggles or thermal
sights.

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

The title screen shows a switch for the summary until your first battle.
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

1. Use the same desktop build on 2–4 computers on the local network. **Learn to play** is solo only.
2. The host opens **Multiplayer**, selects **Host a game** and chooses the map, rules and AI difficulty in the lobby.
3. Guests open **Multiplayer** and click the game. **Refresh** (F5) looks again. For a direct connection, the host can **Copy address** for guests to paste or type before choosing **Join**.
4. Under **Seating**, pick **Co-op** to command one army together, **Split armies** to divide the players between two armies, **Free-for-all** for a separate army per player or **2 vs 2** for four armies, two on each side. For a custom match choose **2**, **3** or **4** under **Armies**. Click an army to join it. The host clicks a player's name to move them.
5. The host clicks an army's name to choose **U.S.**, **Russia**, **Rebels** or **China** for it. Multiple armies can play the same faction. Follow the army names on the score bar and map to tell them apart.
6. **Computer** stands over every army without players. For two friends against two independent AI opponents, choose three armies and put both players in the same one. For 2v1vAI, put two of three players in one army and the third in another.
7. Guests press **Ready**. Changes to the roster or settings can clear readiness. Once everyone is ready, the host selects **Start battle**.

**Town Control** awards each army its own points. In **2 vs 2** the two armies of a side share theirs. A tie for first plays on. In **Conquest** the last army in command wins. **Holdout** and **Breakthrough** use two armies. Adding a third switches those modes to Town Control.

For guests, the move marker and send click come immediately. The host returns
one result for a group move showing how many orders were accepted. A squad's
pip waits for its radio reply.

If the host sees **This computer only**, connect the host to the same network
as the guests. The lobby checks for an address every five seconds. If it
changes, give guests joining directly the new address.

Teammates share orders, supplies and personnel. Each player has a separate
camera, selection and panels. When a teammate orders a squad you share, their
name stands on it for a few seconds. To show your side a place, press **Quote**
with the pointer on the field or the small map, or choose **Point at a place**
beside the clock and click. It stands there for a few seconds with your name.
The battle keeps running when anyone opens a
menu, switches apps or minimizes the game, including the host. Guests can
leave or reconnect without stopping play. An agreed pause stays in effect.
When you leave a local menu, field sounds resume at the current point
in the battle. LAN battles start running even if you use **Start paused** in solo play.

When all players are on one side, **Space** or **Pause** stops the battle for
everyone at once, and the others read who paused. Where players fight each other it
proposes a pause. Guests can also propose
resuming with **Space** or changing speed with the clock controls, **[**,
**]** or the **period key**. The host can resume or set the speed immediately.
Changing speed while paused sets the speed for when play resumes.

Choose **Yes** or **No** on the field within 20 seconds. The player who
called the vote counts as **Yes**. Both players must agree in a two-player
game. With three players, two must agree. With four, three must agree.
All connected players vote together. If someone leaves or finishes reconnecting during
a vote, start a fresh vote with the new group.

If the last player on an army disconnects, AI takes command until a player returns.
A disconnected guest can choose **Reconnect** to try the same host again or **Find games** to return to the list. If the host
leaves, the battle ends.

### Network details

Allow Holdfast to use the local network. If a Mac finds no games, turn Holdfast on in
**System Settings → Privacy & Security → Local Network**. Connections use TCP port 47621.
Discovery uses UDP on the same port. Browser play is solo only.

## Controls

Left-click, right-click, drag, the wheel and **Space** are enough for a whole
battle. Every order has a button, and its key stands on it. Point at the
button to see what it does. The keys are for players who like them.

These are the defaults on a US keyboard. The buttons show your own layout, or the US key where its letter cannot be drawn.
To change a key, open **Settings → Controls → Change keys**, select a row and
press the new one. The number pad, **Insert**, **End**, **Page Up** and
**Page Down** work too. If another order uses it, choose **Swap keys** or press
**Esc** to cancel. **Reset keys** restores every default. Rows marked **None**
have a button and no key until you give them one. On a Mac, Cmd means Command.
**Num** means the numeric keypad.

| Input | Where | Action |
|---|---|---|
| Click | Unit, its sign or its tile | Select it. Click it again to go there. |
| Double-click | Field | Select the visible units of the same kind. |
| Drag | Field | Select everybody inside the box. |
| Right-click | Field or map | Give the order the pointer shows: go there, go inside, get in, dig, repair or attack. A small sign beside the pointer names it; a red one means it would do no good. |
| Right-drag | Field | Choose which way they face when they arrive. With passengers aboard, drag from where they get out to where they walk. |
| Hold right-click | Field | See what the selected units would see and reach from there. Let go to send them. |
| Right-click | Unfinished choice | Take it back. |
| Wheel | Camera | Zoom. |
| Pointer at the edge of the screen | Camera | Move the view. Turn it off with **Settings → Controls → Move at the edge**. In full screen on Windows the pointer stays on that screen during a battle; open the menu to reach another. |
| Middle-drag | Camera | Drag the ground. |
| Click / Drag | Small map | Look there, or move the view across the map. |
| Drag the arrow on the small map | Camera | Turn the view. Click the arrow for north. |
| Click / Right-click | Flag by the score | Look there or send squads to separate blocks. |
| Click | Time on a recruit card | Choose where the unit goes when it arrives. The **×** beside it cancels. |
| Right-click | Recruit card | Cancel the last matching order. |
| Click | House or construction site | See its state, repair, change or cancel it. |
| Drag | Placing a building | Turn it. |
| Drag / Click | Trench, wire or wall | Draw it, or click both ends. |
| Space | Field | Pause or go on. In LAN, players on one side pause at once; otherwise it calls a vote. The host can resume directly. |
| Esc | Field | Take back the last step: the choice, the open panel, the selection. Then it opens the menu. |
| WASD / Arrows | Camera | Move the view. While following infantry, the arrows switch soldiers. |
| Shift | Camera | Hold to move the view faster with the keys. |
| Q / E | Camera | Turn the view, or the building you are placing. |
| = / - / Num+ / Num- | Camera | Zoom in or out. |
| H or Home / O | Camera | Go to your headquarters or to the next enemy base. |
| J | Camera | Go to the selection. With nothing selected, show the way to the first objective. |
| Backtick | Camera | Show the whole district, north up. |
| ; | Camera | Go back to the view you left before jumping to your HQ, a waiting unit, a report or the map. **Back** beside the clock does the same. |
| Quote | Field | In LAN, show your friends the place under the pointer. |
| I | Selection | Follow it. Scroll in again after the stop to see through a soldier’s eyes. |
| N | Field | Go to the last urgent report. **Return** brings you back. |
| Comma | Field | Go to the next waiting unit, like the last tile in the army strip: one without orders, one that is stuck, or one that stands with something to do right here. |
| Tab | Field | Select mobile units without posted or reserved duties. |
| 1-9 | Field | Select a group, or the unit with that number. Tap twice to go there. An open page’s cards take the numbers first. |
| Ctrl+1-9 / Cmd+1-9 | Field | Save the selection as a group, like the **+** at the end of the army strip. An empty selection clears it. |
| Shift+Click / Shift+Drag | Field | Add to the selection, or take out. |
| Shift+Ctrl+1-9 / Shift+Cmd+1-9 | Field | Add the selection to a group. |
| X / F / R / C / G / K | Selection | Hold, Attack, Retreat, Hold fire, Smoke, More. |
| X / F / R / C / G | Helicopter | Hold, Attack, Return, Hold fire, Stay low. |
| X / F / G | Drone | Hover, Dive, Patrol. |
| P | Squad | Fast on or off. |
| V | Selection | Change stance, unload the passengers or switch the floor of a house. |
| U | One armed vehicle | Drive it yourself, or give it back. |
| Double Right-click | Field or map | Infantry runs this one move. |
| Shift+Right-click | Field | Infantry runs this one move. Vehicles reverse. A helicopter does it after the last flight, like **Next**. |
| Ctrl | Field | Hold to see what could be seen from the pointer. |
| Ctrl+Click / Cmd+Click | Field | Give a right-click order if enabled in Controls. |
| Z / B / Y | Field | Open Build, Recruit or air support. Press again for the next page. |
| 1-9, 0 | Build, Recruit or Support | Choose a card by its number. |
| T | Field | Draw a trench. |
| R | Placing a building | Turn it by 90 degrees. |
| Shift+Wheel | Placing a building | Turn it in smaller steps. |
| C / V | Placement preview | Hold **C** for the suggested place, or **V** to place it anywhere. While drawing, **C** pins a corner of a wall or a bend in a trench. |
| Shift | Placing work | Place the next one after this. |
| Backspace / Right-click | Drawing a line | Take back the last point. |
| Delete / Backspace | Outside placement | Cancel unfinished work under the pointer. |
| Tab / F / I | Air view | Next contact, follow it, infrared. |
| Click / Right-click | Air view | Mark a contact, ground or roof, or clear the mark. |
| Enter / Num Enter | Air view | Confirm a strike on the mark. |
| Esc / Y | Air view | Return to the field without recalling the drone. |
| M / L | Field | Open or close Map or Log. |
| [ / ] / . | Field | Slower, faster, or your saved fast speed on and off. LAN guests propose a vote. |
| Slash or F1 / F2 | Field | Open the field guide or hide and restore the interface. |
| Arrows / Tab | Field guide and settings | Turn the page or move to the next item. |
| Arrows / Tab / Enter / Num Enter | Menus | Move between the items and open one. |
| Esc / Right-click | Menus | Go back. |
| 0-9 / . / Num 0-9 / Num . | LAN address | Type the host's IPv4 address. |
| Ctrl+V / Cmd+V | LAN address | Paste an IPv4 address. On Mac, use the left Command key. |
| Backspace / Delete | LAN address | Remove the last character or clear the whole address. |
| F5 | Multiplayer | Scan again for nearby games. |
| N | Updates | Open What's new. |
| F8 | Diagnostics | Mark a problem in the local log when logging is on. |

## Troubleshooting

- **The field is still.** Close the guide or menu. Check the pause indicator and press **Space** to resume. Changing speed alone keeps the game paused.
- **A number picks the wrong thing.** Close the order tabs with **Esc**. Saved groups come before roster units. To clear a group, press **Ctrl** or **Cmd** and its number with nothing selected.
- **R turns a building.** Press **Esc** to leave placement, then **B** to recruit.
- **I can't add a supply truck.** Check the supplying FOB’s queue, supplies and people. [See truck orders](#supply).
- **A squad won't arrive.** Check free people, supplies and the order queue. Let the clock run and keep the base exit clear.
- **The interface disappeared.** Move the mouse and click the eye at the top left, or press **F2**. **Hide interface** in the pause menu does the same as F2. If only **Units** is missing, turn on **Settings → Interface → Unit roster**.
- **The host is missing.** Check the version and local network access on every computer. Enter the address shown on the host's screen and choose **Join**.
