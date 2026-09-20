param(
    [string]$DotnetPath,
    [string]$EvidenceDirectory
)

$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
if (-not $DotnetPath) { $DotnetPath = Join-Path $env:LOCALAPPDATA 'Microsoft/dotnet/dotnet.exe' }
if (-not (Test-Path -LiteralPath $DotnetPath)) { throw 'Specify an installed .NET 8 SDK with -DotnetPath.' }
if (-not $EvidenceDirectory) { $EvidenceDirectory = Join-Path $repoRoot '.utmp/cardchain-session' }
$EvidenceDirectory = [IO.Path]::GetFullPath($EvidenceDirectory)
$temporaryRoot = [IO.Path]::GetFullPath((Join-Path $repoRoot '.utmp'))
if (-not $EvidenceDirectory.StartsWith($temporaryRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'EvidenceDirectory must be inside the project .utmp directory.'
}
[IO.Directory]::CreateDirectory($EvidenceDirectory) | Out-Null

$project = Join-Path $repoRoot 'CardChainCore/console/Unomata.Core.Console/Unomata.Core.Console.csproj'
& $DotnetPath build $project --no-restore | Out-File (Join-Path $EvidenceDirectory 'console-build.log') -Encoding utf8
if ($LASTEXITCODE -ne 0) { throw 'Console build failed.' }
$consoleDll = Join-Path (Split-Path $project) 'bin/Debug/net8.0/Unomata.Core.Console.dll'
$checks = @()
$modes = @('default', 'all', 'timeup', 'wrong-card', 'surrender', 'deadlock', 'overflow', 'unknown', 'malformed')
foreach ($mode in $modes) {
    $arguments = @()
    if ($mode -eq 'malformed') { $arguments = @('--scenario') }
    elseif ($mode -ne 'default') { $arguments = @('--scenario', $mode) }
    $lines = @(& $DotnetPath $consoleDll @arguments 2>&1)
    $code = $LASTEXITCODE
    $lines | Out-File (Join-Path $EvidenceDirectory ("console-" + $mode + '.log')) -Encoding utf8
    $expectedCode = if ($mode -in @('unknown', 'malformed')) { 2 } else { 0 }
    $expectedEnds = if ($mode -in @('default', 'all')) { 5 } elseif ($expectedCode -eq 0) { 1 } else { 0 }
    $endCount = @($lines | Where-Object { "$_" -like 'OnSessionEnd *' }).Count
    $passCount = @($lines | Where-Object { "$_" -like 'PASS *' }).Count
    $passed = $code -eq $expectedCode -and $endCount -eq $expectedEnds -and $passCount -eq $expectedEnds
    $checks += [PSCustomObject]@{ Mode=$mode; ExitCode=$code; ExpectedExit=$expectedCode; Ends=$endCount; Passed=$passed }
}

# Temporary external host verifies the compiled Console's real failure boundary without
# granting Console internal access to Core or adding a fourth project to the solution.
$probeDir = Join-Path $EvidenceDirectory 'console-probe'
[IO.Directory]::CreateDirectory($probeDir) | Out-Null
$escapedProject = [Security.SecurityElement]::Escape($project)
$probeProject = @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings></PropertyGroup>
  <ItemGroup><ProjectReference Include="$escapedProject" /></ItemGroup>
</Project>
"@
$probeCode = @'
using System.Reflection;

var assembly = Assembly.Load("Unomata.Core.Console");
var definition = assembly.GetType("Unomata.Core.Console.DemoScenario", true)!;
var program = assembly.GetType("Unomata.Core.Console.Program", true)!;
var select = definition.GetMethod("Select", BindingFlags.Static | BindingFlags.NonPublic)!;
var execute = program.GetMethod("Execute", BindingFlags.Static | BindingFlags.NonPublic)!;

(int Code, string Output, string Error) Run(bool corrupt, int limit)
{
    var scenarios = (Array)select.Invoke(null, new object[] { "surrender" })!;
    if (corrupt)
    {
        var choices = (int[])definition.GetProperty("Selections")!.GetValue(scenarios.GetValue(0))!;
        choices[0] = int.MaxValue;
    }
    using var output = new StringWriter();
    using var error = new StringWriter();
    var code = (int)execute.Invoke(null, new object[] { scenarios, limit, output, error })!;
    return (code, output.ToString(), error.ToString());
}

var mismatch = Run(true, 64);
if (mismatch.Code != 1 || !mismatch.Error.Contains("FAIL:") || mismatch.Output.Contains("PASS "))
    throw new Exception("Mismatched script did not fail through the host boundary.");
Console.WriteLine("PROBE mismatch exit=1");

var overBudget = Run(false, 1);
if (overBudget.Code != 1 || !overBudget.Error.Contains("exceeded") || overBudget.Output.Contains("PASS "))
    throw new Exception("Operation limit did not fail through the host boundary.");
Console.WriteLine("PROBE step-limit exit=1");

var first = Run(false, 64);
var second = Run(false, 64);
if (first.Code != 0 || second.Code != 0 || first.Output != second.Output)
    throw new Exception("Console replay was not deterministic.");
Console.WriteLine("PROBE deterministic-replay passed");
'@
[IO.File]::WriteAllText((Join-Path $probeDir 'Probe.csproj'), $probeProject, [Text.UTF8Encoding]::new($false))
[IO.File]::WriteAllText((Join-Path $probeDir 'Program.cs'), $probeCode, [Text.UTF8Encoding]::new($false))
$probeLines = @(& $DotnetPath run --project (Join-Path $probeDir 'Probe.csproj') 2>&1)
$probeExit = $LASTEXITCODE
$probeLines | Out-File (Join-Path $EvidenceDirectory 'console-probe.log') -Encoding utf8
$checks += [PSCustomObject]@{ Mode='compiled-host-failure-and-replay'; ExitCode=$probeExit; ExpectedExit=0; Ends=$null; Passed=($probeExit -eq 0) }
$checks | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $EvidenceDirectory 'console-verification.json') -Encoding utf8
$checks | Format-Table -AutoSize
if (@($checks | Where-Object { -not $_.Passed }).Count -ne 0) { throw 'Console verification failed; inspect evidence logs.' }
