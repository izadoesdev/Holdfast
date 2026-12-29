# Add or take out one thing

A unit, a map, an army, a building, an order, a mode, an effect or a sound. Each has one row that says what it is. This page names that row, the
places that stop you when you forget them, and the ones that stay silent. One of each was added this way on 26 December 2026: all compiled, and what belongs to the rules was played in battles without a picture.

**To take something out**, delete its row and its value in the `enum`, then compile. The compiler names every place that still asks for it.
`python3 -m unittest discover -s Tools -p test_assets.py` then names the models, pictures, sounds and recordings nothing asks for any more.
What it can't see are names in text, listed under each heading as *Text*. A number is a place in a table and goes over the network: the last
value can go, one in the middle moves those behind it. Both players need the same rules, so battles over the network notice by themselves.
Saved settings do not. A role keeps its number: mark its row `retired` instead.

**When an owner turns a silent place into a value of the row**, take it off this page.

## Unit

1. `Role` and its row in `Profile.Roster`, both at the end, in [Company.cs](../Assets/Scripts/Simulation/Company.cs). Roles, prices, time to recruit, opening stores, weapons, seats, size of the wreck, picture, map sign, its name on the radio and the word for one of its men stand in the row. The number after the last role belongs to it; a row out of order stops the game.
2. Vehicles: a row with the maker's figures in [VehicleLibrary.cs](../Assets/Scripts/Simulation/VehicleLibrary.cs), named after the model: the family's name with `Rival`, `Free` or `China` before it for the other armies. More guns than the main one: [VehicleMounts.cs](../Assets/Scripts/Simulation/VehicleMounts.cs).
3. Vehicles: its script and its row in `VEHICLES` in `Art/machines.py`, then [the bake](DEVELOPMENT.md#regenerate-artwork). The rules read armour, seats and muzzles from the model, so no battle starts without it. Soldiers: `Art/kit.py` and `Art/people.py`, and `National(...)` in the row.
4. Its button: one `new(Role.X)` in `tabs` in [CommandPanels.cs](../Assets/Scripts/View/CommandPanels.cs).
5. [ROSTER.md](ROSTER.md) with the source of every figure, and the prices in [MANUAL.md](../MANUAL.md#unit-prices). The guide check compares both with the rules and knows units by the names in `Tools/test_guide.py`.

*Stops you:* row order, a value missing in the row, missing chassis row, missing button, missing model, missing profile, prices in the documents.

*Silent, with a default that is probably wrong:*

- who the computer buys: `Purchases.cs`
- good against, weak against: `Match` in `CommandPanels.cs`
- guns that fire missions: `Shell.ChargeFor`, `BatteryInterval`, `ExhaustOffset` and `MissionPauseTicks` in `Mortars.cs`, `Sweep` in `Laws.Barrage.cs`, `Firing` in `FieldEffects.cs`, moving parts in `BatteryView.cs`

*Text:* `VehicleModel.cs` and `BatteryView.cs` know builds by name. In `Art/`: `machines.py`, `hud.py`, `ordwreck.py`, `wrecks.py` and `UnitSigns/index.csv`.

### Helicopter

`Skirmish.Aviation` in [Helicopters.cs](../Assets/Scripts/Simulation/Helicopters.cs) and [Landing.cs](../Assets/Scripts/Simulation/Landing.cs) owns flight, pads and landing. The battle holds it as `Helicopters` and calls `Fly` once in its pass over the people. `FlightState` is one aircraft's state and writes itself into the network comparison. [Laws.Flight.cs](../Assets/Scripts/Simulation/Laws.Flight.cs) has the physics. [Aircraft.cs](../Assets/Scripts/View/Aircraft.cs) draws rotors, flight, falls and wrecks.

A new type takes a `Rotorcraft` row in `Laws.Flight.cs`, with the tail rotor if it has one, a `Helicopter(...)` row in `VehicleLibrary.cs` with the sight of a gunship, its stores in `VehicleMounts.cs`, its model name for the army in `Company.cs`, and the model.

To take helicopters out, delete `Helicopters.cs`, `Landing.cs`, `Laws.Flight.cs`, `CommanderFlight.cs`, `Aircraft.cs` and `FlightPreview.cs`, both roles and `Works.Helipad`. Leave [Ropes.cs](../Assets/Scripts/Simulation/Ropes.cs) apart from the way down from an aircraft: men also leave a roof on a rope.

## Map

1. `District` and its row in `Land.Row`, both in [MatchRules.cs](../Assets/Scripts/Simulation/MatchRules.cs): name, towns, first road, farm and mill, desert or green, sun and weather.
2. Its survey `Assets/Resources/Field/<District>.json`, its blocks in [TownBlocks.cs](../Assets/Scripts/Simulation/TownBlocks.cs) and its words in `lands` in [Camp.cs](../Assets/Scripts/View/Camp.cs). The menu, the network and saved battles take it from there.

*Stops you:* a missing row does not compile. Missing survey, blocks or words stop the game, a survey without a land stops the material check. A third land in the overview picture stops at [FieldChart.cs](../Assets/Scripts/View/FieldChart.cs), whose shader holds two.

## Army

`Faction` in [MatchRules.cs](../Assets/Scripts/Simulation/MatchRules.cs), at the end. Every list over the armies names all of them, so the compiler shows each place that needs the new one. *Text:* model names begin with `Rival`, `Free` or `China`.

## Building

1. `Works` and its row in `Blueprint.Catalog`, both at the end, in [Works.cs](../Assets/Scripts/Simulation/Works.cs): name, price, size, work in cubic metres and hours, who can build it, what it offers.
2. Its button in `tabs` in `CommandPanels.cs`.
3. Its model under the row's `Model`, from `Art/works.py` or a script of its own.
4. The computer builds it only when a `Step` in [Commander.cs](../Assets/Scripts/Simulation/Commander.cs) says so.

*Stops you:* a row that is missing or out of order, or has no icon, picture or map sign; a missing card; a missing model; no word in `FieldAcoustics.cs` on the walls that muffle sound around it.

*Silent:* where a click on its label leads, in `FieldLabels.cs`.

*Text:* the model's name in `ConstructionSites.cs`, which lays the ground under it, and in `Art/district.py`.

## Order

**At a place on the ground** (mine, smoke, bridge): `FieldOp` and its row in `FieldJob` in [FieldOrders.cs](../Assets/Scripts/Simulation/FieldOrders.cs): name and help, who can do it, the rule, the price, the hours and what it leaves behind. [FieldDrawer.cs](../Assets/Scripts/View/FieldDrawer.cs) draws the button from the row. An order without a row stops the game at its first use. *Silent:* a new mine bursts as an infantry mine in `Minefields.Burst`, a new piece of equipment is drawn as a net in `EquipmentView.cs`.

**A key or a button:** `Action` in [FieldGame.cs](../Assets/Scripts/FieldGame.cs) and its row in [OrderTable.cs](../Assets/Scripts/OrderTable.cs): name, key, picture, help, when it is offered, what it does. Settings, hover help and key handling read the row. Draw its button in `CommandPanels.cs` and add the key to [Controls](../MANUAL.md#controls); the guide check compares them. An `Action` without a row stops the game.

**If it changes the battle**, it must travel to the other player: a `Request` in [BattleOrder.cs](../Assets/Scripts/Simulation/BattleOrder.cs), with its limits in the check of what arrives. A field job travels as `Request.Field` already. What it leaves in the state of the battle goes into the comparison in [LanState.cs](../Assets/Scripts/Simulation/LanState.cs); `LanStateChecks` turns red for a field nobody compares.

## Mode

1. `BattleMode` and `Contest.all` in [Contest.cs](../Assets/Scripts/Simulation/Contest.cs), both at the end, and a class of its own beside `Conquest.cs`: words, the story after the battle, opening, how it is won, score, and what the computer orders if towns or bases are not enough (`Plan`). What it leaves out of the class doesn't compile or has a plain default.
2. The manual, `Site/guide.ts` and the README describe the modes.

*Stops you:* a mode without a row in `Contest.all`.

## Effect

1. Find the event it follows in `FieldEffects.Spawn` in [FieldEffects.cs](../Assets/Scripts/View/FieldEffects.cs). `events.Published(tick)` is true once, in the picture in which that tick is shown.
2. Draw it there with what exists: `Spurt`, `Blast`, `Muzzle`. For something that lasts, add one line with `Frame.Part` to the list in the same file; it keeps a fault in one effect from stopping the picture.
3. How the round of a weapon looks is its row in `Look`. A new `Weapon` does not compile until this and the other lists over the weapons have it.

*Silent:* a new `Weapon` takes the last case of `BlastCharge.Of` in `Combat.cs`. A new shader or material also needs [the warmup](../AGENTS.md#shaders).

## Sound

1. `Assets/Resources/Field/Sounds/<Name>0.wav`, `<Name>1.wav` and so on are the takes of one sound. `<Name>Far0.wav` is the same take from far away: as many as near ones, or the game stops when it loads. The recipe goes into `Art/sounds.py`, the source and its licence into `Assets/StreamingAssets/Sound credits.txt`. Import settings: [rebuilding the artwork](DEVELOPMENT.md#rebuilding-the-artwork).
2. Play it in [FieldAudio.cs](../Assets/Scripts/View/FieldAudio.cs): `Hear(Locate(...),"<Name>",strength)` beside the event, or its name in `Report` for a gun; a `Weapon` without one stops the game at its first shot.

*Text:* both ends are a name. To take one out, search for `"<Name>` first. A name without a file stops at the first time it is played.

Radio voices have [a guide of their own](RADIO.md).

## Film

A method of `Film` in the file of whoever owns what it shows, and its word in `Scenes` in [Film.cs](../Assets/Scripts/Checks/Film.cs). A word it reads besides goes into `Options` there. A film asked for with any other word stops and names it.

## Check it

Compile, then play one battle with it. Rules: `Roster`, `Engineering`, `Decisions`. Network: `LanState`. Sound: `SpatialAudio`. Documents: the guide check. [How to run them](DEVELOPMENT.md#check-and-build-on-macos). Battles without Unity read a vehicle's parts from a table that has to be made again after a new model.
