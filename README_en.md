# RimWarehub: Applied RimEnergy

[繁體中文](README.md) | **English**

![Applied RimEnergy](About/Preview.png)

An add-on for [RimWarehub](https://github.com/nekoyasha2512/RimWarehub) that upgrades the warehouse network to RE (Rim matter energy) digital storage. For RimWorld 1.7. The design is inspired by the Minecraft mod Applied Energistics 2.

- Items become data in storage units. They take no map space and do not spoil.
- Buses move items in and out by themselves, and the supply hub puts materials straight onto workbenches.
- Quantum bridges join networks on different maps.
- With a wireless access terminal, colonists can draw from the network wherever they are.

## Screenshots

RE devices and cable, with a quantum bridge on each side:

![RE devices](docs/images/overview.jpg)

Selecting the controller marks its cable network in green:

![Cable network](docs/images/network.jpg)

The RE terminal window:

![RE terminal window](docs/images/terminal_en.jpg)

Storage units in a drive array, each with its own partition:

![Drive array](docs/images/drive_array_en.jpg)

## Installation

Requires [Harmony](https://github.com/pardeike/HarmonyRimWorld) and [RimWarehub](https://github.com/nekoyasha2512/RimWarehub).

1. Install Harmony and RimWarehub.
2. Download this repository (green Code button, then Download ZIP). Extract it, rename the folder to `RimWarehubAppliedRimEnergy` and put it in `RimWorld\Mods`. You should see `About` directly inside the folder.
3. Load order: Harmony, RimWarehub, Applied RimEnergy.

The DLL is included. You do not need to compile anything.

## Getting started

1. Research the multi-analyzer, then "RimWarehub: Applied RimEnergy". When it finishes, a supply pod crashes nearby with one Rymtus core and enough flawless crystals for one crystal incubator. **The core disappears after about 15 days above 0°C, so freeze it or use it soon.**
2. Build an RE component bench. Turn 10 stone blocks plus 1 flawed crystal, 1 neutroamine or 15 chemfuel into 5 Rymtus crystal embryos.
3. Build a crystal incubator and grow the embryos into flawless crystals, the main material for RE buildings and devices.
4. Research the digital hub. Build an RE controller on your power grid and run RE cable from it to an RE drive array and an RE terminal.
5. Make RE storage units. Select a colonist and right-click the unit or the array to insert one. Items hauled to the RE terminal are now stored in the network.

Flawed crystals come from deep drills, exotic goods traders and bulk goods traders.

## Crystal incubator

- Holds up to 20 and turns each into one flawless crystal. Each harvest has a 0.5% chance of an extra core.
- Must be indoors. Needs 400 W and neutroamine (1 lasts 15 days).
- Takes 5 days at 10°C. Colder is faster: double speed at -5°C or below, half speed at 25°C, and no growth above 25°C. Nothing spoils while growth is paused.

## RE networks

Devices connect by themselves to the nearest cable, RE controller or quantum bridge within 6 tiles. **A cable network can have only one RE controller.** The controller pays for the power of the whole network, so only controllers and quantum bridges need the power grid.

| Building | Power | Purpose |
| --- | --- | --- |
| RE cable, hidden RE cable | | Carries data and power. Can run under walls and buildings |
| RE controller | 500 W | Core of the network. Build it over a warehouse controller to upgrade; links are kept |
| RE terminal | 100 W | Where pawns store and fetch and where you take items out. Can be built over a wall terminal |
| RE drive array (2x1) | 80 W + units | Holds up to 8 storage units |
| RE input bus | 60 W | Sends items on the tile in front of the panel into the network, one stack per second |
| RE output bus | 60 W | Restocks the tile in front of the panel, keeping the count you set for each item |
| RE storage bus | 60 W | Joins the shelf or container in front of the panel to the network |
| RE supply hub | 300 W | Serves up to 8 workbenches within 8 tiles. Digital materials appear on the bench, products can go straight into the network, and work speed rises by 10% |
| RE quantum bridge (2x2) | 3000 W | Joins two networks at any distance, also across maps |
| RE transmitter | 800 W | Lets wireless terminals work on other maps and opens cross-map orbital trade |

The quantum bridge and transmitter need the quantum link research. Everything else needs the digital hub.

### Storage units

| Unit | Capacity | Power | Research |
| --- | --- | --- | --- |
| 8x, 16x | 8, 16 stacks | 15, 25 W | Digital hub |
| 32x, 64x, 128x, 256x | 32, 64, 128, 256 stacks | 40, 60, 90, 130 W | More disks |

- Each unit holds up to 63 kinds of items. Larger units are upgraded from an **empty** unit of the previous size.
- Each unit has its own partition: what it accepts and its priority.
- Contents stay inside when you eject a unit, so you can carry it elsewhere. **If a unit is destroyed, its contents are lost.**

### Quantum bridges

Make network sync cards at the component bench. Each batch gives two cards with the same number. Put one in each bridge. Both ends need their own power, and the joined network may have only one controller. A lost card cannot be replaced.

### Wireless access terminal

1. Worn on the waist. It is **off by default** in apparel policies. Allow it in the policy or order the pawn to wear it with a right-click, or the pawn will take it off again.
2. Select the wearer and right-click an RE terminal to bind the network.

### Trade

- Orbital traders: the controller must be in range of a powered orbital trade beacon. With a transmitter, any device of the network in range is enough and items on other maps are included.
- Visiting caravans can buy and sell digital items when the trader can walk to an RE terminal or drive array on that map.

## Known limitations

- For up to 1 second after a controller gets power, the draw of the other devices is not counted.
- Fetching medicine from the network to tend Anomaly entities has not been tested.

## FAQ

**Can I add it to an existing save?** Yes.

**Can I remove it?** Take everything out of storage units and incubators first. **Items left inside are lost.** RE controllers and terminals that replaced the RimWarehub ones disappear too, so build those again and link them.

**The output bus does nothing.** Check its inspect text. The count to keep is 0 by default. It also stops, and lists the items, when a warehouse cabinet with a higher priority would take them back.

**Will the numbers change?** Possibly. Power, cost and work amounts are still being tuned through play.

## Reporting problems

Use [Issues](https://github.com/nekoyasha2512/RimWarehubAppliedRimEnergy/issues) and include the game version, mod list, steps to reproduce and the log. The log may contain your Windows user name, so check it before posting.

## For developers

- [DEVELOPMENT_en.md](DEVELOPMENT_en.md): building, testing, code layout, compatibility and extending
- [RimWarehub API reference](https://github.com/nekoyasha2512/RimWarehub/blob/main/API_en.md): this mod is built on that public API
- [CHANGELOG.md](CHANGELOG.md): release notes

## License

Code and textures are under the [MIT License](LICENSE). You may use, modify and redistribute them as long as you keep the author name and license notice.

RimWorld is copyright Ludeon Studios. This is a fan-made mod. It is not affiliated with Ludeon Studios or Applied Energistics 2 and uses none of their assets.
