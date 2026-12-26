$ErrorActionPreference='Stop'
$csc="$env:windir/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
$src=@('Graph.cs','Compatibility.cs','NativeLayout.cs','Riding.cs','Package.cs','Scan.cs','Window.cs','ModuleData.cs','LocalFiles.cs')|ForEach-Object {Join-Path $PSScriptRoot $_}
& $csc /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Xml.Linq.dll "/out:$PSScriptRoot\SteedCheck.exe" @src
if($LASTEXITCODE){throw 'Build failed'}
