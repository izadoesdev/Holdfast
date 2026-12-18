# Holdfast

![Holdfast troops and a supply truck crossing Salt Market on Red Salt](Site/brand/cover.jpg)

Take streets, dig trenches and keep squads supplied in solo RTS battles or LAN with up to four players.

[First battle guide](MANUAL.md#your-first-battle) · [Set up LAN](MANUAL.md#lan-co-op-and-versus) · [Controls](MANUAL.md#controls) · [How to win](MANUAL.md#objectives-and-modes)

## Play

This guide covers **Mac 1.3.1**. Windows and mixed-platform LAN use earlier rules.

- **Mac** — [Download Holdfast 1.3.1 for Mac](https://github.com/izadoesdev/Holdfast/releases/download/v1.3.1/Holdfast-Mac.dmg) for Apple silicon or Intel. Open the disk image and drag **Holdfast** to Applications. The app is ad hoc signed and has no Apple notarization.
- **Mac updates through 1.3.1** — Check the [releases page](https://github.com/izadoesdev/Holdfast/releases/latest) for a newer version. Quit Holdfast and use the new disk image to replace your copy. These versions cannot find updates in the game.
- **Windows or mixed Mac and Windows LAN** — [Download 1.2.0](https://github.com/izadoesdev/Holdfast/releases/tag/v1.2.0) on every computer. [Installation and update help](MANUAL.md#desktop-updates) lists the older executable names.
- **From source** — Open the project in Unity **6000.7.0f1**, load [the game scene](Assets/Scenes/LowWater.unity) and press Play. Imported art is included. On a configured development Mac, **Play Holdfast** opens `Builds/Local/Holdfast.app`.

## Your first minute

Choose **Learn to play** for a guided Town Control battle. For a custom battle, choose **Single player** on Mac 1.3.1 or **Change battle** in development, set the rules and select **Deploy**.

1. Two squads, a supply truck and an excavator occupy four of your 12 slots. Select both squads. Left-click **West Wells** beside the score to look there. Right-click to send the squads to separate streets.
2. Hold two of the four blocks with a lead. Each neutral block needs two fit soldiers from the same squad on foot for 20 seconds.
3. At 15 seconds the first truck brings 120 supplies and six people. Click **People** and press **1** to recruit a squad. A bunkhouse uses two of those people, so building it first delays the squad.

[Explore Red Salt](MANUAL.md#finding-your-way-across-red-salt) · [Compare prices](MANUAL.md#unit-prices) · [Draw a trench](MANUAL.md#building-and-digging) · [Send a truck](MANUAL.md#truck-routes)

## Choose an army

- **Union** builds faster near stocked bases, depots and outposts.
- **Frontier** can use parked supply trucks for first aid and radio coverage.
- **Free Towns** fields Volunteers and a command bus with room for three squads.

[Compare factions](MANUAL.md#factions) and [check the roster](MANUAL.md#recruiting).

## How to win

| Mode | Objective |
| --- | --- |
| [Town Control](MANUAL.md#town-control) | Lead with two blocks for a point per second. In the development build, one block suffices inside friendly lines. Reach the goal with a lead. |
| [Conquest](MANUAL.md#conquest) | Be the last army in command. A second base buys 90 seconds to retake lost headquarters. |
| [Holdout](MANUAL.md#holdout) | Escort two groups from West Wells back to base, or stop the evacuation. |
| [Breakthrough](MANUAL.md#breakthrough) | Keep a route open and cross East Gate with two squads on foot, or deny the crossing. |

## LAN co-op and versus

Use the same desktop build on every computer. Open **Local multiplayer** on the same network.
The host chooses **Set up game** and **Host game**. Guests select the game and press **Ready**.
The host selects **Start battle** once everyone is ready.

[Choose teams, join by address or reconnect](MANUAL.md#lan-co-op-and-versus).

## Controls

Open the [full controls table](MANUAL.md#controls) or press **F1** in the game.
**Space** pauses solo play or proposes a LAN pause. **M** opens the map.
**N** visits an urgent report. **Shift+N** returns to your previous view.

## Project

[Player manual](MANUAL.md) · [Design direction](VISION.md) · [Development and verification](docs/DEVELOPMENT.md) · [Brand kit](Site/brand/holdfast-brand.zip)
