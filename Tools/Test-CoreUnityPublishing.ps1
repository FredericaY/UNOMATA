#requires -Version 7.2
[CmdletBinding()]
param([string]$EvidenceDirectory)
$ErrorActionPreference='Stop'
$repoRoot=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (-not $EvidenceDirectory) { $EvidenceDirectory=Join-Path $repoRoot ('.utmp/core-unity/publishing-'+[Guid]::NewGuid().ToString('N')) }
$EvidenceDirectory=[IO.Path]::GetFullPath($EvidenceDirectory)
$allowed=[IO.Path]::GetFullPath((Join-Path $repoRoot '.utmp'))+[IO.Path]::DirectorySeparatorChar
if (-not $EvidenceDirectory.StartsWith($allowed,[StringComparison]::OrdinalIgnoreCase)) { throw 'Evidence must be inside .utmp.' }
$staging=Join-Path $repoRoot '.utmp/core-unity/staging'
$manifest=Get-Content -LiteralPath (Join-Path $staging 'CoreBuildManifest.json') -Raw | ConvertFrom-Json
$pwsh=(Get-Process -Id $PID).Path
$utf8=[Text.UTF8Encoding]::new($false)
$results=[Collections.Generic.List[object]]::new()

function Snapshot([string]$Dir) {
    if (-not (Test-Path -LiteralPath $Dir)) { return 'missing' }
    return (@(Get-ChildItem -LiteralPath $Dir -Recurse -File | Sort-Object FullName | ForEach-Object {
        [IO.Path]::GetRelativePath($Dir,$_.FullName)+':'+(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash+':'+$_.LastWriteTimeUtc.Ticks
    }) -join '|')
}
function CopyCase([string]$Name) {
    $root=Join-Path $EvidenceDirectory $Name
    foreach ($inputFile in $manifest.inputs) {
        $dest=Join-Path $root $inputFile.path
        [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($dest)) | Out-Null
        [IO.File]::Copy((Join-Path $repoRoot $inputFile.path),$dest)
    }
    foreach ($rel in @('Assets/_Project/Plugins/Unomata.Core','.utmp/core-unity/staging')) {
        $dest=Join-Path $root $rel
        [IO.Directory]::CreateDirectory($dest) | Out-Null
        foreach ($file in @('Unomata.Core.dll','CoreBuildManifest.json')) {
            [IO.File]::Copy((Join-Path $staging $file),(Join-Path $dest $file))
        }
    }
    return $root
}
function RunCase([string]$Name,[scriptblock]$Mutate,[bool]$Build=$false,[bool]$ExpectedSuccess=$false) {
    $root=CopyCase $Name
    $published=Join-Path $root 'Assets/_Project/Plugins/Unomata.Core'
    & $Mutate $root $published
    $before=Snapshot $published
    $beforeStage=Snapshot (Join-Path $root '.utmp/core-unity/staging')
    $args=@('-NoProfile','-File',(Join-Path $root 'Tools/Build-CoreForUnity.ps1'))
    if (-not $Build) { $args+='-VerifyOnly' }
    if ($Name -eq 'missing-sdk') { $args+=@('-DotnetPath',(Join-Path $root 'absent/dotnet.exe')) }
    $output=@(& $pwsh @args 2>&1)
    $code=$LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $root 'result.log'),[string[]]$output,$utf8)
    $unchanged=($before -ceq (Snapshot $published)) -and ($beforeStage -ceq (Snapshot (Join-Path $root '.utmp/core-unity/staging')))
    $passed=($ExpectedSuccess -eq ($code -eq 0)) -and $unchanged
    $results.Add([ordered]@{name=$Name;exitCode=$code;expectedSuccess=$ExpectedSuccess;publishedAndStageUnchanged=$unchanged;passed=$passed})
    if (-not $passed) { throw ("Unexpected publishing result for "+$Name+": "+($output -join ' ')) }
}
function RewriteManifest([string]$Published,[scriptblock]$Edit) {
    $p=Join-Path $Published 'CoreBuildManifest.json'
    $m=Get-Content -LiteralPath $p -Raw | ConvertFrom-Json
    & $Edit $m
    [IO.File]::WriteAllText($p,($m|ConvertTo-Json -Depth 12),$utf8)
}
try {
    RunCase 'valid-read-only' {param($r,$p)} -ExpectedSuccess $true
    RunCase 'missing-manifest' {param($r,$p) Remove-Item -LiteralPath (Join-Path $p 'CoreBuildManifest.json')}
    RunCase 'missing-dll' {param($r,$p) Remove-Item -LiteralPath (Join-Path $p 'Unomata.Core.dll')}
    RunCase 'damaged-dll' {param($r,$p) [IO.File]::WriteAllBytes((Join-Path $p 'Unomata.Core.dll'),[byte[]]@(1,2,3))}
    RunCase 'wrong-framework' {param($r,$p)
        [IO.File]::Copy((Join-Path $repoRoot 'CardChainCore/src/Unomata.Core/bin/Debug/net8.0/Unomata.Core.dll'),(Join-Path $p 'Unomata.Core.dll'),$true)
    }
    RunCase 'modified-source' {param($r,$p)
        [IO.File]::AppendAllText((Join-Path $r 'CardChainCore/src/Unomata.Core/CardChain/CardData.cs'),([Environment]::NewLine+'// deliberate stale-input probe'),$utf8)
    }
    RunCase 'added-source' {param($r,$p) [IO.File]::WriteAllText((Join-Path $r 'CardChainCore/src/Unomata.Core/NewSource.cs'),'// added source',$utf8)}
    RunCase 'removed-source' {param($r,$p) Remove-Item -LiteralPath (Join-Path $r 'CardChainCore/src/Unomata.Core/CardChain/CardData.cs')}
    RunCase 'modified-build-config' {param($r,$p) [IO.File]::AppendAllText((Join-Path $r 'CardChainCore/Directory.Build.props'),([Environment]::NewLine+'<!-- changed -->'),$utf8)}
    RunCase 'added-build-config' {param($r,$p) [IO.File]::WriteAllText((Join-Path $r 'CardChainCore/Directory.Build.targets'),'<Project />',$utf8)}
    RunCase 'manifest-fingerprint' {param($r,$p) RewriteManifest $p {param($m) $m.inputFingerprint='BAD'}}
    RunCase 'manifest-module' {param($r,$p) RewriteManifest $p {param($m) $m.assembly.mvid=[Guid]::Empty.ToString()}}
    RunCase 'duplicate-assembly' {param($r,$p) [IO.File]::Copy((Join-Path $p 'Unomata.Core.dll'),(Join-Path $r 'Assets/Alias.dll'))}
    RunCase 'source-under-assets' {param($r,$p) [IO.File]::WriteAllText((Join-Path $r 'Assets/Copy.cs'),'namespace Unomata.Core { class Copied {} }',$utf8)}
    RunCase 'missing-sdk' {param($r,$p)} -Build $true
    RunCase 'failed-build-old-staging' {param($r,$p) [IO.File]::WriteAllText((Join-Path $r 'CardChainCore/src/Unomata.Core/Invalid.cs'),'deliberately invalid C#',$utf8)} -Build $true
}
finally {
    [IO.Directory]::CreateDirectory($EvidenceDirectory) | Out-Null
    [IO.File]::WriteAllText((Join-Path $EvidenceDirectory 'checks.json'),($results|ConvertTo-Json -Depth 8),$utf8)
}
$results | ForEach-Object { [pscustomobject]$_ } | Format-Table name,exitCode,publishedAndStageUnchanged,passed -AutoSize
if ($results.Count -ne 16 -or @($results | Where-Object { -not $_.passed }).Count) { throw 'Incomplete publishing validation.' }
Write-Output ("PASS: "+$results.Count+" publishing checks. Evidence: "+$EvidenceDirectory)
