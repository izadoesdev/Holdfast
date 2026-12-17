# Infantry state, position and threat matrix

[InfantryReplay.cs](../Assets/Scripts/InfantryReplay.cs) stages 70 scenes each for Union and Frontier and 68 for Free Towns at both close and overview zoom. Free Towns has no sniper or mortar crew. The combined player still needs visual review.

## Reading the evidence

Each scene starts with a named subject. Read down each sheet for time and across for factions. Each faction has its own seeded battle, so injuries and reaction times can differ. The two zooms replay the same setup independently. The overview crop enlarges the pixels actually drawn. Ordinary friendlies use the instanced model, visible enemies keep rigs, and a carry or transfer can retain both detailed bodies at distance.

Scene labels name the stimulus or observation point. Captions report the selected clip, window rise, equipment or overview submission and the current simulation state. A hidden figure stays labelled hidden. The TSV includes elapsed ticks at 20 Hz, member role, duty, position, height above the room floor, active post, ammunition, remaining shot delay and sheet name. A reserved window has no active post in transit. The log records the largest change in head position between successive visible rig samples. Watch those frames for jumps before attributing a large change to a pose defect.

## Ground, cover and works

| Chapter and position | State and threat | Close inspection | Overview inspection |
|---|---|---|---|
| open · clear ground | Stand, walk, run, sprint, brake and stop | Boot plant, weight transfer, rifle settling | Heading and stride cease together |
| open · stationary and moving | Crouch, lower, lie prone, crawl, rise, exhaust and rest | Hands clear soil, knees fold, head does not snap | Silhouette, ground contact and return upright |
| open · standing | Grenade from front, rear or unseen thrower | Compare the actual landing, first flinch, turn, dive, blast and recovery | Check for a reaction before a visible threat |
| open · crouched, prone and marching | Incoming grenade during each posture or route | Shoulder clears ground, movement resumes or injury takes over | Track displacement, posture and final heading |
| open · range and obstruction | Aim 15 cm inside and outside the grenade fragment radius, with separate cases for a second squad and knockdown | Compare the actual three-dimensional distance to the body, obstacles, overlap and recovery | Distinguish a dodge from an impulse by timing |
| cover · bags, rail and brush | Burst either side of sandbags, rail behind, leave cover and cross brush under pressure | Look for clipped arms, backtracking, feet sliding and repeated flinch | Check exposed side against screened side. Brush is visual vegetation |
| cover · hull and wreck | Shell beyond a live hull and the same destroyed model | Check blast direction, spacing, compression and recovery against the hull | Compare the screened subject with the exposed guard |
| cover · trench | Grenade in cut, beyond parapet, toward closed end and shell in cut | Follow shoulders, head and hands against the revetment during dive or blocked flinch | Track floor versus bank, cut ends and final position |
| cover · parapet | Crouched watch, aim, fire, pinned, prone and traverse | Sight and muzzle clear lip, duck returns to floor, stride stays in cut | Compare raised figure with sheltered and moving figures |
| works · bunker | Three firing slits and two reserves, shots at +23 and +69 ticks, downed gunner, vacancy, relief, grenade in recess | A downed gunner retains the post. Only one reserve should walk forward after release. Check muzzle height | Count seats, follow the replacement and watch for a crouched firing silhouette |
| works · MG nest and outpost | Fire at +23 ticks, take incoming fire, duck and fire again at +69 | Compare hands and muzzle flash with the opening or ring | Check the shot origin against the rendered body |
| works · all three hub connections | Approach, enter and exit via the adjoining cut and sill | Inspect sole contact and elevation change at the join | Check the route through the same landing in both directions |

## Rooms and roofs

