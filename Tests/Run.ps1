[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$MainPak,
    [Parameter(Mandatory)][string]$BaseGraph,
    [string]$AlternatePak,
    [string]$OutputDirectory=(Join-Path ([IO.Path]::GetTempPath()) ("SteedCheck-"+[guid]::NewGuid().ToString("N")))
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path "$PSScriptRoot/..").Path
$files=Get-ChildItem -LiteralPath $root -Filter '*.cs' -File
$compiler="$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$directory=[IO.Path]::GetFullPath($OutputDirectory)
if(Test-Path -LiteralPath $directory){throw 'Please specify a new test directory.'}
[void][IO.Directory]::CreateDirectory($directory)
& $compiler /nologo /platform:x64 /debug+ /codepage:65001 /main:SteedBuilder.Regression /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Xml.Linq.dll "/out:$directory\Regression.exe" $files.FullName "$PSScriptRoot\Regression.cs"
if($LASTEXITCODE){throw 'Test build failed'}
$params=@((Resolve-Path -LiteralPath $MainPak).Path,(Resolve-Path -LiteralPath $BaseGraph).Path,"$directory\Fixture")
if($AlternatePak){$params+=(Resolve-Path -LiteralPath $AlternatePak).Path}
& "$directory\Regression.exe" @params | Tee-Object "$directory\tests.log"
if($LASTEXITCODE){throw 'Test failed'}
"Results in $directory"
