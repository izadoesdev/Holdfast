# Holdfast infantry and commander review

**Gemini 4 Neon reviewed 147 situations in the game code.** We compared 200 target choices before and after the change and reversed the approaches in another 120 trials. The report also covers 168 five-second contacts, 240 thirty-second engagements, 16 defences of Alder and four defences with tanks. The cases overlap. A short firefight can exercise several rules at once.

## What matters in a match

1. **Squads react very quickly up close.** All 36 riflemen in six close encounters began firing within 0.2 seconds of a silent enemy appearing. At 5 m even a squad facing away opened fire. At 30 m six of the seven team types facing away never fired in five seconds. The earlier [test of retaliation](#does-a-rifleman-switch-to-the-shooter) found that a single incoming shot made no difference to the rifleman's next target in either setup before the changes below.
2. **Taking time to aim matters.** At 30 m the controlled rifle test recorded 301 hits in 1,024 settled shots and 76 in 1,024 immediate shots. A soldier's focus value is one input to the shot. It is never the displayed probability of a hit.
3. **The AI can restart an attack and still fail to get through.** After an interruption the lead squad reached 45.5 m from an undefended objective. Against live defenders the original long trial got no closer than 86.1 m. A shorter exchange test confirms they open fire and leaves the outcome unresolved.
4. **The commander now checks what can cover a base.** An incomplete survey could briefly point squads into reported danger. Some decisions also ignored guns more than 110 or 150 m from the objective. Both changed during this review. Against two parked tanks, the revised commander still took ten infantry losses across four games and did less damage to the tanks. That result warrants further work.
5. **Specialists do different jobs within the same squad.** At 145 m the AT team's gunner engaged infantry, while its launcher and rifleman stayed silent. At 185 m only the marksman opened fire. At 42 m the pair lost 19 of 20 trials against a five-person gun section. Both sides had survivors in the last case.

**How to read this report.** Gemini's original 147 judgments concern local revision `231065c6`. They are design opinions and source-based predictions. I checked the priority findings against the implementation, corrected overstatements and added the measured results separately. The simulation and test revisions are identified with each set of results. Each case distinguishes a rule inferred from source from an assertion found in a test. An assertion can cover only part of a case. A proposed change is a recommendation. No playthrough covers every combination of casualties, terrain, orders and timing.

## Do the squads work as an army?

Gemini 4 Neon reviewed the army systems in `10db2d5e` by reading the source. Its strongest example of teamwork was a street fight where one group covers a move, a medic drags a casualty away and a supply truck keeps the position going. The weak point was what happened between squads. Two adjacent sections could duplicate the same watch, a trench could turn its sandbags back toward HQ beyond midfield, and the map could tell a commander exactly which street to attack through fog.

The follow-up changes affect four situations a player can see.

| Situation | What happens now | How to check it |
|---|---|---|
| Two squads stop together | The leaders divide visible approaches. The wings fill gaps. A rear guard can look back after a march. Dragging a facing order takes precedence. | [FieldWatch and NearbyWarning](../Assets/Editor/BehaviorChecks.cs) put two sections 16 m apart, obstruct a lane, dig separate trenches and introduce a rear threat. [Approach](../Assets/Editor/CohesionChecks.cs) compares the visible turn with the soldier's actual facing. |
| A nearby soldier calls a contact | A free leader or trench sentry within earshot can check the bearing. The original timestamp travels with it. A second squad cannot turn that warning into a third squad's sighting. | The warning drill places listeners 14 m and 28 m away. The nearer leader turns without acquiring a target, stays on Hold Fire and resumes watching their lane. The distant leader and the nearer wing stay on watch. |
| A patrol connects with HQ | A larger headquarters footprint and overlapping patrols close gaps along roads. A rival incursion still contests the ground. An isolated team keeps ordinary reach. | [HomeTerritory](../Assets/Editor/TownChecks.cs) measured 2,083 then 5,183 controlled cells on its test terrain. The strip 40 m off the road went from 32 gaps to zero. It also checks loss of the HQ link and recovery. |
| The last observer leaves a street | The flag and score remain public. Street colors, timers, capture progress and order priorities lose the unavailable information. The rival planner uses recent roll calls to choose blocks. | [StreetReports](../Assets/Editor/TownChecks.cs) checks an unseen takeover and an expired report. [The player scenario](../Assets/Scripts/FlowScenario.cs) reveals a rival block and restores fog at the same paused instant. |

### How much ground does HQ cover?

[HomeGround](../Assets/Editor/TownChecks.cs) ran both headquarters through the same terrain survey in `e12360a2`. It counts 4 m × 4 m cells reached by the base alone, with no units, old claims or enemy pressure. Repeating the survey left the boundary unchanged. Restoring the old reach reproduced each starting count.

| Map and starting side | Previous cells | Current cells | Area multiple |
|---|---:|---:|---:|
| Red Salt, southwest | 1,825 | 3,981 | 2.18× |
| Red Salt, northeast | 1,903 | 3,944 | 2.07× |
| Foundry, southwest | 2,109 | 5,639 | 2.67× |
| Foundry, northeast | 2,169 | 5,426 | 2.50× |

Roads and slopes explain why the same change covers different areas. Earlier claims stay on the map when a patrol moves on. Only overlap with an active HQ extends another patrol's reach. Light haze remains outside live sight. Construction range and spotting distance stay the same.

In the native Red Salt scenario, the camera stayed paused at 07:02. East Gate showed four unseen blocks, then one enemy block with fog off, then four unseen blocks when fog returned. The public flag stayed visible throughout.

The review also identified weaker links between aerial reconnaissance and artillery, and between automated transport and infantry movement. Those remain separate issues. These checks measure specific decisions. They do not measure how engaging a full match feels.

## What changed since the review

The numbered cases preserve Gemini's original review. The [marching drills](#c-04--stopping-to-aim) compare `2eaeb4fa` with `1abec6aa`. The table below describes the earlier local build `a41be50b`. Its simulation matches `fe44414e`, where the commander and service checks ran.

| Situation | What the player can expect | What we checked |
|---|---|---|
| A squad moves to get a better angle (XST-007) | Move, Stop and Garrison keep its priority target. **Shift+P** returns it to Fire at Will. | In the Mac player, Stop kept the priority order and Fire at Will restored the launcher's own reported target. |
| A force retries a failed assault (XST-010) | The commander can bring reserves without losing a planned flank or feint. | [RetryWithReserves](../Assets/Editor/DecisionChecks.cs#L3206) checked the plan against the orders. One retry sent four squads on a feint and left two guards at home. |
| A squad or vehicle needs help (XST-011) | The commander uses nearby reported services before calling the unit back. A confirmed loss can be replaced even when nobody can retrieve the body. | [LocalRecovery](../Assets/Editor/DecisionChecks.cs#L2857) removed each of three providers and checked the return order. An IFV beside a loaded truck stayed through its final repair and resumed support on the next healthy report. |
| Friendly mortar fire crosses a march (XST-012) | A correction can bring a previously safe route under fire. The commander stops the advance until the ceasefire reaches the command post. | [ConquestSupport](../Assets/Editor/DecisionChecks.cs#L598) moved the reported aim onto the route, then withheld and delivered the ceasefire. Shells already in flight can still land. |
| Two squads defend Salt Market | A squad standing at the Grand Bazaar post can now count toward its own block. | Before the street boundary moved, four of six members counted toward Merchants' Row alongside the other squad. After the boundary change, the AI held and staffed every town within the original 900 seconds. |

**What stayed consistent.** In the `01d80fda` contact drill, all 16 target-choice results matched `f45f0603`. At 50 m, a visible attacker drew the next shot in 20 of 20 trials. A silent newcomer drew none. All 42 Hold Fire trials stayed silent. Six of 168 contacts changed, all at 5 m and only in rounds fired. The largest change was the marksman pair, from 22 to 34 rounds in five seconds in both facing directions. These drills measure decisions and ammunition use. On `1abec6aa`, all 168 contact rows and all 16 target-choice rows matched `01d80fda` exactly.

## Find a situation

- [Range, retaliation and counters](#does-a-rifleman-switch-to-the-shooter) · [Who actually fires at each distance](#who-actually-fires) · [Rifle accuracy, surprise, cover and the interrupted assault](#what-actually-happened-in-the-tests) · [Survival across 240 engagements](#which-teams-survive-contact)
- [Difficulty and warning time](#how-much-warning-does-a-player-get) · [Armour and route choice](#what-changed-after-the-commander-began-using-reported-range) · [Spotting, smoke and mortar accuracy](#visibility-target-switching-and-indirect-fire)
- [All 168 first contacts](#all-168-infantry-contact-cases) · [Rifles](#rifle-section-at-first-contact) · [Gunners](#gunners-at-first-contact) · [Anti-armour](#anti-armour-team-at-first-contact) · [Marksmen](#marksman-pair-at-first-contact) · [Medics](#medics-at-first-contact) · [Drones](#drone-crew-at-first-contact) · [Mortars](#mortar-crew-at-first-contact)
- [Gemini's judgments](#design-judgments) · [Commander decisions](#commander-decisions) · [Squad orders](#squad-orders) · [Individual soldiers](#individual-soldiers) · [Interacting rules](#interacting-rules)
- [What to watch in play](#what-to-watch-in-play) · [Existing and proposed checks](#existing-and-proposed-checks) · [Sources for weapon ranges](DEVELOPMENT.md#range-and-accuracy-calibration)

**Commander decisions**
[Faction and mode choices](#faction-and-mode-choices) · [Radio reports and threat memory](#radio-reports-and-threat-memory) · [Objectives and checkpoints](#objectives-and-checkpoints) · [Rallies, probes, flanks and recalls](#rallies-probes-flanks-and-recalls) · [Town blocks and doorways](#town-blocks-and-doorways) · [Economy, services and escorts](#economy-services-and-escorts)

**Squad orders**
[Orders and radio delays](#orders-and-radio-delays) · [Marching, formations and overwatch](#marching-formations-and-overwatch) · [Suppression and priority targets](#suppression-and-priority-targets) · [Specialist teams](#specialist-teams) · [Garrisons, gun crews and transport](#garrisons-gun-crews-and-transport) · [Morale, resupply and replacements](#morale-resupply-and-replacements)

**Individual soldiers**
[Sight and smoke](#sight-and-smoke) · [Target selection](#target-selection) · [Accuracy and fire modes](#accuracy-and-fire-modes) · [Interruptions and shelter](#interruptions-and-shelter) · [Stance, pressure and fatigue](#stance-pressure-and-fatigue) · [Grenades and blast effects](#grenades-and-blast-effects) · [Buildings, windows and collapse](#buildings-windows-and-collapse) · [Trenches, traffic and casualty care](#trenches-traffic-and-casualty-care)

## Who actually fires

Each entry counts the soldiers who fired at least once in the opening five seconds, divided by the number in the team. This is the front-facing test against six riflemen under Hold Fire. Everyone on the tested team remained mobile. Each row links to the time of the first shot, the members who fired or were pinned and the results when both sides could fire.

| Team | 5 m | 30 m | 65 m | 120 m | 145 m | 185 m |
|---|---:|---:|---:|---:|---:|---:|
| [Rifle section](#rifle-section-at-first-contact) | 6/6 | 6/6 | 6/6 | 6/6 | 0/6 | 0/6 |
| [Gunners](#gunners-at-first-contact) | 5/5 | 5/5 | 5/5 | 5/5 | 2/5 | 0/5 |
| [Anti-armour team](#anti-armour-team-at-first-contact) | 2/3 | 2/3 | 2/3 | 2/3 | 1/3 | 0/3 |
| [Marksman pair](#marksman-pair-at-first-contact) | 2/2 | 2/2 | 2/2 | 2/2 | 1/2 | 1/2 |
| [Medics](#medics-at-first-contact) | 3/3 | 3/3 | 0/3 | 0/3 | 0/3 | 0/3 |
| [Drone crew](#drone-crew-at-first-contact) | 1/2 | 1/2 | 0/2 | 0/2 | 0/2 | 0/2 |
| [Mortar crew](#mortar-crew-at-first-contact) | 3/3 | 3/3 | 0/3 | 0/3 | 0/3 | 0/3 |

**One example follows the anti-armour team.** At 120 m its gunner and rifleman fired four rounds between them. At 145 m only the gunner fired, three times. At 185 m the team fired nothing. The launcher operator was silent even at 5 m because the opponents were people. A team can be inside the range shown on its card and still have only some members able to engage a particular target.

**What the player sees.** In the signed Mac build at `7306acc2`, the crew card, field ring and minimap agreed on a 125 m maximum for the launcher and 200 m for the marksman. The launcher’s effective distance in the simulation is 75 m. Distance, target type, line of sight and a soldier’s current duty all matter. On a radio report, also check its age.

**The 5 m exchange is a separate test.** When both sides could fire, five of the six tested riflemen could still move after five seconds. Every other team finished its own 5 m exchange with no mobile members. The mortar crew never got a shot off in that exchange. Under Hold Fire, all seven teams obeyed even at 5 m, and none of their members remained mobile. These are single examples, with the same side and initial sequence. They raise a question about how much time a player has to react. They cannot predict the odds of winning a close encounter.

## Does a rifleman switch to the shooter?

**A visible shot breaks a tie.** A rifleman was already watching a silent squad at 50 m when a second squad appeared just as far away. Previously the rifleman kept his original target whether the newcomer shot at him or stayed silent. Now he answers the firing squad but keeps his aim if both are quiet. When the second squad is much closer, he switches even without a shot. When it is much farther away, he stays with the nearer squad.

Each cell counts how often the next shot landed near the new squad. The comparison uses ten starts per side, with the same opening positions and starting sequences. Every observer fired and remained mobile through the decision. The middle column shows the first implementation, before removing the squad’s fire distribution penalty from personal responses.

| Second squad | Fire from second squad | Original | First revision | Current |
|---|---|---:|---:|---:|
| 30 m | Silent | 20/20 | 20/20 | 20/20 |
| 30 m | One shot | 20/20 | 20/20 | 20/20 |
| 50 m | Silent | 0/20 | 0/20 | 0/20 |
| 50 m | One shot | 0/20 | 10/20 | 20/20 |
| 50 m | Continuing fire | 0/20 | 10/20 | 20/20 |
| 60 m | Silent | 0/20 | 0/20 | 0/20 |
| 60 m | One shot | 0/20 | 0/20 | 10/20 |
| 60 m | Continuing fire | 0/20 | 0/20 | 10/20 |
| 90 m | Silent | 0/20 | 0/20 | 0/20 |
| 90 m | One shot | 0/20 | 0/20 | 0/20 |

**Why the first revision split at 50 m.** Holdfast normally spreads a squad’s fire by giving each soldier a different preference among otherwise similar targets. That multiplier depended on roster position and could raise a candidate’s cost by up to 36%. Only the person the enemy shot at can receive the personal preference. There is no need to distribute that response across the squad. On the original approach the first revision gave 0/10 switches on one side and 10/10 on the other. Swapping the bearings gave 10/10 on each side. With the penalty removed for a witnessed attacker, both sides gave 10/10 in both layouts. Silence gave zero switches in both layouts.

**Why 60 m split by starting position.** Turning both approaches around reversed which side switched. A squad’s centre is not the person under observation. The rifleman who stayed on target was already aiming at someone closer than 48.8 m. The one who switched was aiming at someone farther away. This boundary comes from this particular 60 m shot and these two ordinary riflemen. It is not a range cutoff in the code.

| Approach | Side | Held target | Shooter | Held cost | Shooter cost | Switched |
|---|---|---:|---:|---:|---:|---:|
| Original | A | 47.15 m | 59.97 m | 1512 | 1618 | 0/10 |
| Original | B | 49.03 m | 59.93 m | 1635 | 1616 | 10/10 |
| Reversed | A | 49.45 m | 60.00 m | 1663 | 1620 | 10/10 |
| Reversed | B | 48.24 m | 59.95 m | 1582 | 1617 | 0/10 |

The distances in each row come from the first trial of the [instrumented drill](../Assets/Editor/BalanceChecks.cs#L222-L321) on `f45f0603`, which changed only the measurement. The illustrative costs use the displayed distances, rounded to whole points. Lower wins. Take 0.68 times the squared distance to the original target and 0.45 times the squared distance to the visible attacker. A and B refer to the two starting sides. The counts cover all ten trials per side, with identical outcomes for a single shot and continuing fire. Keeping both squads quiet produced zero switches. Across the 16 conditions and 320 trials, the number of opening scores favouring a switch matched the number of shots at the new squad in each row. The log counts outcomes by group. It does not prove every opening prediction individually.

**How the drill works.** On flat ground, the observer acquires a target before another squad appears on a different bearing. Only one member on each side is allowed to fire. In the silent and single-shot cases, the observer can shoot after one second. For continuing fire the opposing leader fires an opening shot and then follows the game's own aim and firing cycle. We release the observer one second after the first actual follow-up. Starting the clock at the opener had allowed a response before the next round. We discarded that earlier attempt. Each condition allows two more seconds for the response.

**What continuing fire changed.** At 50 m the opposing leader fired 24 follow-up rounds across the 20 trials in each version. The revised riflemen changed target squads 20 times in total and answered the second squad 20 times. At 60 m there were 20 follow-up rounds and ten switches, all from the same side in the original setup. The test found no repeated swapping between squads before the response. It does not measure later decisions during a prolonged fight.

The [paired drill](../Assets/Editor/BalanceChecks.cs#L222-L321) ran on `00761924` (original), `abddd8be` (first revision) and `94ce59d5` (current). It classifies each reply by which squad the shot landed near. Ranges are between squad origins. The individual soldiers stand at different distances. Changing their formation or their view can change the result.

### What changes the decision

- **Distance and attention.** [TargetScore](../Assets/Scripts/Simulation/Combat.cs#L1034-L1086) checks if the weapon can engage, then favours closer targets and the current contact. For an ordinary rifleman the current target gets a 32% discount on squared distance. A small difference in range may leave him watching the same person. That discount changes target choice, never the chance of a hit.
- **Incoming fire.** [Pressure](../Assets/Scripts/Simulation/Combat.cs#L1179-L1215) can turn a soldier toward danger, bring a cover check forward, or prompt a fresh scan. Previously a rifleman who already had a target gave no extra weight to the attacker. [Armoured vehicles](../Assets/Scripts/Simulation/Combat.cs#L1021-L1039) already gave a visible, eligible heavy-weapon or launcher attacker top priority for nine seconds. Their rule stays in place.
- **Countering.** A gunner favours exposed runners. A marksman favours specialists. A launcher operator prefers armour over a truck and leaves infantry to the rest of the team. These rules help a soldier choose among visible targets. They do not get the right squad into position. In the [four tank defences](#what-changed-after-the-commander-began-using-reported-range), ten infantry went down and the observer counted no supporting anti-armour or armoured group within 110 m. That observer could miss a longer-range response.

### How the new response works

When one infantryman sees another shooting directly at them, the attacker gets a temporary preference on ordinary scans. The memory lasts 24 ticks, or 1.2 seconds. Only the person under fire gets it. Everyone still needs a valid target and a clear shot. A sound, shared report or unseen hit cannot identify an attacker for this purpose.

This preference competes with distance, the current target and specialist priorities. A gunner gets no double bonus when an exposed runner fires. A new threat gets no special priority during a burst. A marked target and Hold Fire still take precedence. A ducked window occupant can remain the last contact if there is nobody else to engage. On a full scan an available shot now takes precedence over watching the empty window.

### Why the response is limited

- David Graham describes how a preference for the current choice prevents oscillation in [An Introduction to Utility Theory, section 9.7](https://www.gameaipro.com/GameAIPro/GameAIPro_Chapter09_An_Introduction_to_Utility_Theory.pdf#page=10). Holdfast keeps its existing aim preference. An unconditional switch after every shot would make a marksman easy to distract.
- [Epic’s AI perception guide](https://dev.epicgames.com/documentation/en-us/unreal-engine/ai-perception-in-unreal-engine) distinguishes sight from damage and gives observations a limited lifetime. Holdfast uses its own sight checks both when the shot is witnessed and when the soldier chooses whom to engage.
- The [visual attention study](https://pubmed.ncbi.nlm.nih.gov/21861683/) found that task demands affected how distracting a salient stimulus was. It used a visual search task. It supplies no combat time or range constants. The 1.2-second memory and relative weights are game design choices.
- Jeff Orkin describes squad members choosing viable nearby cover while others provide support in [Three States and a Plan, pages 13–14](https://pages.cs.wisc.edu/~dyer/cs540/handouts/gdc2006_orkin_jeff_fear.pdf#page=13). Here the relevant constraint is whether another refuge is available while the soldier keeps the destination the player ordered.

### What changed after the review

The revised infantry logic in `94ce59d5` passed all 15 editor checks. The replay matched all 96 samples. The 28 armoured targeting cases were identical to the first revision. The [window case](../Assets/Editor/BuildingChecks.cs#L947-L982) verified that a rifleman kept a lone contact while the occupant ducked, chose someone else in the street when a shot was available, and accepted a fresh order to watch the window when the occupant rose. The march and resupply checks are described in XST-004 and XST-005.

The signed Mac build passed Drone, Contacts, Houses, Towns and LAN. All 7,790 cached observations matched fresh sight checks. Every test process muted playback. The launcher checks distinguished an escort’s personal sighting from a shared report and dropped the old tracking indication when the target changed. The HUD uses [reported information](../Assets/Scripts/View/FieldSupport.cs#L323-L357). A missing report cannot tell the player whether a wall blocked the shot. The automated checks covered these text transitions. The stills show range and report, with a thin range line behind the field label.

All four players on the same Mac agreed on recovery at tick 276. A guest rejoined at tick 5628 and the AI took over at tick 5632. LAN peers need matching versions.

**Performance on the local Mac.** The first run failed the 4 ms view budget. A repeat passed on the identical signed app. Both used the same settings, played 244 simulated seconds with 187 people and measured 3,600 frames. The original failure stays in the results.

| Measurement | First run | Repeat |
|---|---:|---:|
| Median frame, elapsed | 1.48 ms | 1.43 ms |
| 99th percentile frame, elapsed | 12.40 ms | 3.42 ms |
| Longest frame, elapsed | 271.9 ms | 17.6 ms |
| 99th percentile simulation tick | 0.92 ms | 0.78 ms |
| Longest simulation tick | 1.51 ms | 1.11 ms |
| Longest view update | 4.07 ms | 2.75 ms |
| View updates over 4 ms | 2 | 0 |
| Frames over 150 ms | 1 | 0 |

At tick 985 in the first run, the simulation spent 1.37 ms on the CPU in a 125.1 ms interval. The peak view update happened later, at tick 1144. Only the second run included a host activity trace. Its longest frame included 14.54 ms for a screenshot. The original stall remains unexplained. These runs cannot establish a speedup or attribute a slowdown to target selection.

**Earlier work.** The local build at `5728a5b7` keeps an idle launcher operator in cover after firing, counts support across a town square when the gun can actually cover the window, and releases manual posture and suppression orders when AI takes over a disconnected army. Everyone in a LAN match needs the same build. That earlier build still used the original rifle target scores.

The earlier checks verified town play, visibility and multiplayer recovery. They did not estimate win rates for the town decisions.

## What actually happened in the tests

These are the integration team's measurements alongside Gemini 4 Neon's review. The sections without a later revision use the original measurements. The simulation code is the same in `231065c6` and `5796ca20`. The latter splits one commander test into armed and hold-fire cases. The four interrupted marches produced the same results at `d9f44745` and again after the routing changes at `7306acc2`. Movement, Traffic, MixedTraffic, Construction, Decisions and Determinism passed on the latter revision. The replay matched all 96 samples with 68 people. Distances here are district metres. One simulation tick lasts 50 ms. See [the calibration notes](DEVELOPMENT.md#range-and-accuracy-calibration) for the public source figures and the two game scales.

### When the order is interrupted

[InterruptedExpansion](../Assets/Editor/DecisionChecks.cs) inserts an opposing medic near the AI's home at 270 seconds, varying the insertion time by a few ticks. The commander must respond, regroup, complete three stops and launch the attack. With armed defenders, the AI reached firing range in both runs. The defenders launched many more shots than the number of incoming impacts measured in the yard.

| Offset | Home defenders | Time at sample | Nearest attacking Line so far | Rifle impacts in yard | Rifle shots from yard |
|---|---|---:|---:|---:|---:|
| 3 ticks | Hold fire | 925 s | 45.5 m | — | — |
| 8 ticks | Hold fire | 921 s | 47.4 m | — | — |
| 3 ticks | Armed | 877 s | 123.4 m | 5 | 44 |
| 8 ticks | Armed | 873 s | 122.5 m | 7 | 57 |

The quiet drill stops on passing 48 m. The armed drill stops when a Line section reaches rifle range and both sides have exchanged fire at the yard. The last two columns count opposing rifle impacts within the base radius and friendly rifle launches there. They do not count casualties or measure accuracy. The quiet drill does not collect these counters.

**What the shorter test misses.** With armed defenders, the original offset 3 drill ran to 1,121 s. The nearest section got to 86.1 m. The probe became an advance at 851 s, that advance failed at 914 s, and a second advance started at 1,004 s. The old requirement to reach 48 m against that defence failed. The new test separates the ability to complete the march from the ability to start a firefight. Neither establishes that the AI can break through. Keep the failure visible when judging assault quality. A better follow-up would follow each surviving section through its next order and measure whether it changed approach, withdrew or repeated the same exposure.

### What one rifleman can hit

[PoseDraws](../Assets/Editor/BehaviorChecks.cs) stages a fresh rifleman with zero experience against a single target on clear level ground. Each row uses 1,024 shots. A settled shooter gets 40 stationary ticks on the same target. The moving-target rows assign a velocity of 4 m/s. The moving-pair row uses the unit's movement speed. These are individual shot draws in a controlled setup, not sustained fire or a model of an entire battle.

| State | Hits | Share |
|---|---:|---:|
| 0.5 m, settled | 811 | 79.2% |
| 5 m, settled | 800 | 78.1% |
| 5 m, both moving | 374 | 36.5% |
| 30 m, settled | 301 | 29.4% |
| 30 m, target closing | 259 | 25.3% |
| 30 m, target crossing | 192 | 18.8% |
| 30 m, immediate shot | 76 | 7.4% |
| 50 m, settled | 152 | 14.8% |
| 65 m, settled | 113 | 11.0% |
| 75 m, settled | 96 | 9.4% |
| 125 m, settled | 50 | 4.9% |

The old clear-ground drill at `ee2247c7` gave 73 hits at 30 m and 20 at 65 m. It did not model the new settling interval. The most useful comparison is within the new version. At 30 m, waiting for a stationary target produced almost four times as many hits as the immediate shot. Crossing movement reduced the settled result by about a third. The 11-hit difference between adjacent and five-metre targets is too small to draw a firm conclusion from this sample.

### What a squad does under pressure

| Drill | Observation | Limit on the conclusion |
|---|---|---|
| Surprise at 5 m | Across six contact timings, all 36 riflemen entered the firing state by tick 4. Leaders averaged 2.5 ticks, or 125 ms. | The opposing squad was prevented from firing or throwing. This is the first firing event after spawning a close, exposed contact. It includes no surprise from casualties. |
| Pressure while moving | All 12 leaders started seeking cover within 10 ticks. All 12 were on the trench floor by tick 80. | One usable trench lay 6 m away. This does not test a crowded entrance, a blocked trench or a competing order. |
| Dug-in against exposed at 30 m | After 40 s, the exposed side recorded 12 injuries and the entrenched side zero. | A soldier can suffer more than one injury. The result is one specific encounter. |
| Two exposed sections at 30 m | Four injuries across both sides by 5 s, 13 by 40 s. | A single replay cannot establish faction balance. |

The 200 ms result measures the start of a firing action against a silent opponent. The check observes each soldier’s `FireUntil` flag. It allows five ticks and the last observed response was at tick four. It cannot establish retaliation or show whether the muzzle finished turning before the flash. See [CloseResponses](../Assets/Editor/BehaviorChecks.cs#L151-L188).

### Which teams survive contact

[Counter tests](../Assets/Editor/BalanceChecks.cs) run 10 draws from each side of a flat battlefield. At 30 seconds, a win means only the first force has mobile members left. A trade means neither side does. A loss means only the second force does. Unresolved means both still have someone mobile. Each hull counts as one actor, even when it represents several crew. All 240 trials registered fire on `94ce59d5` and `1abec6aa`. The win, trade, loss and unresolved counts matched for all 12 pairings. At 70 m, marksmen put eight gunners out of action in the later run, down from nine. The other casualty totals matched. These are short, open-ground matchups with unequal forces.

| First force | Opponent | Gap | Setup | Win | Trade | Loss | Unresolved |
|---|---|---:|---|---:|---:|---:|---:|
| AT team | Tank | 42 m | front | 0 | 0 | 20 | 0 |
| Two AT teams | Tank | 42 m | crossfire | 12 | 0 | 5 | 3 |
| Two AT teams | Tank | 70 m | crossfire | 8 | 0 | 6 | 6 |
| AT team | IFV | 42 m | front | 0 | 0 | 18 | 2 |
| AT team | IFV | 42 m | side | 11 | 0 | 9 | 0 |
| AT team | IFV | 70 m | side | 10 | 0 | 9 | 1 |
| Tank | IFV | 42 m | front | 20 | 0 | 0 | 0 |
| Gunners | Rifles | 42 m | front | 3 | 0 | 3 | 14 |
| Marksmen | Gunners | 42 m | front | 0 | 0 | 19 | 1 |
| Marksmen | Gunners | 70 m | front | 0 | 0 | 2 | 18 |
| Marksmen | Gunners | 120 m | front | 0 | 0 | 0 | 20 |
| Rifles | Marksmen | 20 m | front | 20 | 0 | 0 | 0 |

**Rifles and gunners.** At 42 m, each team won three trials outright. Fourteen fights still had mobile soldiers on both sides when the clock stopped. Across all 20 fights the five-person gun sections lost 37 soldiers to incapacitation or death and the six-person rifle sections lost 38. Those are different shares of the starting forces.

**Balance concern.** At 42 m a five-person gun section faced a marksman and a rifleman. Across 20 trials, 39 of 40 members of the marksman teams lost mobility while no member of the opposing teams did. Before the change all 40 lost mobility. One extra survivor in 20 trials is weak evidence of a balance change. The same matchup at 120 m ended with four members of the gunners' teams immobile and no marksmen immobile, yet no team was wiped. Treating all those unresolved runs as draws would hide the change. A fair value test would also score spotting, time spent pinned and objective time. This test measures none of the three.

**What the launcher matchup means.** Adding the second team changes the number of soldiers, the number of launchers and the directions at once. The results cannot isolate which change mattered. A fixed-cost control is needed before pricing a counter from this table.

### How much warning does a player get?

[The rival trial](../Assets/Scripts/RivalWatch.cs) gave the player one gun section and two rifle sections at Alder. The outpost condition added another rifle section 65 m forward. Each row combines four seeds (17, 43, 89 and 137), up to 20 simulated minutes per seed. Group arrivals are counted on qualifying shots after more than a minute of quiet, so a group can arrive more than once. A main-position attack targets someone within 45 m of the home site. The warning column uses the game's middle observation, specifically the upper middle value when there are an even number of arrivals. The wave column gives the most distinct attacking sections arriving within a ten-second window.

| Defence | All arrivals | Median warning | At home | Median at home | No prior warning | Under 15 s | Largest wave | Changed plan after failure |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Easy, home only | 28 | 46 s | 28 | 46 s | 8 | 10 | 2 | 5/5 |
| Regular, home only | 27 | 6 s | 27 | 6 s | 7 | 14 | 3 | 4/4 |
| Veteran, home only | 27 | 6 s | 27 | 6 s | 8 | 15 | 2 | 4/4 |
| Veteran, forward squad | 28 | 0 s rounded | 10 | 43 s | 14 | 20 | 4 | 4/4 |

**A forward squad changes who is surprised.** The 43-second median is for just ten attacks near home. The forward position bore much of the fighting and half of all arrivals in this condition had no prior warning. This setup also adds six soldiers. It cannot separate the effect of placement from the effect of one extra section.

**Changing plans is different from winning.** Regular and Veteran without the extra squad produced the same mix of twelve checkpoint stops, four advances, four flanks and two probes. Easy had one more advance. A change of force, approach or route can count as adaptation. This tally does not establish that the new plan succeeded. These four small samples do not show a consistent ranking of difficulty by wave size.

**The clock in Holdout is predictable.** In [Pacing](../Assets/Editor/BalanceChecks.cs), the first attackers from Union, Frontier and Free Towns reached West Wells at 30.2 s each, with seed 17 and idle defenders. More seeds are needed before calling every opening identical.

### What changed after the commander began using reported range

An objective's exposure now comes from [the same survey](../Assets/Scripts/Simulation/Staff.cs) used for routing. An unfinished bearing is dangerous to the full reported range until its survey finishes. Choosing a target, assembling an anti-armour team and checking for a stationary defender now use this result. A moving report at a town entrance remains a separate short-term concern.

[ArmourSurvey and MixedRoster](../Assets/Editor/DecisionChecks.cs) checked both the boundary and how it affects orders. A flat, partly surveyed tank bearing stayed covered, a point at 300 m was covered and a point at 301 m was outside. In the objective-choice drill, the tank covered one base from 150 m and was about 314 m from the other. With a cannon escort the commander preferred the closer base. With only machine guns it chose the clear one. Adding a fresh launcher restored the closer choice. The earlier test put the second base only 215 m from the tank, so it could no longer stand in for a clear objective.

**The parked-tank test still raises a concern.** Four Veteran matches used two player tanks and a rifle section. Each ran up to 25 minutes, stopping at most ten minutes after the watched approach began. These are results before and after the commander change, on the same four seeds.

| Measure | Before, `5796ca20` | After, `56cbed82` |
|---|---:|---:|
| Infantry incapacitated or killed after being recorded as tank targets on hits | 9 | 10 |
| Entries into the observer's danger zone | 3 | 3 |
| Section-seconds there | 52 | 56 |
| Section-seconds within 70 m in that zone | 0 | 0 |
| AT or armoured groups counted within 110 m | 1 | 0 |
| Recorded injuries on the two tank actors, summed across matches | 21 | 3 |
| Attacks outside the tanks' axis | 2/4 | 2/4 |

Both runs passed the existing limit of 24 infantry losses. The drop in damage to the tanks deserves attention. The test counts an answer only inside 110 m, counts armoured units even if they carry only a machine gun, and checks exposure only within 100 m with a clear sight line. It excludes AT teams from the exposure count. None of those distances is the current tank range. Zero close entries cannot tell us how safe the approach was at 100–300 m. The next useful measurement would record group identity, reported threat, firing opportunities and actual damage over the whole approach.

### Visibility, target switching and indirect fire

- **IFV attention.** In [Targeting](../Assets/Editor/BalanceChecks.cs) on `5796ca20`, an IFV started engaged with infantry. At 60 m it answered the AT contact in all ten trials per side. At 205 m it saw each of the tank, IFV and MRAP in ten trials per vehicle per side, but never switched or fired at them. Its gun reaches 200 m. The out-of-range IFV and MRAP opening shots were scripted to test the response.
- **Smoke.** A scripted hit from behind smoke did not let the observer select the hidden vehicle. After the smoke cleared, median reacquisition was four ticks and the 90th percentile was five ticks on both sides. That is 0.20 and 0.25 seconds, measured in this setup.
- **Foot mortars.** The [mortar drill](../Assets/Editor/FieldChecks.cs) measured follow-up rounds inside 12 m of the mark. Frontier put five of six there at 374 m, Union six at 433 m and Free Towns five at 630 m. The worst misses were 12.5, 11.1 and 13.2 m respectively. Different locations and distances prevent ranking the factions from those three missions.
- **Street defence.** In the earlier `eff2da41` [battery pressure trial](../Assets/Editor/BalanceChecks.cs), an outer squad still held in all 160 single-salvo cases at 320 m. After three staggered salvos, Badger and Sokol each denied scoring in three of eight clustered defences. Neither did so in eight spread defences. Branik and Katyusha denied scoring in zero of eight for either formation. This measures one town under those conditions. It does not test continuous resupply or coordinated players.

## All 168 infantry contact cases

[InfantryContact](../Assets/Editor/BalanceChecks.cs) on `94ce59d5` put each recruitable foot team opposite six riflemen for 100 ticks, or five seconds. Each row starts afresh on flat, clear ground. This gives one reproducible example per combination, with the same random starting sequence, the tested team on the same side and the strategic commanders disabled. Individual soldiers still act. The gap is between team origins. Soldiers can move, go down or take cover. No cover or buildings were added to the lane.

- **Front** and **Back** start the tested team facing toward or away from an opposing squad under Hold Fire. The initial direction can change during the five seconds.
- **Exchange** lets both sides fire. **Hold** places the tested team under Hold Fire while the other side may shoot.
- **First** is time to the team's first direct shot, in milliseconds. **Fired** lists its members who fired at least once. **Pinned** lists anyone pinned at any time. Both use one-based roster slots. A dash means nobody or no shot. **Out** and **In** count direct shots launched by the two sides, including misses. **Mobile** counts tested soldiers who could still move at the end. An immobile soldier may be incapacitated or dead.

All 42 Hold cases recorded zero outgoing shots. All 84 trials with the opponent on Hold Fire recorded zero incoming shots. At 5 m, every team fired when facing away from a silent opponent. At 30 m, only the mortar crew did. At 145 m, the gunners, the gunner attached to the anti-armour team and the marksman fired at a silent opponent ahead. At 185 m only the marksman did.

The [view check](../Assets/Scripts/Simulation/Combat.cs) allows close perception from behind. The especially fast response at 5 m and long silence with a rear contact at 30 m deserve a test with noise, shared sightings and a moving opponent. The gap between those conditions is much more informative than averaging their reaction times.

**Compared with the earlier logic.** Four of 168 cases changed, all with both sides firing. The rifle section at 30 m and gunners at 5, 30 and 65 m saw different round counts or pinning. Every first-shot time, list of members who fired and final mobile count matched across versions. There is one engagement per row, so survival across repeated battles remains a separate question.

### Rifle section at first contact

All six held personal rifles. From 30 to 120 m every soldier fired when facing a silent opponent, and none did after starting with their backs to it. At 5 m all six fired from either starting orientation. The close view check ignores facing within 12 m.

| Gap | Order | First (ms) | Fired | Out | In | Pinned | Mobile |
|---:|---|---:|---|---:|---:|---|---:|
| 5 m | Front | 100 | 1, 2, 3, 4, 5, 6 | 32 | 0 | — | 6/6 |
| 5 m | Back | 100 | 1, 2, 3, 4, 5, 6 | 23 | 0 | — | 6/6 |
| 5 m | Exchange | 100 | 1, 2, 3, 4, 5, 6 | 48 | 11 | 1, 3, 6 | 5/6 |
| 5 m | Hold | — | — | 0 | 22 | 2, 4, 5 | 0/6 |
| 30 m | Front | 200 | 1, 2, 3, 4, 5, 6 | 21 | 0 | — | 6/6 |
| 30 m | Back | — | — | 0 | 0 | — | 6/6 |
| 30 m | Exchange | 200 | 1, 2, 3, 4, 5, 6 | 26 | 30 | 1, 2, 3, 5, 6 | 6/6 |
| 30 m | Hold | — | — | 0 | 24 | — | 4/6 |
| 65 m | Front | 350 | 1, 2, 3, 4, 5, 6 | 11 | 0 | — | 6/6 |
| 65 m | Back | — | — | 0 | 0 | — | 6/6 |
| 65 m | Exchange | 350 | 1, 2, 3, 4, 5, 6 | 9 | 10 | — | 6/6 |
| 65 m | Hold | — | — | 0 | 12 | — | 6/6 |
| 120 m | Front | 350 | 1, 2, 3, 4, 5, 6 | 6 | 0 | — | 6/6 |
| 120 m | Back | — | — | 0 | 0 | — | 6/6 |
| 120 m | Exchange | 350 | 1, 2, 3, 4, 5, 6 | 6 | 6 | — | 6/6 |
| 120 m | Hold | — | — | 0 | 6 | — | 6/6 |
| 145 m | Front | — | — | 0 | 0 | — | 6/6 |
| 145 m | Back | — | — | 0 | 0 | — | 6/6 |
| 145 m | Exchange | — | — | 0 | 0 | — | 6/6 |
| 145 m | Hold | — | — | 0 | 0 | — | 6/6 |
| 185 m | Front | — | — | 0 | 0 | — | 6/6 |
| 185 m | Back | — | — | 0 | 0 | — | 6/6 |
| 185 m | Exchange | — | — | 0 | 0 | — | 6/6 |
| 185 m | Hold | — | — | 0 | 0 | — | 6/6 |

### Gunners at first contact

Slots 1 and 4 carry the machine guns. At 145 m only those two fired. At 120 m all three riflemen joined in. At 5 m with incoming fire, only three soldiers got a shot off before the section lost mobility.

| Gap | Order | First (ms) | Fired | Out | In | Pinned | Mobile |
|---:|---|---:|---|---:|---:|---|---:|
| 5 m | Front | 100 | 1, 2, 3, 4, 5 | 33 | 0 | — | 5/5 |
| 5 m | Back | 150 | 1, 2, 3, 4, 5 | 39 | 0 | — | 5/5 |
| 5 m | Exchange | 100 | 1, 2, 5 | 7 | 49 | 1, 2, 4, 5 | 0/5 |
| 5 m | Hold | — | — | 0 | 24 | 2, 4 | 0/5 |
| 30 m | Front | 200 | 1, 2, 3, 4, 5 | 35 | 0 | — | 5/5 |
| 30 m | Back | — | — | 0 | 0 | — | 5/5 |
| 30 m | Exchange | 200 | 1, 2, 3, 4, 5 | 45 | 13 | 3 | 5/5 |
| 30 m | Hold | — | — | 0 | 23 | — | 3/5 |
| 65 m | Front | 350 | 1, 2, 3, 4, 5 | 12 | 0 | — | 5/5 |
| 65 m | Back | — | — | 0 | 0 | — | 5/5 |
| 65 m | Exchange | 350 | 1, 2, 3, 4, 5 | 14 | 23 | 1, 2, 3, 4, 5 | 5/5 |
| 65 m | Hold | — | — | 0 | 11 | — | 5/5 |
| 120 m | Front | 350 | 1, 2, 3, 4, 5 | 9 | 0 | — | 5/5 |
| 120 m | Back | — | — | 0 | 0 | — | 5/5 |
| 120 m | Exchange | 350 | 1, 2, 3, 4, 5 | 9 | 6 | — | 5/5 |
| 120 m | Hold | — | — | 0 | 6 | — | 5/5 |
| 145 m | Front | 350 | 1, 4 | 6 | 0 | — | 5/5 |
| 145 m | Back | — | — | 0 | 0 | — | 5/5 |
| 145 m | Exchange | 350 | 1, 4 | 6 | 0 | — | 5/5 |
| 145 m | Hold | — | — | 0 | 0 | — | 5/5 |
| 185 m | Front | — | — | 0 | 0 | — | 5/5 |
| 185 m | Back | — | — | 0 | 0 | — | 5/5 |
| 185 m | Exchange | — | — | 0 | 0 | — | 5/5 |
| 185 m | Hold | — | — | 0 | 0 | — | 5/5 |

### Anti-armour team at first contact

Slot 1 carried the launcher and never fired it at infantry. At 120 m both escorts shot. At 145 m only the gunner in slot 2 did. The team can still engage infantry after its launcher falls silent.

| Gap | Order | First (ms) | Fired | Out | In | Pinned | Mobile |
|---:|---|---:|---|---:|---:|---|---:|
| 5 m | Front | 100 | 2, 3 | 29 | 0 | — | 3/3 |
| 5 m | Back | 200 | 2, 3 | 37 | 0 | — | 3/3 |
| 5 m | Exchange | 100 | 2 | 2 | 19 | 2 | 0/3 |
| 5 m | Hold | — | — | 0 | 7 | — | 0/3 |
| 30 m | Front | 200 | 2, 3 | 11 | 0 | — | 3/3 |
| 30 m | Back | — | — | 0 | 0 | — | 3/3 |
| 30 m | Exchange | 200 | 2, 3 | 9 | 14 | 1 | 2/3 |
| 30 m | Hold | — | — | 0 | 14 | 1 | 2/3 |
| 65 m | Front | 850 | 2, 3 | 6 | 0 | — | 3/3 |
| 65 m | Back | — | — | 0 | 0 | — | 3/3 |
| 65 m | Exchange | 850 | 2, 3 | 5 | 11 | — | 3/3 |
| 65 m | Hold | — | — | 0 | 11 | — | 3/3 |
| 120 m | Front | 850 | 2, 3 | 4 | 0 | — | 3/3 |
| 120 m | Back | — | — | 0 | 0 | — | 3/3 |
| 120 m | Exchange | 850 | 2, 3 | 4 | 6 | — | 3/3 |
| 120 m | Hold | — | — | 0 | 6 | — | 3/3 |
| 145 m | Front | 850 | 2 | 3 | 0 | — | 3/3 |
| 145 m | Back | — | — | 0 | 0 | — | 3/3 |
| 145 m | Exchange | 850 | 2 | 3 | 0 | — | 3/3 |
| 145 m | Hold | — | — | 0 | 0 | — | 3/3 |
| 185 m | Front | — | — | 0 | 0 | — | 3/3 |
| 185 m | Back | — | — | 0 | 0 | — | 3/3 |
| 185 m | Exchange | — | — | 0 | 0 | — | 3/3 |
| 185 m | Hold | — | — | 0 | 0 | — | 3/3 |

### Marksman pair at first contact

Both soldiers fired at 120 m. At 145 and 185 m only the marksman in slot 1 fired, once, after 1.35 s. At 5 m with both sides firing, only the companion fired before the pair lost mobility.

| Gap | Order | First (ms) | Fired | Out | In | Pinned | Mobile |
|---:|---|---:|---|---:|---:|---|---:|
| 5 m | Front | 100 | 1, 2 | 22 | 0 | — | 2/2 |
| 5 m | Back | 200 | 1, 2 | 22 | 0 | — | 2/2 |
| 5 m | Exchange | 100 | 2 | 2 | 4 | — | 0/2 |
| 5 m | Hold | — | — | 0 | 5 | — | 0/2 |
| 30 m | Front | 650 | 1, 2 | 8 | 0 | — | 2/2 |
| 30 m | Back | — | — | 0 | 0 | — | 2/2 |
| 30 m | Exchange | 600 | 1, 2 | 2 | 25 | 1, 2 | 0/2 |
| 30 m | Hold | — | — | 0 | 23 | — | 1/2 |
| 65 m | Front | 850 | 1, 2 | 3 | 0 | — | 2/2 |
| 65 m | Back | — | — | 0 | 0 | — | 2/2 |
| 65 m | Exchange | 850 | 1, 2 | 2 | 11 | — | 2/2 |
| 65 m | Hold | — | — | 0 | 12 | — | 2/2 |
| 120 m | Front | 850 | 1, 2 | 2 | 0 | — | 2/2 |
| 120 m | Back | — | — | 0 | 0 | — | 2/2 |
| 120 m | Exchange | 850 | 1, 2 | 2 | 6 | — | 2/2 |
| 120 m | Hold | — | — | 0 | 6 | — | 2/2 |
| 145 m | Front | 1350 | 1 | 1 | 0 | — | 2/2 |
| 145 m | Back | — | — | 0 | 0 | — | 2/2 |
| 145 m | Exchange | 1350 | 1 | 1 | 0 | — | 2/2 |
| 145 m | Hold | — | — | 0 | 0 | — | 2/2 |
| 185 m | Front | 1350 | 1 | 1 | 0 | — | 2/2 |
| 185 m | Back | — | — | 0 | 0 | — | 2/2 |
| 185 m | Exchange | 1350 | 1 | 1 | 0 | — | 2/2 |
| 185 m | Hold | — | — | 0 | 0 | — | 2/2 |

### Medics at first contact

The medics defended themselves at 30 m and stayed silent at 65 m. At 30 m two fired in the exchange and one person could still move at the end. No patient was staged for treatment.

| Gap | Order | First (ms) | Fired | Out | In | Pinned | Mobile |
|---:|---|---:|---|---:|---:|---|---:|
| 5 m | Front | 100 | 1, 2, 3 | 23 | 0 | — | 3/3 |
| 5 m | Back | 200 | 1, 2, 3 | 22 | 0 | — | 3/3 |
| 5 m | Exchange | 100 | 1, 2 | 4 | 14 | 2 | 0/3 |
| 5 m | Hold | — | — | 0 | 7 | — | 0/3 |
| 30 m | Front | 200 | 1, 2, 3 | 10 | 0 | — | 3/3 |
| 30 m | Back | — | — | 0 | 0 | — | 3/3 |
| 30 m | Exchange | 200 | 2, 3 | 3 | 21 | 1 | 1/3 |
| 30 m | Hold | — | — | 0 | 37 | 1 | 2/3 |
| 65 m | Front | — | — | 0 | 0 | — | 3/3 |
| 65 m | Back | — | — | 0 | 0 | — | 3/3 |
| 65 m | Exchange | — | — | 0 | 11 | — | 3/3 |
| 65 m | Hold | — | — | 0 | 11 | — | 3/3 |
| 120 m | Front | — | — | 0 | 0 | — | 3/3 |
| 120 m | Back | — | — | 0 | 0 | — | 3/3 |
| 120 m | Exchange | — | — | 0 | 6 | — | 3/3 |
| 120 m | Hold | — | — | 0 | 6 | — | 3/3 |
| 145 m | Front | — | — | 0 | 0 | — | 3/3 |
| 145 m | Back | — | — | 0 | 0 | — | 3/3 |
| 145 m | Exchange | — | — | 0 | 0 | — | 3/3 |
| 145 m | Hold | — | — | 0 | 0 | — | 3/3 |
| 185 m | Front | — | — | 0 | 0 | — | 3/3 |
| 185 m | Back | — | — | 0 | 0 | — | 3/3 |
| 185 m | Exchange | — | — | 0 | 0 | — | 3/3 |
| 185 m | Hold | — | — | 0 | 0 | — | 3/3 |

### Drone crew at first contact

Slot 2 alone fired five shots against a silent opponent at 30 m. In the exchange both crew members fired and neither could move by the end. This drill measures personal weapons. No flight order was issued.

| Gap | Order | First (ms) | Fired | Out | In | Pinned | Mobile |
|---:|---|---:|---|---:|---:|---|---:|
| 5 m | Front | 100 | 2 | 27 | 0 | — | 2/2 |
| 5 m | Back | 200 | 2 | 26 | 0 | — | 2/2 |
| 5 m | Exchange | 100 | 2 | 1 | 4 | — | 0/2 |
| 5 m | Hold | — | — | 0 | 5 | — | 0/2 |
| 30 m | Front | 700 | 2 | 5 | 0 | — | 2/2 |
| 30 m | Back | — | — | 0 | 0 | — | 2/2 |
| 30 m | Exchange | 600 | 1, 2 | 4 | 20 | — | 0/2 |
| 30 m | Hold | — | — | 0 | 23 | — | 1/2 |
| 65 m | Front | — | — | 0 | 0 | — | 2/2 |
| 65 m | Back | — | — | 0 | 0 | — | 2/2 |
| 65 m | Exchange | — | — | 0 | 12 | — | 2/2 |
| 65 m | Hold | — | — | 0 | 12 | — | 2/2 |
| 120 m | Front | — | — | 0 | 0 | — | 2/2 |
| 120 m | Back | — | — | 0 | 0 | — | 2/2 |
| 120 m | Exchange | — | — | 0 | 6 | — | 2/2 |
| 120 m | Hold | — | — | 0 | 6 | — | 2/2 |
| 145 m | Front | — | — | 0 | 0 | — | 2/2 |
| 145 m | Back | — | — | 0 | 0 | — | 2/2 |
| 145 m | Exchange | — | — | 0 | 0 | — | 2/2 |
| 145 m | Hold | — | — | 0 | 0 | — | 2/2 |
| 185 m | Front | — | — | 0 | 0 | — | 2/2 |
| 185 m | Back | — | — | 0 | 0 | — | 2/2 |
| 185 m | Exchange | — | — | 0 | 0 | — | 2/2 |
| 185 m | Hold | — | — | 0 | 0 | — | 2/2 |

### Mortar crew at first contact

The only crew to fire after starting with its back to a silent target at 30 m. A stationary crew automatically sets up and turns toward the opposing base on taking its stations. That can reverse the initial facing before contact. See [Mortar and Stations](../Assets/Scripts/Simulation/Mortars.cs). No indirect mission was ordered.

| Gap | Order | First (ms) | Fired | Out | In | Pinned | Mobile |
|---:|---|---:|---|---:|---:|---|---:|
| 5 m | Front | 250 | 1, 2, 3 | 32 | 0 | — | 3/3 |
| 5 m | Back | 550 | 1, 2 | 23 | 0 | — | 3/3 |
| 5 m | Exchange | — | — | 0 | 18 | 2 | 0/3 |
| 5 m | Hold | — | — | 0 | 7 | 2 | 0/3 |
| 30 m | Front | 600 | 1, 2, 3 | 12 | 0 | — | 3/3 |
| 30 m | Back | 700 | 1, 2, 3 | 10 | 0 | — | 3/3 |
| 30 m | Exchange | 600 | 1, 2 | 3 | 31 | 1, 2 | 1/3 |
| 30 m | Hold | — | — | 0 | 24 | 1, 2 | 2/3 |
| 65 m | Front | — | — | 0 | 0 | — | 3/3 |
| 65 m | Back | — | — | 0 | 0 | — | 3/3 |
| 65 m | Exchange | — | — | 0 | 12 | — | 3/3 |
| 65 m | Hold | — | — | 0 | 12 | — | 3/3 |
| 120 m | Front | — | — | 0 | 0 | — | 3/3 |
| 120 m | Back | — | — | 0 | 0 | — | 3/3 |
| 120 m | Exchange | — | — | 0 | 6 | — | 3/3 |
| 120 m | Hold | — | — | 0 | 6 | — | 3/3 |
| 145 m | Front | — | — | 0 | 0 | — | 3/3 |
| 145 m | Back | — | — | 0 | 0 | — | 3/3 |
| 145 m | Exchange | — | — | 0 | 0 | — | 3/3 |
| 145 m | Hold | — | — | 0 | 0 | — | 3/3 |
| 185 m | Front | — | — | 0 | 0 | — | 3/3 |
| 185 m | Back | — | — | 0 | 0 | — | 3/3 |
| 185 m | Exchange | — | — | 0 | 0 | — | 3/3 |
| 185 m | Hold | — | — | 0 | 0 | — | 3/3 |

## Design judgments

Gemini's highest priorities were the mismatch between planning distances and weapon ranges, the time needed to regain aim after ducking, and how a soldier resumes a disrupted movement order. These rankings refer to likely effects on play. The tables and case notes distinguish a repeatable behavior from a suspicion.

| Priority | What a player might notice | What the evidence supports |
|---|---|---|
| High | A squad runs through a street covered by a distant gun. | The early survey bug and the old proximity checks were real. Other distances govern how close soldiers prefer to stand, which is a different question from whether a shot is possible. |
| High | A defender ducks and repeatedly loses aim. | Ducking resets the aim counter. How often this happens depends on pressure, the firing animation, a held target and the lookout cycle. A permanent penalty is unproven. |
| High | A squad passes a second threat without taking cover. | Movement now distinguishes a separate threat after a quiet advance from a continuing contact. See XST-004 for the distance and timing conditions. |
| Medium | A moving soldier stops, fires early and starts walking again. | A marching rifleman now takes more time for the first aimed shot beyond single-shot range. The close response stays quick. See C-04. |
| Medium | A player can issue orders that a bot never uses. | The player has more direct actions. Automatic reactions and generic bot orders can still produce some similar outcomes. |
| Medium | The same AI looks different in Holdout, Breakthrough and Conquest. | Different mode branches call different planning routines. Their relative success needs its own matchup tests. |
| Lower | A depleted squad cannot replace a lost specialist. | A report confirming the loss now opens the slot. Check [service and recruitment conditions](../MANUAL.md#medbays-and-replacements) if the squad stays depleted. |
| Lower | Economy timing feels similar on different difficulties. | Review and reaction delays change, while economy decisions retain a shared cadence. Purchases also depend on stock, reports and losses. |

## Strengths worth keeping

- **Commanders work from reports.** A shared sighting can outlive the enemy's presence. Acting on a stale report is a plausible mistake. A bot tracking the hidden unit's current position would be a different problem.
- **The squad receives an order in stages.** The command post, leader and individual soldiers can have different information. An injured or separated member may set off late. The delay makes the difference between a sent and a received order matter.
- **The building has physical consequences.** A soldier can see through one window yet lack clearance for a weapon. A sill can cover a launcher during a reload. A destroyed floor changes where people can stand.
- **Soldiers coordinate without an individual order.** A partner can match an injured walker. A covering group can wait for the moving group. Different thresholds for entering and leaving a pinned state help prevent rapid changes around a single value.
- **The simulation can be replayed.** Tests can distinguish a tactical failure from a failure to deliver an order. A route optimization should reproduce the same battle, including the same bad decisions.

## Findings to investigate

### C-01 · Movement distances and weapon ranges

Gemini questioned whether old flank, staging and alarm distances still fit the larger weapon ranges. The [commander](../Assets/Scripts/Simulation/Commander.cs) can use a 160 m assembly point and a 137 m phase line. Some final approach candidates still lie 40 m from an objective, with support and flanking distances around 58–62 m. The [town planner](../Assets/Scripts/Simulation/TownOrders.cs#L593-L610) used to reject open-ground support 45 m or more from the building centre. In `5728a5b7` it checks the reported weapon against the window. The commander accepted a rifleman at 60 m and an IFV at 199 m, rejected an IFV at 201 m and rejected one on the blind side. These tests measure orders, not casualties.

The [individual soldier](../Assets/Scripts/Simulation/Combat.cs) has a 90 m local armour reaction and [a sighting](../Assets/Scripts/Simulation/Company.cs) can trigger a proximity test inside 60 m. These are local alarm rules. A soldier can see or shoot beyond those limits. Increasing every distance in proportion could send infantry into cover whenever a distant vehicle appears and leave nobody close enough to take the objective. Compare time exposed, losses before reaching the block and the number actually reaching it.

### C-02 · Losing aim at a window

[Cover and ReadyToFire](../Assets/Scripts/Simulation/Combat.cs#L970-L996) make a pressed soldier more cautious. The last three ticks before a shot are one reason to expose the soldier. A firing gesture, a periodic look and a retained target whose ready time has already passed can also keep the soldier exposed. Ducking resets the steady count. Three steady ticks give a rifle a focus factor of about 0.31, but that value is neither a permanent ceiling nor a hit probability. A marksman uses a different focus rule. The missing evidence is a log of exposure, target identity, steady ticks and actual shots during several burst cycles.

### C-03 · Returning to danger

[BreakAdvance and recovery](../Assets/Scripts/Simulation/People.cs#L1055-L1085) preserve the march destination. A fresh attack after a lull can now trigger another search for cover. An idle launcher operator instead adopts the shelter reached after firing. Pinning and injury can still force an interruption.

### C-04 · Stopping to aim

[MarchingContact](../Assets/Editor/BehaviorChecks.cs#L107) starts a rifleman walking toward a silent truck. The rifle becomes available on tick 28. The drill records the first round spent, the time the weapon was steady and forward progress over the next 45 ticks. Distances are the starting gaps. One tick is 0.05 seconds.

| Starting gap | First shot, before → after | Time steady, before → after | Forward progress after firing, before → after |
|---|---|---|---|
| 30 m | Tick 32 → 32 | 0.15 → 0.15 s | 4.33 → 4.33 m |
| 95 m | Tick 32 → 41 | 0.15 → 0.60 s | 4.59 → 4.81 m |

[The rifle rule](../Assets/Scripts/Simulation/Combat.cs#L654) uses the same distance that normally prompts single shots, 50 m for careful soldiers and 62.5 m for others. The extra wait fits within the existing pause. It applies to a fresh, aimed shot on the march. Suppressing fire, pinning and a burst already underway have their own timing. The delay is a game tuning choice. These runs measure when shots leave the rifle. They establish no change in hit rate.

**Who watches while the squad moves?** In the six-person drill, the two halves swapped at tick 61 in both versions. Previously nobody had a steady aim for seven ticks. Now [one advancing member can brace early](../Assets/Scripts/Simulation/Skirmish.cs#L530) when another can still advance. Someone was aiming at the truck and someone advanced on every one of the 25 sampled ticks. The drill delays firing to isolate the handover. It also gives Hold Fire during the next handover and checks that everyone drops the target.

This split between the squad choosing a role and the individual deciding whether they can perform it is also described in Tobias Karlsson’s [Squad Coordination in Days Gone](https://www.gameaipro.com/GameAIProOnlineEdition2021/GameAIProOnlineEdition2021_Chapter12_Squad_Coordination_in_Days_Gone.pdf). In Holdfast a soldier moving too fast to aim or looking at a ducked opponent no longer blocks a ready teammate from volunteering to suppress.

**Run and cover.** [OrderedCrossing](../Assets/Editor/BehaviorChecks.cs#L4166) checks that a fit runner makes progress despite light fire from armour. Both receiving a normal move and getting pinned led to shelter and then a return to the destination. [The shelter drill](../Assets/Editor/ShelterChecks.cs#L154) distinguishes a friendly reservation, a hidden enemy order and an opponent who has physically arrived. Only the first and last can claim the space.

### C-05 · Player orders and bot capabilities

The [player requests](../Assets/Scripts/BattleOrder.cs#L9-L16) include actions with no equivalent [commander directive](../Assets/Scripts/Simulation/Commander.cs#L6). The AI may benefit from a narrow set of additional decisions, especially whether to occupy a trench, order covering fire or request smoke. Some reactions already happen automatically. Count actual use before adding a new directive. Check whether players can tell which of their own orders take effect immediately.

### C-06 · Game modes

[Holdout](../Assets/Scripts/Simulation/Logistics.cs#L977-L1033) has a distinct planning path. [Breakthrough](../Assets/Scripts/Simulation/Commander.cs#L2220-L2266) passes through normal unit filtering before its more direct objective routine. In larger games, a reference point mirrored across the map may face away from the closest threat. Compare the same contacts across modes and starting positions. A direct march alone cannot tell us whether a planner skipped a service or chose to prioritize the flag.

### C-07 · Difficulty

[Difficulty](../Assets/Scripts/Simulation/MatchRules.cs#L47-L48) changes review intervals and reaction delays. The [economy check](../Assets/Scripts/Simulation/Skirmish.cs#L681-L700) still runs every 100 ticks. A shared review schedule does not ensure identical purchasing, since resources and losses change. The four-seed results above show a longer warning on Easy, and very similar opening pressure between Regular and Veteran.

### C-08 · Replacement after a loss

The old rule could keep a specialist slot empty for an entire match. [Vacancy](../Assets/Scripts/Simulation/Replacements.cs#L141) now checks that the death report identifies the same soldier. The survivors need six quiet seconds per recruit near a [replacement provider](../MANUAL.md#medbays-and-replacements), personnel, supplies and a clear way in. Work, movement, combat or casualty care can delay recruitment.

## Commander decisions

`Commander` ([Commander.cs](../Assets/Scripts/Simulation/Commander.cs), [Staff.cs](../Assets/Scripts/Simulation/Staff.cs), [TownOrders.cs](../Assets/Scripts/Simulation/TownOrders.cs), [Logistics.cs:960-1033](../Assets/Scripts/Simulation/Logistics.cs#L960-L1033)) is a pure command-post planner. It reads only its own `Force`, its own delayed `CommandPost`, public `Town` flags, `Map.Structures` public geometry, and a frozen starting `Battlefield.Survey()`.

### Faction and mode choices

#### CMD-001 · Faction Identity & Unit Roster Differentiation

`Union`, `Frontier`, or `FreeTowns` force initialized.

`Union`: `+1` slot per Depot (`SiteSlots`), `+35%` non-trench build speed near stocked site (`WorkRate`), `AFV` light transport, `Badger` tracked mortar. `Frontier`: `AFV` light transport, `Sokol` howitzer + `Katyusha` rockets, parked off-road stocked `Hauler` acts as a `FieldStation` (slow aid `12 s` + mobile radio relay `15 m`). `FreeTowns`: `Warden` (Dorna Utility) light transport, `Branik` rocket flatbed, `FieldBus` mobile relay (`50 m`, 18 seats). Note: Infantry stats (speed, range, ammo, HP, grenades, accuracy) are 100% identical across all three factions.

**Judgment**

Faction asymmetry lives solely in logistics/vehicles/artillery. Infantry-vs-infantry duels have zero doctrinal difference between Union, Frontier, and FreeTowns.

**Recommendation**

Explain the common infantry rules so a player choosing a faction can concentrate on the differences in supply, vehicles and artillery.

Test cited (`FactionChecks.Run`, `TownChecks.FreeTowns`) · [Logistics.cs:155-161](../Assets/Scripts/Simulation/Logistics.cs#L155-L161), [Production.cs:465-484](../Assets/Scripts/Simulation/Production.cs#L465-L484), [Company.cs:80-84](../Assets/Scripts/Simulation/Company.cs#L80-L84)

#### CMD-002 · FreeTowns Command Bus Ignored by AI

AI controls `Faction.FreeTowns`.

`Commander.Economy()` only calls `Direction.Recruit(Role)` using `Role` enum values. `Profile.FieldBus` shares `Role.Hauler` and has its own `OrderId` (`22`), so `Commander` can never recruit or deploy a `FieldBus`.

**Judgment**

FreeTowns AI loses its signature mobile radio-relay / 18-seat troop bus advantage entirely.

**Recommendation**

Add a `FieldBus` recruitment path (or `Profile` overload on `Direction.Recruit`) for FreeTowns AI when operating beyond FOB radio reach.

Source inference · [Commander.cs:1175-1406](../Assets/Scripts/Simulation/Commander.cs#L1175-L1406), [Company.cs:184](../Assets/Scripts/Simulation/Company.cs#L184)

#### CMD-003 · Frontier AI Never Deliberately Parks Field Stations Off-Road

Frontier AI has an idle stocked `Hauler`.

`FieldStation()` requires `!Map.OnRoad(driver.Position)` + parked + `Reserve > 0` + `!Supply`. `Commander.Services()` parks standby haulers at `Frontier - ahead*12 + side*8` without checking `!map.OnRoad(at)`, so Frontier AI activates Field Station bonuses purely by chance.

**Judgment**

Frontier's signature mobile aid + radio station mechanic is accidental rather than intentional under AI control.

**Recommendation**

In `Services()` Standby placement for Frontier haulers, snap to nearest `!map.OnRoad(at)` reachable wheel tile.

Source inference · [Production.cs:474-484](../Assets/Scripts/Simulation/Production.cs#L474-L484), [Commander.cs:858-866](../Assets/Scripts/Simulation/Commander.cs#L858-L866)

#### CMD-004 · Difficulty Scaling Only Changes Reaction Latency, Not Economy

`Difficulty.Easy` (`200`/`40`), `Regular` (`150`/`20`), `Veteran` (`100`/`0`).

`ReportsReady()` delays report-driven reviews by `StaffDelay` (`2 s / 1 s / 0 s`), and periodic field reviews run every `ReviewInterval` (`10 s / 7.5 s / 5 s`). However, `economy = !afterMovement && (Ticks - 1) % 100 == 0` runs every `5 s` on all difficulties.

**Judgment**

Easy AI builds, recruits, and upgrades convoys at Veteran cadence. Players on Easy still face a full-strength army with only slightly sluggish order updates.

**Recommendation**

Scale `economy` cadence or spending aggressiveness with `Difficulty` if Easy is intended to ease macro pressure, or label the setting "Rival Staff Speed".

Test cited (`FieldChecks.Difficulties`) · [MatchRules.cs:47-48](../Assets/Scripts/Simulation/MatchRules.cs#L47-L48), [Skirmish.cs:661-705](../Assets/Scripts/Simulation/Skirmish.cs#L661-L705)

#### CMD-005 · Conquest Mode — 90-Second Overrun Rally & Multi-FOB Survival

Main FOB (`Sites[0]`) is lost (`Lost == true`) while a forward base still stands.

`InCommand()` starts a 90-second countdown (`RallySeconds = 90`). If `Bases == 0`, loss is instant (`CommandLeft == 0`). `Commander.Choose()` assigns `-2000` priority to retaking `Sites[0]` and `-500` to forward bases. Exit: retaking `Sites[0]` resets `OverrunAt = -1`.

**Judgment**

Clean comeback window. However, if `Commander` is currently locked in a distant assault (`launched >= 0`), `Choose()` isn't even called until the active assault finishes or `pressed != null` pulls squads back via `danger`.

**Recommendation**

When `own.Sites[0].Lost` becomes true, immediately break off any offensive `launched >= 0` operation (`Finish(false)`) and recall all assault groups to retake HQ.

Test cited (`FieldChecks.Modes`, `DecisionChecks.ObjectiveCosts`) · [MatchRules.cs:98-110](../Assets/Scripts/Simulation/MatchRules.cs#L98-L110), [Skirmish.cs:1111-1126](../Assets/Scripts/Simulation/Skirmish.cs#L1111-L1126), [Commander.cs:433-437](../Assets/Scripts/Simulation/Commander.cs#L433-L437)

#### CMD-006 · Holdout Mode AI (`ThinkHoldout`) Strips Services, Specialists & Tactics

`BattleMode.Holdout` with AI on Alder (`defend = true`) or Thorn (`defend = false`).

`ThinkHoldout` filters to `CanCapture || DirectArmor`, sending Thorn odd IDs to ambush `road` (50 m toward Alder from Wells) and even IDs to Wells. Alder sends squads to Wells and drives one `Hauler` back and forth. Omitted: `Services()` (medics/ambulances/supply trucks idle), `Cover()` (mortars/snipers/drones/AT teams never ordered), `RecoveryPoint()`, flanking, and armor standoff. Also if `defend && driver == null` on a periodic tick, `Think(..., reviewField: false)` is skipped entirely, halting all economy/builds until a Hauler is queued.

**Judgment**

Holdout leaves some of the jobs used in Conquest and Town Control unassigned. A specialist may stay near the yard. Check the job and orders over a full match before concluding the unit never moves.

**Recommendation**

Run `Services()`, `RecoveryPoint()`, and `Cover()` inside `ThinkHoldout`, and don't skip `Think(reviewField: false)` when only reserving a replacement Hauler.

Test cited (`DecisionChecks.HoldoutEvacuation`, `BalanceChecks.Pacing`) · [Logistics.cs:977-1033](../Assets/Scripts/Simulation/Logistics.cs#L977-L1033)

#### CMD-007 · Breakthrough Mode AI (`FightForGate`) Direct-Rushes East Gate

`BattleMode.Breakthrough`. AI runs `Army()` → branches into `FightForGate(crossing)`.

Assigns nearest squad (`anchor`) to hold/cut a route town block (`route[1]` or any block Alder claimed), sends all other squads straight to `EastGate.BlockCenter(1)` / `(2)`, and parks armour at `EastGate.Center`. Uses no `Around()`, no `TownFlank()`, no building garrisons, and no anti-armour standoff.

**Judgment**

Breakthrough AI squads walk straight into defended kill zones at East Gate without using urban cover or flanking.

**Recommendation**

Route `FightForGate` moves through `Around(g, at)` and garrison adjacent East Gate buildings when defending.

Source inference (win condition checked in `FieldChecks.Modes`, AI gate routing unchecked) · [Commander.cs:2220-2266](../Assets/Scripts/Simulation/Commander.cs#L2220-L2266), [Skirmish.cs:1089-1109](../Assets/Scripts/Simulation/Skirmish.cs#L1089-L1109)

#### CMD-008 · 3–4 Army Matches Inherit 2-Army Mirror Assumptions

`TeamCount` is 3 or 4 (`Birch` at `(158, 936)`, `Flint` at `(1134, 80)`).

`Commander` computes `company = own.Size.Mirror(home)` for `stops`, `patrol`, `BuildOrder` gun-nest yaw, `TownWorks` exposure, and `HoldTown` facing. `TrenchBanks.Begin` (`TrenchBanks.cs:30`) and `Mortar` initial `Lay` (`Mortars.cs:561`) likewise point toward the diagonally opposite corner.

**Judgment**

On 3–4 army maps, defensive pits, sandbags, and town postures point toward the farthest diagonal opponent instead of the nearest adjacent enemy or district center.

**Recommendation**

Compute default threat bearing from the nearest known enemy base (or nearest contested town / district center when multiple bases are equidistant).

Source inference (`TownChecks.FourForces` checks scoring/flags, not AI gun-nest yaw) · [MatchRules.cs:16-88](../Assets/Scripts/Simulation/MatchRules.cs#L16-L88), [Commander.cs:510-533](../Assets/Scripts/Simulation/Commander.cs#L510-L533), [Commander.cs:1080](../Assets/Scripts/Simulation/Commander.cs#L1080), [TownOrders.cs:762](../Assets/Scripts/Simulation/TownOrders.cs#L762)

#### CMD-009 · Human-to-AI Handover & Reclaim Seam

`Handover(side)` activates AI on a human side. `Reclaim(side)` restores human control.

On takeover the AI releases Hold Fire, forced targets, ordered posture and manual suppression on the affected side. Pending orders and reports remain. `PlayerOrder()` respects an in-flight player march until arrival or a reported failure. `Reclaim` clears `ReactionDue`.

**Judgment**

The previous takeover could leave an AI squad stuck with a human posture preference or a suppression order. Physical suppression from incoming fire still applies after takeover.

**Checked in `5728a5b7`**

[IndependentArmies](../Assets/Editor/LanStateChecks.cs) checks the affected side and an independent army on both peers, including the first AI tick and reclaim.

Test cited (`DecisionChecks.PlanningHandover`, `TownChecks.Handover`) · [Skirmish.cs:709-731](../Assets/Scripts/Simulation/Skirmish.cs#L709-L731), [Commander.cs:2996-3002](../Assets/Scripts/Simulation/Commander.cs#L2996-L3002)

### Radio reports and threat memory

#### CMD-010 · Delayed Command-Post Review Triggers & Coalescing

Roll call, sighting, surrender, or site report sets `desk.ReviewPending = true`.

`Command(afterMovement: true)` fires an extra review on the same tick movement finishes (once per army per tick, subject to `StaffDelay`), without re-running `Economy()`. Stale/older packets (`report.At < g.ReportedAt`) are ignored. `ReviewPending` wakes on contact changes, casualties, ammo changes, post/window changes, or new armor sightings.

**Judgment**

Gives Veteran AI immediate reaction to battlefield news without running expensive planning every tick or double-spending economy.

**Recommendation**

Keep as-is. Well-engineered event-driven review loop.

Test cited (`ResponseChecks.Run`) · [Skirmish.cs:661-705](../Assets/Scripts/Simulation/Skirmish.cs#L661-L705), [CommandPost.cs:264-321](../Assets/Scripts/Simulation/CommandPost.cs#L264-L321)

#### CMD-011 · Merged Contact Memory (`reportedContacts`, 30 s) vs Desk Contacts (37 s)

`Think()` merges `desk.Contacts` plus every unit's `Direct` and `Shared` member reports into `reportedContacts`.

`reportedContacts` retains contacts for `PressureMemory = 600` ticks (30 s) and prunes surrendered keys. Meanwhile `desk.Contacts` expires at `CommandPost.Expiry = 740` ticks (37 s), and `Sighting.Recent` (`IsContact`) is only `85` ticks (4.25 s).

**Judgment**

Correctly captures sightings carried in roll calls before map markers arrive. However, `LocalPressure` (`Commander.cs:373`) reads `reports.Contacts` while `ReportedApproach(town >= 0)` (`Commander.cs:1769`) reads `reportedContacts`, creating subtle asymmetry between Conquest and TownControl.

**Recommendation**

Unify contact reads onto `reportedContacts` (or document why Conquest deliberately ignores unmerged roll-call sightings).

Source inference · [Commander.cs:356-365](../Assets/Scripts/Simulation/Commander.cs#L356-L365), [Commander.cs:591-617](../Assets/Scripts/Simulation/Commander.cs#L591-L617), [CommandPost.cs:35](../Assets/Scripts/Simulation/CommandPost.cs#L35)

#### CMD-012 · Persistent Heavy-Weapon Threat Memory & 16-Bearing Incremental Survey

Any contact with `DirectArmor` or `Role.Guard`, or enemy `Outpost` site seen (`OutpostRevision`).

The commander remembers up to 16 threats. A newly reported vehicle counts as stationary until movement is reported. After moving it needs 400 ticks of reports near the same position to regain that status. Stationary and moving memories last up to 6,000 and 900 ticks respectively. A later friendly infantry report near an old position can remove the remembered threat. Survey work is limited to 16 sight checks per pass across a total of 16 bearings.

**Judgment**

On the reviewed version a successful intermediate sight check could shorten a partly surveyed direction. The integrated commander treats it as dangerous up to the reported range while the bearing is incomplete. See the measured armour checks above.

**Recommendation**

Keep the interrupted-survey regression and add an obstructed-bearing case.

Test cited (`DecisionChecks.OutpostReports`, `DecisionChecks.ScreenedApproach`) · [Staff.cs:21-189](../Assets/Scripts/Simulation/Staff.cs#L21-L189), [Commander.cs:666-669](../Assets/Scripts/Simulation/Commander.cs#L666-L669)

#### CMD-013 · Threat Survey Uses Pre-Shot `DirectRange` Even When `Guard` Is Inside a Building

`Role.Guard` spotted in open (`GunRange = 150`) vs inside an MG nest/bunker (`FixedGunRange = 200`).

`t.Reach = weapon?.DirectRange ?? Person.FixedGunRange`. Because `Sighting` carries `Profile` (`Role.Guard`), `DirectRange` is always `150 m` even if the gunner is firing a `200 m` fixed emplacement, and `Survey()` traces from `eye = 1.6 m` even if the gunner is on a 2nd floor or rooftop terrace (`+2.79–5.58 m`).

**Judgment**

A report that identifies only the crew's normal weapon can underestimate an elevated or fixed gun. A separate report of an occupied outpost can also exist. Verify what the commander has actually received before attributing a bad route to this rule.

**Recommendation**

When `seen.Post >= 0` and inside a known `Structure`, seed `Survey` eye height from `Storey(post)` and use `FixedGunRange` for `GunPost`.

Source inference · [Staff.cs:79](../Assets/Scripts/Simulation/Staff.cs#L79), [Company.cs:128-129](../Assets/Scripts/Simulation/Company.cs#L128-L129)

#### CMD-014 · Kill-Zone Scars (`scars`) & Casualty Reaction

Any unit reports `Wounded + Dead` strictly higher than last recorded `hurt[g.Id]`.

Appends `(g.Position, tick)` to `scars` (max 24, expires after `3600` ticks = 3 min). Each scar within `18 m` adds `+1` to `Danger(p)` (`-25` score per scar in `Plan`/`PlanFlank`/`Decide`).

**Judgment**

Good reactive kill-zone avoidance without cheating. Quirk: Uses `g.Position` (leader's position), so if a straggler dies 40 m behind the leader, the scar is painted at the leader's position instead of the casualty's.

**Recommendation**

Record the scar at the newly wounded/killed member's reported `p.Position` rather than `g.Position`.

Source inference · [Commander.cs:629-660](../Assets/Scripts/Simulation/Commander.cs#L629-L660), [Commander.cs:941-947](../Assets/Scripts/Simulation/Commander.cs#L941-L947)

#### CMD-015 · Operational Learning (`Lesson`, `Record`, `Habit`)

Operation closes (`Close()`) with `Approach` other than `Stop`/`Wait`.

Stores up to 24 `Lesson`s (`Objective`, `Kind`, 20°-quantized `Sector`, `Failed`). `Record()` fades over `12000` ticks (10 min): `-1.3` per failure, `+0.4` per success within `40 m` and `±1` sector. `Habit()` penalizes `-14` for each of the last 2 planned attacks that used the same `Approach`.

**Judgment**

Prevents repetitive head-banging into the same sector and gives the AI varied, legible behavior across a match.

**Recommendation**

Keep as-is. Well-balanced decay and sector tolerance.

Test cited (`FieldChecks.Conquest`, `DecisionChecks`) · [Staff.cs:239-285](../Assets/Scripts/Simulation/Staff.cs#L239-L285), [Staff.cs:395-415](../Assets/Scripts/Simulation/Staff.cs#L395-L415)

#### CMD-016 · Building Avoidance Cooldown (`avoidBuildings`)

Garrison order gets `Unreachable`, or in TownControl gets `Refused` (lost door contest) or `StalledEntry` (`>= 300` ticks not inside).

Marks `avoidBuildings[building] = Max(OrderedAt + 1200, tick + 300)` (up to 60 s). `Blocked()` excludes it from `Strongpoint`, `Defend`, and `TownShelter`.

**Judgment**

Stops AI squads from endlessly queuing at a blocked or lost doorway.

**Recommendation**

Preserve this behavior.

Test cited (`DecisionChecks.BlockedPost`, `DecisionChecks.TownRegroup`) · [Commander.cs:621-627](../Assets/Scripts/Simulation/Commander.cs#L621-L627), [Commander.cs:2991-2995](../Assets/Scripts/Simulation/Commander.cs#L2991-L2995)

### Objectives and checkpoints

#### CMD-017 · Objective Selection & Mandatory Checkpoint Stepping (`Choose`)

`canStart` in Conquest (`assault.Count == 0 && tick >= regroupUntil`).

Evaluates lost own sites (`-2000` HQ, `-500` FOB, `0` other) and `KnownBases`. Any enemy base farther than `Max(110, dist(home, stops[secured]) + 20)` when `secured < 3` is deferred (`needsStop = true`), forcing a `checkpoint` leg to `stops[secured]` (`29%`, `51%`, `73%` across map) first. Failed objectives enter an `1800`-tick (90 s) hard cooldown + `1800`-tick soft penalty. If all known bases are cooling, returns `false`. If no bases known, patrols `patrol[]`.

**Judgment**

Produces natural front-line advancement rather than cross-map suicide marches. Quirk: `stopRetries` shifts `NextStop` laterally by `±80 m` (`PairDiversionReach + 20`) on failure, which can push a checkpoint far off the main road network.

**Recommendation**

Keep checkpoint stepping. Clamp lateral `NextStop` shift to stay within `60 m` of a main road corridor if open ground is clear.

Test cited (`DecisionChecks.ObjectiveCosts`, `DecisionChecks.LocalObjectives`, `DecisionChecks.NormalProgression`) · [Commander.cs:404-460](../Assets/Scripts/Simulation/Commander.cs#L404-L460)

#### CMD-018 · Checkpoint Consolidation, Fortification & Advance (`HoldCheckpoint`)

The first assault group to settle within 17 m of the checkpoint starts the hold. The radius then widens to 22 m.

At the first and third stops, `CheckpointReady()` looks for an operational Outpost. The middle stop needs a Bunker. The advancing army must have built it less than 25 m from the objective, and it must still stand. If the post is missing and no matching project is underway nearby, `Economy()` tries to build 7 m to the side once supplies, work capacity and the retry timer allow.

After 20 s the guard can secure a fortified stop once the assault groups have settled, their contact reports have cleared and there is no reported approach or recent contact. After 60 s the guard can secure a quiet stop without the fortification. At that point a guard can also hold alone if a partner failed to reach both the stop and its alternate position.

The commander regroups if a partner was blocked. Otherwise it starts the next leg if it can choose one. At 150 s an unsecured stop times out. A guard still in place shortens the delay before another attempt.

**Judgment**

A completed post lets the advance resume up to 40 s earlier. An unfinished project prevents duplicate orders but gives no credit toward securing the stop.

**Recommendation**

When tuning the wait, compare quiet stops that lack supplies with contested stops. Enemy reports and the presence of a guard must still govern whether the advance can continue.

Tests cited (`DecisionChecks.CheckpointReports`, `DecisionChecks.LocalObjectives`, `DecisionChecks.ContestedCheckpoint`) · [Fortification](../Assets/Scripts/Simulation/Commander.cs#L979-L990), [Construction](../Assets/Scripts/Simulation/Commander.cs#L1339-L1362), [Hold and advance](../Assets/Scripts/Simulation/Commander.cs#L2976-L3053)

#### CMD-019 · Home Defense & Base Overrun Override (`danger`)

Own site has `Capture > 0` or `Sites[0].Lost` (`pressed != null`), OR an enemy contact `< 300` ticks old is within `70 m` of an FOB / `40 m` of another site (`threat`).

Computes `quota = (pressed != null || Recent > 4 ? 2 : 1) - pendingDefenders`, capped at `MemberLimit = 24`. Pulls `defender`, then `holder`, then nearest `available` (only pulls active `assault` squads if `pressed != null`). If `pressed != null && assault.Count == 0`, finishes active attack and deploys all `armour` to `at`.

**Judgment**

Prevents base sniping while ignoring transient single scouts so attacks aren't constantly aborted.

**Recommendation**

Note: `70 m` threat radius is now less than `RifleRange` (`125 m`) and `SniperRange` (`200 m`) — an enemy squad shooting an FOB's defenders from `80–120 m` won't trigger `threat` until it walks inside `70 m`. Raise FOB threat radius to `Person.RifleRange` (`125 m`).

Test cited (`ResponseChecks.Run`) · [Commander.cs:2280-2290](../Assets/Scripts/Simulation/Commander.cs#L2280-L2290), [Commander.cs:2430-2468](../Assets/Scripts/Simulation/Commander.cs#L2430-L2468)

#### CMD-020 · Home Guard Assignment (`Defend` / `holder`) & Light-Duty Rotation

Conquest mode. Non-assault squads left after `danger`.

First two idle infantry become `defender` (mans best home crew-work or holds `home + ahead*33`) and `holder` (takes `Strongpoint` within `46 m` of `Frontier` or `home + ahead*36`). Depleted `lightDuty` squads are swapped into `defender`/`holder` so full squads go forward. Skips reordering if `Engaged(g, tick)`.

**Judgment**

Smart role hygiene that keeps battered squads out of offensive spears.

**Recommendation**

Note: `home + ahead*33` is right behind `OpeningTrench` (`ahead*36`), but without `OccupyTrench`, `defender` stands behind the trench rather than manning it unless suppressed.

Test cited (`DecisionChecks.RoutinePosting`, `DecisionChecks.RetryWithReserves`) · [Commander.cs:2421-2428](../Assets/Scripts/Simulation/Commander.cs#L2421-L2428), [Commander.cs:2538-2545](../Assets/Scripts/Simulation/Commander.cs#L2538-L2545), [Commander.cs:2969-2985](../Assets/Scripts/Simulation/Commander.cs#L2969-L2985)

#### CMD-021 · Assault Force Composition & Reserve Retry Scaling

`canStart`, enough squads (`>= 3`, or `>= 2 && readyPair`), and `Choose()` returns true.

Normally commits `limit = 2` squads (preferring mixed roles, e.g. `Line` + `Guard`, avoiding `lightDuty` and `lastCommitment` first). If retrying a previously failed enemy base (`objectiveKey > 0`), `secured == 3`, no `danger`, and a home `defender` is actually `AtHome`, escalates to `limit = 4` (capped at `MemberLimit = 24`).

**Judgment**

Gives players a tangible feeling of the AI "coming back with reinforcements" after repelling a first push.

**Recommendation**

Preserve this behavior.

Test cited (`DecisionChecks.RetryWithReserves`, `DecisionChecks.MixedRoster`) · [Commander.cs:2471-2575](../Assets/Scripts/Simulation/Commander.cs#L2471-L2575)

#### CMD-022 · Tactical Approach Scoring (`Decide`) — Advance, Flank, Feint, Probe, Wait

`StartLeg()` targeting an enemy base or lost own site (`!checkpoint && objectiveKey != 0`).

Scores 5 approaches from `Odds()`, `approachesOnMap` (`front` vs `sides` cover), `Record()`, `Habit()`, and seeded `Luck(20)`: `Advance`, `Flank` (pair), `Feint` (pair + 50° spread), `Probe` (no attack in last 3 min, boosted `+22` when `known == 0`), and `Wait` (`enemy > mine*1.4` or `uncontested` armor, up to 2–4 waits). `Wait` logs an `Operation` and delays `regroupUntil = now + 600` (30 s).

**Judgment**

One of Holdfast's standout features — reads terrain cover and intel gaps to pick varied doctrines. Gap: `Flank` and `Feint` require `assault.Count == 2` in `StartLeg()` (`Commander.cs:1927-1928`), EVEN THOUGH `Decide()` checks `pair = assault.Count >= 2` (`Staff.cs:364`). On a 3- or 4-squad escalated retry (`CMD-021`), `Decide()` can choose `Flank` or `Feint`, only for `StartLeg()` to silently downgrade it to `Advance`.

**Recommendation**

Allow `Flank`/`Feint` with `assault.Count >= 2` (splitting into fire element + flank element), or set `pair = assault.Count == 2` in `Decide()` so `Habit` and scoring stay honest.

Test cited (`FieldChecks.Conquest`, `DecisionChecks`) · [Staff.cs:343-392](../Assets/Scripts/Simulation/Staff.cs#L343-L392)

#### CMD-023 · Approach Cover Sampling (`SampleApproaches` / `Plan`) vs 40 m Staging Point

`Plan(target)` or `Decide()` evaluates 9 bearings (`-80°..+80°` in `20°` steps).

Samples cover along 8 points from `8 m` to `Person.RifleRange` (`125 m`), scoring hidden views (`+10`) and shelter (`+5`), minus `Danger * 25` + `Record * 25`. Picks best (`first`) and optional pincer (`other`, `>= 50°` apart, within `40` points of `best`). Contradiction (C-01): Despite evaluating cover out to `125 m` (`eff2da41`), the actual staging coordinate `at` stored in `approachesOnMap` is still `target + dir * 40`.

**Judgment**

Squads ordered to "Form up" / "Advance" to `axis[g.Id]` walk straight to `40 m` from an enemy base — deep inside point-blank rifle, MG, and bunker range — before the `attacking` fire-and-movement phase even begins.

**Recommendation**

Place the pre-assault staging point at ~`90–100 m` (or first covered position along the ray outside `CloseReach`), not a hardcoded `40 m`.

Source inference (`eff2da41` changed line 1543 only) · [Commander.cs:1499-1549](../Assets/Scripts/Simulation/Commander.cs#L1499-L1549)

### Rallies, probes, flanks and recalls

#### CMD-024 · Assembly Rally (`RallyFor` / `Assemble`) Beyond Rifle Reach

Enemy base or lost own site. `reach = Min(RifleRange + 35, dist * 0.6) >= 70 m`.

Searches `turns = {0, 25, -25}` × `steps = {0, -15, -30, 20, 40}` for `Exposure(at) <= 0` ground (`~160 m` from objective). Holds assault groups at `RallySpot` (6 m lateral spread) until all arrive within `20 m` (or on the `spot->axis` line for `Advance`) or `2400` ticks (2 min) elapse.

**Judgment**

Updated properly for `RifleRange = 125` (`160 m` rally). Keeps squads from trickling in one by one.

**Recommendation**

Preserve this behavior.

Test cited (`7db9ce18` / `DecisionChecks`) · [Commander.cs:2008-2120](../Assets/Scripts/Simulation/Commander.cs#L2008-L2120)

#### CMD-025 · Direct Advance Phase Line & Lead/Follow Release

`plan == Approach.Advance` released from `Rally` when `dist(assembly, objective) >= 145 m`.

Sets `phaseLine` at `objective + u * (RifleRange + 12)` (`137 m`). Lead squad advances first. Second squad follows after `300` ticks (15 s) OR as soon as `reports.Units[lead].Contact` is true (`eff2da41`). Each squad halts `300` ticks at `phaseLine` unless `g.Contact`. Once `>= 2/3` are within `22 m` of `axis[g.Id]` (`40 m` from objective), `attacking` starts: `Guard` (or lead) covers from `axis` for `400` ticks while others `Breach()`.

**Judgment**

Notice the giant gap: from `phaseLine` (`137 m`) the next waypoint is `axis` (`40 m` — a `97 m` single march across rifle range). Also, at `137 m`, `Line` (`NormalSight = 130 m`) rarely gets `Contact` against defenders at the objective unless defenders step forward or man a window (`+20 m` sight is one-way for the window defender, not the attacker!).

**Recommendation**

Add an intermediate covered bound (~`80–90 m`) or move `axis` outward so `phaseLine -> axis -> Breach` doesn't leap 97 m in one open leg.

Test cited (`DecisionChecks` at `5796ca20`, `eff2da41`) · [Commander.cs:2092-2106](../Assets/Scripts/Simulation/Commander.cs#L2092-L2106), [Commander.cs:2695-2731](../Assets/Scripts/Simulation/Commander.cs#L2695-L2731)

#### CMD-026 · Reconnaissance Probe (`Probe`)

`plan == Approach.Probe` (`assault.Count > 1`). `probing` = smallest squad.

Probing squad moves to `axis[probing]` (`40 m`!) while others wait at `RallySpot`. Ends when prober is lost, loses `>= 2` strength points, sustains `Contact` for `200` ticks (10 s), sits at `axis` for `600` ticks, or `2400` ticks timeout — then calls `StartLeg()` to re-plan with newly reported intel.

**Judgment**

Great concept, but because `axis[probing]` is `40 m` from the objective (`CMD-023`), the "probe" walks straight into point-blank range instead of stopping at sight/rifle distance (`~100 m`) to draw fire safely.

**Recommendation**

Set probe waypoint to ~`90–110 m` (or first sighted ridge along `axis`) so the prober spots defenders without walking into grenade/dump-fire range.

Source inference · [Commander.cs:2038-2068](../Assets/Scripts/Simulation/Commander.cs#L2038-L2068)

#### CMD-027 · Fire-and-Flank (`PlanFlank` / `Maneuver`) & Feint (`PlanFeint`)

`plan is Flank or Feint` (or pair diversion). `support` = `Guard` else nearer squad. `flank` = other squad.

`support` moves to `firePost` (`FireReach = 62 m` or `48 m`), `flank` swings via `swing[]` (35° arc steps) → `flankWay` (`WideReach = 58 m`, 75–110° round) → `flankPost` (`CloseReach = 24 m`) → `Breach()`. In `Flank`, `support` closes `300` ticks after `phase == 2`. In `Feint`, `flank` waits until `support` has `Contact` or sat `400` ticks at `firePost` (max `1600`), and `support` never breaches. If either drops out before `phase == 2`, attack aborts (`Recall`).

**Judgment**

At 58 m the wide approach is still inside the 125 m rifle limit. Sight lines and cover determine who can actually fire. The support element can fire on its own initiative, but the commander does not explicitly order suppression here.

**Recommendation**

Compare wider routes with the current approach, measuring losses, time exposed, whether support can see the objective and whether the moving group reaches it.

Test cited (`FieldChecks.Conquest` `checkFlank`) · [Commander.cs:1581-1750](../Assets/Scripts/Simulation/Commander.cs#L1581-L1750), [Commander.cs:2125-2147](../Assets/Scripts/Simulation/Commander.cs#L2125-L2147)

#### CMD-028 · Mid-March Local Diversion (`VisitLocal`)

Active assault (`arrived < 0`), `now >= nextDiversion` (400-tick cooldown after previous visit).

Scans contacts (`< 300` ticks), secondary known bases, and hostile/occupied buildings within `PairDiversionReach = 60 m` (pair) or `42 m` (solo), ignoring anything behind (`Dot < -10`), within `14 m` of objective, within `30 m` of enemy HQ, or covered by uncountered armor. Pairs attempt `PlanFlank` against MGs, prior `Contest` failures, or `35%` `Luck`. Lasts `800` ticks (`3000` for flank).

**Judgment**

Makes marching columns respond dynamically to ambushes and side outposts. Note `PairDiversionReach = 60` is now half of `RifleRange` (`125 m`), so an ambush from `70–120 m` is ignored by `VisitLocal` even while taking heavy fire.

**Recommendation**

Scale `PairDiversionReach` to ~`100–125 m` (or include any contact actively causing `UnderFire` on an assault squad).

Source inference · [Commander.cs:1809-1900](../Assets/Scripts/Simulation/Commander.cs#L1809-L1900)

#### CMD-029 · Armour-First Clearing Phase (`ArmourFirst`)

An assault reaches its release point with stationary armour reported near the objective. The reviewed build used a 110 m cutoff. The integrated planner checks the weapon's surveyed coverage and looks for launchers or a cannon vehicle.

The team waits near its rally spot while designated anti-armour units take up a position toward the reported vehicle. With no available launcher, a tank or IFV can act as the gun escort. The planner may end the operation after 2,400 ticks. A machine-gun-only escort does not initiate that clearing phase.

**Judgment**

The desired post is still about 60 m from the threat. Both a launcher and a cannon can be sent there even though their usable ranges differ. Compare the two parked-tank runs above before assuming this improves survival.

**Recommendation**

Record actual first shots and time exposed for each escort type before changing the preferred post.

Source inference · [Staff.cs:421-460](../Assets/Scripts/Simulation/Staff.cs#L421-L460)

#### CMD-030 · Breach Side-Rotation & Blocked-Approach Swap (`Breach` / `attackRetry`)

Assaulting an objective (`attacking >= 0`). Every `CaptureInterval` (20 s) after `arrived`, or on `FailedMove` (wire/traps).

`Breach()` rotates one squad 90° around the objective every 20 s to clear defenders hiding behind a solid central FOB footprint. If `FailedMove` triggers and `approaches.Count > 1`, switches `axis[g.Id]` to the alternate approach.

**Judgment**

Solves the classic "two squads stuck on the wrong side of a solid FOB while one defender sits on the far side" stalemate.

**Recommendation**

Preserve this behavior.

Source inference · [Commander.cs:1638-1661](../Assets/Scripts/Simulation/Commander.cs#L1638-L1661), [Commander.cs:2758-2777](../Assets/Scripts/Simulation/Commander.cs#L2758-L2777)

#### CMD-031 · Assault Attrition, Timeout & Recall (`Finish` / `Recall`)

Remaining assault `Strength` drops below `60%` of `committed` (`left*10 < strength*6`), OR timeout (`AdvanceTicks = 5400` / `7200` flank / `1400` stalled progress / `2400` contested after arrival).

Orders all assault squads to `Around(g, Frontier or home + ahead*30)` with reason `"Fall back"`, records `Operation` + `Lesson`, puts `objectiveKey` on `1800`-tick cooldown, and sets `regroupUntil = now + 900` (45 s).

**Judgment**

Prevents suicidal grinding and produces credible retreats. Gap: `"Fall back"` is issued as an ordinary walk (`run: false`) — retreating squads stroll out of fire instead of sprinting (`run: true`).

**Recommendation**

Allow `Direction` to carry `run: true` for `"Fall back"` recalls (or let `Commander` emit `Run` on urgent recalls).

Test cited (`DecisionChecks.ObjectiveArrival`, `DuelChecks.Ledger`) · [Commander.cs:316-354](../Assets/Scripts/Simulation/Commander.cs#L316-L354), [Commander.cs:2651-2660](../Assets/Scripts/Simulation/Commander.cs#L2651-L2660)

### Town blocks and doorways

#### CMD-032 · Town Priority, Block Distribution & Territory-Rule Awareness (`TownChoice` / `NextBlock`)

`BattleMode.TownControl`. Free infantry assigned across 5 towns × 4 blocks (`RedSalt`).

Reads `RequiredBlocks(own.Side)` (1 block inside friendly territory, 2 elsewhere). Prioritizes: `relief` (0) → `NeedsReserve` (1) → partially staffed towns `< needed` (2) → unstaffed/contested (3) → `QuietPost` (4). Within a town, `NextBlock` picks open MG pits first, then blocks `awaitingRelief`, then own/claimed blocks, then enemy-majority blocks, then neutral, then contested. Tracks `ForecastWinner` to reinforce winning flags.

**Judgment**

Very sophisticated strategic prioritization. Understands the 1-block-interior vs 2-block-frontline territory rule and relief handovers.

**Recommendation**

Preserve this behavior.

Test cited (`DecisionChecks.BlockOrders`, `DecisionChecks.TownPosts`, `TownChecks.SettledTowns`) · [TownOrders.cs:269-295](../Assets/Scripts/Simulation/TownOrders.cs#L269-L295), [TownOrders.cs:1108-1182](../Assets/Scripts/Simulation/TownOrders.cs#L1108-L1182), [Town.cs:76-87](../Assets/Scripts/Simulation/Town.cs#L76-L87)

#### CMD-033 · Last-Guard Relief Grace Period (`UnrelievedTown` / `reliefSince`)

Sole capture-capable squad holding a town block needs rest (`NeedsRest`) or is `LowAmmo`.

Sets `awaitingRelief[town]` bit so `TownChoice` dispatches a fresh squad at priority 0. Holds the battered guard on the flag for `Town.Grace` (45 s), doubled to `90 s` if a supply truck is inbound, `PinnedDown`, or `Engaged`, before finally releasing it to `RecoveryPoint`.

**Judgment**

Prevents the AI from abandoning a scoring town flag prematurely just because the garrison hit 50% casualties or 20% ammo.

**Recommendation**

Preserve this behavior.

Test cited (`DecisionChecks.TownRelief`, `DecisionChecks.GuardHandover`) · [Commander.cs:2326-2339](../Assets/Scripts/Simulation/Commander.cs#L2326-L2339), [TownOrders.cs:483-509](../Assets/Scripts/Simulation/TownOrders.cs#L483-L509)

#### CMD-034 · Screened Urban Approach & Launcher Flank (`TownFlank` / `SendToTown`)

Approaching a town with `Defended()` true (reported approach, reported armor in town for AT, or `Exposure > 0`).

Stages outside the town (`reach = FireReach = 62 m` for AT, `Town.SearchRadius + 12 = 87 m` for rifles) at `0° / ±45° / ±75°` scored by `FlankCover` against the reported window/armor. If no screened angle exists against uncountered armor, stops at `armour.Reach + 12` (`192–312 m`). Once close, enters a screened block point `12 m` off block center.

**Judgment**

Stops infantry from blindly walking into reported tanks and window fields of fire. Minor inconsistency: AT launcher uses `FireReach = 62 m` while `AntiArmorEffective = 75 m` and `mid` uses `AntiArmorRange = 125 m` (`TownOrders.cs:391,410`).

**Recommendation**

Use `AntiArmorEffective` (`75 m`) for AT staging reach so `TownFlank` matches `Combat.cs` constants.

Test cited (`DecisionChecks.ScreenedApproach`, `DecisionChecks.PendingFlank`) · [TownOrders.cs:375-445](../Assets/Scripts/Simulation/TownOrders.cs#L375-L445)

#### CMD-035 · Urban House Occupation & Covered Doorway Assault (`HoldTown` / `CheckHouse` / `KeepCover`)

Guarding or contesting a town block with enterable buildings / MG pits.

`HoldTown` picks the best un-overflowed `TownShelter` (preferring crew works, matching block, watching the reported approach). `CheckHouse` only assaults an enemy-occupied house if the window sighting is `live` AND `KeepCover()` confirms another unit (the town guard or a nearby `armour` vehicle) has reported weapon range + LOS to cover the enemy window. If cover drops, armor arrives, or the window goes stale while approaching, `RecallEntry()` pulls the assaulting squad back to its prior shelter.

**Judgment**

A useful covering position can be across the square. The old 45 m test measured distance to the centre of the house, which ruled out a clear shot at the reported window.

**Checked in `5728a5b7`**

[WindowCover](../Assets/Editor/TownChecks.cs#L1171) checks entry orders and movement of the supporting unit on both sides of weapon range and on the blind side of the house. See C-01.

Test cited (`DecisionChecks.OccupiedHouse`, `DecisionChecks.DoorwayWarning`, `DecisionChecks.HouseCover`, `DecisionChecks.BlindPost`, `DecisionChecks.ReportedFloor`, `DecisionChecks.ArmedWatch`) · [TownOrders.cs:548-778](../Assets/Scripts/Simulation/TownOrders.cs#L548-L778)

#### CMD-036 · Friendly Mortar Deconfliction (`CrossesFire` / `WaitForFire` / `DivertFromFire`)

`towns.Count > 0` and any friendly indirect unit reports `OnMission`.

Collects `MissionTarget` and `MissionAim` into `mortarWarnings`. Any town move whose segment passes within `FireClearance = DangerClose + 8 = 53 m` (or `62 m` near a wall) is diverted to a safe waiting point at `62 m` until the fire mission clears — even while the order is still pending on the radio.

**Judgment**

Prevents AI squads from marching into their own mortar barrages. Gap: Only runs in `TownControl` (`Commander.cs:601`: `if (towns.Count > 0 ...)`). In Conquest, AI infantry walk straight into friendly mortar/artillery fire missions.

**Recommendation**

Enable `mortarWarnings` + `DivertFromFire` in Conquest as well (at least during `Assemble`, `Advance`, and `Maneuver`).

Test cited (`DecisionChecks.MortarApproach`, `DecisionChecks.MortarDetour`, `DecisionChecks.PendingFlank`) · [TownOrders.cs:315-373](../Assets/Scripts/Simulation/TownOrders.cs#L315-L373)

#### CMD-037 · Town Fortification, Refits & Excavator Staging (`TownWorks` / `Refit` / `TownOrders:1036`)

Quiet secure town with no enemy approach, no `townPressure`, and spare supplies.

Refits garrisoned town houses into `Clinic`, `Bunkhouse`, `Depot`, or `Relay` (or repairs `Stage > 0`), and places `MGNest` pits in blocks held by `<= 3`-person crews so full rifle squads aren't evicted into the street. Stages the idle `Mole` excavator behind a quiet center-town patrol once a `Bunkhouse` exists.

**Judgment**

Very clever economy/terrain adaptation. Respects crew sizes (`g.Present > 3` won't trade a house for a 3-seat pit).

**Recommendation**

Preserve this behavior.

Test cited (`DecisionChecks.TownEngineering`, `DecisionChecks.PitCapacity`, `DecisionChecks.ForwardWorks`) · [Commander.cs:1042-1148](../Assets/Scripts/Simulation/Commander.cs#L1042-L1148), [TownOrders.cs:1036-1052](../Assets/Scripts/Simulation/TownOrders.cs#L1036-L1052)

### Economy, services and escorts

#### CMD-038 · Economic Priority Queue & Anti-Armor Spend Lock (`Economy`)

Every 100 ticks (`5 s`), `canOrder = !full && depot >= 0`.

Reserves full supplies + personnel for the highest-priority missing role (`reserve`), blocking lower-priority buys until funded. In TownControl: `Tank` (if `reportedVehicle.Still && Serials[AT] > 0`) → `AntiArmor` (if `sawArmor > 0`) → `Mole` replacement → 2 `Line` → `AntiArmor` → `Guard` → fill town posts → `LightTransport` → `Medic` → `Tank` → `Hauler`/`Ambulance` → `Battery`/`IFV`/`Mortar`/`Drone`/`Sniper`. Upgrades convoy fleet only when `!saveForUnit && casualties < 2 && shortages == 0 && minutes >= 5 * Fleet`.

**Judgment**

Prevents the AI from blowing its Tank budget on endless rifle squads. Quirk: In Conquest (`!townMatch`), `vehicle` (`LightTransport → IFV → Tank`) is selected at lines 1203–1211 and placed as fallback `reserve ??= vehicle` (line 1300), so after `2 Line + 1 Guard`, Conquest AI saves straight for `LightTransport` → `IFV` → `Tank`, and only buys `Mortar`/`Drone`/`Sniper` *after* all three vehicles are owned (`!vehicle.HasValue`, lines 1289–1297).

**Recommendation**

Allow Conquest AI to pick up a `Mortar` or `Sniper` earlier (e.g., after `LightTransport` + `IFV`, before saving `580` for a `Tank`) so mid-game Conquest armies show specialist variety.

Test cited (`DecisionChecks.PurchasePriorities`, `DecisionChecks.LauncherLoss`, `DecisionChecks.ContestedProgression`, `DecisionChecks.MixedRoster`) · [Commander.cs:1174-1406](../Assets/Scripts/Simulation/Commander.cs#L1174-L1406)

#### CMD-039 · Field Services Dispatch (`Services` — Freight, Aid, Recovery, Reload, Standby)

Every `40` ticks (`2 s`) or on `planEconomy`.

Scans units `< 240` ticks stale for casualties (`Unable: 100`, `Injured: 90`, `Dead: 50`, skipped if `ArmourCovers(at)` or `Covered(false)`) and shortages (`Empty: 95`, `Low: 85`, `<50% reserve: 55`, standoff if `Contested`). Dispatches idle `Hauler`, `Ambulance`, `Medic`, and non-escort `ArmoredSupply` carriers (`Warden`/`IFV`/`AFV`). Reloads carriers `< 30` cargo (up to `75%`). Stalled deliveries (`900` ticks no progress) enter `1000`-tick retry backoff.

**Judgment**

The old check treated a truck parked near its assigned stop as making progress even when it could never reach the squad. An empty squad now looks for a meeting point within transfer range. See [the handoff case](#xst-005--an-empty-squad-and-a-truck-waiting-apart).

**Limit**

The commander checks the direct walk against terrain and known danger. A covered detour around a building may exist even when the squad waits.

[Delivery decisions](../Assets/Scripts/Simulation/Commander.cs#L774-L803) · [Meeting point](../Assets/Scripts/Simulation/Commander.cs#L924-L961)

#### CMD-040 · Specialist Posting (`Cover` — Mortars, Batteries, Drones, Snipers, AT)

Idle `Drone`, `Mortar`, `Battery`, or (in Conquest) `Sniper`/`AntiArmor`.

Posts each specialist relative to `Frontier`/`Depot` (Conquest) or `TownChoice(g, true)` (TownControl) for `600` ticks: `Mortar` at `MortarMinimum + SearchRadius + 20 = 165 m` behind town (or `Frontier + back*30`), `Battery` at mid-range `(MinRange+MaxRange)/2`, `Drone` at `anchor + back*16`, `Sniper` at `anchor + side*9`, `AntiArmor` near threatened site or `0.6 * AntiArmorRange = 75 m` from armor.

**Judgment**

Keeps indirect crews and drones off frontline flag capture. Gap: In Conquest, `Mortar` is posted `30 m` behind `Frontier` — if `Frontier` is `stops[2]` (`73%` across map), `30 m` behind may still be inside `MortarMinimum` (`70 m`) of close fighting, and `Sniper` is parked at `anchor + side*9` in open ground without seeking a building or high ground.

**Recommendation**

Check `Strongpoint` / high-elevation cover for `Sniper` in `Cover()`, and place Conquest `Mortar` at least `MortarMinimum + 20` behind active contact/objective.

Test cited (`DecisionChecks.ArtilleryPosts`, `DecisionChecks.Coverage`) · [Commander.cs:2166-2218](../Assets/Scripts/Simulation/Commander.cs#L2166-L2218)

#### CMD-041 · Armored Escort & Support Distribution (`Escort` / `Support` / `Accompany`)

`armour.Count > 0` during assault or idle line holding.

Assigns `primary` escort (`Tank` preferred) to closest assault group and round-robins remaining vehicles across `escorted` groups (`8–12 m` behind with `±8 m` lane spread). Mounted-gun transports (`Warden`/`AFV`) refuse stations where `ArmourCovers(at)`. Holds spare 3rd+ vehicles at `Frontier` during initial direct advance until rally release. In Conquest, AT `hunters` trail `8 m` behind the lead assault squad.

**Judgment**

Prevents vehicle piling and keeps thin-skinned MRAPs out of reported tank fire. Quirk: `Support()` positions tanks `8–12 m` *behind* infantry even though Tank `ArmorRange = 300 m` and `IFV` `AutocannonRange = 200 m` — fine for overwatch, except when infantry enter tight urban streets the tank trails straight into close AT/grenade ambushes (`< 24 m`).

**Recommendation**

Keep Tanks/IFVs at a slightly deeper standoff (`25–40 m` behind lead infantry on open approaches) when supporting an assault.

Test cited (`DecisionChecks.EscortCoverage`, `DecisionChecks.MixedRoster`, `DecisionChecks.TownArmour`) · [Commander.cs:2860-2951](../Assets/Scripts/Simulation/Commander.cs#L2860-L2951)

#### CMD-042 · Bot Action Surface Deficit vs Human Player

Comparing `Directive` (8 values) vs `Request` (39 values).

Bot never issues: `Hold`, `Run`, `Posture`, `Suppress`, `ForceTarget`, `HoldFire`, `OccupyTrench`, `Board`/`Unload`, manual `FireMission`/smoke, `Patrol`/`DroneStrike`, `CallAir`/`Strike`, `HireRunner`, `Sap`, `Help`, or `Priority`. Bot also has no awareness of `FieldBus` and its squads can surrender while human squads cannot (`Skirmish.cs:415`).

**Judgment**

A player can combine direct commands in ways the bot cannot deliberately reproduce. Some actions still occur as independent soldier reactions. The size of the advantage needs match data.

**Recommendation**

Prioritize adding bot access to the highest-impact infantry tools: `OccupyTrench` (for its own trenches!), `Run` (for recalls/defense), `Suppress` (for fire-and-flank `support`), and smoke fire missions on its `Mortar`/`Badger`.

Source inference · [Commander.cs:6](../Assets/Scripts/Simulation/Commander.cs#L6), [BattleOrder.cs:9-16](../Assets/Scripts/BattleOrder.cs#L9-L16)

## Squad orders

A `Section` ([People.cs:1315-1599](../Assets/Scripts/Simulation/People.cs#L1315-L1599), [Skirmish.cs:6-28](../Assets/Scripts/Simulation/Skirmish.cs#L6-L28), [Orders.cs:206-647](../Assets/Scripts/Simulation/Orders.cs#L206-L647)) owns squad-level orders, radio state, formation geometry, overwatch handovers, fire discipline, shared ammo reserve, work/garrison/transport assignments, and specialist state machines.

### Orders and radio delays

#### SEC-001 · HQ → Leader Radio Delay & Channel Contention

Any `Transmit()` or `Call()` sends an order over `Radio.Send`.

Delay = `Max(2, Round((4 + 48 * Min(1, dist/191) + 24 * load) * equipment * service))` ticks, where `load = Strain + 0.72*Fatigue + (Injured ? 0.8 : 0)`, `equipment = 1 / 0.65 / 0.34` (radio tier 0/1/2), `service = 0.61` when `Supported(s)` (near FOB/Relay/FieldBus/FieldStation). Serialized per section by `FreeChannel` (`+5 - Radio` ticks). Worst case (unsupported, far, pinned + exhausted + injured, tier 0): `~110` ticks (`5.5 s`).

**Judgment**

Gives radio infrastructure, forward bases, and relays tangible mechanical value rather than passive buffs.

**Recommendation**

Preserve this behavior.

Test cited (`RadioChecks`, `FactionChecks.Reports`) · [CommandPost.cs:596-620](../Assets/Scripts/Simulation/CommandPost.cs#L596-L620)

#### SEC-002 · Leader → Member Local Order Propagation (`Radio.Local`)

Leader accepts a move/garrison/trench order. Non-leader slots receive via `Local()`.

Each follower receives the order after `1 + (2 + (slot*13 + key*7 + serial*3) % 17) / (Radio + 1)` ticks (`2–19` ticks at tier 0. `1–7` at tier 2). Cancelled silently if `s.LastOrder != serial` or `p.LastOrder >= serial` before delivery.

**Judgment**

Produces natural staggered squad start-ups instead of robotic lockstep pivoting.

**Recommendation**

Preserve this behavior.

Test cited (`FieldChecks.UnitOrders`, `FieldChecks.SupersededOrders`) · [CommandPost.cs:718-729](../Assets/Scripts/Simulation/CommandPost.cs#L718-L729), [Orders.cs:379-396](../Assets/Scripts/Simulation/Orders.cs#L379-L396)

#### SEC-003 · Order Supersession & Refusal Preservation (`ReceiveOrder`)

A second order is issued while the first is still on the air, OR the arriving order is impossible (cancelled job, collapsed building, leader immobile).

`serial != record.Issued` drops stale in-flight orders silently. On refusal (`!possible`), updates `LastReceived = serial` (acknowledging receipt) and sends `OrderReply.Refused` without advancing `s.LastOrder` or overwriting `s.Accepted`, preserving the previous active assignment. Superseded `TrenchPosts` remain reserved in `SupersededPosts` until a later roll call confirms delivery/expiry.

**Judgment**

Eliminates "spam-clicking broke my unit's old order" and prevents double-booking trench slots during radio lag.

**Recommendation**

Preserve this behavior.

Test cited (`FieldChecks.SupersededOrders`, `BehaviorChecks.SupportOrders`) · [Orders.cs:241-263](../Assets/Scripts/Simulation/Orders.cs#L241-L263), [CommandPost.cs:362-366](../Assets/Scripts/Simulation/CommandPost.cs#L362-L366)

#### SEC-004 · Duplicate Move Deduplication vs Order Queue Reset

Player issues `Move()` with identical destination, `run`, and `arrival` while `team.AwaitingOrder(g)` is true.

Returns `true` without re-transmitting, preventing repeated clicks from resetting the radio delay. Once delivered (even if reply roll call is still in flight), allows retry.

**Judgment**

Great UX polish for players who double-click move commands under radio delay.

**Recommendation**

Preserve this behavior.

Source inference · [Orders.cs:88-96](../Assets/Scripts/Simulation/Orders.cs#L88-L96)

#### SEC-005 · Instant Local Execution of Fire Control, Posture, Suppression & Drone Micro

Player invokes `ForceTarget`, `HoldFire`, `FireAtWill`, `ToggleSuppression`, `SetPosture`, `SetPatrol`, or `OrderDive`.

Mutates `Section` directly on the same tick with zero `Radio.Send` latency, no `Issued` increment, and no leader-health check (except `Orderable(g)`). Even cancels indoor watch rounds immediately (`CancelWatch`).

**Judgment**

Contradiction (C-05): Breaks Holdfast's signature radio-delay friction specifically on the highest-leverage micro controls. A player can instantaneously snap a squad prone or hold/focus fire across the whole map during a firefight while movement takes 1–5 seconds.

**Recommendation**

Route `DirectFire`/`ToggleSuppression`/`SetPosture` through a fast radio hop (or at minimum local leader delay) — or if instant toggles are intentional for responsiveness, explicitly document the boundary in `MANUAL.md`.

Test cited (`BehaviorChecks.FireOrders`, `BehaviorChecks.SuppressiveFire`) · [Orders.cs:102-185](../Assets/Scripts/Simulation/Orders.cs#L102-L185), [Drone.cs:66-105](../Assets/Scripts/Simulation/Drone.cs#L66-L105)

#### SEC-006 · Destination Spacing Around Friendly Squads (`Alongside`)

Move order arrives (`posts == null && purpose != MovePurpose.Board`). Another active friendly unit's `Destination` is within `Size(s) + Size(other)` (`5.2–7.0 m`).

Searches 4 concentric rings (`6*ring` points per ring) for a free passable spot so two squads ordered to the same point form up side-by-side rather than overlapping.

**Judgment**

Eliminates multi-squad destination clumping automatically.

**Recommendation**

Preserve this behavior.

Test cited (`FieldChecks.CrowdedPoint`) · [Orders.cs:617-647](../Assets/Scripts/Simulation/Orders.cs#L617-L647)

### Marching, formations and overwatch

#### SEC-007 · March Formation Offsets & Uncrossing (`AssignMarch` / `UncrossMarch`)

Foot section (`Party < 0`) receives a `Move` order (`posts == null` or `posts.Length > 1`).

Leader takes `at` (`MarchOffset = 0`). Ranks 1–5 form a loose staggered wedge/echelon (`±2.1 m` at `-1.2 m`, `±3.45 m` at `-3.45 m`, center rear at `-4.45 m`), widened by `1 + 0.36 * s.Spacing` (which jumps `+0.25` per nearby blast `< 25 m` and decays over 180 s). Blocked spots spiral out in 32 checks (`>= 1.8 m` apart). `UncrossMarch` swaps pairwise goals (or trench-floor arc positions for bent trenches) so squadmates don't crisscross paths.

**Judgment**

Produces organic, non-grid infantry formations that naturally disperse under artillery fire (`Spacing`).

**Recommendation**

Preserve this behavior.

Test cited (`FieldChecks.Formation`, `CohesionChecks.TrenchShift`) · [Orders.cs:424-557](../Assets/Scripts/Simulation/Orders.cs#L424-L557)

#### SEC-008 · March Cohesion & Wing Pacing (`PrepareMarch`)

Walking squad on march (`OnMarch && !Overwatch`). At least one `Marching` member.

Snapshots `guide` (first `Marching` member). Computes each member's `Lag` and lateral `MarchSide` correction relative to `guide` when aligned (`Dot > 0.72`, `< 24 m` away, open segment ahead). Front walkers slow up to `-44%` (`check`) to wait for the rear while stragglers speed up to `+32%`, without stopping for a truly separated member.

**Judgment**

Keeps squads walking together as a recognizable unit instead of stretching into a 100 m single-file conga line.

**Recommendation**

Preserve this behavior.

Test cited (`FieldChecks.Movement`, `CohesionChecks.MarchSurface`) · [Movement.cs:1096-1146](../Assets/Scripts/Simulation/Movement.cs#L1096-L1146), [Movement.cs:2435-2448](../Assets/Scripts/Simulation/Movement.cs#L2435-L2448)

#### SEC-009 · Dynamic March Surface Preference (`GroundFor` / `PreferredGround`)

Marching foot section re-evaluates every `9–12` ticks (`NextGroundCheck`).

Chooses `Cover` if any desk contact `< 240` ticks is within `45 m`, OR any own/nearby friendly (`< 32 m`) is `UnderFire`/`HasNews`/`Target != null` (sticky for `CautiousUntil = Ticks + 60`). Chooses `Road` (`+12%` speed bonus + parallel road-join lookahead on legs `>= 48 m`) if another friendly is within `24 m` (`supported`). Otherwise `Direct`. `MarchHeading` biases the leg up to `±5.1 m` toward roads or walls/cover.

**Judgment**

Very cool: squads naturally take roads in the rear and hug walls/hedges near the front. Quirk: A lone squad walking through safe rear territory with all members `< 24 m` from leader gets `supported = true` (line 484: `p != leader && gap < 24`), so a multi-member squad uses `Road` while a solo survivor uses `Direct`. Also `45 m` contact radius in `GroundFor` is tiny compared to `125 m` rifle range.

**Recommendation**

Raise the `GroundFor` desk-contact caution radius from `45 m` to `~90–125 m` so squads hug cover as they enter rifle reach, not only at close quarters.

Test cited (`CohesionChecks.MarchSurface`) · [Skirmish.cs:470-520](../Assets/Scripts/Simulation/Skirmish.cs#L470-L520), [Movement.cs:1853-1927](../Assets/Scripts/Simulation/Movement.cs#L1853-L1927)

#### SEC-010 · Automatic Overwatch & Alternating Bounding (`March` / `Overwatch`)

`Line` or `Guard` squad on a non-run march (`RunOrder != LastOrder`), `mobile >= 4`, both odd and even slot halves have a `CanBound` walker (`movingHalves == 3`), and any member saw an enemy `< 60` ticks ago or has `Strain > 0.3`.

Splits squad by `Slot % 2`: `Covering` half crouches/halts (`Brace`), watches threat, freezes congestion timers, while the other half sprints (`rushing = true` if `tick < alarmUntil`). Hands over every `54–76` ticks (`2.7–3.8 s`), starting with whichever half already has `CanShoot`. Disabled immediately when `< 4` mobile, one half stops, or `RunOrder` is active.

**Judgment**

Looks awesome and tactically authentic. Interaction flaw: Look at `Movement.cs:2394`: the moving half only sprints (`rushing = true`) if `tick < alarmUntil`. Because `Sighting.CloseTo` is `60 m`, an enemy spotted at `61–125 m` sets `alert = true` in `March()` (`p.Seen` `< 60` ticks) — turning `Overwatch` ON — while `alarmUntil` stays `0` until shots land. Result: half the squad halts to cover while the other half casually walks at normal speed for 3 seconds at a time, cutting march speed in half under distant observation.

**Recommendation**

Either require `alarmUntil` / `UnderFire` / `< 80 m` to engage `Overwatch`, or set `rushing = true` whenever `Team.Overwatch && CanBound` regardless of `alarmUntil`.

Test cited (`FieldChecks.Bounding`, `BehaviorChecks.OpenGround`) · [Skirmish.cs:521-546](../Assets/Scripts/Simulation/Skirmish.cs#L521-L546), [Movement.cs:1990-1993](../Assets/Scripts/Simulation/Movement.cs#L1990-L1993), [Movement.cs:2229-2234](../Assets/Scripts/Simulation/Movement.cs#L2229-L2234)

#### SEC-011 · Injured-Walker Pace Escort (`PaceEscort`)

Marching squad (`!Overwatch`, no work/garrison), fit member near an injured squadmate (`<= 10 m`, `12 m` for `Guard`), aligned legs (`Dot >= 0.8`), `> 7 m` from goal, no fire/news.

Picks one fit volunteer (preferring `Kind` → `Steady`, avoiding `Leader`, checks every `32–40` ticks) and caps their `Headway` down to `0.51` whenever `> 1.5 m` ahead of the injured teammate.

**Judgment**

Wonderful human touch that keeps wounded walkers from being completely abandoned on quiet marches.

**Recommendation**

Preserve this behavior.

Test cited (`BehaviorChecks.Escort`) · [People.cs:1457-1505](../Assets/Scripts/Simulation/People.cs#L1457-L1505)

#### SEC-012 · Straggler Regroup & Catch-Up (`Regroup`)

Every `40` ticks (`(tick + Key) % 40 == 0`), `OnMarch`, `!UnderFire`, `!HasNews` (unless `TrenchDuty`), clear of vehicles (`HullGap >= 36`), `!Overwatch`.

If walking and `> 12 m` from `Goal` while `Leader` has already arrived, gets `catchUpUntil = tick + 40` (`1.25x` pace boost). If stopped `> 5 m` from `Goal` (or not `AtTrench`), retries `Route(Goal)` once every `100–116` ticks. If `Goal` is permanently unreachable (not `TrenchDuty`), moves once (`regrouped = true`) to a clear spot `2 m` beside a settled peer.

**Judgment**

Heals accidental squad splits caused by walls, wire, or temporary cover stops.

**Recommendation**

Preserve this behavior.

Test cited (`BehaviorChecks.Recovery`) · [Movement.cs:1340-1393](../Assets/Scripts/Simulation/Movement.cs#L1340-L1393), [People.cs:1297-1299](../Assets/Scripts/Simulation/People.cs#L1297-L1299)

#### SEC-013 · Rear Watch & Ambient Smoke Breaks (`WatchStep` / `BreakStep`)

Quiet multi-member squad (`!Overwatch`, no work/garrison/trench).

`WatchStep`: assigns the furthest-back undisturbed member (`RearWatch`) to glance behind the formation (`DisplayFacing`, cosmetic only). `BreakStep`: after `600–1080` quiet ticks (`30–54 s`), rotates one fit standing member to light a smoke for `360` ticks (`18 s`, cooldown `90+ s`). Zero gameplay/RNG side effects.

**Judgment**

Pure visual soul without polluting simulation determinism.

**Recommendation**

Preserve this behavior.

Test cited (`InfantryChecks.SmokeBreaks`) · [People.cs:1379-1455](../Assets/Scripts/Simulation/People.cs#L1379-L1455)

#### SEC-014 · Retreat / Rescued Party (`Party >= 0`) Isolated Behavior

Rescue/evacuee party (`Party >= 0`, 3 members, slot 1 starts `Injured`, starts `Isolated = true`).

Treated as `Duty.Returning` on moves, exempt from `ConditionStep` cover-seeking and `Surrender`, lowest targeting priority (`rank = 5` for armor, `priority = 6` for infantry), excluded from Town capture (`Town.CanHold`), and excluded from `Commander` combat rosters.

**Judgment**

Cleanly separates non-combat rescue parties from fighting squads.

**Recommendation**

Preserve this behavior.

Test cited (`FieldChecks.Rescue`) · [People.cs:280,652,1110,1530,1550](../Assets/Scripts/Simulation/People.cs#L1530-L1551), [Combat.cs:1065,1076](../Assets/Scripts/Simulation/Combat.cs#L1065-L1076)

### Suppression and priority targets

#### SEC-015 · Voluntary Automatic Suppression Handover (`ShouldSuppress` / `Willingness`)

`Line` or `Guard` squad (`CanSuppress`), no `ForcedTarget`, not `Pinned`, enemy is `Human`, at least one *other* teammate is `UnderPressure` (`Strain >= 0.25`) OR shooter is `Covering`, shooter is `!Exhausted && Strain < RestThreshold`.

At most one squadmate volunteers at a time (highest `Willingness = RestThreshold - Strain - 0.25 * recent`. Skips if anyone else is `Suppressing(tick)`). Fires `FireMode.Suppress` (`5` rifle / `12` MG rounds, `0.2x` hit chance, `0.42` direct + `0.29` area suppression). If currently mid-`Dump`, breaks burst first (`600ada0c`).

**Judgment**

Brilliant emergent infantry teamwork: one squadmate automatically pins the threat while pressured buddies recover or bound.

**Recommendation**

Note that in `Combat.cs:932`, if a soldier is on an emplacement (`mount != null`), the check `(mount == null || member.Emplacement != mount)` lets *two* people on the *same* emplacement pass (only one can fire the shared gun anyway), while blocking a second emplacement in the same squad. Fine in practice since a squad only has one fixed gun, but worth noting.

Test cited (`BehaviorChecks.SuppressionVolunteers`, `BehaviorChecks.SuppressiveFire`) · [Combat.cs:910-951](../Assets/Scripts/Simulation/Combat.cs#L910-L951), [Combat.cs:1934-1939](../Assets/Scripts/Simulation/Combat.cs#L1934-L1939)

#### SEC-016 · Explicit Ordered Suppressive Fire (`ToggleSuppression`)

Human toggles Suppress on `Line`/`Guard` selection.

Clears `HoldFire` and `ForcedTarget`, sets `SuppressionOrdered = true`. Every squadmate switches to `FireMode.Suppress`, restricts targeting exclusively to `Human` targets (`CanEngage` line 1038), and disables grenades (`CanThrow` line 1006).

**Judgment**

Strong player tactical lever for fixing enemy infantry in place. Gap: AI never uses it. Also persists indefinitely until player manually toggles it off (even across new move/garrison orders, burning through ammo at 5–12 rounds per burst!).

**Recommendation**

Consider auto-clearing `SuppressionOrdered` on a fresh `Run` or `Move` order far from contact, or show a high-visibility HUD badge so players don't forget it on.

Test cited (`BehaviorChecks.SuppressiveFire`) · [Orders.cs:146-173](../Assets/Scripts/Simulation/Orders.cs#L146-L173), [Combat.cs:922,1006,1038](../Assets/Scripts/Simulation/Combat.cs#L922-L923)

#### SEC-017 · Forced Priority Target (`ForceTarget`) & Auto-Release

Player right-clicks a visible enemy key with compatible armed units.

A compatible priority target clears Hold Fire and manual suppression. The contact update refreshes its sighting from a visible mobile enemy. A visible incapacitation, a surrender report or a stale sighting (85 ticks) can release the priority. The target cannot be tracked by its current hidden position.

**Judgment**

Clean anti-cheat tracking (uses team's `GroundContacts`, never raw positions). Subtle trap: Issuing a `Move` or `Garrison` order silently clears `ForcedTarget` (`Orders.cs:226`), even though `Skirmish.cs:14` says `"Fire discipline is independent of route, stance and garrison orders"`.

**Recommendation**

Either preserve `ForcedTarget` on `Move`/`Garrison` orders (matching the comment) or update the comment & HUD feedback so players expect a move to release target lock.

Test cited (`BehaviorChecks.FireOrders`, `FieldChecks.Surrender`) · [Orders.cs:116-144](../Assets/Scripts/Simulation/Orders.cs#L116-L144), [Combat.cs:1820-1828](../Assets/Scripts/Simulation/Combat.cs#L1820-L1828), [Combat.cs:1036](../Assets/Scripts/Simulation/Combat.cs#L1036)

#### SEC-018 · Hold Fire (`HoldFire`) & Fire-Mission Auto-Release (`ResumeOnMission`)

Player toggles `HoldFire` on armed units.

Prevents acquiring/keeping any target (`CanEngage` returns `false`) and stops automatic/ordered mortar/battery fire (`CanFireMortar` returns `false`), while keeping full observation and radio reporting active. Ordering a manual `FireMission` while on `HoldFire` sets `ResumeOnMission = true`, releasing `HoldFire` upon radio delivery (unless a newer `DirectFire` intervened).

**Judgment**

Allows clean ambushes without blinding scouting.

**Recommendation**

Preserve this behavior.

Test cited (`BehaviorChecks.FireOrders`, `BehaviorChecks.SupportOrders`) · [Orders.cs:108-144](../Assets/Scripts/Simulation/Orders.cs#L108-L144), [Orders.cs:227](../Assets/Scripts/Simulation/Orders.cs#L227), [Mortars.cs:276](../Assets/Scripts/Simulation/Mortars.cs#L276)

#### SEC-019 · Mortar/Drone Crew Self-Defense vs Primary Duty Suppression

`Mortar` crew with laid tube + active `Mission`, or `Drone` leader while `Flight > 0`.

`CanShoot` blocks rifles (`40 m` self-defense reach) while actively serving a mortar mission (`Serving && Mission != null && CanFireMortar`) or piloting an airborne drone (`Flight > 0 && Leader == this`). A player `ForceTarget` overrides `CanFireMortar`, switching the mortar crew from tube to rifles without losing the mission.

**Judgment**

Thoughtful edge-case handling — lets players defend a mortar crew at close range without discarding a ranged fire mission.

**Recommendation**

Note: While a Drone is airborne (`Flight > 0`), the *second* crew member (`Slot == 1`) CAN still shoot self-defense rifles (`40 m`) to protect the operator (`Leader`). Good design.

Test cited (`BehaviorChecks.FireOrders`) · [Combat.cs:800-804](../Assets/Scripts/Simulation/Combat.cs#L800-L804), [BehaviorChecks.cs:289-300](../Assets/Editor/BehaviorChecks.cs#L289-L300)

### Specialist teams

#### SEC-020 · Infantry 60 mm Mortar — Lay, Traverse, Spotting & Fire for Effect

Stationary `Role.Mortar` (`70–750 m`, `18` rounds / `8` stores each, `30 s` lay scaled by `3 / crew`, can fire from inside an `Outpost` ring `InRing`).

Takes `Stations` around `Baseplate`. Fires adjusting rounds (`Effect = false`) with persistent lay error (`uncertainty = 1 + 0.001*r` ordered, `7 + 0.006*r` auto) until an observer sees a burst (`Observed`) within `MortarAccuracy = 20 m` (or 6 adjustments), correcting `Offset` each round, then fires `6` FFE rounds (`EffectInterval = 48..59` ticks). Manual orders go straight to unobserved FFE if the first spotting round isn't seen. Automatic missions cancel after 2 unobserved misses. Any traverse `> 3°` costs `30 + 1.5*swing` ticks and repositions crew. Moving packs the tube and cancels the mission.

**Judgment**

Authentic artillery feel with real observed spotting corrections. Quirk: Automatic targeting (`MortarTarget`, line 815) skips `Armored`, `Medic`, and `Ambulance`, and requires `!Near(c.position, side, DangerClose = 45 m)` — checked against live friendly positions (`Near()`), even though enemy contact locations come from delayed reports.

**Recommendation**

Document that friendly-proximity safety (`Near()`) uses live unit coordinates (reasonable safety guard against frustrating teamkills) or add a slight commander-side warning when a player's manual mission is danger-close (already exposed via `MissionDanger`).

Test cited (`FieldChecks.Mortars`, `BehaviorChecks.SupportRoles`, `BehaviorChecks.MortarCrews`) · [Mortars.cs:124-128,535-750](../Assets/Scripts/Simulation/Mortars.cs#L535-L750)

#### SEC-021 · Mortar & Battery Smoke Screens (`CanScreen`)

Player orders smoke mission on `Mortar` (3 rounds) or `Badger M81` (4 rounds, 2x fire rate `24` ticks, auto-packs after screen).

Immediate `Effect = true` (no spotting round), distributes bursts laterally `6 m` apart (`ScreenPoint`) perpendicular to bearing, spawning `SmokeCloud`s (`Battlefield.AddSmoke`).

**Judgment**

High-skill tactical tool for masking advances — completely unused by AI.

**Recommendation**

Give `Commander` a smoke-screen mission trigger for `Mortar`/`Badger` ahead of `Advance`/`Flank` breach phases when enemy MGs/windows are reported.

Test cited (`FieldChecks.MobileFire`, `FieldChecks.SwitchBadgerRounds`) · [Company.cs:85](../Assets/Scripts/Simulation/Company.cs#L85), [Mortars.cs:233-240,434-436,482-532](../Assets/Scripts/Simulation/Mortars.cs#L482-L532)

#### SEC-022 · Self-Propelled & Rocket Batteries (`Badger`, `Sokol`, `Branik`, `Katyusha`)

Stationary battery outside `PackUntil`, `CanFireMortar`, target within `[MinRange, MaxRange]` (`90–440`, `230–450`, `215–435`, `240–410`).

Sets up (`SetTicks = 7–18 s`), locks `MountFacing` (`±90°` Badger, `±25°` others. Exceeding arc forces full pack + re-lay!). Fires faction volley (`4` Badger, `3` Sokol, `4` Branik in 2 road-straddling pairs, `16` Katyusha across `64 × 32 m` pattern) with range-scaled scatter (`BatterySpread`). Enforces chassis-owned `VolleyReset` (`35–150 s`) so retargeting or resupply cannot reset cooldown. Auto-fire requires cluster score `>= 1.5` (`>= 2.5` for Katyusha).

**Judgment**

Distinct, punchy faction artillery identities with clean anti-exploit volley timers.

**Recommendation**

Preserve this behavior.

Test cited (`BalanceChecks.Batteries`, `BalanceChecks.BatteryPressure`, `FieldChecks.MobileFire`, `FieldChecks.BreakSalvo`) · [Company.cs:76-105](../Assets/Scripts/Simulation/Company.cs#L76-L105), [Mortars.cs:439-533](../Assets/Scripts/Simulation/Mortars.cs#L439-L533)

#### SEC-023 · Drone Team — Launch, Local Orbit, Patrol, Hover & Kamikaze Dive

`Role.Drone` (2 soldiers). `CanScout`: every mobile member is `Waiting`, not in building, not moving, has team order, and `>= 1` non-pinned/non-diving operator.

Launches over `3 s` (`DroneTransferSeconds`) to `14 m` altitude, orbits `42 m` around team (`DroneRadius = 144 m` sight, sees open units and roof posts only, never indoor windows), reports 1 contact/sec to `CommandPost` (preferring unseen contacts first). Player can send `Orbit`/`Hover` up to `DroneLink = 180 m` or spend `75` supplies to `OrderDive` (12 s max, `Rocket` blast, `60 s` refit. Freezes aim if feed lost, cannot strike `ProtectedYard` or `Medic`/`Ambulance`). Moving/pinning both operators recalls drone home first before descending.

**Judgment**

Super crisp recon + precision-strike specialist. Gap: AI drones NEVER use `SetPatrol` or `OrderDive` — they only ever orbit `42 m` around their `Cover()` posting (`anchor + back*16`).

**Recommendation**

Teach `Commander` to `SetPatrol` its drone over contested towns / unprobed objectives (within `DroneLink = 180 m`) instead of orbiting passively behind the line.

Test cited (`BehaviorChecks.SupportSafety`) · [Drone.cs:19-265](../Assets/Scripts/Simulation/Drone.cs#L19-L265)

#### SEC-024 · Marksman Team (`Role.Sniper` — 1 Marksman + 1 Rifleman)

Slot 0 is `Role.Sniper` (`Sight = 220`, `Range = 200`, `sightScale = 0.42`, `settle = 8`, `RifleFocus = 1`, `10`-round mag, `3 s` reload). Slot 1 is `Role.Line` (`Sight = 170` because `Team.Role == Sniper`, `Range = 125`).

Slot 0 prioritizes enemy `Gunner`/`Spotter`/`Sniper`/`Guard`/`AntiArmor` (`0.35x` score), inflicts massive direct suppression (`0.80` on hit, `0.46` on miss — pinning exposed infantry in 1–2 shots!), and fires `FollowUp` (2 rounds) `< 18 m` or `Measured` (1 round) beyond. Slot 1 acts as spotter (`Sight = 170`!) and close escort.

**Judgment**

Spotter + sniper pairing feels awesome. Quirk: Because `Team.Members == 2`, losing 1 member drops `Present == 1`, making the lone survivor unable to capture Town blocks (`OnPost`/`Town.Sample` require `>= 2` fit members) AND unable to be replaced if the body isn't recovered (`C-08`).

**Recommendation**

Consider allowing a lone sniper to still contest/guard or improving replacement rules (`C-08`).

Test cited (`BalanceChecks.Counters`, `BehaviorChecks.InfantryBursts`, `BehaviorChecks.MovingFire`) · [Company.cs:119,173](../Assets/Scripts/Simulation/Company.cs#L119), [Combat.cs:769-793,857,1079-1080,2169-2197,2438-2440](../Assets/Scripts/Simulation/Combat.cs#L769-L793)

#### SEC-025 · Anti-Armor Team (`Role.AntiArmor` — Launcher + Gunner + Rifleman)

Slot 0: `AntiArmor` (`Launcher`, `8` rockets, `6` stores each, `AntiArmorEffective = 75`, `AntiArmorRange = 125`, `DirectWeapon` = `!enemy.Human` only, `KneelTicks = 12`, `5 s` reload). Slot 1: `Guard` (`GunRange = 150`). Slot 2: `Line` (`RifleRange = 125`).

Slot 0 targets armored vehicles before soft trucks (`rangeSquared + 1`), kneels 12 ticks before launch, startles teammates within `4 m`, then triggers `fallBackAt = tick + 5` (`BreakAdvance`). Slots 1–2 cover against enemy infantry (`TeamRoles`). If Slot 0 dies, leadership shifts to Slot 1 without transferring the launcher (`Member(slot)` is slot-bound).

**Judgment**

The gunner and rifleman can still fight after the launcher is lost. The commander needs to distinguish a mobile team from an available launcher. A surviving launcher may also resume an exposed position after firing. See XST-003.

**Recommendation**

Watch the launcher through the end of its rest. Check the remaining team’s assignment after losing the launcher and after a replacement joins.

Test cited (`BehaviorChecks.TeamRoles`, `BehaviorChecks.MovingFire`, `BalanceChecks.Counters`) · [Company.cs:116-117,168](../Assets/Scripts/Simulation/Company.cs#L116-L117), [Combat.cs:778,850,861-870,1011,1072-1073](../Assets/Scripts/Simulation/Combat.cs#L1011)

#### SEC-026 · Gunner Team (`Role.Guard` — 2 MGs + 3 Riflemen)

Slots 0 & 3 are `Role.Guard` (`Sight = 160`, `GunRange = 150`, `60`-round belt, `5 s` reload, `7`-round close / `3`-round distant `> 45 m` bursts, `Grazing` 5-round burst on moving targets `> 45 m`). Slots 1, 2, 4 are `Role.Line` (`125 m`).

MGs prioritize moving exposed infantry (`0.45x` score), build `GuardFocus` from `0.26 → 0.62` over `50` ticks of holding a target, and deal `0.21` area suppression per round.

**Judgment**

A gunner can cover a lane from a trench or building. At a window each duck resets the aim timer, which may keep a gunner under pressure near the minimum focus of 0.26 for several bursts. The duration has not been measured.

**Recommendation**

Compare aim ticks and hits per round for the same gunner at a window and in a trench, with and without pressure.

Test cited (`BehaviorChecks.InfantryBursts`, `BehaviorChecks.FireDiscipline`, `BalanceChecks.Counters`) · [Company.cs:118,162](../Assets/Scripts/Simulation/Company.cs#L118), [Combat.cs:649,770-793,808,1081-1082](../Assets/Scripts/Simulation/Combat.cs#L1081-L1082)

#### SEC-027 · Medic Team (`Role.Medic` — 3 Medics)

3 fit soldiers with `40 m` self-defense rifles, `2x` treatment speed (`4 s` vs `8 s`), immune to `Pinned` & `Strain` checks during aid (`AvailableForAid`, `Step:1255`), only role able to recover `Dead` bodies (`< 12 m`, `!UnderFire`) and evacuate `Unable` casualties to Clinics/FOBs (`Evacuation`).

Lowest enemy targeting priority (`priority = 2` infantry, `rank = 4` armor, forbidden for Drone/Reaper strikes & auto-mortars). Can intercept `Unable` casualties while walking (`Dot >= 0`), but cannot intercept `Injured` or `Dead` while walking (`People.cs:672`).

**Judgment**

Heroic, readable battlefield triage. Gap: If ordered to walk past an `Injured` soldier (not yet `Unable`), medics ignore them unless they halt first.

**Recommendation**

Allow idle/moving medics arriving within `4 m` of an `Injured` stationary casualty to pause and tend if `!UnderFire`.

Test cited (`BehaviorChecks.Triage`, `BehaviorChecks.TrenchCare`, `BehaviorChecks.ClosedCare`, `BehaviorChecks.QueuedCarry`) · [Company.cs:160](../Assets/Scripts/Simulation/Company.cs#L160), [People.cs:651-996](../Assets/Scripts/Simulation/People.cs#L651-L996), [Combat.cs:791](../Assets/Scripts/Simulation/Combat.cs#L791)

### Garrisons, gun crews and transport

#### SEC-028 · Building Garrisoning, Overflow & Floor Evacuation (`Garrison` / `Evacuate` / `Collapse`)

Infantry ordered to `Garrison(g, b)`.

Leader reserves a post (`Reserve()`), checks door reachability (`DoorReachSquared = 2.6`), then sends `Local` orders to squadmates. Overflow members (`Post < 0`) pick cover spots around the sheltered side of the building (`Outside()`, `> 2 m` from door) and retry every `20–26` ticks. Leaving a building ejects immobile casualties to the door (`Evacuate`). Building collapse ejects everyone inside (`Eject`), cancels work/outpost requests, and converts footprint to `Rubble`.

**Judgment**

Robust handling of full houses, mixed squads, and collapses.

**Recommendation**

Preserve this behavior.

Test cited (`FieldChecks.Buildings`, `FieldChecks.CollapseWithOverflow`, `BuildingChecks.GarrisonSpacing`) · [Orders.cs:319-334](../Assets/Scripts/Simulation/Orders.cs#L319-L334), [Structures.cs:1098-1140,1212-1216,1446-1474](../Assets/Scripts/Simulation/Structures.cs#L1098-L1140)

#### SEC-029 · Emplaced Crew-Works & Auto-Crewing (`Crews.cs`)

Standing `MGNest` (3 seats), `Bunker` (5 seats, central fixed gun on slit 1), or AI `Outpost` (12 seats).

Reviews 1 crew-work per tick (`crewCursor`). If unmanned and `Auto == true`, borrows nearest idle non-medic, non-posted human squad within `CrewReach = 110 m` whose last order was `>= 1200` ticks (60 s) ago and passes `planner.CanSpare()` (respecting `CrewOverflow` in TownControl). For player Outposts, uses explicit `PostRoster` / `StaffRequest` production orders instead of borrowing field squads.

**Judgment**

Prevents auto-crew from stealing freshly ordered squads while keeping bunkers manned.

**Recommendation**

Preserve this behavior.

Test cited (`BuildingChecks.Manned`, `BuildingChecks.Remanned`, `BuildingChecks.StaffingOrders`) · [Crews.cs:16-260](../Assets/Scripts/Simulation/Crews.cs#L16-L260)

#### SEC-030 · Outpost Trench Ring Duties & Shared Belt (`Outposts` / `GunPost`)

Squads posted inside a friendly `Outpost` (12 ring seats) or `MGNest`/`Bunker`.

Outpost assigns `PostDuty` per person up to caps (`2 Gunner`, `3 Soldier`, `1 Observer`, `1 Runner`. `Guard`/`AntiArmor` fill `Gunner` first, others fill `Observer` first. `AntiArmor` slot 0 never becomes `Gunner`). `Gunner` gets `FixedGunRange = 200 m` and `Sight = 200 m`. `Observer` (`Spotter`) gets `+22 m` sight, `1`-tick local contact relay, `16`-tick broadcast cadence, and halved radio delay. MGNest/Bunker share one `GunBelt` across crew relief (`HasFixedGun`). Outpost consumes `(manned + 2) / 3` stores every `15 s` (`300` ticks) for rations/medical upkeep.

**Judgment**

Gives Outposts rich garrison roles (`Spotter` + `Gunner` + ring mortar firing) and meaningful logistics upkeep.

**Recommendation**

Preserve this behavior.

Test cited (`BuildingChecks.PostRing`, `BuildingChecks.GunFires`, `BuildingChecks.Station`) · [Network.cs:810-850](../Assets/Scripts/Simulation/Network.cs#L810-L850), [Structures.cs:12-13,204-217](../Assets/Scripts/Simulation/Structures.cs#L204-L217)

#### SEC-031 · Outpost Radio Jamming & Foot Runners (`HireRunner` / `Errand` / `RunnerPath`)

Outpost beyond `RadioReach = 150 m` of any FOB/Relay/FieldStation OR within `10 m` of a blast (`Jam(post, 45 s)`).

Radio reports fail. If player hired a `Runner` (`40` supplies, `1` person, `Speed = 3.15 * 1.22`), the runner walks reports/supplies (`RunnerLoad = 60`, `RunnerReach = 260 m`) to/from the best safe FOB/Depot, automatically using connected trench corridors (`RunnerPath`, weighting exposed ground `2x` vs trench floor) and dodging contested sites. If the outpost falls, a surviving runner returns cargo to a friendly shelf and refunds `+1 personnel` (`LooseCarry`).

**Judgment**

One of the coolest logistics details in any RTS. Gap: AI never hires runners (`CMD-042`), so jammed AI outposts go dark until the 45 s jam expires.

**Recommendation**

Allow `Commander` to hire a runner on any remote outpost beyond `RadioReach` (`150 m`).

Test cited (`CohesionChecks.RunnerTrip`, `SupplyChecks`) · [Network.cs:500-511,785-1069](../Assets/Scripts/Simulation/Network.cs#L500-L511), [TrenchLinks.cs:397-447](../Assets/Scripts/Simulation/TrenchLinks.cs#L397-L447)

#### SEC-032 · Troop Transport Boarding (`Board` / `ApproachTransport`)

Right-clicking a friendly transport reserves seats for each whole squad that fits (`Warden`/`AFV` 6, `IFV` 8, `Hauler` 12, `Ambulance` 4, `FieldBus` 18). Squads share one halt order and wait in cover while the driver stops moving or turning. Pickup cannot interrupt a supply run in motion, evacuation or unloading. A parked supply truck keeps its route.

Squads with `Unable` members or active casualty care cannot board. Once the driver stops, the squad approaches `TransportDoor`. The leader must be within `1.6 m`, all members within `8 m` with clear paths, the drone grounded (`Flight == 0`), and the vehicle stationary within `6 m` of the approach point. A new departure order or a casualty needing care cancels pickup. Boarding calls `StandDown`, clears `InTrench` and `Sheltered`, sets `squad.Riding = vehicle` and suspends `StepSection` while riding.

**Judgment**

Clean, physically grounded embarkation with no teleporting from across the map. Gap: AI never boards transports (`CMD-042`).

**Recommendation**

Keep boarding rules. Eventually teach AI mechanized pushes (`Warden`/`IFV` carrying `Line` to distant towns).

Test cited (`VehicleChecks`) · [Transport.cs:30-206](../Assets/Scripts/Simulation/Transport.cs#L30-L206)

#### SEC-033 · Troop Transport Unloading & Emergency Bailout (`Unload` / `Dismount`)

Player orders `Unload(vehicle)` (parked), OR carrier is destroyed (`Wiped || !Leader.Mobile`).

`Dismount` finds complete `ExitSpots` for all living passengers, adds them to `Routes.Landings` (preventing spawns on top of them), places each soldier facing outward, sets `Accepted = Hold`, and on emergency bailout applies `Suppress(vehicle.Position, 1.0f)` (immediately pinning/alerting passengers!). If no exit spots exist on normal unload, reports `OrderReply.Unreachable`.

**Judgment**

Edge bug on emergency bailout: If `carrier` is destroyed in a tight spot where `ExitSpots(..., emergency: true)` returns `false`, `Dismount` returns `false`, `squad.Riding` stays set to the dead `carrier`, and `MovePassengers` retries every tick — leaving the passengers trapped invisible inside a burning wreck until the wreck expires (`75 s`) or nearby obstacles move.

**Recommendation**

On `emergency == true`, if `ExitSpots` fails, fall back to `Map.Routes.Nearest(carrier.Position, Travel.Foot, out spot, 12)` (or kill passengers if completely walled in) so squads can never stay ghosted inside a destroyed hull.

Test cited (`VehicleChecks`) · [Transport.cs:66-122,208-231](../Assets/Scripts/Simulation/Transport.cs#L66-L122)

#### SEC-034 · Trench Occupation Orders (`PlanOccupation` / `OccupyTrench`)

Player clicks/drags on a trench (`CutWeight > 0.13`) with infantry selected.

Walks trench centerline BFS (`postWalk`) avoiding reserved/occupied posts (`SlotGap = 1.4 m`, tightening to `CloseGap = 1.15 m` in 2 packing passes on short stubs), verifies every soldier can reach the trench via `CanReachPosts`, assigns `TrenchPosts` via `AssignPosts` (respecting `reported` bitmask + `UncrossMarch` along bent runs). Unassigned members (e.g., someone recovered mid-flight) stop where the order arrives (`HoldHere = true`).

**Judgment**

Seamless, zero-overlap trench posting that stays in-trench when shifting along a connected run.

**Recommendation**

Expose `OccupyTrench` to `Commander` (`CMD-042`) so AI actually mans its own `OpeningTrench`.

Test cited (`FieldChecks.TrenchOrders`, `CohesionChecks.TrenchShift`) · [TrenchLinks.cs:1240-1381](../Assets/Scripts/Simulation/TrenchLinks.cs#L1240-L1381), [Orders.cs:401-421](../Assets/Scripts/Simulation/Orders.cs#L401-L421)

### Morale, resupply and replacements

#### SEC-035 · Section Surrender (`CheckSurrender` / `SurrenderWitness` / `Surrender`)

AI-controlled (`Planner != null`) human section (`Party < 0`), checked every 5 ticks. All living members must be outdoors, not `InCare`, and within `12 m` of `Leader`. Either (a) `mobile * 2 <= People.Length` AND all mobile members `Shaken` AND `Leader.UnderFire`, OR (b) `Ticks < EntryLostUntil` (within 8 s of losing a doorway contest) AND (`depleted || shaken * 2 >= mobile`). Plus a hostile human `witness` within `16 m` has direct LOS to `Leader`.

Hesitates `2 s` (`1 s` after lost doorway contest) in `BreakingSince`. If conditions hold, stands everyone down (`Safe = Surrendered = true`), decrements `Force.Count`, drops all enemy locks on them, sends radio report to own desk AND sends a delayed white-flag confirmation from `witness` to the opposing desk (which clears `ForcedTarget`, `Contacts`, and drone locks on arrival).

**Judgment**

Immersive, fair surrender mechanic that prevents tedious mopping-up of broken AI remnants. Asymmetry: Human squads can never surrender (even when 1 pinned wounded survivor is surrounded at 5 m).

**Recommendation**

Consider either keeping human immunity (standard RTS player-agency preference, just document it) or adding a voluntary human "Surrender / Stand down" or forced surrender after losing a doorway contest with 0 ammo.

Test cited (`FieldChecks.Surrender`) · [Skirmish.cs:415,549-634](../Assets/Scripts/Simulation/Skirmish.cs#L549-L634)

#### SEC-036 · Personal & Section Ammo Distribution (`Distribute` / `IssueLocalAmmo`)

Every `10` ticks (`0.5 s`) per force.

Pass 1: Fair round-robin refills dry (`Ammo == 0`) infantry weapons first (`1` round at a time) from any stocked friendly site within `InfantryReach = 35 m`. Pass 2: Tops up remaining infantry up to `Refill = 6` stores from sites within `35 m`. Pass 3: Refills section `Reserve` (`members * 12` stores) from sites within `ResupplyReach = 20 m` (`18` stores/tick) or parked non-assigned cargo trucks (`TruckReach = 15 m`) / armored carriers (`ArmorSupplyReach = 15 m`, `6` stores/tick). Pass 4: Each mobile member within `15 m` (`225` sq) of `s.Position` draws up to `Refill = 6` stores from `s.Reserve`.

**Judgment**

Super clean multi-tier resupply. Preventing one greedy gunner from draining the last site ammo while a buddy is dry is a great touch. Quirk: Pass 4 checks `DistanceSquared(p.Position, s.Position) < 225` (`15 m` from `Leader`), so a separated squadmate `16+ m` away from their leader cannot draw from the squad's `Reserve` even when out of ammo.

**Recommendation**

Keep the `15 m` proximity rule (it reinforces cohesion!), but surface a subtle HUD cue ("Separated from reserve") if a soldier is dry while `Reserve > 0`.

Test cited (`ResponseChecks.Reloads`, `SupplyChecks`) · [Production.cs:519-643](../Assets/Scripts/Simulation/Production.cs#L519-L643)

#### SEC-037 · FOB Casualty Replacement (`Replacements` / `Vacancy`)

Every `10` ticks: human squad (`Party < 0`, not riding/boarding/pending/working/garrisoned), all living members within `20 m` of a linked uncontested `ForwardBase`, none moving/indoor/under fire/having news/in care, `Supplies >= ReplacementCost`, `Personnel >= 1`.

Requires a `Dead` slot whose body is BOTH physically `p.Recovered` AND radio-confirmed (`report.Recovered`), then waits `ReplacementTicks = 200` (`10 s`) before spawning a fresh `Experience = 0` recruit at a clear `EntryPoint` with a new key (`>= 1,000,000`). Resets timer if squad receives a new order or moves.

**Judgment**

An unrecovered casualty can leave a vacancy even after the survivors have reached a fully supplied base. Restoring the recovery and radio conditions can allow a replacement.

**Recommendation**

Allow replacement of confirmed-dead (`report.Condition == Dead`) unrecovered slots after a cooldown (e.g., 120–180 s) or at +50% supply cost.

Test cited (`ReplacementChecks.Relief`, `ReplacementChecks.TwoVacancies`, `ReplacementChecks.LastReturn`) · [Replacements.cs:75-169](../Assets/Scripts/Simulation/Replacements.cs#L75-L169)

#### SEC-038 · Acting Leader & Quiet Command Handover (`AdmitRecruit` / `ReviewHandover`)

Recruit fills a lower slot than the surviving veteran (`recruit.Slot < leader.Slot`).

Preserves the veteran as `ActingLeader` so a fresh `Pvt` doesn't hijack leadership/radio immediately. Transfers command back to `FirstMobile` only after `2 s` (`40` ticks) of `quiet` within `4 m` of each other (or immediately if `ActingLeader` goes down).

**Judgment**

Subtle, grounded detail — prevents leadership snapping on arrival during a rush.

**Recommendation**

Preserve this behavior.

Test cited (`ReplacementChecks.CommandHandover`) · [Replacements.cs:9-46](../Assets/Scripts/Simulation/Replacements.cs#L9-L46), [People.cs:1506-1515](../Assets/Scripts/Simulation/People.cs#L1506-L1515)

#### SEC-039 · Infantry Construction Helpers (`Help` / `Assist`)

Human explicitly orders infantry to `Help` an active non-sap `Assignment`.

Squad walks to `HelperSpot`s around the footprint/line. While `w.Excavating` is true (excavator actively working) and soldiers are fit, undisturbed, and within `reach`, each adds `+10%` build speed (capped at `6` helpers = `+60%`). Automatically stops helping if `UnderFire`, `Pinned`, or excavator pauses.

**Judgment**

Gives infantry meaningful engineering synergy without letting 50 riflemen instant-build a bunker.

**Recommendation**

Preserve this behavior.

Test cited (`FieldChecks.Labour`) · [Orders.cs:1388-1444,1600-1618,1732-1745](../Assets/Scripts/Simulation/Orders.cs#L1600-L1618)

#### SEC-040 · Hand-Dug Trench Sapping (`CanSap` / `SapHand` / `Sap` / `StandDownSappers`)

Human selects 1 `Line`/`Guard` squad already in a trench or outpost ring (`CanSap`) and commissions a trench connected to their occupied trench/ring (`sap: true`).

Picks up to 2 fit members (`LeadHand`, `SecondHand`) with covered trench-floor route (`trenchPaths.Plan`). Digs at `HandRate = 1.25` work/sec per digger (`2nd` hand joins after `2 m` dug), staying strictly on the trench floor (`UseTrenchRoute` blocks surface rerouting), accumulating `+0.014` fatigue/sec (`People.cs:1088`), while the rest of the squad keeps watch. If an excavator arrives and starts digging the same job, `StandDownSappers` returns the sappers cleanly to their ring/positions.

**Judgment**

Awesome WW1/modern trench-warfare mechanic — safely extending trenches under fire without exposing an excavator. Gap: AI never saps.

**Recommendation**

Keep as-is (and optionally let `Commander` sap short spurs from besieged Outposts).

Test cited (`FieldChecks.Labour`) · [Orders.cs:1510-1598](../Assets/Scripts/Simulation/Orders.cs#L1510-L1598), [Structures.cs:1740-1755](../Assets/Scripts/Simulation/Structures.cs#L1740-L1755)

## Individual soldiers

An individual `Person` ([People.cs](../Assets/Scripts/Simulation/People.cs), [Combat.cs](../Assets/Scripts/Simulation/Combat.cs), [Movement.cs](../Assets/Scripts/Simulation/Movement.cs), [Structures.cs](../Assets/Scripts/Simulation/Structures.cs), [TrenchLinks.cs](../Assets/Scripts/Simulation/TrenchLinks.cs)) executes independent perception, target selection, weapon cycling, cover seeking, posture, grenade throws, dives, indoor movement, trench vigil, traffic negotiation, and casualty aid.

### Sight and smoke

#### IND-001 · Full Scan vs Close-Glance Observation Cadence (`StepSection` / `Observe`)

Full scan every `6` ticks (`0.3 s`, or `ContactInterval = 12` ticks while holding a `Target`). Interleaved close glance (`local = true`, radius `Look.Close = 12 m`) runs every `2` ticks (`(Ticks + Key) & 1 == 0`) when an opponent occupies a neighboring 24 m sector (`nearbySides`).

Close glance spots ambushes within `12 m` in `<= 5` ticks without running an aid search or firing extra radio broadcasts. If `Target` is already within `12 m`, close glance exits early (`line 300`).

**Judgment**

Ensures crisp CQB reaction without blowing CPU budgets on full 130–220 m scans every tick.

**Recommendation**

Preserve this behavior.

Test cited (`BehaviorChecks.CloseResponses`, `BehaviorChecks.Contacts`) · [Skirmish.cs:279-381,430-441](../Assets/Scripts/Simulation/Skirmish.cs#L430-L441)

#### IND-002 · Field-of-View Arc & Close-In 360° Awareness (`Look.InView`)

Outdoor non-armored soldier scanning a target beyond `Look.Close = 12 m`.

Rejects targets behind the soldier (`Dot(Facing, delta) < -0.18 * d`, ~`200°` forward arc), UNLESS `tracking` an already-locked target within `LookUntil` (`Dot(LookFacing, delta) > 0`). Within `12 m` (or inside a window port, or in an armored vehicle), rear arc check is skipped (windows enforce port `Faces()` cone instead).

**Judgment**

Prevents "eyes in the back of the head" at long range while allowing natural close-in awareness.

**Recommendation**

Preserve this behavior.

Test cited (`BehaviorChecks.Contacts`, `ResponseChecks.RidgeContacts`) · [Combat.cs:464-478](../Assets/Scripts/Simulation/Combat.cs#L464-L478)

#### IND-003 · Conspicuousness, Posture Stealth & Firing Signature (`Look.Conspicuous`)

Evaluating detection distance multiplier `share` for an outdoor `Human` target (vehicles and indoor occupants always `1.0`. Indoor windows shrink reach via `InReach`: `0.72` roof, `0.38` window!).

Base `share`: Stand `1.0`, Crouch `0.8`, Prone `0.55`. `Sheltered` multiplies by `0.72`. Moving (`Velocity^2 > 0.25`) multiplies by `1.25` (cap `1.0`). Firing (`tick < Max(FireUntil, MortarFireUntil) + 40`, i.e., `2 s` after fire gesture) raises floor to `0.9`. Camera (`overall = true`) blends `Lerp(share, 1, 0.6)`.

**Judgment**

An outdoor standing target starts at a visibility factor of 1. Firing raises the minimum to 0.9, so it cannot lower that target's visibility. A concealed or prone firer may still be visible over less than the full weapon range. For a 130 m observer the 0.9 floor corresponds to 117 m before other checks.

**Recommendation**

Show sight and weapon range separately. Compare acquisition time for standing and prone contacts at 117, 120 and 125 m.

Test cited (`BehaviorChecks.SightBoundary`, `BehaviorChecks.SupportRoles`) · [Combat.cs:448-458](../Assets/Scripts/Simulation/Combat.cs#L448-L458)

#### IND-004 · Retained-Contact Release Margin (`following` / `ReleaseMargin`)

Target was `Seen` within `ContactMemory = 24` ticks and moved `< 8 m`, OR is current `Target` (`engaged`).

`following` blends `share` 75% toward `1.0` and adds `+ReleaseMargin` (`+0.06`, i.e. `+6%` reach), preventing edge-of-sight flicker when a spotted target ducks or steps a metre back.

**Judgment**

Clean hysteresis at the vision boundary.

**Recommendation**

Preserve this behavior.

Test cited (`BehaviorChecks.SightBoundary`, `ResponseChecks.RidgeContacts`) · [Combat.cs:420-425](../Assets/Scripts/Simulation/Combat.cs#L420-L425), [Skirmish.cs:316](../Assets/Scripts/Simulation/Skirmish.cs#L316)

#### IND-005 · Smoke Obscuration & Visibility Symmetry (`ClearSmoke` / `VisibleSmoke`)

One or more active `SmokeCloud`s intersect a sight ray (`ClearSight`).

`ClearSmoke` reverses ray endpoints canonically (`ReverseSight`) so both ends agree identically. Ray is blocked once cumulative chord depth across clouds reaches `obscured = 1.55 m`. Also hides incoming grenade warnings (`Combat.cs:2682`) without stopping fragments or pressure.

**Judgment**

Fair, symmetric smoke screening that even masks grenade landing cues.

**Recommendation**

Preserve this behavior.

Test cited (`SmokeChecks`) · [Battlefield.cs:1300-1357](../Assets/Scripts/Simulation/Battlefield.cs#L1300-L1357), [Skirmish.cs:254-277](../Assets/Scripts/Simulation/Skirmish.cs#L254-L277)

#### IND-006 · Local Contact Broadcast & Stationary Listener Turn (`Radio.Share` / `React`)

Soldier sees an enemy (`other != null && !other.Ducked`) and `Ticks >= NextBroadcast` (`64..80` ticks, or `16` for `Spotter`).

Shares `Sighting` locally to squadmates (`< 20 m` if tier-0 radio, unlimited range if tier 1–2) after `4 + 10*Fatigue + (2-Radio)*4` ticks (`1` tick for `Spotter`), then relays to `CommandPost` if `Leader` received it. Stationary undisturbed teammates turn `face` toward `RecentReport(tick)` so their next `Observe` scan picks up the enemy cleanly without cheating instant target locks.

**Judgment**

Outstanding realism: squadmates hear a callout, turn their heads, and then acquire the target through their own eyes.

**Recommendation**

Preserve this behavior.

Test cited (`ResponseChecks.RidgeContacts`) · [CommandPost.cs:664-696](../Assets/Scripts/Simulation/CommandPost.cs#L664-L696), [Combat.cs:1313-1316](../Assets/Scripts/Simulation/Combat.cs#L1313-L1316)

### Target selection

#### IND-007 · Weapon-Target Eligibility Matrix (`CanEngage` / `DirectWeapon` / `NeedsGrenade`)

Evaluating any spotted opponent `enemy` within `RangeSquared`.

- `Launcher` (`AntiArmor` slot 0): vehicles only (`!enemy.Human`), requires `Ammo > 0`. - `Human` non-launcher vs `Armored`: `NeedsGrenade = true` → can ONLY engage if `CanThrow` (`8–24 m`, has grenades, off cooldown, not pinned, not suppressing). - `MountedGun` (`Warden`/`AFV`): non-armored only (`!Armored`). - `SuppressionOrdered`: `Human` targets only. - `Scout` (retired role): `<= 45 m` (`ScoutRestraint`) unless `ForcedTarget`, `Strain >= 0.1`, or already `Target`. - `HoldFire`: blocks all engagement.

**Judgment**

Clean weapon specialization. Quirk: In `CombatStep` (`Combat.cs:1940-1942`), if a rifleman acquires an armored vehicle because `CanThrow` was true, and `TryThrow` fails (e.g., friendly within 5 m of the tank!), line 1941 hits `if (p.NeedsGrenade(...)) { p.DropContact(Ticks). Continue. }`, dropping the target and scheduling `NextCheck = Ticks + 1` — causing the rifleman to re-acquire and re-fail `TryThrow` (setting `NextThrow = Ticks + 80`). That's actually properly throttled by `NextThrow`, avoiding spin, though the rifleman briefly loses lock on nearby enemy infantry during that tick.

**Recommendation**

In `Observe`/`TargetScore`, check `NeedsGrenade` friendly-clearance or give `NeedsGrenade` a small priority penalty vs direct-fire infantry threats so riflemen don't drop a live close infantry target just to attempt a blocked anti-tank grenade.

Test cited (`BehaviorChecks.FireOrders`, `BehaviorChecks.Contacts`, `BehaviorChecks.TeamRoles`) · [Combat.cs:1009-1044](../Assets/Scripts/Simulation/Combat.cs#L1009-L1044)

#### IND-008 · Infantry Target Priority & Section Fire Spreading (`TargetScore`)

Non-launcher human scoring eligible targets.

Start with squared distance. Multiply by 0.68 for the current contact. A stable factor from 1 to 1.36 helps spread squad fire across new contacts. It is skipped when responding to someone seen firing at this soldier. Evacuees receive a cost of 6 and medics a cost of 2. A marksman weights specialists at 0.35. Gunners weight exposed moving infantry at 0.45. A witnessed attacker gets the same 0.45 factor when a switch would not break a burst. Only one of these discounts applies. Lower scores win.

**Judgment**

A nearby silent target can still matter more than a distant attacker. Two attackers can be remembered independently because each stores the identity of its last witnessed target.

**Recommendation**

Compare a single opener with continuing fire and a silent approach. Count target changes separately from actual shots.

[Target choice](../Assets/Scripts/Simulation/Combat.cs#L1051-L1096) · [FireDiscipline and ReturnFire](../Assets/Editor/BalanceChecks.cs#L168-L283)

#### IND-009 · Target Persistence, Reaction Delay & Familiar Reacquisition (`Acquire`)

`Observe` or `Track` calls `Acquire(target, tick)`.

Switching target resets `steadyTicks = 0` and calls `BreakBurst(tick)`. On fresh acquisition (`Target == null`), sets `readyAt = tick + delay` (`1–2` ticks `<= 12 m`. `3–7` ticks `< 35 m`. `5–22` ticks `>= 35 m`), UNLESS `familiar` (`Seen` same key `< 24` ticks ago). Switching from an existing target can only *shorten* `readyAt` (`Min`), never lengthen it. Against infantry, pushes `NextThrow` out by `25..97` ticks so fresh contacts don't open with instant grenade spam.

**Judgment**

Subtle consequence of `familiar`: When a soldier re-acquires a `familiar` target (`readyAt` skipped), they fire on tick 1 (`steadyTicks = 1`, `RifleFocus = 0.27`) — less accurate than a fresh contact that waited `10–22` ticks (`RifleFocus = 0.46–0.71`).

**Recommendation**

When `familiar` skips `readyAt`, seed `steadyTicks` partially (e.g., `steadyTicks = 12`) or keep a minimum settle (`settle >= 4`) so re-acquiring a known enemy isn't *less* accurate than spotting a stranger.

Test cited (`BehaviorChecks.CloseResponses`, `BehaviorChecks.Gestures`) · [Combat.cs:1096-1128](../Assets/Scripts/Simulation/Combat.cs#L1096-L1128)

#### IND-010 · Continuous Target Tracking & Per-Tick Validation (`Track`)

Every tick in `CombatStep` while `Target != null`.

Re-checks `Target.Mobile`, `!Safe`, `!Isolated`, `CanEngage`, and `Look.Spot(..., out blocked, game)`. If lost or `blocked` (e.g., turret/nest sill or intervening vehicle hull blocks gun barrel while eye still sees enemy), drops target (`DropContact`, `NextCheck = tick + 1`) and still records a sighting if `blocked && !Ducked`.

**Judgment**

Guarantees soldiers never shoot through freshly arrived vehicles, smoke, or cover.

**Recommendation**

Preserve this behavior.

Test cited (`BehaviorChecks.Contacts`, `BehaviorChecks.ObstructedFire`, `BehaviorChecks.InterveningHull`) · [Combat.cs:1139-1157](../Assets/Scripts/Simulation/Combat.cs#L1139-L1157)

#### IND-011 · Armor Threat Memory & Return-Fire Escalation (`NoticeFire` / `Threatens`)

Heavy weapon (`Tank`/`IFV`/`Launcher`) fires at an armored vehicle that can see and engage the shooter.

Marks `shooter.ThreatenedKey = target.Key`, `ThreatUntil = tick + 180` (`9 s`, outlasting a Tank's `160`-tick reload), and wakes `NextCheck = tick + 1`. In `TargetScore`, a visible threatening attacker promotes to `rank = 0` (matching highest priority class, e.g., an AT launcher shooting a Tank rises from `rank 2` to `rank 0`!).

**Judgment**

Prevents Tanks from tunnel-visioning a distant target while an AT team or IFV flanks them.

**Recommendation**

Preserve this behavior.

Test cited (`BehaviorChecks.VehicleReaction`, `BalanceChecks.Targeting`) · [Combat.cs:1019-1033,1054-1070](../Assets/Scripts/Simulation/Combat.cs#L1019-L1033)

#### IND-012 · Lethal-Hit-Pending Fire Discipline (`LethalHitPending`)

A travelling `Cannon`/`Autocannon`/`Launcher` round is already in flight whose `ArmorDamage` will finish the target vehicle (`Injuries + PendingArmorDamage >= Durability`).

Other units tracking that vehicle hold fire (`continue;`) instead of wasting rockets or tank shells on a doomed hull, while keeping tracking lock in case the vehicle dodges behind cover (`AdvanceFlight` updates `PendingArmorDamage`).

**Judgment**

Eliminates classic RTS overkill rocket waste.

**Recommendation**

Note: `LethalHitPending` is shared across ALL shooters (including other squads/armies), which is a tiny bit of omniscient coordination between separate squads, though it dramatically improves player feel. Preserve this behavior.

Test cited (`BehaviorChecks.CommittedFire`) · [Combat.cs:553,1888,1931,2326](../Assets/Scripts/Simulation/Combat.cs#L1931)

### Accuracy and fire modes

#### IND-013 · Range-Scaled Aimed Rifle Curve (`RifleChance` & `FootScale = 4`)

Direct human small-arms shot (`!heavy && !launcher`).

`RifleChance(d * sightScale) = 0.03 + 0.79 / (1 + (d * sightScale / 24)^2)` (`sightScale`: `0.42` Sniper, `0.8` Scout, `1.0` Line/Guard). Yields ~`18%` base hit at `50 m` (200 ref m), ~`10%` at `75 m` (300 ref m), ~`5.8%` at `125 m` (500 ref m). Below `24 m` (`2 * Look.Close`), blends smoothly toward close-quarters clear chance (`0.82` rifles / `GuardFocus` MGs) so CQB remains decisive even during movement.

**Judgment**

Well-grounded statistical curve with satisfying close-range lethality and realistic long-range attrition.

**Recommendation**

Preserve this behavior.

Test cited (`BehaviorChecks.PoseDraws` at `231065c6`) · [Combat.cs:776,816-820,2191-2205](../Assets/Scripts/Simulation/Combat.cs#L816-L820)

#### IND-014 · Aim Settling (`steadyTicks`, `RifleFocus`, `GuardFocus`) & Stationary First-Shot Variance

`ReadyToFire(tick)` increments `steadyTicks` whenever `CanShoot`, not ducked, not moving, not diving/throwing.

Ordinary rifle focus rises from 0.25 to 1 over 36 steady ticks. The marksman's rifle focus is 1. Gunner focus rises from 0.26 to 0.62 between ticks 18 and 68. Minimum settling takes 12 ticks for a launcher, eight for a marksman, three for a walking rifleman who stops and one for a stationary rifleman. Readiness can delay release beyond these minimums.

**Judgment**

A duck interrupts settling, but a lookout, firing gesture or retained target can keep a window occupant exposed. Minimum settling time does not determine a soldier's actual focus at release.

**Recommendation**

Log focus at actual shot times in a building, a trench and the open against the same target.

Test cited (partial: `BehaviorChecks.PoseDraws` checks `settled` vs `snap`. Window-duck interaction is Source inference) · [Combat.cs:806-858](../Assets/Scripts/Simulation/Combat.cs#L806-L858)

#### IND-015 · Lateral Crossing vs Radial Closing Motion Penalty (`231065c6`)

Target moving (`Velocity.sqrMagnitude > 0.25`) and not diving.

`chance *= 1 - 0.12 * Clamp01(speed / 4) - 0.23 * Clamp01(crossing / 4)` where `crossing` is perpendicular speed relative to sight line. Running straight at a defender costs `-12%` accuracy. Running laterally across their front costs up to `-35%`. Diving applies flat `0.8x`.

**Judgment**

Rewards flanking angles and punishes charging straight down a barrel.

**Recommendation**

Preserve this behavior.

Test cited (`BehaviorChecks.PoseDraws` at `231065c6`) · [Combat.cs:2218-2223](../Assets/Scripts/Simulation/Combat.cs#L2218-L2223)

#### IND-016 · Fire Mode Selection (`SelectFire` — `231065c6`)

Choosing `FireMode` at the start of a burst (`burst == 0` or suppression toggle).

- `Suppress`: when `suppressing == true` (`5` rifle / `12` MG, interval `2`/`3`, pause `24`). - MG (`gun`): `Grazing` (`5` rounds, pause `42`) if `distance > 45 && moving`, else `Measured` (`7` close / `3` distant `> 45 m`, pause `50`). - Low ammo (`Ammo < 6`): always `Single`. - `Sniper`/`Scout`: `FollowUp` (`2` rounds, interval `5`) `< 18 m`, else `Measured` (`1`). - Rifleman: `Dump` (`15` rounds, or full `30`-round mag if `Strain >= 0.4` or `Impulsive`, interval `2`, accuracy decays `1/(1 + 0.32*(Fired-3))`) at `< 18 m` or `<= 24 m` when alarmed/impulsive/target in cover. `Single` (`1` round) beyond `RifleRange * (Careful ? 0.4 : 0.5)` (`50 m` / `62.5 m`) or vs covered target if `Careful` or `Cpl+` (`xp >= 30`). `Rapid` (`3–5` rounds, interval `2`, pause `23`) `<= 45 m` if `!Careful` and target moving/exposed/firing/impulsive. Else `Measured` (`2` rounds, interval `3`, pause `33`).

**Judgment**

Rich, readable fire discipline that reflects temperament, experience, ammo conservation, and range.

**Recommendation**

Note: For `FireMode.Dump`, a rifleman at `17 m` with `Strain = 0.0` and `Steady` temperament still dumps `15` rounds (`0.5` mag) AND triggers a forced reload at the end of the burst (`Combat.cs:710`: `burst == 0 && feed.Mode == FireMode.Dump`) — which leaves them reloading for `2.4 s` at point-blank range even with 15 rounds still in the magazine. Consider only forcing reload on `Dump` when `feed.Loaded == 0` (or `< 6`).

Test cited (`BehaviorChecks.FireDiscipline` at `231065c6`) · [Combat.cs:646-666](../Assets/Scripts/Simulation/Combat.cs#L646-L666)

#### IND-017 · Burst Recoil, Range-Scaled Pause & Magazine Reload (`Cycle` / `BreakBurst` / `AdvanceReload`)

Firing rounds from `PersonalFeed`, `PostBelt`, or emplacement `GunBelt`.

Non-dump follow-up rounds in a burst divide hit chance by `1 + (BurstRound - 1) * (0.18 MG : 0.55 rifle)`. Pause scales with range: `(pause + roll*22) * (1 + Max(0, distance - 30) / 50)`. Magazine sizes/swaps: Rifle `30 / 48 ticks (2.4 s)`, Sniper/Scout `10 / 60 ticks (3.0 s)`, MG/Mounted `60 / 100 ticks (5.0 s)`. Losing sight after `>= 6` rounds of `Dump` triggers a tactical reload (`BreakBurst`). Dry magazines set `ReloadUntil = -1` so freshly resupplied ammo must still execute a full reload swap before firing.

**Judgment**

Prevents infinite bullet-hose fire and makes reloads tactically exploitable.

**Recommendation**

Preserve this behavior.

Test cited (`BehaviorChecks.FireDiscipline`, `ResponseChecks.Reloads`) · [Combat.cs:18-47,619-644,668-727](../Assets/Scripts/Simulation/Combat.cs#L668-L727)

#### IND-018 · Cover, Stance & Fortification Hit Modifiers (`Shoot`)

Target in window (`AtPost`), trench/sheltered, or prone.

- Window (`AtPost`): `Ducked = 0.025x`, `Exposed = 0.14x`, hidden lookout = `0.085x`, `Roof = 0.20x`, further divided by `1 + 0.7 * Fortification` (`1.7x` sandbagged, `2.4x` bunkered!). - `Map.Sheltered` (trench floor or screened hedge/sandbag): `0.13x`. - `NearBarrier` screened (`enemy.Sheltered` only): `0.32x`. - `Prone`: additional `0.51x`. - `Suppressing`: `0.20x` hit chance.

**Judgment**

Cover genuinely saves lives (`~7.7x` protection in trenches, `~17x` in bunkered windows).

**Recommendation**

Preserve this behavior.

Test cited (`BehaviorChecks.PoseDraws`, `BehaviorChecks.LowCover`, `BehaviorChecks.TrenchParapets`) · [Combat.cs:2206-2228](../Assets/Scripts/Simulation/Combat.cs#L2206-L2228)

#### IND-019 · Injury Escalation, Bleed-Out & Direct-Fire Lethality (`Wound` / `ResolveInjury` / `Step`)

Human takes a bullet (`severe` roll `< 0.065`, or `< 0.24` heavy) or blast hit.

1st normal hit → `Injured` (`0.48x` speed, `-0.14` `RestThreshold`, `needsInjuryRest = true`). 2nd hit (or `severe`) → `Unable` (down, immobile, bleeds out in `AidDeadline = Max(440, 950 - 120*Injuries + Key%80)` ticks = `22–51 s` unless `Aid` advances or `Evacuated`). Instant `Dead` if `Injuries >= 4`, `severe && fate < 0.32`, or `Unable && Injuries >= 2 && fate < 0.18`.

**Judgment**

Creates authentic triage pressure — wounded soldiers are still combat-capable at reduced pace while downed soldiers give medics a tense ~30–45 s window.

**Recommendation**

Preserve this behavior.

Test cited (`FieldChecks.InjuryCues`, `InfantryChecks.Injuries`) · [Combat.cs:1204-1279](../Assets/Scripts/Simulation/Combat.cs#L1204-L1279), [People.cs:151,1229-1239](../Assets/Scripts/Simulation/People.cs#L1229-L1239)

### Interruptions and shelter

#### IND-020 · Marching Exposure Interruption (`exposedSince` → `SeekRefuge`)

Walking (`Duty == Moving`, `!Team.Work`, `!HoldingStation`, `tick >= committedUntil`, `> 5 m` from `Goal`, `!Covering || tick < pressureUntil`). Exposed (`alert && !Sheltered`) for `3–6` ticks under direct fire (`pressureUntil`) or `12–20` ticks under sight-only alarm.

Calls `SeekRefuge(map, tick)` (searches `12 m` radius for unoccupied, directionally screened cover or trench floor via `Battlefield.Refuge`). If found: routes to refuge (`Duty = SeekingShelter`, `Stance = Crouch`), sets `interruptedOrder = LastOrder`. On arrival: rests `>= 94` ticks (`Duty = Resting`), then resumes `Goal` with `committedUntil = tick + 100..140`.

**Judgment**

An order used to permit just one ordinary cover break. A separate contact can now justify a second stop after real progress and a lull. Being pinned or wounded can force a stop sooner.

**Recommendation**

Keep repeated fire from one place distinct from a new contact. Test that all routes still reach their destination.

Test cited (`ShelterChecks.Run`, `BehaviorChecks.CoverArrivals`) · [People.cs:1106-1108,1199-1210](../Assets/Scripts/Simulation/People.cs#L1199-L1210)

#### IND-021 · Armor Alert Mid-March Interruption (`ArmorAlert` → `BreakAdvance`)

Marching infantry (`Duty == Moving`, `!HoldingStation`, `!InPassage`, `interruptedOrder != LastOrder`, `tick >= committedUntil`, `> 3 m` from `Goal`, advancing *toward* `armorAt` with `Dot > 0`), spotted/heard armor within `ArmorRadius = 90 m` (`armorUntil = at + 48`). Checked every 6 ticks.

Calls `BreakAdvance`: sets `interruptedOrder = LastOrder`. Tries `SeekRefuge`. If no cover exists, tries 3 short evasive steps `3 m` away + `±2 m` sideways (`Duty = SeekingShelter`, `nextCover = tick + 160`). If blocked, halts `Duty = Resting`, `RestUntil = tick + 60`.

**Judgment**

The 90 m limit applies to this particular interruption. It does not prevent sight, direct fire, recognition of incoming rounds or other reactions outside that radius. The shared per-order interruption marker is a separate constraint.

**Recommendation**

Compare the retreat rate before and after a delivered armour report, holding the route, shooter and order fixed.

Source inference (partial: `ArmorCrossing` tests `BlockedByArmor`, not `BreakAdvance` 90 m blind spot) · [People.cs:1053-1080,1164-1172](../Assets/Scripts/Simulation/People.cs#L1164-L1172), [Combat.cs:887-901](../Assets/Scripts/Simulation/Combat.cs#L887-L901)

#### IND-022 · Launcher displacement after firing from rest

`Launcher` fires a rocket (`Launched` sets `fallBackAt = tick + 5`). Five ticks later, if `!Sheltered && !HoldingStation && !TrenchDuty && HasTeamOrder`.

An idle operator who falls back now adopts the position actually reached after resting. A kneeling operator on a march retains the destination, even when velocity briefly falls to zero.

**Judgment**

Movement at the moment of launch is a poor test of intent. The soldier can be still because they have stopped to fire during a march.

**Checked in `5728a5b7`**

[TeamRoles and MovingFire](../Assets/Editor/BehaviorChecks.cs) follow recovery, a new return order, onward travel and a later pin on the march.

[Launch](../Assets/Scripts/Simulation/Combat.cs#L861-L870) · [Fallback](../Assets/Scripts/Simulation/People.cs#L1112-L1123) · [Recovery](../Assets/Scripts/Simulation/People.cs#L1287-L1302)

#### IND-023 · Armor Close-In Path Avoidance (`BlockedByArmor`)

Walking soldier (`Duty == Moving`), `ArmorAlert(tick)` active, `armorAt` within `18 m` and `< 9 m` off current leg.

Inserts a `14 m` lateral bypass waypoint around `armorAt` (if clear and `!FollowingTrench`, `detourAt = tick + 100`). If no clear bypass exists and `< 12 m` from `armorAt`, halts (`Brace`) facing the vehicle without incrementing stall/jam counters until the vehicle leaves or route opens.

**Judgment**

Prevents infantry from walking literally into a tank's treads even after recovering from `BreakAdvance`.

**Recommendation**

Preserve this behavior.

Test cited (`BehaviorChecks.ArmorCrossing`) · [Movement.cs:2018-2048,2221-2225](../Assets/Scripts/Simulation/Movement.cs#L2018-L2048)

#### IND-024 · Stopping to fire on the march

Outside squad overwatch, an eligible soldier can [pause to aim](../Assets/Scripts/Simulation/Combat.cs#L841) for 1.5 seconds and then move for 1.5–1.9 seconds before another pause. The soldier keeps the route. Soldiers skip this pause in narrow passages, while retreating, while waiting for a route or on trench duty.

The original review found that a moving rifleman could fire after just three steady ticks at any distance. [The firing decision](../Assets/Scripts/Simulation/Combat.cs#L1981) now waits for 12 steady ticks on a fresh, distant aimed shot. In the [paired march drill](#c-04--stopping-to-aim), the 95 m shot came 0.45 seconds later and the 30 m shot stayed on the same tick. The rifleman resumed the march in both trials.

#### IND-025 · Refuge Search, Directional Screening & Anti-Shuttle Crossfire Lock (`Refuge` / `CoveredHere` / `Suppress`)

Soldier seeks cover (`SeekRefuge`) or validates current refuge every 6 ticks (`ConditionStep:1126-1139`).

Searches rings `0..12 m` for unoccupied (`SlotGap = 1.4 m`) trench floor, shelter (`cost = d`), or barrier (`cost = d + 4`) that passes `CoveredHere` (`CutWeight >= TrenchFloor` OR `Screens(map, at, danger)`). Supports 1 indirect detour (`<= 14 m`). Under crossfire, `bearingUntil` locks `danger` to the initial direction for `12` ticks whenever shots continue within `~23°` (`0.16` sq), preventing endless shuttling between two sandbag walls. Once fire shifts exclusively to the opposite flank, smoothly re-seeks cover on the new side.

**Judgment**

Rock-solid cover behavior with zero shuttle oscillation and zero double-booking.

**Recommendation**

Preserve this behavior.

Test cited (`ShelterChecks.Run`, `BehaviorChecks.HoldGround`) · [Battlefield.cs:1184-1278](../Assets/Scripts/Simulation/Battlefield.cs#L1184-L1278), [Combat.cs:1178-1183,1329-1340](../Assets/Scripts/Simulation/Combat.cs#L1329-L1340)

#### IND-026 · Stationary Sight-Only Restraint (`HoldingStation` / `Covering` / `Serving`)

Soldier is `HoldingStation` (explicit `Hold` or unassigned trench stop), `Serving` a mortar, `Covering` in overwatch, or `Launcher && MovingAway`, and only has a sight `alert` (`tick >= pressureUntil`, `Strain < RestThreshold`, `Fit`, `Fatigue <= 0.91`).

Refuses to abandon position for a sight-only alert — stays on post until actual bullets land (`pressureUntil` / `Strain >= RestThreshold`).

**Judgment**

Prevents players' carefully placed ambushes and mortar crews from scampering away just because they spotted an enemy squad.

**Recommendation**

Preserve this behavior.

Test cited (`BehaviorChecks.HoldGround`) · [People.cs:1161-1163](../Assets/Scripts/Simulation/People.cs#L1161-L1163), [BehaviorChecks.cs:4030-4039](../Assets/Editor/BehaviorChecks.cs#L4030-L4039)

#### IND-027 · Rest Recovery & Resume Commitment (`Step:1286-1296` / `ConditionStep:1154-1158`)

Soldier in `Duty.Resting` after taking cover, strain, injury, or exhaustion.

While `Sheltered && Team.Work == null`, stays put as long as `tick < pressureUntil` OR (`alert && interruptedOrder != LastOrder`). Exits `Resting` once `Helper == null && tick >= RestUntil && !Exhausted && Fatigue < (Injured ? 0.48 : 0.62) && (Building != null || Party >= 0 || Strain < RestThreshold * 0.55)`, setting `committedUntil = tick + 100..140` (`5–7 s`) and routing back to `Goal`.

**Judgment**

A soldier resuming an interrupted route can head toward the same exposed destination. Measure how far the soldier travels after recovery and whether renewed pressure triggers another stop.

**Recommendation**

Watch out: if `Goal` is right inside a lethal crossfire and `interruptedOrder == LastOrder`, after `committedUntil` expires the soldier will stay committed to walking into death (`C-03`).

Test cited (`ShelterChecks.Run`) · [People.cs:1154-1158,1286-1296](../Assets/Scripts/Simulation/People.cs#L1286-L1296)

### Stance, pressure and fatigue

#### IND-028 · Automatic Stance Selection & Ordered-Stance Override (`React` / `Step` / `TravelStep`)

Every tick for outdoor/indoor humans.

Automatic: `Inside` → `Crouch`. `Pinned` or `lowUntil` (unless `Withdrawing`) → `Prone`. `alert || Sheltered || patient != null || Injured || Serving` → `Crouch` (or `Prone` if stationary + `alert && !Sheltered`). Else `Stand`. Walking fit unsheltered soldiers pop up to `Stand` (`Movement.cs:2391`) unless `OrderedStance` is set (`Prone = 0.27x` speed, `Crouch = 0.63x` speed). `ResolveBodies` (`Movement.cs:978,999`) pops `Prone` back to `Crouch` if a wall or crowded body prevents extending prone legs (unless `OrderedStance == Prone`).

**Judgment**

Legible posture transitions that automatically hit the dirt under fire while obeying player crouch/crawl orders. Quirk: In `People.cs:1305`, an `Injured` walker in the open who is undisturbed resets `Crouch → Stand`, whereas a `Fit` walker who is `alert` in the open also resets to `Stand` (`Movement.cs:2391`) and sprints (`rushing`). Consistent and clean.

**Recommendation**

Preserve this behavior.

Test cited (`BehaviorChecks.OpenGround`, `InfantryChecks`) · [Combat.cs:1289-1326](../Assets/Scripts/Simulation/Combat.cs#L1289-L1326), [People.cs:1246-1249](../Assets/Scripts/Simulation/People.cs#L1246-L1249), [Movement.cs:2387-2402](../Assets/Scripts/Simulation/Movement.cs#L2387-L2402)

#### IND-029 · Suppression Accumulation, Decay & Pinning Hysteresis (`Strain` / `Pinned` / `Suppress`)

Incoming shots (`0.116` rifle, `0.19` dump, `0.21` MG, `0.29` suppress, `0.47` autocannon, `0.46–0.80` sniper) or blasts (`1.5–2.0`).

Scaled by cover (`0.38x` Sheltered, `0.74x` Prone, `1.0x` open). Decays `-0.18/sec` (`-0.009/tick`, ~`5.5 s` from `1.0 → 0`). `Pinned` turns ON at `Strain >= 0.70`, turns OFF only below `0.60`. While `Pinned`: cannot move (`People.cs:1254`, except `SeekingShelter`, `Withdrawing`, `Inside`, or `Medic` crawling to a casualty at `0.35x` speed), `Launcher`/`Sniper` cannot fire at all (`ReadyToFire:851`), and other soldiers fire only `12%` of ready ticks (`CombatStep:1933`) at `(1 - 0.78 * Strain)` accuracy.

**Judgment**

Textbook pinning feel — suppression genuinely freezes an advancing rifle squad without killing every man instantly.

**Recommendation**

Preserve this behavior.

Test cited (`ShelterChecks.Run`, `BehaviorChecks.SuppressiveFire`) · [People.cs:118-130,1085](../Assets/Scripts/Simulation/People.cs#L118-L130), [Combat.cs:1168-1202,1933](../Assets/Scripts/Simulation/Combat.cs#L1168-L1202)

#### IND-030 · Temperament & Experience Effects (`Disposition` / `Composure` / `RestThreshold`)

Deterministic per `Key`: `Careful` (`0.32`), `Kind` (`0.39`), `Steady` (`0.44`), `Impulsive` (`0.49`), `Resolute` (`0.54`), plus `+0.0015 * Min(Experience, 60)` (`+0.09` max at `Sgt`). `RestThreshold = Composure - 0.12*Fatigue - (Injured ? 0.14 : 0)`.

Shapes: (1) when a soldier breaks to rest/cover (`Strain >= RestThreshold`). (2) how long they rest (`105 - 100*Composure` ticks). (3) winded break threshold (`Careful` `0.81` vs `0.87`). (4) fire discipline (`Careful` fires `Single` past `50 m` and avoids `Rapid`. `Impulsive` dumps full mags at `<= 24 m`). (5) non-medic aid (`Kind` helps injured squadmates and non-squad `Unable` casualties!). (6) pace escort preference (`Kind` > `Steady`). (7) walking separation (`1.38 + 0.12*(int)Temper`).

**Judgment**

Remarkably cohesive personality system — one enum drives 7 subtle, readable behaviors.

**Recommendation**

Preserve this behavior.

Test cited (`InfantryChecks.Temperaments`, `BehaviorChecks.FireDiscipline`) · [People.cs:185-195,211-213](../Assets/Scripts/Simulation/People.cs#L185-L195)

#### IND-031 · Fatigue, Exhaustion & Quiet Winded Breaks (`ConditionStep`)

Walking (`+0.0063/s`), running (`+0.037/s` — ~25 s sprint to exhaustion), sapping (`+0.014/s`), resting (`-0.029/s`).

`Fatigue > 0.91` triggers `Condition.Exhausted` (clears `< 0.50`, ~14 s rest). On quiet long open legs (`> 15 m` from `Goal`, `!alert`, `!UnderFire`, `!HasNews`), takes a proactive winded rest at `0.81` (`Careful`) / `0.87` (others) without searching for cover. Speed scales by `1 - 0.3 * Fatigue`. `RunEffort` fades smoothly from `Fatigue 0.40 → 0.81`.

**Judgment**

Stops endless map-wide sprinting and gives marches realistic pacing.

**Recommendation**

Preserve this behavior.

Test cited (`FieldChecks.Endurance`) · [People.cs:1087-1102,1176-1185](../Assets/Scripts/Simulation/People.cs#L1087-L1102)

#### IND-032 · Personal Kit — Automatic Smoke Grenade (`SmokeCover`)

Each fresh squad issues `Special.Smoke` to 1 slot (`index == 0`). Triggered when `UnderFire`, `!Sheltered`, `!Inside`, `!Isolated`, `!Work`, `!Garrison`, not diving/throwing/firing, no existing smoke within `6 m`, AND either (`Assisting` a casualty) OR (`Walking` on `Moving`/`Returning` while `Injured` or `Strain >= 0.6`).

Pops a personal smoke cloud right at `Position`, consumes `Kit` (`Spent`), and schedules `NextReport = tick + 1`. Stationary observers explicitly keep their smoke pocketed.

**Judgment**

Fantastic autonomous squad survivability detail — medics and pressured walkers instinctively pop smoke.

**Recommendation**

Note: `SmokeCover` fires on `Position` instantly without a throw animation/delay or friendly-LOS downside check (though `ClearSmoke` is symmetric, so popping smoke at your own feet also blinds your own squadmates behind you!). Usually helpful when retreating/rescuing. Keep as-is.

Test cited (`InfantryChecks.Kit`, `SmokeChecks`) · [People.cs:54-64,226-240](../Assets/Scripts/Simulation/People.cs#L226-L240)

#### IND-033 · Personal Kit — Field Dressing & Thermos (`AidStep` / `ConditionStep`)

Non-smoke slots receive `Dressing`, `Thermos`, `MapCase`, or `Rope`.

`Special.Dressing` adds an instant `+0.20` aid jump when tending a patient with `Aid < 0.8` (single use). `Special.Thermos` instantly restores `-0.15` fatigue when resting quietly with `Fatigue > 0.7` (single use). `MapCase` and `Rope` are purely cosmetic/silhouette props.

**Judgment**

Neat micro-variation across soldiers in a squad.

**Recommendation**

Preserve this behavior.

Test cited (`InfantryChecks.Kit`) · [People.cs:973-977,1096-1101](../Assets/Scripts/Simulation/People.cs#L973-L977)

### Grenades and blast effects

#### IND-034 · Autonomous Grenade Decision & Throw Qualification (`CanThrow` / `TryThrow`)

`Line`/`Guard` (`2` grenades) or `Scout` (`1` grenade). `!SuppressionOrdered`, `!Launcher`, `!Pinned`, `8–24 m` range (`InThrowRange`), `tick >= NextThrow` (260–324 ticks personal) AND `tick >= Team.NextAreaEvent` (`400..490` ticks squad-wide!). Target must be `Sheltered`, `Armored`, OR have a second visible enemy teammate within `4 m` (`cluster`).

Scatters aim `0.8–4.6 m`, traces 3D parabolic arc (`TraceGrenade`, including bouncing off walls and dropping off ledges!), verifies no friendly grenade within `9 m` and no friendly soldier within `5 m` of either target or final `Landing`. On throw: `Flight = 20` ticks (`1 s`), `Fuse = 30` ticks (`1.5 s`), `Release = tick + 8`.

**Judgment**

Prevents grenade spam (`NextAreaEvent`) and suicide throws. Minor quirk: `Clear()` (`Combat.cs:2491`) checks flat 2D `DistanceSquared(mate.Position, point) < 25` against global `people` without comparing floor elevation — so a friendly on a 2nd-floor terrace blocks a ground-floor throw, and it checks live unseen friendlies.

**Recommendation**

Compare `Mathf.Abs(mate.FloorHeight - landing.y) < FloorTolerance` in `Clear()` when inside buildings so upstairs teammates don't veto ground-floor grenades.

Test cited (`ResponseChecks.WitnessedFire`, `BehaviorChecks.GrenadeCover`, `BehaviorChecks.FallingGrenade`, `BehaviorChecks.GrenadeHull`) · [Combat.cs:1003-1008,2465-2496](../Assets/Scripts/Simulation/Combat.cs#L2465-L2496)

#### IND-035 · Interrupted Throw Windup (`UpdateThrows` / `ThrowInterrupted`)

Thrower dies, goes `Unable`, dives, leaves post, or ducks for an enemy grenade during the `8`-tick windup (`Ticks < round.Release`).

The order commits the grenade to its path. If the throwing animation ends early, the visible release moves earlier. The original landing point and fuse are retained in the interrupted window drill.

**Judgment**

A player may see the projectile leave an interrupted animation. The test explicitly requires the landing to stay the same. This is a timing choice with a visible consequence.

**Recommendation**

Make the moment of commitment clear in the animation. Changing the landing after injury would change the existing gameplay rule.

Test cited (`BehaviorChecks.InterruptedThrow` covers a fatal injury, a dive and a collapsing building) · [Combat.cs:615-617,2017-2040](../Assets/Scripts/Simulation/Combat.cs#L2017-L2040)

#### IND-036 · Grenade & Incoming Shell Warning Reactions (`Scatter` / `Incoming` / `Dive` / `DuckForGrenade`)

Grenade lands (`Tick + 20`, 0.5 s before fuse) within `FragmentRadius = 4.5 m` with clear fragment path and no smoke. OR artillery shell is `12` ticks from impact within `22 m` (`65%` chance).

Indoor occupants duck (`DuckForGrenade`, drops target & fire gesture until `explosion + 1`). Outdoor soldiers `Dive` (`DiveTicks = 14`, tries `0° / ±48°` at `3.1 m` then `1.65 m`, staying on trench floor if in a trench, avoiding rails/vehicles/other divers via `DiveClear`). If boxed in, flinches in place. On finishing dive, re-plans old route (`DiveStep:1452`).

**Judgment**

Extremely visceral, fair counterplay to grenades and artillery.

**Recommendation**

Preserve this behavior.

Test cited (`BehaviorChecks.GrenadeWarnings`, `BehaviorChecks.DiveSpace`, `BehaviorChecks.ScatterClearance`) · [Combat.cs:959-968,1345-1454,2610-2687](../Assets/Scripts/Simulation/Combat.cs#L1345-L1454), [Mortars.cs:323-328,895-915](../Assets/Scripts/Simulation/Mortars.cs#L895-L915)

#### IND-037 · 3D Blast, Fragment Cover Classification & Pressure Knockdown (`Explode` / `FragmentCover` / `BlastPerson`)

Grenade, autocannon, tank HE, mortar, howitzer, rocket, or Hellfire burst.

Traces 3D rays through walls, roofs, vehicle hulls, trench lips, and window openings. Classifies exposure: `Slit = 0.012`, `Lip = 0.024`, `Window = 0.04`, `Rest = 0.06`, `SameBay = posture` (`0.26` prone/ducked, `0.5` indoor, `0.66` crouch, `1.0` stand). Pressure still applies (`0.2x` even if `Blocked`) and knocks down exposed bodies inside `charge.Core` (`KnockDown`, releasing carried patients). Nearby blasts (`< 25 m`) also widen squad `Spacing += 0.25`.

**Judgment**

Best-in-class RTS blast physics — diving prone or hugging a trench floor dramatically cuts casualties while a shell landing inside the same bay is lethal.

**Recommendation**

Preserve this behavior.

Test cited (`BehaviorChecks.ShellCover`, `BehaviorChecks.TrenchBlast`, `BehaviorChecks.ShellWindow`, `BehaviorChecks.HullBlast`, `BehaviorChecks.BlastRecovery`) · [Combat.cs:2623-2830](../Assets/Scripts/Simulation/Combat.cs#L2623-L2830)

#### IND-038 · Building Collapse Drops Seated Grenades (`UpdateThrows:2003-2016`)

A building supporting an airborne or landed grenade changes damage stage or collapses mid-fuse.

Airborne grenades re-trace their remaining arc against the new building shell. Landed grenades fall under `Shell.Gravity` toward the rubble floor (`FallHeight`), detonating midair if the fuse expires first.

**Judgment**

Extraordinary attention to physical continuity.

**Recommendation**

Preserve this behavior.

Test cited (`BehaviorChecks.FallingGrenade`, `BehaviorChecks.CoincidentFalls`) · [Combat.cs:1985-2016](../Assets/Scripts/Simulation/Combat.cs#L1985-L2016)

### Buildings, windows and collapse

#### IND-039 · Window Peeking, Ducking & Launcher Sill Reload (`Cover`)

Soldier `AtPost` at a building port (`HasPort`).

Peeks (`Exposed = true`) when `!Pinned && tick >= DiveUntil` and either firing, aiming (`Max(RoundAt, readyAt) - tick <= (pressed ? 3 : Launcher ? 12 : 8)`), or periodic lookout window (`8/24` ticks pressed, `9/16` alert, `32/100` calm). `Launcher` behind a real sill (`HasSill`) automatically ducks below the sill during reload until `KneelTicks` before `NextRound`. `Ducked = !Exposed && alert`.

**Judgment**

A duck resets the steady count when readiness is evaluated. Short peeks can reduce focus. Continuous exposure can preserve it.

**Recommendation**

Keep sill reload and peek rhythm, but do not zero `steadyTicks` in `ReadyToFire()` during short `Ducked` intervals against the same `Target`.

Test cited (`BuildingChecks.WindowLaunch`, `BehaviorChecks.Contacts`) · [Combat.cs:970-996](../Assets/Scripts/Simulation/Combat.cs#L970-L996)

#### IND-040 · Entry-Time Window Optimization & Specialist Reservation Swap (`Approach` / `ChooseWindow`)

Entering a `CanAdapt` house (`AtDoor`).

Re-evaluates `WatchReport(tick)` at the doorway (`ChooseWindow`). If a squadmate outside is a `CanReserveShot` (`Launcher` or `Sniper` with ammo), lets them claim/swap the best firing window *before* the escort enters (`ChangePost`) so an escort doesn't steal the only rocket/sniper angle.

**Judgment**

Solves a super annoying RTS frustration where riflemen hog the only window facing an enemy tank.

**Recommendation**

Preserve this behavior.

Test cited (`BuildingChecks.EntryWindows`, `BuildingChecks.LauncherWatch`) · [Structures.cs:1505-1550](../Assets/Scripts/Simulation/Structures.cs#L1505-L1550)

#### IND-041 · Automatic Indoor Window Shifting & Quiet Patrol (`Watch` / `Round` / `Response` / `Patrol`)

`AtPost` in a `CanAdapt` house, `Target == null`, `Strain < 0.3`, `!Contested`, `FreeToShift` (or `DirectedTarget`).

On a report (`nextResponse`, every `14–20` ticks): shifts to a free window that covers the reported threat/opening (up to 2 covering guards. Prioritizes same-floor shortest hall path, keeps sole watch on other sides unless `Launcher`/`ForcedTarget` needs the shot). Quiet (`nextWatch`, every `40–62` ticks, `nextRound` 10 s): rotates onto unwatched sides without giving up a clear outlook for a blocked one. Bunker relief slots (`post 3–4`, `!HasPort`) automatically move forward into any `FreeSlit()` (`0/1/2`, preferring central gun `1`).

**Judgment**

Makes garrisoned houses feel genuinely staffed by thinking soldiers rather than static turrets.

**Recommendation**

Preserve this behavior.

Test cited (`BuildingChecks.DirectedWatch`, `BuildingChecks.TacticalWatch`, `BuildingChecks.StackedWindows`, `BuildingChecks.BunkerWatch`, `FieldChecks.WindowWatch`, `FieldChecks.TerraceWatch`) · [Structures.cs:847-1002,1594-1695](../Assets/Scripts/Simulation/Structures.cs#L847-L1002)

#### IND-042 · Contested Doorway Melee (`WaitForEntry` / `ResolveEntry` / `GiveGround`)

Hostile infantry reaches the door of an occupied `CanAdapt` building (`!Service`, `!Collapsed`).

Adds attacker to `arrivals`. Closest indoor defender along actual hall/stairs (`HallLength`) walks down to meet them (`MeetAtDoor`). Once `guard.AtDoorway`, computes `edge = arrivals[0].Readiness - guard.Readiness + 0.28 * (Min(3, support) - Min(3, backup)) - 0.10` (`-0.10` defender bias. Upstairs/roof `backup` weighted `1/(1 + Level)`). `balance` integrates at `0.15..0.55/sec`. Hitting `±1` forces the loser to `GiveGround` (defender exits, attacker falls back `Outside`). If the whole attacking squad loses the door, sets `Team.EntryLostUntil = tick + 160` (fast 1-second surrender window for AI!). If only immobile casualties remain inside, they are ejected immediately.

**Judgment**

Tense, fair, non-random CQB doorway resolution. Minor 3-army edge bug: `arrivals` is a single list per `Structure` — if two different hostile armies (e.g. Alder and Birch) simultaneously queue at Thorn's door, `support` sums *both* hostile armies' readiness together to help `arrivals[0]`.

**Recommendation**

Filter `support` in `ResolveEntry` (`Structures.cs:809`) to only count `arrivals[i].Team.Side == arrivals[0].Team.Side`.

Test cited (`FieldChecks.DoorContest`, `BuildingChecks.StairOrders`) · [Structures.cs:718-829,1280-1314](../Assets/Scripts/Simulation/Structures.cs#L761-L829)

#### IND-043 · Progressive Structural Damage & Room Loss (`LosePost` / `Stage`)

Building crosses `Integrity` thresholds (`0.75 / 0.50 / 0.25 / 0.0` → `Stage 1/2/3/4`).

Drops nearest posts to `BreakOrigin` (`Stage 3` closes roof terrace access). Occupants at invalidated posts call `LosePost`: if still outside, silently switches reservation to another open window without replanning. If inside, exits (`LeaveRoom`) and moves to sheltered side outside (`Outside`, `FinishExit:1787`).

**Judgment**

Smooth, non-punishing evacuation as buildings crumble instead of instant squad deletion.

**Recommendation**

Preserve this behavior.

Test cited (`BehaviorChecks.Displacement`, `BuildingChecks.StructuralDamage`, `BuildingChecks.TornRoof`) · [Structures.cs:139-174,1055-1064,1318-1324](../Assets/Scripts/Simulation/Structures.cs#L139-L174)

#### IND-044 · Stairway Redirection Mid-Climb (`Indoors:1659-1671`)

Soldier walking between posts inside a building (`Duty == Holding`) with a `DirectedTarget` (`ForceTarget`).

Only reconsiders switching windows at a junction or stair landing (`turning`), never snapping mid-flight.

**Judgment**

Clean indoor pathing hygiene.

**Recommendation**

Preserve this behavior.

Test cited (`BuildingChecks.StairOrders`) · [Structures.cs:1659-1671](../Assets/Scripts/Simulation/Structures.cs#L1659-L1671)

### Trenches, traffic and casualty care

#### IND-045 · Trench Vigil Rotation & Stand-To Wave (`KeepTrenchWatch` / `Heed` / `AtParapet`)

Stationary human soldiers on a connected trench floor (`InTrench`, every `4` ticks).

Groups connected cuts into union-find `Run`s. Surveys 8 compass bearings (`WatchRange = 40 m`). Elects minimum watchers (`WatchReach = 34 - 2*openGround`) to stand at the parapet (`Vigil.Watching`, `15–21 s` shifts, overlap handover `16` ticks) while others rest below the lip (`Vigil.Resting`). Any roused soldier sends a stand-to wave down the run at `~8 m/s` (`Vigil.Alert`), staying up `6–9 s` past the alarm. Important combat interaction: `BodyStance()` (`Combat.cs:1973`) raises `Crouch → Stand` torso height (`1.38 m` vs `1.02 m`) when `Peeking` (`Vigil >= Watching` or aiming/firing).

**Judgment**

Extraordinary immersion — trenches breathe with rotating sentries and rippling stand-to alarms, and sentries actually expose head/shoulders over the lip.

**Recommendation**

Preserve this behavior.

Test cited (`ShelterChecks.WatchGround`, `BehaviorChecks.TrenchParapets`) · [TrenchLinks.cs:568-688,1110-1212](../Assets/Scripts/Simulation/TrenchLinks.cs#L1110-L1212), [Combat.cs:1970-1980](../Assets/Scripts/Simulation/Combat.cs#L1970-L1980)

#### IND-046 · Trench-Floor Navigation & Blocked-Cut Holding (`UseTrenchRoute` / `RejoinTrench` / `KeepsTrench`)

Walking between two points on a connected trench floor (trench orders, sapping, linked gun doors, protected rescues).

Plans strictly on the quarter-metre trench floor (`TrenchWalk.Plan`) instead of climbing out over the berm. If a bend is temporarily obstructed (`Passage.Blocked`), `BlockedFootStop` holds `Stalled = true` (`HeldUp`) and retries rather than exposing the soldier on open ground. `RejoinTrench` opportunistically re-enters newly dug cuts.

**Judgment**

Prevents the #1 RTS trench bug (soldiers climbing out of trenches into MG fire to cut a corner).

**Recommendation**

Preserve this behavior.

Test cited (`CohesionChecks.TrenchShift`, `FieldChecks.TrenchApproach`, `BehaviorChecks.TrenchDiversion`) · [TrenchLinks.cs:261-338,459-566](../Assets/Scripts/Simulation/TrenchLinks.cs#L506-L566), [People.cs:332-341](../Assets/Scripts/Simulation/People.cs#L332-L341)

#### IND-047 · Queued Foot Pathfinding Budget & Reversible First Step (`FootRoute` / `StartFootOrder` / `Borrow`)

Long foot route exceeds per-tick `WalkSlice` (`960` normal, `640` at `>= 128` participants).

Followers try `Borrow()` from their leader or peers first (`< 15 m` goal gap) to avoid duplicate A* searches. Otherwise `FootRoute` queues the search (`pendingFoot = true`), sets `steps = [Position]`, and `StartFootOrder` takes a reversible `<= 1 m` first step while waiting so the squad reacts visually with zero frame spike.

**Judgment**

Clever engineering for smooth 20 Hz ticks at high unit counts.

**Recommendation**

Preserve this behavior.

Test cited (`LoadChecks`, `CohesionChecks.GuideEdits`) · [People.cs:431-620](../Assets/Scripts/Simulation/People.cs#L431-L620), [Movement.cs:1931-1947](../Assets/Scripts/Simulation/Movement.cs#L1931-L1947), [Routes.cs:65-86,1205-1216](../Assets/Scripts/Simulation/Routes.cs#L65-L86)

#### IND-048 · Congestion Bypass, Replanning & 20-Second Stall Backoff (`TravelStep:2236-2368`)

Walker makes `< 1 m` progress toward goal/route (`confined`) or `< 0.6 m` route progress (`stall`).

At `confined >= 30` (`1.5 s`): `StepAround` inserts a lateral bypass around a `Blocker` (or trench-floor bypass). At `confined >= 100` (`5 s`) / `stall >= 80` (`4 s`): replans (staggered across 4 ticks for foot) and drops formation pull (`independentUntil = tick + 140`). At `confined >= 200` (`10 s`) on `SeekingShelter`: settles in place (`Resting`). At `confined >= 400` / `stall >= 400` (`20 s`): sets `Stalled = true` (`HeldUp`), clears path, and retries with exponential backoff (`40 + 40*retries` ticks, up to 5 retries).

**Judgment**

Robust deadlock recovery without instant giving-up on crowded bridges.

**Recommendation**

Preserve this behavior.

Test cited (`CrowdChecks`, `FieldChecks.SharedCorridor`, `CohesionChecks.BarrierDetour`) · [Movement.cs:1267-1299,2136-2145,2236-2368](../Assets/Scripts/Simulation/Movement.cs#L2236-L2368)

#### IND-049 · Infantry-Vehicle Shared Road Negotiation (`ShareRoad` / `CrossLane` / `ChooseShoulder` / `Clearance`)

Infantry walking across or standing in a moving/parked vehicle's lane.

Crossers compare crossing time vs vehicle arrival (`CrossLane`): wait on verge (`stopShort`) if too late, else signal `driver.AllowCrossing` so vehicles smoothly yield. Parallel walkers sidestep onto shoulders (`ChooseShoulder`) and warn squadmates (`WarnTraffic`). Idle friendly files stalled ahead of a queued truck sidestep together (`2191-2206`). If an immobile casualty traps a vehicle for `20 s` (or confirmed no detour), `ClearRoad` eases the casualty `2.5–7 m` onto the verge so freight isn't permanently gridlocked.

**Judgment**

Surprisingly graceful mixed-traffic choreography — far better than tanks crushing or endlessly jittering behind riflemen.

**Recommendation**

Preserve this behavior.

Test cited (`RoadChecks.MixedTraffic`, `LocalTrafficChecks`, `FieldChecks.MotorTraffic`) · [Movement.cs:1011-1091,1537-1846,2188-2207](../Assets/Scripts/Simulation/Movement.cs#L1537-L1846)

#### IND-050 · Autonomous Battlefield Casualty Aid, Triage, Carry & Evacuation (`AidCost` / `Assist` / `AidStep` / `ReceiveAid`)

`AvailableForAid` soldier observes a friendly casualty within `16 m` (`gap < 256`).

Priority (`AidCost`): `Unable` (boosted by urgency as `AidDeadline - Bleeding < 300`, `-24` own squad) → `Injured` (`+512`) → `Dead` (medics only, `< 12 m`, `!UnderFire`, `+1024`). Non-medics: max 1 helper per squad. `Guard`/`Careful` cap `Unable` reach at `8 m`. Only `Kind` treats `Injured` squadmates (`<= 6 m`, quiet) or non-squad `Unable`. On contact: `Unable` casualties are carried (`Duty.Carrying`, `Dragging` if strained/news) to a Clinic/FOB (`Evacuation`, medics) OR nearest `Refuge` (non-medics / if exposed), then stabilized (`4 s` medic, `8 s` non-medic, `+0.2` with `Dressing`) from `Unable → Injured → Fit` (`+16 XP`). Failed legs (`240` ticks no progress) defer for `160` ticks (`DeferAid`) to prevent alternating loops between two blocked patients. Clinics (`4–5 s`), HQ (`5 s`), Ambulances (`6 s`), Outposts (`12 s`), and Frontier Field Stations (`12 s`) heal passively (`BaseCare`, fastest single provider wins).

**Judgment**

Probably the best autonomous battlefield medevac simulation in any RTS. Watch-out: `AvailableForAid` requires `Team.Work == null && Team.Garrison == null && Building == null`, so soldiers inside a building or helping on a work site never step out to grab a bleeding buddy 2 m outside the door.

**Recommendation**

Consider allowing an idle overflow member waiting *outside* a full garrison (`!Inside && Post < 0`) to assist a dying buddy right beside them.

Test cited (`BehaviorChecks.Triage`, `BehaviorChecks.Volunteers`, `BehaviorChecks.TrenchCare`, `BehaviorChecks.InterruptedPickup`, `BehaviorChecks.SharedCare`, `BehaviorChecks.MobilityDuringRescue`, `BehaviorChecks.ClosedCare`, `BehaviorChecks.QueuedCarry`) · [People.cs:651-1030](../Assets/Scripts/Simulation/People.cs#L651-L1030), [Medbay.cs:85-163](../Assets/Scripts/Simulation/Medbay.cs#L85-L163)

## Interacting rules

These are predictions from the original review. See [what changed since the review](#what-changed-since-the-review) for later observations and fixes. The word “test” below identifies a related fixture, which may cover only one side of the interaction.

#### XST-001 · Pressure at a window and time to regain aim

Garrisoned `Line`/`Guard`/`Sniper` at a building window takes any pressure (`Strain >= 0.3`).

A pressed soldier may peek during the last three ticks before firing. Periodic looks and firing or aiming can keep the soldier visible longer. Ducking resets steady aim. The code alone does not give the number of steady ticks accumulated before the next round.

**Judgment**

An occupant who repeatedly ducks may trade accuracy for protection. The size and frequency of that trade are unmeasured.

**Recommendation**

Decay `steadyTicks` slowly while `Ducked` on the same `Target` instead of zeroing it, or peek `12–16` ticks ahead of `RoundAt`.

Source inference · [Combat.cs:839-858,970-996](../Assets/Scripts/Simulation/Combat.cs#L839-L858)

#### XST-002 · Distant Sighting Triggers Overwatch Without Sprint (`March` × `CloseTo` × `TravelStep`)

`Line`/`Guard` squad marches past an enemy spotted at `61–125 m` (no rounds landed yet).

A recent sighting can trigger alternating overwatch even when the contact is too far away to raise the close alarm. With no incoming pressure or Run order, the advancing soldiers can keep walking. As the groups swap, one soldier can now stop early to take over the watch if another can keep moving.

**Judgment**

The [handover drill](#c-04--stopping-to-aim) measured uninterrupted movement and aim through one swap. It did not measure time to reach the destination or the cost of sprinting. The original estimate of half speed was unverified.

Source inference · [Skirmish.cs:535](../Assets/Scripts/Simulation/Skirmish.cs#L535), [Combat.cs:1303](../Assets/Scripts/Simulation/Combat.cs#L1303), [Company.cs:471](../Assets/Scripts/Simulation/Company.cs#L471), [Movement.cs:2394](../Assets/Scripts/Simulation/Movement.cs#L2394)

#### XST-003 · Returning to a previous position after a launcher shot

Stationary (`!Walking`) `AntiArmor` slot 0 fires a rocket (`fallBackAt = tick + 5`) with `!HoldingStation && !TrenchDuty`.

The earlier logic preserved a firing point as a destination even when no march was underway. After resting in shelter the soldier could walk back into the open.

**Judgment**

Preserving an onward order is important. Returning to the previous firing position without an order is surprising.

**Checked in `5728a5b7`**

An idle launcher stayed in the trench after recovery and accepted an explicit order to return. A moving launcher continued marching. See IND-022.

[BehaviorChecks](../Assets/Editor/BehaviorChecks.cs) · [People.cs](../Assets/Scripts/Simulation/People.cs#L1112-L1123)

#### XST-004 · A second threat on the same march

A marching rifleman crosses two exposed areas on one movement order.

After a first interruption, another voluntary break requires a quiet advance, a new source of fire or armour, at least 25 m of progress toward the goal, at least 25 m between danger positions and eight seconds beyond the movement commitment. The second stop requires reachable cover. A Run order does not take this extra voluntary break.

**Judgment**

The source of danger is estimated by position. Nearby shooters can count as one threat. A moving enemy that reappears elsewhere after a lull can count as new. Wounds, pinning and fatigue have separate rules.

**Regression**

Compare a vehicle keeping pace, renewed fire from the same place, and a separate contact on the flank. Each should leave the original destination intact.

[Movement rule](../Assets/Scripts/Simulation/People.cs#L1055-L1072) · [MultiAmbushInterrupt](../Assets/Editor/BehaviorChecks.cs#L4112-L4157)

#### XST-005 · An empty squad and a truck waiting apart

A driver can stop 76 m from the recipient while supplies transfer only within 15 m. Previously the driver could report arrival indefinitely. Only a vehicle receiving supplies had a separate timer for a failed handoff.

An empty squad now waits until the driver stops. The commander checks four places around the truck and looks for a reachable direct walk that avoids reported threats. If danger clears while the squad is waiting, the driver can close the gap. A squad with armed escorts still fighting keeps its position. The last guard keeps its relief rules.

**What ends the wait**

Once the truck parks, a smaller gap or more ammunition can extend the handoff. Without progress for 900 ticks (45 seconds), the commander can send the squad back for supplies. This is a decision to try another source. There is no promise of delivery if every route is blocked or the supply points are empty.

**Regression**

The test checks the order issued to a dry squad, an intervening enemy, an expired report, an empty launcher with armed escorts and a handoff that stops making progress. It stages the reports, so it cannot measure how long the actual walk or transfer takes.

[Driver progress](../Assets/Scripts/Simulation/Commander.cs#L775-L799) · [Recipient orders](../Assets/Scripts/Simulation/Commander.cs#L2370-L2408) · [EmptySquadMeetsStandoffTruck](../Assets/Editor/DecisionChecks.cs#L2581-L2638)

#### XST-006 · Manual orders surviving an AI takeover

Human sets a squad to `Prone` (`OrderedStance = Prone`) or `SuppressionOrdered = true`, then hands control over to AI (`Handover`).

Previously, a team ordered to suppress without a forced target or Hold Fire could skip the reset. A manual posture also survived takeover.

**Judgment**

The incoming AI should retain the march and react to actual pressure without inheriting a human’s fire or stance override.

**Checked in `5728a5b7`**

Both peers cleared manual posture and suppression on the transferring side. Taking over another army first left these settings intact. Reclaim did not restore them.

[Handover](../Assets/Scripts/Simulation/Skirmish.cs#L709-L728) · [IndependentArmies](../Assets/Editor/LanStateChecks.cs)

#### XST-007 · Move Order Silently Cancels `ForcedTarget` Despite Independent-Fire-Discipline Comment

Player sets `ForceTarget` on an enemy MG/tank, then clicks `Move` or `Garrison` to reposition the squad for a better angle.

`IssueOrder` line 226 runs `if (s.ForcedTarget.HasValue) s.DirectFire(Ticks);` — wiping `ForcedTarget` immediately on order dispatch (even before radio delivery!) while `HoldFire` and `SuppressionOrdered` survive.

**Judgment**

Surprises players trying to micro an AT team or sniper into a flanking position while focused on a specific target.

**Recommendation**

Remove line 226 (let `SampleContacts` handle auto-release when target is lost/dead) or keep it only for `Intent.Work`/`Supply`.

Source inference · [Orders.cs:226](../Assets/Scripts/Simulation/Orders.cs#L226), [Skirmish.cs:14-15](../Assets/Scripts/Simulation/Skirmish.cs#L14-L15)

#### XST-008 · An injury after a throw is committed

Soldier starts throwing a grenade (`LaunchGrenade` adds to `live` immediately at tick `T`, `Release = T + 8`), then is killed or knocked down at tick `T + 2`.

The soldier stops the throwing animation. The visible release comes forward. The simulation keeps the committed throw, whose usual flight ends at tick T + 20 and whose fuse expires at T + 30. The landing distance depends on the original path.

**Judgment**

The throw can look impossible when the player sees an injury before the hand appears to let go. The interrupted-throw test explicitly preserves this outcome.

**Recommendation**

Compare frames immediately before and after an interruption. Align the hand animation and visible release with the intended commitment point before considering a different damage rule.

Test cited (`BehaviorChecks.InterruptedThrow` checks that one grenade remains with the original landing and explosion time) · [Combat.cs:2017-2040,2517-2526](../Assets/Scripts/Simulation/Combat.cs#L2017-L2040)

#### XST-009 · Blocked exits after the loss of a transport

Loaded transport (`Warden`/`IFV`/`Hauler`/`FieldBus`) is destroyed in a narrow alley/pileup where `ExitSpots(..., emergency: true)` returns `false`.

Emergency dismount tries extra space and a less restrictive second pass. If it still cannot place everyone, the riding reference can remain set. The transport update retries while passengers remain aboard.

**Judgment**

A squad could be inaccessible as long as the exit stays blocked. There is no measured duration here. Test clearing an exit after several failed attempts.

**Recommendation**

Verify each survivor exits exactly once when a space opens. Keep the checks against overlapping other people and hulls.

Source inference · [Transport.cs:86-98,208-231](../Assets/Scripts/Simulation/Transport.cs#L86-L98)

#### XST-010 · Escalated 3–4 Squad Conquest Assault Silently Downgrades `Flank`/`Feint` to `Advance`

Conquest retry commits `3` or `4` squads (`limit = 4`).

`Decide()` checks `bool pair = assault.Count >= 2` and scores `Flank`/`Feint` normally. If either wins, `StartLeg()` checks `assault.Count == 2` (`lines 1927-1928`), fails, and silently forces `plan = Approach.Advance` — bypassing `Advance`'s habit/record penalty.

**Judgment**

Large 3–4 squad retries NEVER flank or feint. They always blob straight down the `Advance` lane.

**Recommendation**

Support `assault.Count >= 2` in `Pair`/`Maneuver` (assigning `support` + multiple `flank` groups, or split evenly), or set `pair = assault.Count == 2` in `Decide()`.

Source inference · [Staff.cs:364,374-375](../Assets/Scripts/Simulation/Staff.cs#L364-L375), [Commander.cs:1927-1928,2555-2560](../Assets/Scripts/Simulation/Commander.cs#L1927-L1928)

#### XST-011 · A missing casualty holds a replacement slot

A soldier dies in armor-covered ground or `> 12 m` from any medic. Surviving squad retreats to a fully stocked home FOB.

The vacancy check requires both recovery and a matching report. Until those arrive, a well-supplied home base alone cannot restore a lost specialist.

**Judgment**

A squad can remain depleted for an entire match if the body stays inaccessible. Recovery can still reopen the slot.

**Recommendation**

Allow confirmed-dead slots to be replaced at an FOB after a timeout (e.g., 120 s) even without body recovery (with a log message noting MIA replacement).

Source inference · [Replacements.cs:121-130](../Assets/Scripts/Simulation/Replacements.cs#L121-L130), [People.cs:689-691](../Assets/Scripts/Simulation/People.cs#L689-L691), [Commander.cs:726](../Assets/Scripts/Simulation/Commander.cs#L726)

#### XST-012 · Friendly mortar missions during a Conquest advance

AI fields `Mortar` or rocket/howitzer `Battery` in `BattleMode.Conquest` (`towns.Count == 0`).

Town planning explicitly checks friendly missions. A Conquest movement order may lack that check. Automatic fire can cancel remaining rounds when allies enter the danger area, but shells already in flight can still land.

**Judgment**

The risk depends on order timing and the path actually followed. Record routes and each remaining impact in both modes.

**Recommendation**

Collect `mortarWarnings` in all modes and apply `CrossesFire`/`WaitForFire` in Conquest `Army()`/`Maneuver()` too.

Source inference · [Commander.cs:601-607](../Assets/Scripts/Simulation/Commander.cs#L601-L607), [TownOrders.cs:315-373](../Assets/Scripts/Simulation/TownOrders.cs#L315-L373)

#### XST-013 · Grenade Friendly-Safety Check Ignores Building Floor Height (`TryThrow.Clear`)

Friendly soldier stands on the 2nd floor or roof directly above/within `5 m` (2D) of an enemy outside the ground-floor wall.

`Clear(point)` tests 2D `DistanceSquared(mate.Position, point) < 25` without checking `FloorHeight`, blocking valid ground-level grenade throws whenever a teammate is upstairs.

**Judgment**

Urban multi-storey fights silently suppress grenade usage.

**Recommendation**

Check 3D vertical separation (`Mathf.Abs(mate.FloorHeight - height) < FloorTolerance`) inside `Clear()`.

Source inference · [Combat.cs:2487-2495](../Assets/Scripts/Simulation/Combat.cs#L2487-L2495)

#### XST-014 · 3-Army Doorway Contest Pools Rival Attackers Together (`ResolveEntry`)

3- or 4-army match (`Birch`/`Flint`). Soldiers from two *different* hostile armies arrive simultaneously at a third army's occupied house door.

`arrivals` holds all non-defender waiters in one list. Line 809 sums `support += arrivals[i].Readiness` across *all* entries, so Army B inadvertently boosts Army A's melee power against Army C's defender.

**Judgment**

This concern requires at least three armies. A two-army fight cannot demonstrate it.

**Recommendation**

Only sum `support` for `arrivals[i].Team.Side == arrivals[0].Team.Side`.

Source inference · [Structures.cs:807-814](../Assets/Scripts/Simulation/Structures.cs#L807-L814)

#### XST-015 · Retired Role Residue (`Scout`, `Specialist`, `Engineer`, `Workshop`) Inside Active Simulation

`Profile.Retired()` disables `Scout`, `Specialist`, `Engineer`, `Workshop` from recruitment (`Force.Offers`), yet simulation files still branch on them.

`Role.Scout` still has special sight (`170 m`), `ScoutRestraint = 45 m`, `sightScale = 0.8`, `10`-round mag, `Radio = 1`, `1` grenade, and roof-terrace priority (`Structures.cs:685`). Not a crash bug, but adds branching complexity and misleading constants when reading/balancing live infantry combat.

**Judgment**

Confuses designers auditing `Combat.cs` (e.g., `Scout` vs `Sniper` `scout` boolean on line 2170).

**Recommendation**

Either un-retire `Scout` deliberately or prune dead `Scout` branches / centralize retired-role handling.

Source inference · [Company.cs:151](../Assets/Scripts/Simulation/Company.cs#L151), [Combat.cs:24,651,769-793,1042,2169-2170](../Assets/Scripts/Simulation/Combat.cs#L769-L793), [People.cs:215,1531](../Assets/Scripts/Simulation/People.cs#L215)

## What to watch in play

In the launcher check on `7306acc2`, hovering the team covered part of the reported vehicle icon. The minimap had discarded the field label positions. After preserving them, the `96cde766` capture shows the tooltip below the team with the vehicle and report still visible. The player check also verifies the marker remains protected after the minimap draws. The marksman and launcher range labels stayed visible.

These are Gemini's proposed observations for a playtest. Each includes a way to tell competing explanations apart.

| Player experience | Check before changing the rule |
|---|---|
| The entire squad answers a close enemy at once. | Compare the tick of first sight, each soldier's aim time and the firing animation. The six close drills confirm the speed of the response. |
| A garrison loses a firefight despite good protection. | Compare exposure and steady aim on the actual firing ticks. Count injury and suppression on both sides. |
| A launcher operator steps back into the street after firing. | Keep watching through rest, then inspect the old goal, the interrupted order and any new instruction. |
| A flanking squad comes under fire before it turns. | Compare the waypoint to the report the commander had at planning time. Record actual sight, cover and the chosen support position. |
| A team walks under covering fire even though it can see a distant opponent. | Record the alarm timer separately from the overwatch assignment. A soldier can see farther than the distance used by the local alarm. |
| A grenade appears to arrive after its thrower goes down. | Compare the thrower's state, the visible windup, the live round and its impact. Check each side's view to avoid revealing a hidden casualty. |
| A squad remains depleted at base. | Check the reported casualty's identity, staff and supply costs, nearby services, time out of combat, vacancy and entry point. |
| Different modes make the same bot look more or less capable. | Compare orders after matching reports. Distinguish capability, available time, transport access and support already in progress. |

### Limits of the wave counter

[RivalWatch](../Assets/Scripts/RivalWatch.cs#L31-L81) looks for an attacking group member with a target and a firing gesture ending 12 ticks later. The [launcher](../Assets/Scripts/Simulation/Combat.cs#L861-L868) sets that timer to its fallback time, five ticks later. A launcher shot alone can therefore go uncounted even though a shot from an escort can count. Detection is sampled every ten ticks and can be inferred from a nearby visible group. The warning data describe what this observer recorded. They are not a direct measurement of when a human noticed the threat.

## Existing and proposed checks

Gemini read the following tests. Their presence establishes what the fixtures try to check. Only the measurements reported in this document are attributed to the runs described here.

| Check File | Key Infantry / AI Assertions Present |
| :--- | :--- |
| [BehaviorChecks.cs](../Assets/Editor/BehaviorChecks.cs) | `PoseDraws` (range/crossing/snap/suppress curves), `CloseResponses`, `CoverArrivals`, `Gestures`, `FireOrders`, `Contacts`, `SightBoundary`, `SupportRoles`, `MortarCrews`, `SupportOrders`, `SupportSafety` (drones), `SuppressionVolunteers`, `SuppressiveFire`, `InfantryBursts`, `FireDiscipline` (`231065c6`), `MovingFire`, `TeamRoles` (AT launch), `LowCover`, `TrenchParapets`, `ObstructedFire`, `CommittedFire`, `ShellCover`, `TrenchBlast`, `GrenadeCover`, `FallingGrenade`, `GrenadeWarnings`, `InterruptedThrow`, `DiveSpace`, `Priorities`, `Triage`, `Volunteers`, `TrenchCare`, `OpenGround`, `HoldGround`, `ArmorCrossing`, `Displacement`, `Escort`, `Recovery`. |
| [DecisionChecks.cs](../Assets/Editor/DecisionChecks.cs) | `ObjectiveArrival`, `BlockedPost`, `CheckpointReports`, `OutpostReports`, `MortarReports`, `ArtilleryPosts`, `MortarApproach`, `MortarDetour`, `ScreenedApproach`, `PendingFlank`, `BlockOrders`, `TownPosts`, `PitCapacity`, `TownRelief`, `GuardHandover`, `SplitGarrison`, `CarryAcrossFlag`, `IsolatedGuard`, `IncomingFire`, `OccupiedHouse`, `DoorwayWarning`, `BlindPost`, `ReportedFloor`, `SharedWatch`, `ArmedWatch`, `HouseCover`, `TownRegroup`, `VacatedHouse`, `TownEngineering`, `TownArmour`, `ForwardWorks`, `PurchasePriorities`, `LauncherLoss`, `Delivery`, `AmbulanceArrival`, `ServiceRounds`, `StagedDelivery`, `ObjectiveCosts`, `LocalObjectives`, `ContestedCheckpoint`, `RetryWithReserves`, `NormalProgression`, `HoldoutEvacuation`, `RoutinePosting`, `ContestedProgression`, `MixedRoster`, `EscortCoverage`. |
| [FieldChecks.cs](../Assets/Editor/FieldChecks.cs) | `Difficulties`, `Modes`, `Rescue`, `Combat`, `Buildings`, `Surrender`, `DoorContest`, `TerraceWatch`, `WindowWatch`, `Movement`, `TrenchOrders`, `TrenchApproach`, `Labour`, `Mortars`, `MobileFire`, `SwitchBadgerRounds`, `BreakSalvo`, `RadioCaptions`, `SupersededOrders`, `UnitOrders`, `ShelterOrders`, `Endurance`, `Formation`, `Conquest`, `Bounding`. |
| [BuildingChecks.cs](../Assets/Editor/BuildingChecks.cs) | `StreetCover`, `Openings`, `GarrisonSpacing`, `RuinWatch`, `DirectedWatch`, `TacticalWatch`, `StackedWindows`, `EntryWindows`, `LauncherWatch`, `WindowLaunch`, `WindowAmbush`, `ContactWatch`, `StairOrders`, `BunkerWatch`, `StructuralDamage`, `TornRoof`, `PostRing`, `Manned`, `GunFires`, `Remanned`, `StaffingOrders`, `MedbayService`. |
| [ShelterChecks.cs](../Assets/Editor/ShelterChecks.cs) | Directional refuge selection, live slot reservation, half-metre trench gaps, crossfire bearing lock (`bearingUntil`), pinning hysteresis, `WatchGround` trench vigil survey. |
| [ResponseChecks.cs](../Assets/Editor/ResponseChecks.cs) | Event-driven `ReviewPending` coalescing, `RidgeContacts` (local callout → head turn → sight), `WitnessedFire` (grenade cluster/friendly check, unseen rockets), `Reloads` (dry reload + magazine LAN/StateHash). |
| [CohesionChecks.cs](../Assets/Editor/CohesionChecks.cs) | `TrenchShift`, `RunnerTrip`, `BarrierDetour`, `MarchSurface`, `ResidentOrders`, `Recovery`. |
| [FactionChecks.cs](../Assets/Editor/FactionChecks.cs) | Union Depot slots + 35% work speed. Frontier parked off-road FieldStation radio + aid + best-single-provider + pending-move cutoff. |
| [TownChecks.cs](../Assets/Editor/TownChecks.cs) | `Territory`, `SupportPosts`, `Flags`, `FriendlyTown`, `StreetFight`, `Forecast`, `FourForces`, `Counterattack`, `SettledTowns`, `TownTrips`, `Handover`, `Relief`, `CommandBus`, `FreeTowns`. |
| [ReplacementChecks.cs](../Assets/Editor/ReplacementChecks.cs) | `Relief`, `CommandHandover`, `BaseReports`, `TwoVacancies`, `LastReturn`. |
| [BalanceChecks.cs](../Assets/Editor/BalanceChecks.cs) | `Pacing` (Holdout), `Run` (TTK), `Counters` (mirrored role matchups), `Batteries`, `BatteryPressure`, `Targeting`. |
| [RadioChecks.cs](../Assets/Editor/RadioChecks.cs) | Voice priority/cooldowns/interruptions, distress escalation, delayed contacts. |

### Twelve regression checks from the review

Four checks have run. Launcher recovery and AI takeover passed on `5728a5b7`. The separate ambush and parked truck cases passed on `dcdfe1a7`. The other eight scenarios are proposals.

1. **`BehaviorChecks`: `WindowAimSettle`** (covers `C-02` / `XST-001`)
   Compare uninterrupted contact, a brief duck and a duck of at least 12 ticks at the same window. Maintain pressure below pinning, keep the target fixed and log exposure, target identity, aim ticks and actual fire through two bursts.
2. **Completed in `BehaviorChecks.TeamRoles` and `MovingFire`** (covers `C-03` / `IND-022` / `XST-003`)
   The idle launcher stayed in the trench and took a new return order. A marching launcher resumed the route and recovered after pinning.
3. **Completed in `BehaviorChecks.MultiAmbushInterrupt`** (covers `C-03`, `IND-020` and `XST-004`)
   On a 120 m march, continuous danger or a return to danger at the same place each caused one stop. A threat on a separate flank after a lull caused two. The soldier finished all three marches.
4. **`BehaviorChecks`: `DistantOverwatchSprint`** (covers `XST-002`)
   Stage an enemy rifle squad at `90 m` in front of an advancing `Line` squad with `NextRound = int.MaxValue`. Assert that either `Overwatch` waits until `alarmUntil` OR the bounding half sets `Running == true` instead of walking at half squad speed.
5. **`BehaviorChecks`: `LongRangeArmorAlert`** (covers `C-01` / `IND-021`)
   Place an enemy `Tank` at `150 m` firing at a marching infantry squad. Assert `ArmorAlert(Ticks)` triggers and triggers cover/avoidance rather than being ignored past `90 m`.
6. **`BehaviorChecks`: `KilledThrowerDropsGrenade`** (covers `IND-035` / `XST-008`)
   Kill a thrower 2 ticks after `LaunchGrenade` (before `round.Release = Tick + 8`). Assert no grenade detonates `20 m` away at the original target.
7. **`DecisionChecks`: `FlankReachAtRifleRange`** (covers `C-01` / `CMD-023` / `CMD-027`)
   Run `PlanFlank` and `SampleApproaches` against an objective on a flat/lightly covered map. Assert `firePost`, `flankWay`, and initial staging `approaches` respect the `125 m` rifle envelope instead of staging at `40–62 m` inside point-blank range.
8. **Completed in `DecisionChecks.EmptySquadMeetsStandoffTruck`** (covers `XST-005`)
   The commander sent the squad along the clear approach and waited on the blocked one. Closing the gap extended the meeting. A stalled delivery prompted a return for supplies. On the blocked route the driver approached after the danger report expired.
9. **`DecisionChecks`: `EscalatedRetryCanFlank`** (covers `XST-010`)
   Trigger a 3- or 4-squad Conquest retry (`limit = 4`) where `Decide()` picks `Approach.Flank`. Assert `StartLeg()` actually executes a flank or `Decide()` excludes `Flank` cleanly.
10. **Completed in `LanStateChecks.IndependentArmies`** (covers `XST-006`)
    Two peers transferred separate stance and suppression orders to the AI, checked the first AI tick and reclaimed the army.
11. **`FieldChecks`: `ThreeArmyDoorContest`** (covers `XST-014`)
    Stage Alder and Birch waiting at Thorn's occupied farmhouse door. Assert `ResolveEntry` does not pool Birch's readiness into Alder's `support`.
12. **`VehicleChecks`: `EmergencyBailoutBlockedAlley`** (covers `XST-009`)
    Destroy a loaded transport wedged between two wrecks/walls. Assert passengers never remain stuck with `squad.Riding != null` on a dead vehicle.
