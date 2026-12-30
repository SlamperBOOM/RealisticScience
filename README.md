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

Run the following command from the repository root in PowerShell, adjusting the game path.

```powershell
dotnet msbuild Release.proj "-p:KSPDir=E:\Games\Kerbal Space Program"
```

This builds both plugins in `GameData/RealisticScience/Plugins`, generates KSP-AVC metadata and creates `dist/RealisticScience-<version>.zip`. It leaves the game installation unchanged.

## Preparing a release

1. Set the three-part numeric version in [Directory.Build.props](Directory.Build.props). Update `KspVersion` only when changing the target game version.
2. Move the unreleased entries in [CHANGELOG.md](CHANGELOG.md) under a dated version heading. Include any save compatibility warnings.
3. Build the archive and test it in a separate KSP installation.
4. Commit the release changes, tag the commit as `v<version>` and verify the tagged ZIP and attach it to the corresponding GitHub release. Use the [release notes template](docs/release-template.md) for the description.

### Automatic ZIP builds on Windows

This optional Git hook uses the local KSP and BRP installation. In a trusted clone with the default Git hooks directory, install it once if the destination is free.

```powershell
if (!(Test-Path .git/hooks/reference-transaction)) {
    Copy-Item tools/hooks/reference-transaction .git/hooks/
}
```

Creating a new tag such as `git tag -a v0.1.0 -m "Release 0.1.0"` on HEAD triggers a build from the tagged files. The tag must match the committed version. A matching tag fetched at HEAD can also trigger a build. The ZIP in `dist/` replaces any existing archive for that version. Nothing is uploaded.

The tag remains if packaging fails. After fixing local build dependencies, retry with `.\tools\package-tag.ps1 v0.1.0`. Verify the success message before uploading.

## License

RealisticScience is distributed under the [MIT License](LICENSE). The Kerbalism material credited above comes from a project distributed under [The Unlicense](https://github.com/Kerbalism/Kerbalism/blob/master/LICENSE).
