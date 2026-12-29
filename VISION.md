# Holdfast

[Player manual](MANUAL.md) · [Development](docs/DEVELOPMENT.md)

## Command on Red Salt

In Town Control you start with a forward operating base, two six-person
infantry squads, a loaded supply truck and an excavator. The first delivery can staff
a third squad. Spend two people on a bunkhouse and that squad must wait.
The nearest idle excavator digs while the infantry keep moving. A radio
order can call soldiers back to help at the trench.

The player chooses what the company should do. Each person chooses how
to get there, what they can see and when a teammate needs help. The
interface must show the difference between an order leaving headquarters,
a squad carrying it out and a report arriving back. Players should be
able to explain a lost street even when the last report was wrong.

## The experience

- **Command intent.** Select a named detachment, give a destination or job, see it
  enter the dispatch queue, and wait for acknowledgement. Local initiative continues
  while a message is in transit. A thoughtful order can stay useful for minutes.
- **People persist.** A group is a relationship between individuals, not an object
  with six cosmetic followers. Each person has a place, attention, a memory, physical
  condition and a current task. Two members of the same group can know different things.
  Someone who stops to help a colleague has a reason to be missing from the formation.
- **Information has provenance.** A report has a source, an observation time and a
  receipt time. A stale report is still useful history. It is never a live tracking
  device. A newer sighting cannot be overwritten by an old message arriving late.
- **Each army has its own account.** A commander can know the landscape, its own operation
  brief and reports delivered to its staff. An opponent changing position out of
  contact must not change the commander's decision. Both sides live with mistakes.
- **Consequence over spectacle.** The ground remembers excavation and construction.
  The company remembers absences, fatigue and unfinished work. Success is measured in
  completed assignments and people returned, not accumulated kills or coloured circles.

## One district, four objectives

[Red Salt](MANUAL.md#finding-your-way-across-red-salt) puts competing demands
on the same roads, buildings and people. In Town Control, a third squad
can break a street tie. In Conquest that squad could defend headquarters
while a forward base keeps recruitment going. In Holdout the player must
decide when a supply truck can leave its route to evacuate people from
West Wells. In Breakthrough a squad holding a route open may be the only
one available to reinforce the crossing.

A player may inspect any known destination without changing a unit’s orders.
Keep urgent reports and their ages visible. Show what each action will cost,
why a command is blocked and what would make it available. Keep the action
on the object it affects. The camera, minimap and reports must use the
same names for the same places.

## The field should explain the game

Watch a section with the interface hidden. It should still be possible to tell when
somebody is struggling, why the others have slowed, what is being built, and whether
the yard has received a delivery. Check each new feature against these decisions.

- **A person can interrupt the plan.** Someone who falls behind is a person another
  member can go back for. Assistance takes the helper out of formation. A medic is
  quicker, but the rest of the team has a reason to care too.
- **Movement has a history.** Turning takes time. People choose their own pace,
  separate in crowds, negotiate obstacles and rejoin their group. Tracks and disturbed
  ground make recent movement legible at the isometric scale.
- **Geometry matters.** A fence or excavated bank changes a person's choices.
  A person and a truck do not share the same route. A changed work site must also
  change the available shelter and access.
- **The economy is something you can follow.** Start at the people unloading a truck
  and trace the delivery back to the yard. If the vehicle never arrives, the post
  should not receive a free shipment. Construction costs and time should be visible at the site.
- **Make delays legible.** Known friendly bodies move smoothly.
  Headquarters records, opposing sightings and acknowledgements can fall behind.
  A slow radio must never look like a low frame rate.

The broader district simulation should eventually connect damaged infrastructure,
rebuilding, evacuation, civilian displacement, personnel rotations and the condition
of each road between operations. A damaged bridge or an experienced person who
doesn't return should change what the next morning feels like.

## The simulation contract

1. **World.** Physical positions, persistent terrain, injuries and jobs change on
   simulation time. This is the only authoritative record of what occurred.
2. **People.** Each person acts on personal experience and news actually shared
   with them. Anxiety, exhaustion, separation and injury change their priorities.
   The player can inspect the difference between an order and what someone is doing.
3. **Group.** A local report, a team briefing and a headquarters report are separate
   events. Sharing a uniform does not imply sharing a mind. A group can continue a
   job, seek shelter, tend a casualty or regroup while waiting for the next order.
4. **Communications.** Orders, acknowledgements and observations are timestamped.
   Equipment, staff condition, separation, service availability and competing messages
   affect delivery. Upgrades can speed delivery of existing reports.
5. **Command.** Human and computer commanders work from their own records. The
   computer commander has priorities, a working plan and reasons for revising it.
   Its interface must not take a world object, list of opposing units or live enemy
   objective state. The map, tooltips, particles and audio obey the same boundary.
6. **Future debrief.** After a battle, a synchronized replay should compare the world, the
   separate command pictures and a selected person's account. It should explain a defeat
   better than a scoreboard could.

## Roles and progression

Infantry, marksmen, mortar crews, medics and machine gunners share the same human model.
Their differences come from training, responsibilities, equipment and team composition.
Add leaders, radio operators, drivers, crews, mechanics, supply personnel and relief
specialists as the underlying responsibilities become playable. A vehicle should
eventually be a place people occupy rather than a separate kind of person.

Armoured transports, ambulances and supply trucks should change what the company
can accomplish, what it costs and what gets reported. Vehicles need available
crews, work sites need labour. No free stream of replacement
troops. Progression should provide better organization, communications, transport,
recovery and construction options, with limited capacity to take all of them.

## Art, sound and interface

- Work at human scale. Use believable proportions, weighted poses, fabric folds,
  irregular silhouettes, dust and material wear. Tell armies apart by the real
  equipment each country fields, never by team markings. Remove oversized logos,
  turquoise paint, exaggerated helmets and toy-like faction colours.
- Ground every scene in a lived-in place. Follow the drainage of the land, vehicle
  tracks, market awnings, courtyards, salt flats, changing soil and scattered
  possessions. Use restrained daylight and atmospheric depth.
- Let the player read the scene on the command map, at group scale and up close. At distance each group must have an
  identifiable symbol, unique name, activity and destination. The map should
  help a player answer "who is going where?" in one glance.
  Avoid permanent health bars, score ribbons and floating icons over every person.
- Radio traffic should be sparse, intelligible and captioned. Silence is meaningful.
  Give interrupted work, injuries, help and acknowledgement distinct cues. Provide
  reduced motion, UI scaling, remappable controls and redundant shape/text cues.

## What to preserve as the game grows

- **Current battles.** Keep all four armies playable in solo and LAN.
  Two to four players can share an army or compete. Every commander must
  work from public objectives and reports available to that army.
- **Future work.** Explore named leaders, group-local conversations,
  contradictory reports, an after-action timeline and saved games. Check
  whether each addition helps a player understand a choice or a consequence.
- **Campaign direction.** Persistent personnel histories, changing weather
  and damaged roads could link future operations. The loss of a truck or
  the return of a veteran should change the next day’s decisions.