| Chapter and position | State and threat | Close inspection | Overview inspection |
|---|---|---|---|
| rooms · ground floor and barn | Bare, sandbagged, boarded and high windows under fire | Check aim, grip, arm lift, muzzle, duck and return against the sill | Verify orientation and window exposure at each fortification level |
| rooms · wall exterior | Grenade pushes a standing soldier toward a wall | Watch the attempted landing and any alternate escape | Check the soldier stays on the accessible side |
| rooms · threshold, hall, upstairs | Enter, climb, reach upper window, fire and duck | Inspect footfalls, hands, stair landing and rise at post | Follow height, roof cut and visibility through the climb |
| rooms · occupied upper window | Fatal head hit and ejection | Compare first falling hips with the new exterior position and final ground contact | Check for an indoor duplicate or a disappearing body |
| rooms · accessible terrace | Stand watch, fire, duck, shell at roof post | Check parapet, roof height and reaction on the correct level | Check roof remains visible and figure stays on its deck |
| rooms · contested doorway | Occupant walks out to meet challenger, grenade at threshold | Follow the inside path and jamb clearance. Watch both sides at contact | Check arrival, bearing and separation across the door |
| rooms · occupied window with vacancies | Fire, flank report, retrace hall and change window | Look for a direct slide through partitions or an aim held in transit | Compare original post, junction and new angle |
| rooms · incoming window grenade | Low and high trajectories toward the opening | Locate the actual burst relative to the wall. Compare pressure with direct impact | Watch the difference between indoor shelter and exposure |
| rooms · weakened house | Shell, roof damage, collapse and evacuation | Compare body and rubble immediately before and after collapse | Check evacuation or ejection leaves no occupied ruin |

## Casualties, roles and withdrawal

| Chapter and position | State and threat | Close inspection | Overview inspection |
|---|---|---|---|
| care · open ground | Fatal head hit, severe non-head blast, prone hit, incapacitation and bleed-out | Check fall from current posture, injury location, limb loss, breathing and cessation without restarting the fall | Compare downed versus dead silhouette and location |
| care · walking wounded | Injured, automatic crouch, ordered stand, crawl and treatment | Compare crouched movement with upright limp and recovery | Check stance changes without sideways jumps |
| care · patient and helper | Buddy treats injured soldier, medic treats unable soldier | Check approach, working hands, return through Injured to Fit, and release | Distinguish the pair at rest and after treatment |
| care · field and trench | Shoulder pickup, carry, bank handoff, interruption and set-down | Check pack and knee contact, no dropped or duplicated body | Both participants can retain rigs through transfer |
| care · stair landing | Incapacitated inside, attempted rescue, forced ejection and outside approach | Pickup is blocked inside. Check where the helper and patient reconnect outside | Verify no passenger appears through the wall |
| roles · line, Guard and sniper | Ready, aim, burst, suppression, shot delay, hold fire, flinch and pin. Sniper is available to Union and Frontier only | Compare rifle, gunner and marksman cadence, recoil and return | Check bearing, muzzle cue and change to pinned posture |
| roles · anti-armor | Kneel, brace on vehicle, launch and recover | Check stock, knee, launcher direction and recoil | Check the bearing and crouched profile against the shot |
| roles · grenade thrower | Throw at a clustered pair using normal throw selection | Compare launch tick, windup, hand release and follow-through | Check facing and airborne round |
| roles · engineer and patrol | An Engineer builds for every faction. A Scout patrols for Free Towns and a Line soldier patrols for Union and Frontier | Compare digging, sandbag placement, tool grip and stopping | Check orientation and spacing while working |
| roles · mortar baseplate | Union and Frontier only. Lay, launch at +37 ticks, recoil at +38, settle at +44 and pack | Compare gunner, tube, carried equipment and personal weapon on launch | Check crew positions relative to emplacement |
| roles · drone operator | Aircraft starts lifting, assistant moves, recall and rifle defence | Follow controller, switch, grip and return under pressure | Verify firing cue and heading even if the prop is fixed |
| roles · leader | Order pending, signal, acknowledgment and return | Check arm, shoulder and rifle blend. Signal is a gesture across roles | Check whether the gesture survives the mesh change |
| surrender · witnessed field position | Hesitation, retirement, radio delay, white flag and expiry | Watch the last enemy pose and the later flag. No raised-hands state exists | Verify the same sequence and flag removal. Columns name the witnessing army |

