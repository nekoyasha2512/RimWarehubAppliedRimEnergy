# Development

[繁體中文](DEVELOPMENT.md) | **English**

## Building and testing

1. Put the repository in `RimWorld\Mods\RimWarehubAppliedRimEnergy`, next to `RimWorld\Mods\RimWarehub` (the build uses its DLL and reference list).
2. Run `_build\build.bat` and check that the last line of `_build\build_log.txt` says `exit=0`. Tools and environment variables are the same as for [RimWarehub](https://github.com/nekoyasha2512/RimWarehub/blob/main/DEVELOPMENT_en.md).
3. Background tests (no window; need Royalty, Biotech, Odyssey and Pick Up And Haul):

```
powershell -NoProfile -ExecutionPolicy Bypass -File _build\tools\run_tests.ps1 -Rounds 2
```

`-Only zh` runs a single setup. `run_demo.ps1` opens a window with a showcase scene. Tests only run when the environment variable `RIMENERGY_DEVTEST` is set.

## Code layout (`Source`)

| Folder | Contents |
| --- | --- |
| `Core` | Entry point, registration with RimWarehub |
| `Network` | Cable networks, controller, terminal, trade |
| `Storage` | Storage units, drive array, deposit and extraction |
| `Bus`, `Hub`, `Bridge`, `Wireless`, `Rymtus` | Buses, supply hub, quantum bridge, wireless and transmitter, crystals |
| `Fetch` | Pawns fetching items from the network |
| `DevTest` | Automated tests and showcase scene |

## For other mods

This mod has no stable public API of its own. Prefer the [RimWarehub API](https://github.com/nekoyasha2512/RimWarehub/blob/main/API_en.md). The public classes below can be used but may change. The namespace is `RimWarehub.AppliedRimEnergy`.

- New storage unit: inherit `RWARE_StorageUnitBase` in XML and set `fields`, `powerDraw` and `slotTexPath` in `CompProperties_REStorageUnit`.
- New network device: add `CompProperties_RENode` (`powerDraw`). Implement `IREPowerDraw` if the draw varies.
- Network contents: `REDigital.AllThings`, `DigitalThings`, `Deposit`, `Extract`. `RimWarehubAPI.NetworkThings` covers cabinets only, not digital items.
- Digital items are not spawned on a map. Do not put them directly into vanilla jobs; extract them first.
- Every workbench supports the supply hub automatically, including those from other mods.
- The controller's power comp must be vanilla `CompPowerTrader` itself. Subclasses are not connected to the power grid.
