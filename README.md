# Holdfast

![A Black Hawk carrying a squad into Kilns under fire in a Holdfast battle on Red Salt](Site/media/battle.jpg)

Holdfast is a free strategy game for Mac and Windows where you command troops in real time. Play solo, over LAN or online with an invite code.

[First battle guide](MANUAL.md#your-first-battle) · [Set up LAN](MANUAL.md#lan-co-op-and-versus) · [Controls](MANUAL.md#controls) · [How to win](MANUAL.md#objectives-and-modes)

## Play

**Holdfast 1.6.1** is available for Mac and Windows. Use 1.6.1 on every Mac and Windows computer in a LAN match.

- **Mac** — [Download Holdfast 1.6.1 for Mac](https://github.com/izadoesdev/Holdfast/releases/download/v1.6.1/Holdfast-Mac.dmg) for Apple silicon or Intel. Open the disk image and drag **Holdfast** to Applications. The app is ad hoc signed and has no Apple notarization.
- **Windows x64** — Run the [installer](https://github.com/izadoesdev/Holdfast/releases/download/v1.6.1/Holdfast-Windows.exe) in a new folder or extract the [portable ZIP](https://github.com/izadoesdev/Holdfast/releases/download/v1.6.1/Siltline-windows.zip) and open **Siltline.exe**.
- **Web** — The browser version stays at 1.4.0, without the new maps, China or helicopters. Extract the [browser build](https://github.com/izadoesdev/Holdfast/releases/download/v1.4.0/Siltline-web.zip) and [start its local server](Tools/Web-README.md). Solo play requires WebGL 2 and WebAssembly.
- **Upgrading** — From 1.4.0 or later, open **Updates** on the title screen. If a Windows update asks for the ZIP, run the new installer once. [Install by hand once](MANUAL.md#desktop-updates) from an older version, which cannot follow the move to the new GitHub address.
- **From source** — Open the project in Unity **6000.7.0f1**, load [the game scene](Assets/Scenes/LowWater.unity) and press Play. Imported art is included. On a configured development Mac, **Play Holdfast** opens `Builds/Local/Holdfast.app`.

## Your first minute

Choose **Learn to play** for a guided Town Control battle. For a custom battle, choose **Change**, set the rules and select **Deploy**.

1. You start with two squads, a supply truck and a digger. Select both squads. Left-click **West Wells** beside the score to look there. Right-click to send the squads to separate streets.
2. Hold two of the four blocks with a lead. Each neutral block needs two fit soldiers from the same squad on foot for 20 seconds.
3. At 15 seconds the first truck brings 120 supplies and six people. Click **People** and press **1** to recruit a squad. A bunkhouse uses two of those people, so building it first delays the squad.

[Explore Red Salt](MANUAL.md#finding-your-way-across-red-salt) · [Compare prices](MANUAL.md#unit-prices) · [Draw a trench](MANUAL.md#building-and-digging) · [Send a truck](MANUAL.md#truck-routes)

## Choose an army

Four armies share the [field orders](MANUAL.md#field-orders). Select one unit and press **K** to see its options. For one or more infantry squads, **More → Quiet** makes them sneak and **R** orders a retreat toward cover. Use the same build on every computer in a LAN match.

- **U.S.** crews build faster near stocked bases, depots and outposts.
- **Russia** can turn a parked supply truck into an aid and radio station.
- **Rebels** pay less for field defences and can carry three squads in one command bus.
- **China** can field both the Badger mortar carrier and the Sokol howitzer.

[Compare factions](MANUAL.md#factions) and [check the roster](MANUAL.md#recruiting).

## How to win

| Mode | Objective |
| --- | --- |
| [Town Control](MANUAL.md#town-control) | Earn a point per second with one block inside friendly lines. At the front, hold two and lead. At the goal, win with the lead and the most towns. |
| [Conquest](MANUAL.md#conquest) | Be the last army in command. A second base buys 90 seconds to retake lost headquarters. |
| [Holdout](MANUAL.md#holdout) | Escort two groups from West Wells back to base, or stop the evacuation. |
| [Breakthrough](MANUAL.md#breakthrough) | Hold one of the two exits at East Gate while a route is open, or stop it until time runs out. |
| [Playground](MANUAL.md#playground) | No goal and no price. Put units of any army on either side, press Go, pause, change them, or reset. |

## LAN co-op and versus

Use the same desktop build on every computer. Open **Multiplayer** on the same network.
The host chooses **Host a game**. Guests select the game and press **Ready**.
The host selects **Start battle** once everyone is ready.

[Choose teams, join by address or reconnect](MANUAL.md#lan-co-op-and-versus).

## Controls

Open the [full controls table](MANUAL.md#controls) or press **F1** in the game.
**Space** pauses solo play or proposes a LAN pause. **M** opens the map.
**N** visits an urgent report and **Return** brings you back.

## Project

[Player manual](MANUAL.md) · [Design direction](VISION.md) · [Development and verification](docs/DEVELOPMENT.md) · [Add or take out one thing](docs/ADDING.md) · [Brand kit](Site/brand/holdfast-brand.zip)
