# SteedCheck 1.3.2

## Build on Windows x64

Run build.ps1 in PowerShell using the .NET Framework 4.8 C# compiler. The script compiles the nine named production files in this directory into SteedCheck.exe. No installer, external graph, NuGet package or administrator permission is required for the tool. Run SteedCheck.exe --check from a shell for a read-only report.

## Compatibility checks

Scan.cs first identifies the exact shared blueprint path. ModuleData.cs verifies each matching module's folder and UUID against the active list in the Public profile. Only Find Steed has a known UUID. A partner may use any distinct UUID consistent with its own active entry. Review covers the main file digest, the profile and the partner's directory, metadata, priority and selected graph. Unrelated partner assets are never imported. No release PAK or mod graph digest list is required. This verifies consistency, not publisher authenticity.

Graph.cs reads LSF 7 with adjacent key tables. Riding.cs reads the Find Steed extension, validates its variable and stack types, pose outputs, RP_Mount slot, supported sockets, instruction ranges and normal/debug call order. It strips the riding additions and normalizes the main output and optional idle operand in memory. NativeLayout.cs calculates a canonical fingerprint of the remaining stock game records, omitting the build identifier, physical packing and dictionary order. This is a guard against silently discarding unknown modifications to the original graph. No game records or external mod assets are distributed with this tool.

The current layout assumes stock section boundaries, one appended RP_Mount sequence and one slot. Private control counts and node counts are derived from the graph. The two input graphs can change independently within those constraints. A new game layout, new instruction or node family, or a different integration site requires review of the parser and regression cases. Do not accept an arbitrary baseline as a substitute for reviewing the change.

Compatibility.cs checks the destination graph for symbol collisions, ambiguous slots, modified dependencies and conflicting instructions. It remaps the riding nodes, variables, stacks and slot into the destination. It reads the result back, removes the inserted rows and reverses the localized edits in memory, then requires the normalized destination to match. This validation never provides a user-facing restore operation.

Package.cs checks the two editable ranges in a V18 single-part package. It replaces only Characters_Common.lsbc and the Name field in RideProbe metadata. It adjusts directory offsets and PAK priority, preserves shared streams and reads back all untouched physical ranges through the locked staging handle.

LocalFiles.cs uses Windows file handles to reject redirects and prevent another writer from substituting files during commit. The original stays intact until the verified staging file has the final name. The rename may not overwrite an existing file. If the old name cannot be retired, the tool requests removal of its own new output. The two operations do not form a single crash-proof transaction. After a system interruption check for a temporary file or two packages before restarting the game. A successful operation is irreversible. No persistent backup or receipt is created.

## Maximum priority

The output priority is `max(34, input + 1)` up to input 254. At 255 the output stays at 255. Commit rechecks the original priority even if the resulting priority is unchanged. Every rescan clears the inline confirmation checkbox. The only output filename is `FindSteed-Ride - Compatible Version.pak`. After a priority tie the main window suggests an optional filename prefix. The metadata marker still prevents repeat merges after a manual rename.

## Regression tests

Close the game and mod manager before running the test suite. It uses the same process checks as a normal merge. Supply the original Find Steed 1.4.22 PAK and the matching clean game Characters_Common.lsbc. The optional alternate PAK must be a different build with the same character graph. Input packages and game assets are not bundled.

~~~powershell
.\Tests\Run.ps1 -MainPak .\FindSteed-Ride.pak -BaseGraph .\Characters_Common.lsbc -AlternatePak .\R2\FindSteed-Ride.pak
~~~

Tests run in a new temporary fixture directory. They include synthetic edits on both sides, incompatible branches, wrong typed references, stale confirmations, duplicate output protection, metadata marking and blocked repeat merges. Never install or redistribute test packages.
