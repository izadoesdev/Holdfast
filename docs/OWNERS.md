# Who owns what

One writer per surface. If the cause of a fault sits in somebody else's file, tell its owner the file, the line and what you need, or agree who does it. Owners are T3 threads whose names start with "Holdfast ·". The lead keeps this list; change your own line when your job changes and hand it in with your work.

State: 26 December 2026, night.

## Always

| Surface | Owner |
|---|---|
| Order of work, ownership questions, review of results | Orchestrator (Gemini 4 Neon) |
| Merging, the network version number, `CommandPost.cs`, `RadioNet.cs`, `LanState.cs` | Lead |
| Unity, combined builds, player scenarios, captures, frame times | Combined visual verification |
| Follow, the ground lens and its flight from the field, `FieldCamera.cs` | A real lens beside your men |
| Rosters, weapons, purchase values, `VehicleLibrary.cs`, `InfantryKit.cs`, `InfantrySmoke.cs`, `Drone.cs`, `Laws.Barrage.cs`, the entries in `BlastCharge` | National rosters and real weapons |
| Everything that flies, the helipad, ropes, the missile team against aircraft, `Helicopters.cs`, `Landing.cs`, `Laws.Flight.cs` | Helicopters, fast ropes and the helipad |
| Vehicle and weapon models | Vehicle and weapon models |
| How the houses of a surveyed city are drawn: `CityPicture.cs`, `CityMasonry.cs`, `CityFall.cs`, `City.shader`, `Art/city_walls.py` | World, ground and lighting. What such a house consists of, `HouseMesh.cs`, stays with City houses |
| Houses, ruins, trees, ground, light, camps, `Trenchworks.cs`, `TrenchBanks.cs`, `TrenchLinks.cs`, `Minefields.cs` | World, ground and lighting |
| `Breach.cs`, `Posts.cs`, `Interiors.cs`, entry in `Structures.cs` | Building interiors, cutaways and rooftop movement |
| People on foot in `Movement.cs`, `Transport.cs`, `Places.cs`, `March.cs`, `Battlefield.CoverPlaces` and `Refuge`, `Orders.cs` `Issue` and previews | Movement and pathfinding |
| Vehicles in `Movement.cs`, `SupplyLine.cs`, how a hull moves in `FleetView.cs` | Movement and pathfinding (Opus) |
| Soldier models and what they carry | Soldiers of four armies |
| Skeleton, poses, `InfantryMotion.cs`, `CasualtyMotion.cs`, the game side of special teams | Soldier animation |
| Recorded takes, the mine crew's hands | Soldier animation (Opus) |
| Smoke, fire, dust, blast and wash pictures | Desert, construction and combat overhaul |
| Battlefield sound, radio, conversations, `FieldAudio.cs`, `FieldBanter.cs` | Radio and battlefield sound |
| The rotor in `FieldAudio.cs` | Radio and battlefield sound (Opus) |
| Interface files, icons, minimap | Interface, icons and minimap |
| The map's land, living title, loading screen, after-battle page, the guided battle, the card for a vehicle with its men | Interface, icons and minimap (Opus) |

Files that many pieces touch have one writer at a time. Everybody else sends the owner file, line and the hook they need:

| File | Writer |
|---|---|
| `FleetView.cs` | Movement and pathfinding (Opus) for hulls and springs, Helicopters for aircraft |
| `FieldView.cs`, `SoldierHands.cs` | Soldier animation |
| `Commander.cs` | one helper at a time, the lead or the orchestrator gives the turn |
| `Glazing.shader` | World for houses, Vehicle models for burnt-out wrecks, Effects for soot while it burns |
| `docs/FORMULAS.md` | each owner in their own section only |

## Now, in the computer's play and the laws

