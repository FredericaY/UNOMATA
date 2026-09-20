param(
    [string]$UnityEditorDirectory,
    [string]$DotnetPath,
    [string]$EvidenceDirectory
)

$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$versionText = [IO.File]::ReadAllText((Join-Path $repoRoot 'ProjectSettings/ProjectVersion.txt'))
$version = [regex]::Match($versionText, 'm_EditorVersion: (.+)').Groups[1].Value.Trim()
if (-not $UnityEditorDirectory) { $UnityEditorDirectory = Join-Path $env:ProgramFiles ("Unity/Hub/Editor/" + $version + '/Editor') }
if (-not $DotnetPath) { $DotnetPath = Join-Path $env:LOCALAPPDATA 'Microsoft/dotnet/dotnet.exe' }
if (-not $EvidenceDirectory) { $EvidenceDirectory = Join-Path $repoRoot '.utmp/cardchain-session/compatibility' }
$EvidenceDirectory = [IO.Path]::GetFullPath($EvidenceDirectory)
$temporaryRoot = [IO.Path]::GetFullPath((Join-Path $repoRoot '.utmp'))
if (-not $EvidenceDirectory.StartsWith($temporaryRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'EvidenceDirectory must be inside the project .utmp directory.'
}
$unityData = Join-Path $UnityEditorDirectory 'Data'
$unityDotnet = Join-Path $unityData 'NetCoreRuntime/dotnet.exe'
$compiler = Join-Path $unityData 'DotNetSdkRoslyn/csc.dll'
foreach ($required in @($DotnetPath, $unityDotnet, $compiler)) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) { throw ("Preflight tool missing: " + $required) }
}
$profile = Get-ChildItem -LiteralPath (Join-Path $repoRoot 'Library/Bee/artifacts') -Filter 'Assembly-CSharp.rsp' -Recurse |
    Sort-Object LastWriteTimeUtc -Descending | Select-Object -First 1
if (-not $profile) { throw 'No generated Unity compilation response file; preflight was not run.' }
$profileLines = [IO.File]::ReadAllLines($profile.FullName)
$languageLine = @($profileLines | Where-Object { $_ -match '^-langversion:' })
$references = @($profileLines | Where-Object { $_ -match '^-r:' -and $_ -match '/NetStandard/' })
if ($languageLine.Count -ne 1 -or $references.Count -eq 0) { throw 'Unity language/API reference profile is incomplete.' }
foreach ($reference in $references) {
    $referencePath = $reference.Substring(3).Trim('"')
    if (-not (Test-Path -LiteralPath $referencePath)) { throw ("Unity reference missing: " + $referencePath) }
    if (-not $referencePath.Replace('\','/').Contains('/' + $version + '/')) { throw 'Cached response file refers to a different Unity version.' }
}

[IO.Directory]::CreateDirectory($EvidenceDirectory) | Out-Null
$sourceRoot = Join-Path $repoRoot 'CardChainCore/src/Unomata.Core'
$sources = @(Get-ChildItem -LiteralPath $sourceRoot -Filter '*.cs' -Recurse |
    Where-Object { $_.FullName -notmatch '[\\/](obj|bin)[\\/]' } | Sort-Object FullName)
if ($sources.Count -eq 0) { throw 'No runtime sources.' }
$sourceManifest = @($sources | ForEach-Object {
    [PSCustomObject]@{ Path=$_.FullName.Substring($repoRoot.Length + 1).Replace('\','/'); SHA256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash }
})
$manifestText = ($sourceManifest | ForEach-Object { $_.Path + ':' + $_.SHA256 }) -join "`n"
$sha = [Security.Cryptography.SHA256]::Create()
try { $sourceHash = [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($manifestText))).Replace('-','') }
finally { $sha.Dispose() }
$sourceManifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $EvidenceDirectory 'source-manifest.json') -Encoding utf8
$compilerVersion = @(& $unityDotnet $compiler '-version' 2>&1) -join "`n"
if ($LASTEXITCODE -ne 0) { throw 'Unity compiler could not execute.' }
$sdkVersion = @(& $DotnetPath --version 2>&1) -join "`n"
if ($LASTEXITCODE -ne 0) { throw '.NET SDK could not execute.' }

# Probe the unchanged source set against Unity's actual C# 9 / BCL profile.
$responsePath = Join-Path $EvidenceDirectory 'unity-source.rsp'
$response = @('-nologo', '-target:library', '-nostdlib+', '-nullable:enable',
    ('-out:"' + (Join-Path $EvidenceDirectory 'Unomata.Core.UnityProbe.dll') + '"'))
$response += $languageLine
$response += $references
$response += @($sources | ForEach-Object { '"' + $_.FullName + '"' })
[IO.File]::WriteAllLines($responsePath, $response, [Text.UTF8Encoding]::new($false))
$sourceOutput = @(& $unityDotnet $compiler ("@" + $responsePath) 2>&1)
$sourceExit = $LASTEXITCODE
$sourceOutput | Out-File (Join-Path $EvidenceDirectory 'unity-source.log') -Encoding utf8

# SDK compiler with the same sources, latest language + SDK implicit usings, but
# netstandard2.1 API references. This isolates candidate DLL API limitations.
$probeDir = Join-Path $EvidenceDirectory 'netstandard-probe'
[IO.Directory]::CreateDirectory($probeDir) | Out-Null
$compileItems = @($sources | ForEach-Object {
    '    <Compile Include="' + [Security.SecurityElement]::Escape($_.FullName) + '" />'
}) -join "`n"
$projectText = @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>netstandard2.1</TargetFramework>
    <LangVersion>latest</LangVersion>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
  </PropertyGroup>
  <ItemGroup>
$compileItems
  </ItemGroup>
</Project>
"@
$projectPath = Join-Path $probeDir 'CoreCompatibilityProbe.csproj'
[IO.File]::WriteAllText($projectPath, $projectText, [Text.UTF8Encoding]::new($false))
$candidateOutput = @(& $DotnetPath build $projectPath 2>&1)
$candidateExit = $LASTEXITCODE
$candidateOutput | Out-File (Join-Path $EvidenceDirectory 'netstandard-build.log') -Encoding utf8

$report = [PSCustomObject]@{
    UnityVersion=$version
    CompilerVersion=$compilerVersion
    DotnetSdk=$sdkVersion
    ProfilePath=$profile.FullName
    ProfileWrittenUtc=$profile.LastWriteTimeUtc.ToString('o')
    Language=$languageLine[0]
    BclReferenceCount=$references.Count
    SourceCount=$sources.Count
    SourceManifestHash=$sourceHash
    UnitySourceExit=$sourceExit
    CandidateTarget='netstandard2.1'
    CandidateExit=$candidateExit
    UnityImported=$false
    RuntimeAcceptance=$false
    Commands=@(
        ('"' + $unityDotnet + '" "' + $compiler + '" "@' + $responsePath + '"'),
        ('"' + $DotnetPath + '" build "' + $projectPath + '"')
    )
}
$report | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $EvidenceDirectory 'report.json') -Encoding utf8
$report | Select-Object UnityVersion,CompilerVersion,DotnetSdk,Language,BclReferenceCount,SourceCount,SourceManifestHash,UnitySourceExit,CandidateTarget,CandidateExit | Format-List
Write-Output 'Preflight executed. Inspect both logs; compiler failure is evidence, not Unity acceptance.'
