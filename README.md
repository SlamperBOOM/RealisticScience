# RealisticScience

My goal with RealisticScience is to make science in **Kerbal Space Program** work as much like [Kerbalism](https://github.com/Kerbalism/Kerbalism)'s science system as possible, without requiring Kerbalism itself.

Experiments take time. A probe needs power to keep collecting data, space to store it and a connection home to transmit it. If you leave a biome before a survey is complete, another mission can pick up where you left off. The science you earn counts toward the stock R&D archive.

## Why I built RealisticScience

Kerbalism lets you choose which systems to use through configuration files. [KerbalismScienceOnly](https://github.com/Kerbalism/KerbalismScienceOnly) keeps just the science system, which was exactly what I wanted. Its [last release](https://github.com/Kerbalism/KerbalismScienceOnly/releases/latest) was in April 2022, and I found the configuration too outdated for my setup.

I also wanted to keep using [BackgroundResourceProcessing](https://github.com/Phantomical/BackgroundResourceProcessing) (BRP). Both Kerbalism and BRP simulate resource use on unloaded vessels. When I ran them together, background processing was unreliable in my game.

That's why I built RealisticScience as a standalone mod. It uses BRP to handle resource consumption for experiments on unloaded vessels. Without BRP, you can still run experiments on loaded vessels.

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

Run the following command from the repository root in PowerShell, adjusting the game path.

```powershell
dotnet msbuild Release.proj "-p:KSPDir=E:\Games\Kerbal Space Program"
```

This builds both plugins in `GameData/RealisticScience/Plugins`, generates KSP-AVC metadata and creates `dist/RealisticScience-<version>.zip`. It leaves the game installation unchanged.

## License

RealisticScience is distributed under the [MIT License](LICENSE). Experiment definitions, groups, instrument settings and storage capacities were adapted from Kerbalism, which is distributed under [The Unlicense](https://github.com/Kerbalism/Kerbalism/blob/master/LICENSE).
