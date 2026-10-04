#requires -Version 7.2
[CmdletBinding()]
param(
    [switch]$VerifyOnly,
    [string]$DotnetPath,
    [string]$ArtifactDirectory
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$sourceRoot = Join-Path $repoRoot 'CardChainCore/src/Unomata.Core'
$projectPath = Join-Path $sourceRoot 'Unomata.Core.csproj'
$workRoot = Join-Path $repoRoot '.utmp/core-unity'
$defaultPublished = Join-Path $repoRoot 'Assets/_Project/Plugins/Unomata.Core'
$utf8 = [Text.UTF8Encoding]::new($false)

function Get-Sha256([byte[]]$Bytes) {
    return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($Bytes))
}

function Get-Inputs {
    if (-not (Test-Path -LiteralPath $projectPath)) { throw 'Core project is missing.' }
    $paths = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $sources = @(Get-ChildItem -LiteralPath $sourceRoot -Recurse -File -Filter '*.cs' |
        Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' })
    if ($sources.Count -eq 0) { throw 'No Core runtime sources.' }
    foreach ($source in $sources) { [void]$paths.Add($source.FullName) }
    [void]$paths.Add($projectPath)
    [void]$paths.Add((Join-Path $repoRoot 'Tools/Build-CoreForUnity.ps1'))
    foreach ($dir in @($repoRoot, (Join-Path $repoRoot 'CardChainCore'),
            (Join-Path $repoRoot 'CardChainCore/src'), $sourceRoot)) {
        foreach ($name in @('Directory.Build.props','Directory.Build.targets','Directory.Packages.props',
                'global.json','NuGet.Config','nuget.config','.editorconfig')) {
            $candidate = Join-Path $dir $name
            if (Test-Path -LiteralPath $candidate -PathType Leaf) { [void]$paths.Add($candidate) }
        }
    }
    # This project uses SDK defaults. Additional repository imports must be fingerprinted too.
    $queue = [Collections.Generic.Queue[string]]::new()
    foreach ($p in $paths) { if ([IO.Path]::GetExtension($p) -in @('.props','.targets','.csproj')) { $queue.Enqueue($p) } }
    while ($queue.Count -gt 0) {
        $inputPath = $queue.Dequeue()
        [xml]$xml = [IO.File]::ReadAllText($inputPath)
        foreach ($import in $xml.SelectNodes('//Import')) {
            $importText = $import.GetAttribute('Project')
            if ($importText -match '[$*?]') {
                throw "Dynamic custom import is unsupported for provenance: $importText"
            }
            $importPath = [IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetDirectoryName($inputPath)) $importText))
            if (-not $importPath.StartsWith($repoRoot + [IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase)) {
                throw 'Custom build imports must be inside the repository.'
            }
            if (-not (Test-Path -LiteralPath $importPath -PathType Leaf)) { throw "Missing imported build file: $importText" }
            if ($paths.Add($importPath)) { $queue.Enqueue($importPath) }
        }
        if ($xml.SelectNodes('//Compile[@Include or @Remove or @Update]').Count -gt 0) {
            throw 'Custom Compile items require an explicit provenance implementation; SDK runtime source glob expected.'
        }
    }
    $files = @($paths | ForEach-Object {
        [ordered]@{
            path = [IO.Path]::GetRelativePath($repoRoot,$_).Replace('\','/')
            sha256 = Get-Sha256 ([IO.File]::ReadAllBytes($_))
            kind = if ($sources.FullName -contains $_) { 'source' } else { 'build' }
        }
    } | Sort-Object { $_.path } -CaseSensitive)
    $canonical = ($files | ForEach-Object { $_.path + ':' + $_.sha256 }) -join ([char]10)
    return [ordered]@{ files=$files; fingerprint=(Get-Sha256 ($utf8.GetBytes($canonical))); sourceCount=$sources.Count }
}

function Get-DllMetadata([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) { throw "DLL missing: $Path" }
    $bytes = [IO.File]::ReadAllBytes($Path)
    # Load bytes for metadata only; never execute Core methods or instantiate custom attributes.
    $assembly = [Reflection.Assembly]::Load($bytes)
    $target = @($assembly.GetCustomAttributesData() |
        Where-Object { $_.AttributeType.FullName -eq 'System.Runtime.Versioning.TargetFrameworkAttribute' })
    if ($target.Count -ne 1) { throw 'Target framework metadata is missing or ambiguous.' }
    $framework = [string]$target[0].ConstructorArguments[0].Value
    $references = @($assembly.GetReferencedAssemblies() | ForEach-Object { $_.Name } | Sort-Object)
    if ($references | Where-Object { $_ -match 'Unity|QFramework|xunit|Tests|Console' }) { throw 'Core has forbidden host dependencies.' }
    return [ordered]@{
        name=$assembly.GetName().Name
        version=$assembly.GetName().Version.ToString()
        targetFramework=$framework
        mvid=$assembly.ManifestModule.ModuleVersionId.ToString()
        sha256=(Get-Sha256 $bytes)
        sizeBytes=$bytes.Length
        references=$references
    }
}

function Assert-Compatible($Metadata) {
    if ($Metadata.name -ne 'Unomata.Core' -or $Metadata.targetFramework -ne '.NETStandard,Version=v2.1') {
        throw 'Only Unomata.Core targeting netstandard2.1 may be imported.'
    }
}

function Test-Artifact([string]$Directory, $Inputs) {
    $manifestPath = Join-Path $Directory 'CoreBuildManifest.json'
    if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) { throw 'CoreBuildManifest.json is missing.' }
    $manifest = [IO.File]::ReadAllText($manifestPath) | ConvertFrom-Json
    if ($manifest.schemaVersion -ne 1 -or $manifest.targetFramework -ne 'netstandard2.1' -or $manifest.configuration -ne 'Release') {
        throw 'Unsupported manifest schema, framework or configuration.'
    }
    if ($manifest.inputFingerprint -cne $Inputs.fingerprint -or $manifest.sourceCount -ne $Inputs.sourceCount) {
        throw 'Core artifact is stale: runtime sources or build inputs changed.'
    }
    $storedFiles = @($manifest.inputs)
    if ($storedFiles.Count -ne $Inputs.files.Count) { throw 'Manifest input list does not match the source snapshot.' }
    for ($i=0; $i -lt $storedFiles.Count; $i++) {
        if ($storedFiles[$i].path -cne $Inputs.files[$i].path -or $storedFiles[$i].sha256 -cne $Inputs.files[$i].sha256) {
            throw 'Manifest input entries do not match the current snapshot.'
        }
    }
    $metadata = Get-DllMetadata (Join-Path $Directory 'Unomata.Core.dll')
    Assert-Compatible $metadata
    foreach ($field in @('name','version','targetFramework','mvid','sha256','sizeBytes')) {
        if ([string]$metadata[$field] -cne [string]$manifest.assembly.$field) { throw "DLL/manifest mismatch: $field" }
    }
    return $manifest
}

