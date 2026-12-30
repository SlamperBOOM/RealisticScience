# RealisticScience

RealisticScience brings long-running experiments to **Kerbal Space Program 1.12**.
Start a survey over a biome, collect data while you have power, and transmit it when you regain contact with home. If you leave the biome early, another mission can finish the survey. Progress counts toward the stock R&D archive.

## Inspired by Kerbalism

**The science system in [Kerbalism](https://github.com/Kerbalism/Kerbalism) inspired this mod.**
We wanted the same mission planning decisions around experiment time, storage and communications in a standalone science mod. Kerbalism itself is not required.

Thank you to the Kerbalism team for the experiment definitions and groups adapted in [ScienceDefs.cfg](GameData/RealisticScience/ScienceDefs.cfg) and [Groups.cfg](GameData/RealisticScience/Groups.cfg). Instrument settings and drive capacities also draw on Kerbalism's configs.

## Installation

This is a development build. Full in-game testing is still pending. Back up your save before trying it.

1. Install [ModuleManager](https://github.com/sarbian/ModuleManager) to apply the part patches.
2. Install [BackgroundResourceProcessing](https://github.com/Phantomical/BackgroundResourceProcessing) (BRP) for experiments on unloaded vessels. Without it, those experiments pause when you switch away and the vessel unloads.
3. Copy the built `GameData/RealisticScience` folder into your game's `GameData`. Check that `RealisticScience/Plugins` contains both `RealisticScience.dll` and `RealisticScienceBRP.dll`.

The source tree excludes compiled plugins. If you cloned this repository or downloaded a source archive, build the plugins first.

## Your first experiment

1. Equip a vessel with a science instrument, power and storage. Add an external antenna if you plan to transmit data.
2. In flight, open RealisticScience from the application launcher. Under **Experiments**, choose **Start** when the instrument's conditions are met.
3. Open **Storage**. Select **Send** for a data file once you have a link to the Deep Space Network. For a physical sample, choose **Analyse** with a working lab on board or recover the vessel.
4. Open **Vessels** at the space center or tracking station to check on other missions.

See [Settings.cfg](GameData/RealisticScience/Settings.cfg) for tuning options.

## Build from source

Building both plugins requires the .NET SDK and a local KSP installation with BackgroundResourceProcessing installed. BRP is optional when playing.

From the repository root, run these commands in PowerShell with your KSP path.

```powershell
$KSPDir = "E:\Games\Kerbal Space Program"
dotnet build .\src\RealisticScience -c Release "-p:KSPDir=$KSPDir"
dotnet build .\src\RealisticScience.Brp -c Release "-p:KSPDir=$KSPDir"
```

Both plugins are written to `GameData/RealisticScience/Plugins`.
