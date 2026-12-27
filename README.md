# SteedCheck 1.3.2

SteedCheck helps players of [Find Steed](https://www.nexusmods.com/baldursgate3/mods/27081) check for a shared character animation conflict in Baldur's Gate 3. It runs offline on 64-bit Windows. The interface supports English and Simplified Chinese.

**Try a scan if** your rider stands on the saddle, the riding pose disappears, or changing load order fixes one mod’s animations while breaking another’s. If riding works normally, you can skip this tool.

> **Scanning is read-only. Merging is irreversible.** Confirming a merge replaces your local Find Steed package and changes its name. SteedCheck keeps no backup. To restore the original, remove the Compatible Version and reinstall Find Steed from [Main Files](https://www.nexusmods.com/baldursgate3/mods/27081?tab=files).

## Changes in 1.3.2

When another mod uses the maximum package priority (255), SteedCheck can now try the merge at the same priority. It still checks the complete graph and asks for confirmation. Both packages can have priority 255, so BG3 may still load the other blueprint. All lower input priorities keep the previous behavior.

SteedCheck always creates `FindSteed-Ride - Compatible Version.pak`. If the riding pose is still missing after a priority tie, adding a few “!” (ASCII 33) characters to the start of the merged filename may help. Close BG3 and the mod manager before renaming, then refresh the mod manager.

## Changes in 1.3.1

- Ignore backup files such as `example.pakbackup` even when the Windows file search returns them.
- Check each matching module’s folder and UUID against the active profile. Refuse ambiguous inputs and changes made after the scan.
- Limit XML depth, decompression sizes and graph parsing work.
- Keep the original and staging files locked during the write. Verify the output before retiring the original, and stop if the destination already exists.

For the previous release, see [v1.3.1](https://github.com/kdouni00/SteedCheck/tree/v1.3.1).

## Build from source

You need Windows x64, PowerShell and .NET Framework 4.8. The build uses the Framework64 C# compiler installed with Windows. No game files, mod packages, package restore or administrator privileges are required to compile.

1. Extract `SteedCheck-Source-v1.3.2.zip` into an empty directory.

2. Open PowerShell in the directory containing [build.ps1](build.ps1). Check for the compiler and run the build.

   ```powershell
   Test-Path "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
   .\build.ps1
   Get-FileHash .\SteedCheck.exe -Algorithm SHA256
   ```

   The first command should print `True`. A successful build creates `SteedCheck.exe` in the same directory. Building does not launch the application.

3. For release verification, compare the build with the corresponding distribution archive using the [verification instructions](VERIFY.md). The compiler generates a new timestamp and module identifier, so a local rebuild can have a different raw SHA-256 digest.

[BUILD.md](BUILD.md) describes the file formats, validation rules and regression tests. Game assets are required only for integration testing or actual use.

## How to use SteedCheck

1. Enable the mods you plan to use and export your load order. Close the game and mod manager.
2. Run SteedCheck outside your Mods folder. The initial scan is automatic. For a read-only check from PowerShell, run `.\SteedCheck.exe --check`.
3. If the tool reports **No active graph conflict**, close it. For an incomplete scan, multiple active overrides or an incompatible graph, review the message before proceeding.
4. Check the read-only input, the package to replace and the output filename. Tick the confirmation box, then select **Merge permanently** or **Try merging (irreversible)**. The merge starts immediately and the result appears in the same window.
5. Refresh the mod manager. Keep only one Find Steed enabled. The merged file is `FindSteed-Ride - Compatible Version.pak`. Leave the other mod enabled.

Before updating either input or disabling the other mod, remove the merged package and reinstall the original Find Steed. Scan again if needed. Never distribute the merged file. It contains data from locally installed mods.

## Scope and limits

SteedCheck reads the Public profile and top-level PAKs in the game’s Mods directory. It supports one active package in addition to Find Steed that overrides the same resource.

```text
Public/Shared/Assets/Blueprints/Characters_Common.lsbc
```

The merge changes the shared character graph, the Find Steed display name and package priority. It leaves the other package, load order and saves unchanged. It cannot detect loose files, conflicts at other paths or missing menu actions. Passing the structural checks does not guarantee every animation or multiplayer combination will work.

Use a local fixed drive. Redirected paths, a read-only Find Steed package or multiple hard links to that package can prevent a merge. After an interruption, check that only one Find Steed package remains enabled before starting the game.

This repository contains the utility’s source and tests. No game assets, mod packages, player profiles or compiled binaries are included.