## What to check in the player

- [Combat](../Assets/Scripts/Simulation/Combat.cs) checks who can see the landing before anyone ducks. A witness who missed the throw should see a stationary grenade with the original fuse and no indication of its source. Compare the release with the hand motion. At landing, `Scatter` uses the fragment radius and current cover. Check indoor ducking through the explosion and outdoor dives against nearby squads on either side. [Mortars](../Assets/Scripts/Simulation/Mortars.cs) gives eligible outdoor soldiers a separate chance to react 12 ticks before impact.
- [People](../Assets/Scripts/Simulation/People.cs), [Movement](../Assets/Scripts/Simulation/Movement.cs) and [TrenchLinks](../Assets/Scripts/Simulation/TrenchLinks.cs) provide posture, travel, rescue reach and floor continuity. [Structures](../Assets/Scripts/Simulation/Structures.cs) owns post reservations, meetings, relief and ejection. A moving casualty cannot be carried through a building. The stair scene stages the subsequent release outside explicitly.
- [FieldView](../Assets/Scripts/View/FieldView.cs) raises guards at firing posts in buildings, bunkers and gun nests. Check the grip at the side seats and the launcher's clearance beside the mounted gun. Compare the upright limp with crouched travel. Treatment should begin on contact with the patient. [InfantryMotion](../Assets/Scripts/View/InfantryMotion.cs) gates the controller swap on aim or reach. Check that a mortar launch moves the tube without a rifle gesture and that a rifle shot leaves the tube still. Infantry burst delay has no separate reload clip.
- [InfantryAnatomy](../Assets/Scripts/View/InfantryAnatomy.cs), [InfantryManner](../Assets/Scripts/View/InfantryManner.cs) and [StepContact](../Assets/Scripts/View/StepContact.cs) constrain joint travel, gestures, flinch and footing. Inspect the first outdoor frame after ejection for a pose left over from upstairs. [CasualtyMotion](../Assets/Scripts/View/CasualtyMotion.cs) uses the building’s doorway width for clearance. [FieldInjuries](../Assets/Scripts/View/FieldInjuries.cs) and [RescuePose](../Assets/Scripts/View/RescuePose.cs) own injury cues and visible helper pairing.
- [MatchRules](../Assets/Scripts/Simulation/MatchRules.cs) and [Skirmish](../Assets/Scripts/Simulation/Skirmish.cs) restrict surrender to the AI opponent. Union witnesses Frontier. Frontier and Free Towns witness Union. Free Towns cannot be the surrendering side in this setup.

## Combined verification

Only the verification team runs the combined Mac check player. Replace `all` in both commands with a single chapter to repeat an affected group. The existing `poses` check without the watch flag remains independent.

```sh
python3 Tools/siltline.py scenario --app "$APP" --timeout 3600 poses -- -capture-detail -infantry-watch all
python3 Tools/reel.py "$(dirname "$APP")" --watch all
```

The replay queues selected frames after pose fitting and writes the raw streams and indices under `Footage` beside the app. [reel.py](reel.py) checks frame boundaries, completion and matching scene sequences before publishing the sheets and `Watch-all.tsv` beside the app. A complete set has 140 sheets. Compare the original flag still if the HUD is unclear.

The [company roster](../Assets/Scripts/Simulation/Logistics.cs) determines availability before staging. The Free Towns column and TSV mark all nine sniper moments and seven mortar moments per view as `Unavailable`. These cells have no tick, pose data or image. A missing frame for an available role still fails the sheet check.

These are controlled observations. Incoming trajectories are placed deliberately, then normal combat ticks resolve them. The outgoing throw, weapon engagements, mortar and surrender use simulation ticks. Post, gait, work, injury, aid and gesture scenes isolate inputs or advance selected people. Some timers are shortened. A labelled keyframe does not establish a hit, an autonomous decision, successful pathfinding or a visually correct pose.
