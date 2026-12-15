# SILTLINE / 2027

**Build a company from one field base. Give orders to groups; let people handle the details.**

You begin at FOB Alder with one engineering crew and one excavator.
Town Control also gives you an infantry squad. The field
belongs to you before any story objective starts. The scheduled delivery truck
is the only thing with a standing travel assignment. Nobody recruits, builds,
or decides to cross the district on the player's behalf.

The first meaningful choice is whether to spend the arrivals on a squad,
specialists, a vehicle or another base. Every new base gives the whole company
more capacity. Better communications reach everyone automatically as the
network grows. No individual upgrade shopping and no compulsory countdown.

Once you opt into Low Water, you ask a squad to bring two stranded crews
home. A voice reports that one person has fallen behind. The last report
from the mill is already old. You can wait, send help, or change the assignment. What
you cannot do is pause, zoom in and discover everything the opposing commander knows.
After the operation you should be able to reconstruct what *actually* happened, what
each commander thought had happened, and why those accounts diverged.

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
- **One world, two accounts.** A commander can know the landscape, its own operation
  brief and reports delivered to its staff. An opponent changing position out of
  contact must not change the commander's decision. Both sides live with mistakes.
- **Consequence over spectacle.** The ground remembers excavation and construction.
  The company remembers absences, fatigue and unfinished work. Success is measured in
  completed assignments and people returned, not accumulated kills or coloured circles.

## Optional operation: Low Water

Alder Reach, a fictional farming district, late summer 2027. Two work parties have missed
their return window. The relief company must reach them and bring them back before
the road closes. The resident force has orders to keep the district under its control.
The two locations are part of the initial brief, not a live feed of anyone's location.

The mission clock begins only after an explicit launch from the briefing.
Keep pause with planning and time acceleration: the player
is responsible for the quality of decisions, not how quickly they can click.

| | Relief company | Resident command |
|---|---|---|
| Priority | Find both parties and return them to camp | Maintain presence until the window closes |
| Character | Mobile, specialist-heavy, limited materiel | Local, patient, reluctant to abandon responsibilities |
| Initiative | A group can finish a rescue without constant input | Groups continue assigned duties when reports go quiet |
| Friction | Balancing welfare, engineering work and communications | Committing scarce staff to uncertain reports |
| Difficulty lever | Starting condition, time, equipment and staff experience | Quality of judgment and organization, never access to hidden state |

An example of the intended tension: a party has started home, but its escort is
still regrouping. An engineer has nearly finished a shelter. Do you interrupt the
work? An order revoking an assignment also has to travel. A good interface makes
this uncertainty intelligible without giving away the answer.

## The field should explain the game

Watch a section with the interface hidden. It should still be possible to tell when
somebody is struggling, why the others have slowed, what is being built, and whether
the yard has received a delivery. Use the following tests for new features:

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
  should not receive a free shipment. Construction advances through real labour.
- **Delay belongs in information, not animation.** Known friendly bodies move smoothly.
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
   affect delivery. Upgrades improve service; they cannot create information.
5. **Command.** Human and computer commanders work from their own records. The
   computer commander has priorities, a working plan and reasons for revising it.
   Its interface must not take a world object, list of opposing units or live enemy
   objective state. The map, tooltips, particles and audio obey the same boundary.
6. **Debrief.** On completion only, allow a synchronized replay of the world, the
   two command pictures and a selected person's account. It should explain a defeat
   better than a scoreboard could.

## Roles and progression

Line personnel, scouts, engineers, medics and machine gunners share the same human model.
Their differences come from training, responsibilities, equipment and team composition.
Add leaders, radio operators, drivers, crews, mechanics, supply personnel and relief
specialists as the underlying responsibilities become playable. A vehicle should
eventually be a place people occupy rather than a separate kind of person.

Armoured transport, excavators and supply trucks should change what the company
can accomplish, what it costs and what gets reported. Vehicles need available
crews, work sites need labour. No free stream of replacement
troops. Progression should provide better organization, communications, transport,
recovery and construction options, with limited capacity to take all of them.

## Art, sound and interface

- Work at human scale. Use believable proportions, weighted poses, fabric folds,
  irregular silhouettes, quiet identifying patches, dust and material wear. Remove
  oversized logos, turquoise paint, exaggerated helmets and toy-like faction colours.
- Ground every scene in a lived-in place. Follow the drainage of the land, vehicle
  tracks, orchard rows, utility buildings, weathered timber, changing soil and scattered
  possessions. Use restrained daylight and atmospheric depth, not a board-game palette.
- Let the player read the scene at three scales: a command map, the group in its
  surroundings, and a close human view. At distance each group must have an
  identifiable symbol, unique name, activity and destination. The map should
  help a player answer "who is going where?" in one glance.
  Avoid permanent health bars, score ribbons and floating icons over every person.
- Radio traffic should be sparse, intelligible and captioned. Silence is meaningful.
  Give interrupted work, injuries, help and acknowledgement distinct cues. Provide
  reduced motion, UI scaling, remappable controls and redundant shape/text cues.

## Scope gates

**First playable:** one relief mission, two private command pictures, one opposing
general, individual movement and condition, delayed dispatches, a communications
choice, persistent excavation, support sites and a legible end state. Prove that an
unseen change cannot affect the opposing plan and that a delayed report can mislead
both sides. No claim of simulating real-world equipment.

**Next playable:** named leaders and succession, crew seats, actual boarding and
transport, group-local conversations, disconnected groups with standing orders,
partial and contradictory reports, an after-action timeline and saves. Make the
resident side independently playable with its own brief, tools and outcomes.

**Campaign:** persistent personnel histories, replacements, changing weather and
ground conditions, a linked set of original districts and consequences that carry
between days. Add scenarios about evacuation, restoring access, resupply and withdrawal.

**Only after the single-player loop works:** profile larger companies, separate
high-frequency simulation work from presentation, and consider cooperative command
and multiplayer. Each participant must receive only their own authorized picture.
No network work, giant tech tree or thousand-person performance promise is a
prerequisite for making one difficult decision feel real.
