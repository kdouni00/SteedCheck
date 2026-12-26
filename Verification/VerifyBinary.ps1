#requires -Version 7.2
param([Parameter(Mandatory)][string]$Archive,[Parameter(Mandatory)][string]$Rebuilt,[Parameter(Mandatory)][string]$Expected)
$ErrorActionPreference='Stop'
function Get-Digest([byte[]]$data){[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($data))}
function Get-PortableEvidence([byte[]]$bytes){
  $stream=[IO.MemoryStream]::new($bytes,$false)
  $p=[System.Reflection.PortableExecutable.PEReader]::new($stream)
  try{
    $m=[System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($p)
    $id=$m.GetGuid($m.GetModuleDefinition().Mvid)
    $types=@($m.TypeDefinitions|ForEach-Object {$m.GetString($m.GetTypeDefinition($_).Name)})
    $tag='<PrivateImplementationDetails>{'+$id.ToString().ToUpperInvariant()+'}'
    if($tag -cnotin $types){throw 'Compiler-generated class mismatch'}
    $refs=@($m.AssemblyReferences|ForEach-Object {$m.GetString($m.GetAssemblyReference($_).Name)})
    $calls=@($m.MemberReferences|ForEach-Object {$r=$m.GetMemberReference($_);if($r.Parent.Kind -eq 'TypeReference'){$t=$m.GetTypeReference([System.Reflection.Metadata.TypeReferenceHandle]$r.Parent); $m.GetString($t.Namespace)+'.'+$m.GetString($t.Name)+'.'+$m.GetString($r.Name)}}|Sort-Object -Unique)
    $native=@($m.MethodDefinitions|ForEach-Object {$d=$m.GetMethodDefinition($_);if($d.Attributes -band [Reflection.MethodAttributes]::PinvokeImpl){$imp=$d.GetImport();$m.GetString($m.GetModuleReference($imp.Module).Name)+'!'+$m.GetString($imp.Name)}})
    $copy=[byte[]]$bytes.Clone()
    $pos=$p.PEHeaders.CoffHeaderStartOffset+4
    if([BitConverter]::ToInt32($bytes,$pos) -ne $p.PEHeaders.CoffHeader.TimeDateStamp){throw 'COFF offset'}
    [array]::Clear($copy,$pos,4)
    $ranges=@(@{name='COFF timestamp';offset=$pos;length=4})
    $full=[Convert]::ToHexString($bytes)
    foreach($kind in 'MVID','generated type'){
        $target=if($kind -eq 'MVID'){$id.ToByteArray()}else{[Text.Encoding]::ASCII.GetBytes($tag)}
        $pattern=[Convert]::ToHexString([byte[]]$target)
        $loc=$full.IndexOf($pattern,[StringComparison]::Ordinal)
        if($loc -lt 0 -or $loc%2 -ne 0 -or $loc -ne $full.LastIndexOf($pattern,[StringComparison]::Ordinal)){throw 'Non-unique compiler identifier'}
        $start=[int]($loc/2)
        if($kind -ne 'MVID'){$start+=$tag.IndexOf('{')+1}
        $size=if($kind -eq 'MVID'){16}else{36}
        if($start -lt $p.PEHeaders.MetadataStartOffset -or $start+$size -gt $p.PEHeaders.MetadataStartOffset+$p.PEHeaders.MetadataSize){throw 'Unexpected metadata range'}
        [array]::Clear($copy,$start,$size)
        $ranges+=@{name=$kind;offset=$start;length=$size}
    }
    [pscustomobject]@{sha256=(Get-Digest $bytes);length=$bytes.Length;normalized=(Get-Digest $copy);id=$id;excluded=$ranges;assemblies=$refs;native=$native;methodCount=$m.MethodDefinitions.Count;resources=$m.ManifestResources.Count;calls=$calls;image=$copy}
  }finally{$p.Dispose();$stream.Dispose()}
}
$z=[IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $Archive).Path)
try{
  if(($z.Entries.FullName|Sort-Object) -join ',' -cne 'README.md,SteedCheck.exe'){throw 'Unexpected bundle'}
  $file=$z.GetEntry('SteedCheck.exe')
  if($file.Length -gt 2MB){throw "Invalid size"}
  $s=$file.Open();$buf=[IO.MemoryStream]::new()
  try{$s.CopyTo($buf);$data=$buf.ToArray()}finally{$s.Dispose();$buf.Dispose()}
}finally{$z.Dispose()}
if((Get-Digest $data) -ne $Expected){throw 'Published hash mismatch'}
$a=Get-PortableEvidence $data
$b=Get-PortableEvidence ([io.file]::ReadAllBytes($Rebuilt))
if(![Linq.Enumerable]::SequenceEqual[byte]($a.image,$b.image)){throw 'Unexplained byte differences'}
[ordered]@{match=$true;zip=(Get-FileHash -LiteralPath $Archive).Hash;release=($a|Select-Object * -ExcludeProperty image);rebuild=($b|Select-Object * -ExcludeProperty image,calls)}|ConvertTo-Json -Depth 7
