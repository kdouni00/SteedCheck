# Verifying SteedCheck 1.3.1

This page identifies the original Windows distribution for the source at [v1.3.1](https://github.com/kdouni00/SteedCheck/tree/v1.3.1). The two hashes below apply to the player download and the executable inside it. GitHub generates its own source archives separately.

| File | SHA-256 |
| --- | --- |
| SteedCheck-v1.3.1.zip | `330967D38E3EDF4741A51E0C389DA252C46894E93DF067BFC474B9F9F006C561` |
| SteedCheck.exe | `D54CF432E51B376B38F884299AACB5E511B1FD25811828811B16E346E07D97BE` |

## Compare without running the application

1. Build the tag using the [instructions in the README](README.md#build-from-source). Keep the original distribution ZIP separate from your build directory.
2. Open PowerShell 7.2 or later at the repository root. Adjust the ZIP path below to point to the original distribution.
3. Run the checks below. The first command prints the distribution archive's raw hash. Check it against the table. The second check verifies the original executable hash and compares the rebuilt file to it.

```powershell
$archive = '..\SteedCheck-v1.3.1.zip'
Get-FileHash -LiteralPath $archive -Algorithm SHA256
.\Verification\VerifyBinary.ps1 -Archive $archive -Rebuilt (Resolve-Path .\SteedCheck.exe).Path -Expected 'D54CF432E51B376B38F884299AACB5E511B1FD25811828811B16E346E07D97BE'
```

The [comparison script](Verification/VerifyBinary.ps1) reads the PE and .NET metadata as data. It does not launch either executable. It checks that the distribution contains exactly SteedCheck.exe and README.md, then compares the full executable images in memory after excluding three compiler-generated fields.

- The COFF timestamp
- The module version identifier (MVID)
- The same identifier repeated in the compiler-generated private implementation type name

A matching comparison prints JSON with `"match": true`. The comparison does not change the files. Different compiler versions can cause additional differences. Investigate any mismatch before relying on a rebuild. A match establishes correspondence with the reviewed source under these assumptions. It does not certify software safety.

## File access

The scan reads PAK indexes and the game’s Public load order. When relevant, it reads module metadata and the shared character graph. The program checks whether the game or the mod manager is running before writing. The **Open Mods** button opens the local folder in Windows Explorer.

A confirmed merge writes a temporary file, checks the resulting package, then replaces the local Find Steed package. The output name ends in **Compatible Version**. A completed merge has no automatic rollback. See [the format and regression notes](BUILD.md) for this version's implementation.