| Job | Files | Owner |
|---|---|---|
| Hearing a running engine out of sight | `Laws.Hearing.cs`, engine levels in `Laws.Sound.cs` | Who hears a report, and how soon, as one law |
| Watched missions, purchase value and vehicle damage | `MissionEffect` in `Batteries.cs`, `FirePlan` in `Mortars.cs`, `Purchases.cs`, `HullDamage` in `Combat.cs`, `VehicleCrew.cs` | The failing checks, at their cause |
| Which town next, and when a hurt squad goes back | `TownOrders.cs` except the armour loop, `PlanAttack` in `Strike.cs`, `Batteries.cs`, the danger part of `Mortars.cs` | The computer attacks held houses |
| Quiet stretches in Town Control and Conquest | `ScoutBlocks`, patrol decisions in `Cover` and `HoldCheckpoint` in `Commander.cs`, the editor's `LastShellContact` in `Mortars.cs` | What the computer buys, as one rule |
| Rides, trucks, home guard, how a hurt squad gets fit, how the computer flies and buys helicopters | `Lift.cs`, `Rear.cs`, `Services.cs`, `RecoveryPoint`, `CommanderFlight.cs` | The computer's rides, trucks and home guard |
| An attack on a trench | `Assault.cs`, `Suppress.cs`, `Cover()` in `Combat.cs` | An attack order against a held trench |
| Launcher posts | `Cover` in `Commander.cs`, `Services` in `Services.cs`, the armour loop in `TownOrders.cs`, `Escort`, `Support`, `DeployVehicles` | Network play and the lobby |
| Conquest, three and four armies, the fixed distances for opening fire and stopping | the attack in `Commander.cs`, `FireReach`, `WideReach`, `CloseReach` | Battles with three and four armies |
| Known fire as part of the road, then where a supporting vehicle stands and what a crew does in its first seconds under fire | `KnownFire.cs`, the cost of a step in `Routes.cs`, `ResumeRound` and `Heed` in `People.cs`, `Support` and `Park` in agreement with launcher posts | A supporting tank fires from outside the town |
| Difficulty from measured win rates, the fit, compiling in the cloud | the three levels, the scripted opponents, the forward base and housing decision in `Commander.cs` | A missed round never flies through the tank |
| Why one corner of the map wins more often | `ControlHistory.cs` and the places its report names | Why the southwest corner wins on Foundry |
| One clock for digging, building, loading and deliveries | `Laws.Work.cs`, `Engineering.cs`, `Logistics.cs`, `Production.cs`, `Replacements.cs` | One clock for work |
| How the computer judges its chances | `Laws.Odds.cs`, `Against` in `Strike.cs`, `Mustered`, `Due` and `Hopeless` in `Commander.cs` | The computer weighs its odds |
| Bleeding, treatment, who gets up again | `Laws.Wounds.cs`, `AidDeadline`, `Bleed`, `AvailableForAid`, `AidCost`, `Assist`, `Medbay.cs` | Wounds, bleeding and first aid |
| Everything that can stop the picture or a match for good | `Frame.cs` | What can freeze the picture |
| Unarmed vehicles under guns, taking abandoned vehicles | `VehicleCapture.cs`, `FriendlyMotion`, `UnderGuns` in `Rear.cs` | What an army knows about a street |

## Now, for the player (from the page on Broken Arrow, 25 December)

| Job | Files | Owner |
|---|---|---|
| Low camera beside a soldier, tank or helicopter | the camera in `FieldCamera.cs` | The low-lens helper of the director |
| What would they see from there: sight, reach and reported danger at a place, on a held key | its own file, asks `Laws.Sight` and the reports | Movement and pathfinding |
| Save and continue a battle against the computer | their own files, one call in `FieldGame.Order` | Network play and the lobby, the place on the title with Interface (Opus) |
| Rifle squad with a squad gun and a light launcher | `Company.cs`, `InfantryKit.cs`, `People.cs` and `Combat.cs` | National rosters and real weapons, the man with Soldiers of four armies, the card with Interface |
| A helicopter's way before the click, red where a reported weapon reaches it | `Helicopters.cs`, after the missile teams | Helicopters, fast ropes and the helipad |
| Hits with more punch | the pictures with Effects, their light with World, the first far shot with Radio and battlefield sound | Desert, construction and combat overhaul |

## Finished laws

Their owners are done. Faults go to the lead: `Laws.Sight.cs`, `Laws.Reports.cs`, `Laws.Strain.cs`, `Laws.Fire.cs`, `Laws.Recoil.cs`.

Explosions belong to nobody. Today's sizes in `BlastCharge` stay as they are, one per round.
