# AE2 for Terraria

[简体中文](README.md) · **English**

Press **Tab** in Terraria to look up a weapon's recipes, drops, and uses. Build an ME network to store materials in a shared inventory, queue crafting jobs at a terminal, and tell a collector to pick up only the materials you still need.

**[Download the 0.27.12 preview](https://github.com/S4kuzy0/AE2ForTerraria/releases/tag/v0.27.12)** · [Build your first network](docs/quickstart.md) · [Player guide](AE2ForTerraria/README.md) · [Build from source](#build-from-source)

![Inventory and crafting controls in the ME Crafting Terminal](docs/images/terminal-0.27.11.png)

## Install the preview

AE2 for Terraria is an independent community mod for tModLoader. The public preview and the source tree are at different versions. Check your installed version in the mod list before following a guide.

| Version | Where to start |
| --- | --- |
| [Public preview 0.27.12](https://github.com/S4kuzy0/AE2ForTerraria/releases/download/v0.27.12/AE2ForTerraria-0.27.12.tmod) | Look up recipes, insert a disk, deposit and retrieve items, and craft a Wooden Sword at the terminal |
| [Current source 0.29.7](AE2ForTerraria/build.txt) | Build from source for boss preparation, combined gathering lists, and in-game guidance. The guide was added in 0.28.0 and the `/meguide` chat command in 0.28.1 |

Download the `.tmod` file and verify it against the [SHA-256 checksums](https://github.com/S4kuzy0/AE2ForTerraria/releases/download/v0.27.12/SHA256SUMS.txt). From the tModLoader menu, open the active `Mods` folder, place the file inside, enable **AE2 for Terraria**, and reload. Use matching mod versions in multiplayer.

## Craft a Wooden Sword

1. Enter a world and press **Tab**. Look up **ME Disk Drive**, **ME Storage Disk (32 Types)**, and **ME Crafting Terminal**. Craft all three using the recipes shown in your game. Have a Work Bench and a stack of Wood ready.
2. Place the drive and terminal side by side, or connect them with an unbroken line of ME Network Cable. Right-click the drive to insert the disk. **The drive holds your items. The disk provides capacity.**
3. Right-click the terminal. Hold **Shift** and left-click the Wood in your inventory. Once the item count appears in the terminal, put the Work Bench in the station slot at the bottom of the catalog.
4. Set the view to include stored and craftable items. Search for **Wooden Sword**, hover over its icon, and press **R**. Set the quantity to 1 and click **Craft**. When the job finishes, return to the catalog and left-click the sword to take it out.

If the sword is missing, check the Work Bench slot first. If you cannot deposit materials, press **O** to check connections, capacity for item types, and permissions. See [troubleshooting](docs/quickstart.md#卡住时从这里查) and [disk capacity rules](AE2ForTerraria/README.md#当前磁盘容量) for details.

## Prepare for the next boss

These instructions apply to the current source. Type `/meguide boss` or open **Help → Boss prep**, choose a boss, and browse **Gear for this stage** by class or switch to accessories. Choose **This stage only** to see newly unlocked recipes. Enable **Drops** to include loot from defeated bosses.

![The item browser groups items by progression stage with collapsible sections](docs/images/progression-0.27.11.png)

Both screenshots show the 0.27.11 client. The terminal and progression controls may look different in later builds.

| What you need | What to do in the game |
| --- | --- |
| Gear you can craft now | Open a connected crafting terminal and select **Craftable only** on the [boss preparation page](AE2ForTerraria/README.md#准备下一场战斗) to filter by inventory, stations, and recipe conditions |
| A missing ingredient | **Alt + left-click** the target to favorite it. Click **Next** in the favorites tree to trace [tools, substitute materials, and stations](AE2ForTerraria/README.md#从缺料查到工作站). See the [Calamity material examples](AE2ForTerraria/README.md#灾厄材料怎么找) |
| Materials shared by several recipes | Choose recipes under **Material choices**. The [combined gathering list](AE2ForTerraria/README.md#从目标到成品) subtracts accessible stock. A network manager can set the ME Drop Collector to gather the shortfall and go idle when the target is met |
| Automatic restocking | Monitor the queue and set stock targets at the [crafting terminal](AE2ForTerraria/README.md#开始自动合成). Bulk deposits protect favorited items |
| Inventory across different areas | Connect devices with cables or wireless bridges. Select a network in the [network overview](AE2ForTerraria/README.md#查看网络状态) to rename it, check permissions, or transfer items between networks |

Search for items by name, pinyin, or mod. Use **Filter** in the creature catalog to check this world's Bestiary. Progression stages reflect known gathering, drop, shop, and recipe paths. You can customize the boss order. Third-party conditions the mod cannot evaluate remain unknown. See [acquisition sources](docs/acquisition-sources.md) for coverage.

The storage bus currently supports vanilla chests only. Recipes with custom callbacks may require manual crafting. The old ME Access Terminal remains available for compatibility. Use the crafting terminal for new networks. A few items on the [Recipe Browser comparison](ui-preview/recipe-browser/FEATURE-PARITY.md) still await verification.

## Build from source

The mod uses .NET 8 and C# 12. Locate your tModLoader installation directory and run these commands in PowerShell. Previous checks used Windows, Terraria 1.4.4.9, and tModLoader 2026.08.3.0. Calamity, Fargo, and BossChecklist are optional.

```powershell
git clone https://github.com/S4kuzy0/AE2ForTerraria.git
Set-Location AE2ForTerraria
$env:TML_INSTALL = Read-Host 'tModLoader installation directory'
pwsh -File tools/build.ps1
```

The [build script](tools/build.ps1) uses a new, isolated save directory. It writes the `.tmod` package and `SHA256SUMS.txt` to `dist/` and leaves your regular saves and Mods directory untouched. If the package already exists, use `-OutputDirectory` to choose a new location.

For a compile-only check, use the following command. It does not package or install the mod. The standard ModSources layout also supports `tModLoader.targets` in the parent directory.

```powershell
dotnet build AE2ForTerraria/AE2ForTerraria.csproj -p:TmlInstall="$env:TML_INSTALL" -p:BuildMod=false
```

### What has been tested

The [maintenance guide](docs/maintenance.md) records the Chinese and English server checks and static checks for 0.29.7. The most recent client rendering and isolated-world tests used 0.28.4. Other mod combinations and sessions with two real clients need separate testing. See the [2026-12-31 research status and open validation gates](docs/rd-status-2026-12-31.md): the isolated 0.29.12 candidate has not been released or installed and is not the current source.

- With the .NET 10 SDK, run `dotnet run --project validation/stage2/PlannerHarness/PlannerHarness.csproj` to test the planner independently.
- The client validation script `tools/run_client_validation.ps1` requires an explicit installation path. Some scenarios also need your own world copy. Enable the relevant `AE2_*` options for diagnostics. Output defaults to `AE2-Validation` under the save directory. Override it with `AE2_VALIDATION_ROOT`.
- Before committing, run `python tools/check_git_upload.py` to check staged content. Keep personal saves, configuration, extracted game assets, validation output, and recovery copies local.

## Files and documentation

| Topic | Resources |
| --- | --- |
| Gameplay and source | [Mod directory](AE2ForTerraria/) · [Player guide](AE2ForTerraria/README.md) · [Build manifest](AE2ForTerraria/build.txt) |
| Current rules and compatibility | [Requirements and acceptance criteria](docs/requirements.md) · [Network and data design](docs/design.md) · [Acquisition conditions](docs/acquisition-sources.md) |
| Builds and regression tests | [Maintenance scripts](tools/) · [Planner tests](validation/stage2/PlannerHarness/) · [Automated checks](.github/workflows/check.yml) |
| Behavior in earlier versions | [Architecture, UI, and verification notes for 0.22 and 0.23](docs/history/) · [Later project notes](docs/project-memory.md) |

## License and third-party assets

Original code is licensed under [MIT + NO CLAUDE (MITNC-1.0)](LICENSE). Keep [ThirdPartyNotices.txt](AE2ForTerraria/ThirdPartyNotices.txt) with distributions for the sources and copyright notices of reference graphics. Terraria, tModLoader, other mods, and third-party assets in screenshots belong to their respective rights holders.