function Assert-NoDuplicateCore {
    $assets = Join-Path $repoRoot 'Assets'
    if (-not (Test-Path -LiteralPath $assets)) { return }
    $expected = [IO.Path]::GetFullPath((Join-Path $defaultPublished 'Unomata.Core.dll'))
    foreach ($dll in Get-ChildItem -LiteralPath $assets -Recurse -File -Filter '*.dll') {
        if ($dll.FullName -eq $expected) { continue }
        try { $name = [Reflection.AssemblyName]::GetAssemblyName($dll.FullName).Name }
        catch [BadImageFormatException] { continue }
        if ($name -eq 'Unomata.Core') { throw ('Duplicate Core assembly: ' + [IO.Path]::GetRelativePath($repoRoot,$dll.FullName)) }
    }
    foreach ($source in Get-ChildItem -LiteralPath $assets -Recurse -File -Filter '*.cs') {
        if ([IO.File]::ReadAllText($source.FullName) -match '(?m)^\s*namespace\s+Unomata\.Core\s*[;{]') {
            throw ('Core source copy under Assets: ' + [IO.Path]::GetRelativePath($repoRoot,$source.FullName))
        }
    }
}

try {
    $inputs = Get-Inputs
    if ($VerifyOnly) {
        if (-not $ArtifactDirectory) { $ArtifactDirectory = $defaultPublished }
        $manifest = Test-Artifact ([IO.Path]::GetFullPath($ArtifactDirectory)) $inputs
        Assert-NoDuplicateCore
        [ordered]@{ status='verified'; inputFingerprint=$manifest.inputFingerprint; assembly=$manifest.assembly } | ConvertTo-Json -Depth 8
        exit 0
    }
    if ($ArtifactDirectory) { throw 'ArtifactDirectory is for VerifyOnly; builds use the project staging directory.' }
    if (-not $DotnetPath) {
        $candidate = if ($env:LOCALAPPDATA) { Join-Path $env:LOCALAPPDATA 'Microsoft/dotnet/dotnet.exe' } else { '' }
        if ($candidate -and (Test-Path -LiteralPath $candidate)) { $DotnetPath=$candidate }
        else { $DotnetPath=(Get-Command dotnet -ErrorAction Stop).Source }
    }
    if (-not (Test-Path -LiteralPath $DotnetPath -PathType Leaf)) { throw 'The requested .NET SDK executable is missing.' }
    $sdk = @(& $DotnetPath --version 2>&1) -join ' '
    if ($LASTEXITCODE -ne 0 -or $sdk -notmatch '^8\.') { throw 'An installed .NET 8 SDK is required.' }
    $buildDir = Join-Path $workRoot ('build-' + [Guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($buildDir) | Out-Null
    $args = @('build',$projectPath,'-c','Release','-f','netstandard2.1','-o',$buildDir,
        '-p:Deterministic=true','-p:DebugType=None','-p:IncludeSourceRevisionInInformationalVersion=false')
    $buildLog = @(& $DotnetPath @args 2>&1)
    $buildExit = $LASTEXITCODE
    [IO.File]::WriteAllLines((Join-Path $buildDir 'build.log'),[string[]]$buildLog,$utf8)
    if ($buildExit -ne 0) { throw "Core build failed (exit $buildExit); see $buildDir/build.log. Published/staged assets were not changed." }
    $after = Get-Inputs
    if ($after.fingerprint -cne $inputs.fingerprint) { throw 'Core inputs changed during build; refusing to stage.' }
    $metadata = Get-DllMetadata (Join-Path $buildDir 'Unomata.Core.dll')
    Assert-Compatible $metadata
    $manifest = [ordered]@{
        schemaVersion=1; targetFramework='netstandard2.1'; configuration='Release'
        sdkVersion=$sdk; inputFingerprint=$inputs.fingerprint; sourceCount=$inputs.sourceCount
        buildOptions=@('Deterministic=true','DebugType=None','IncludeSourceRevisionInInformationalVersion=false')
        inputs=$inputs.files; assembly=$metadata
    }
    $json = $manifest | ConvertTo-Json -Depth 12
    [IO.File]::WriteAllText((Join-Path $buildDir 'CoreBuildManifest.json'),$json + [Environment]::NewLine,$utf8)
    [void](Test-Artifact $buildDir $inputs)
    Assert-NoDuplicateCore
    $staging = Join-Path $workRoot 'staging'
    [IO.Directory]::CreateDirectory($staging) | Out-Null
    [IO.File]::Copy((Join-Path $buildDir 'Unomata.Core.dll'),(Join-Path $staging 'Unomata.Core.dll'),$true)
    [IO.File]::WriteAllText((Join-Path $staging 'CoreBuildManifest.json'),$json + [Environment]::NewLine,$utf8)
    [ordered]@{ status='staged'; inputFingerprint=$inputs.fingerprint; assembly=$metadata; directory='.utmp/core-unity/staging' } |
        ConvertTo-Json -Depth 8
}
catch {
    [Console]::Error.WriteLine($_.Exception.Message)
    exit 1
}
