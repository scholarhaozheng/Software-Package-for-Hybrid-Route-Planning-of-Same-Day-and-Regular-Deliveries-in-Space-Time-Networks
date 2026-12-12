param(
    [Parameter(Mandatory = $true)][string]$LocalSourceRoot,
    [Parameter(Mandatory = $true)][string]$GurobiAssembly,
    [switch]$RequireNative
)

$ErrorActionPreference = 'Stop'
$LocalSourceRoot = (Resolve-Path -LiteralPath $LocalSourceRoot).Path
$GurobiAssembly = (Resolve-Path -LiteralPath $GurobiAssembly).Path
$auxiliary = @('String_beads0427.cs', 'vrp_time_space_ini.cs', 'vrp_time_space_vis_pas.cs', 'RoadNetwork_no_vis.cs')
foreach ($file in $auxiliary) {
    if (-not (Test-Path -LiteralPath (Join-Path $LocalSourceRoot "zhenghao\$file") -PathType Leaf)) {
        throw "Missing required local auxiliary source: $file"
    }
}
$assembly = [Reflection.AssemblyName]::GetAssemblyName($GurobiAssembly)
if ($assembly.Name -ne 'Gurobi110.NET' -or $assembly.Version.Major -ne 11) {
    throw 'The verification project requires the Gurobi 11 .NET assembly.'
}
$repo = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..\..')).Path
$output = Join-Path $repo 'artifacts\research-validation'
$obj = (Join-Path $output 'obj').Replace('\', '/') + '/'
$bin = (Join-Path $output 'bin').Replace('\', '/') + '/'
New-Item -ItemType Directory -Force -Path $output, $obj, $bin | Out-Null
$resultPath = Join-Path $output 'results.json'
if (Test-Path -LiteralPath $resultPath) { Remove-Item -LiteralPath $resultPath }
$arguments = @(
    'build', (Join-Path $PSScriptRoot 'ResearchChecks.csproj'),
    '--configfile', (Join-Path $PSScriptRoot 'NuGet.Config'),
    '-v:minimal',
    "-p:LocalSourceRoot=$LocalSourceRoot", "-p:GurobiAssembly=$GurobiAssembly",
    "-p:BaseIntermediateOutputPath=$obj", "-p:MSBuildProjectExtensionsPath=$obj",
    "-p:OutputPath=$bin"
)
& dotnet @arguments 2>&1 | Tee-Object -FilePath (Join-Path $output 'build.log')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
& (Join-Path $bin 'ResearchChecks.exe') $GurobiAssembly $resultPath
$checksExit = $LASTEXITCODE
if ($checksExit -ne 0) { exit $checksExit }
$result = Get-Content -LiteralPath $resultPath -Raw | ConvertFrom-Json
if ($RequireNative -and $result.native.status -ne 'PASS') { exit 2 }
