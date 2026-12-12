[CmdletBinding()]
param([switch]$WriteResults)
$ErrorActionPreference = 'Stop'
$exampleRoot = $PSScriptRoot
$temporaryInputs = Join-Path $exampleRoot '../artifacts/verification'
New-Item -ItemType Directory -Force -Path $temporaryInputs | Out-Null
$results = [System.Collections.Generic.List[object]]::new()
$recordedOutputs = [ordered]@{}
foreach ($project in @('01-space-time/SpaceTime.csproj', '02-dynamic-update/DynamicUpdate.csproj')) {
    & dotnet build (Join-Path $exampleRoot $project) --nologo --verbosity quiet
    if ($LASTEXITCODE -ne 0) { throw "Build failed: $project" }
}
function Invoke-Check([string]$name, [string]$project, [string]$inputPath, [int]$expected, [string[]]$contains = @(), [string]$record = '') {
    $projectPath = Join-Path $exampleRoot $project
    $assemblyName = [IO.Path]::GetFileNameWithoutExtension($projectPath)
    $arguments = @((Join-Path (Split-Path $projectPath) "bin/Debug/net10.0/$assemblyName.dll"))
    if ($inputPath) { $arguments += $inputPath }
    $output = & dotnet @arguments 2>&1
    $actual = $LASTEXITCODE
    $text = $output -join "`n"
    $missing = @($contains | Where-Object { -not $text.Contains($_) })
    $passed = $actual -eq $expected -and $missing.Count -eq 0
    $results.Add([pscustomobject]@{check=$name;expectedExit=$expected;actualExit=$actual;expectedOutput=$contains;passed=$passed})
    if ($actual -ne $expected) { throw "$name expected exit $expected but received $actual`n$text" }
    if ($missing.Count) { throw "$name missing expected output: $($missing -join '; ')`n$text" }
    if ($WriteResults -and $record) { $recordedOutputs[$record] = $output }
    Write-Output "PASS: $name"
}
function Invoke-Variant([string]$name, [string]$folder, [string]$project, [scriptblock]$change, [int]$expected, [string[]]$contains) {
    $data = Get-Content (Join-Path $exampleRoot "$folder/input.json") -Raw | ConvertFrom-Json
    & $change $data
    $path = Join-Path $temporaryInputs "$name.json"
    $data | ConvertTo-Json -Depth 20 | Set-Content $path -Encoding utf8
    Invoke-Check $name "$folder/$project.csproj" $path $expected $contains
}
Invoke-Check 'space-time fixture' '01-space-time/SpaceTime.csproj' '' 0 @(
    'truck1: feasible; arcs=6; cost=9.00; peakLoad=1',
    'robot1: feasible; arcs=4; cost=3.00; peakLoad=1',
    '10 directed time-space arcs; 2 feasible routes') 'space-time-output.txt'
Invoke-Check 'dynamic fixture' '02-dynamic-update/DynamicUpdate.csproj' '' 0 @(
    'At t=3: frozenSteps=2; replanFrom=A@3; onboard=r1',
    'ACCEPT r2: suffixTravel=4.00; returnTime=10',
    'REJECT r3:', '2 served orders; 1 accepted updates; 1 rejected updates') 'dynamic-output.txt'

Invoke-Variant 'non-advancing arc' '01-space-time' 'SpaceTime' { param($d) $d.arcs[0].to.time = 0 } 1 @('arcs must advance time')
Invoke-Variant 'capacity violation' '01-space-time' 'SpaceTime' { param($d) $d.routes[0].capacity = 0 } 1 @('nonpositive capacity')
Invoke-Variant 'broken route source' '01-space-time' 'SpaceTime' { param($d) $d.routes[0].arcs = @($d.routes[0].arcs | Select-Object -Skip 1) } 1 @('endpoint mismatch')
Invoke-Variant 'delivery deadline' '01-space-time' 'SpaceTime' { param($d) $d.orders[0].latestDelivery = 5 } 1 @('invalid delivery')
Invoke-Variant 'early pickup' '01-space-time' 'SpaceTime' { param($d) $d.orders[0].earliestPickup = 4 } 1 @('invalid pickup')
Invoke-Variant 'wrong vehicle layer' '01-space-time' 'SpaceTime' { param($d) $d.routes[0].layer = 'robot' } 1 @('layer or endpoint mismatch')
Invoke-Variant 'missing route arcs' '01-space-time' 'SpaceTime' { param($d) $d.routes[0].arcs = $null } 1 @('route identities, endpoints and arcs are required')
Invoke-Variant 'oversized exclusive order' '01-space-time' 'SpaceTime' { param($d) $d.orders[1].quantity = 2 } 1 @('order quantity exceeds capacity')
Invoke-Variant 'missing order quantity' '01-space-time' 'SpaceTime' { param($d) $d.orders[0].PSObject.Properties.Remove('quantity') } 1 @('required properties')
Invoke-Variant 'renamed orders' '01-space-time' 'SpaceTime' {
    param($d)
    foreach ($o in $d.orders) { $o.id = 'order-' + $o.id }
    foreach ($a in $d.arcs) { if ($null -ne $a.order) { $a.order = 'order-' + $a.order } }
} 0 @('2 feasible routes')
Invoke-Variant 'single robot route' '01-space-time' 'SpaceTime' { param($d) $d.routes = @($d.routes[1]) } 0 @('1 feasible routes', 'robot1: feasible')

Invoke-Variant 'duplicate order' '02-dynamic-update' 'DynamicUpdate' { param($d) $d.incoming[0].id = $d.accepted[0].id } 1 @('duplicate order id')
Invoke-Variant 'future order' '02-dynamic-update' 'DynamicUpdate' { param($d) $d.incoming[0].release = 4 } 1 @('Future order cannot be processed')
Invoke-Variant 'one feasible arrival' '02-dynamic-update' 'DynamicUpdate' { param($d) $d.incoming = @($d.incoming[0]) } 0 @('1 accepted updates; 0 rejected updates')
Invoke-Variant 'no arrivals' '02-dynamic-update' 'DynamicUpdate' { param($d) $d.incoming = @() } 0 @('1 served orders; 0 accepted updates; 0 rejected updates')
Invoke-Variant 'initially empty vehicle' '02-dynamic-update' 'DynamicUpdate' { param($d) $d.accepted = @() } 0 @('replanFrom=D@3; onboard=', '0:3 wait D->D', 'ACCEPT r2: suffixTravel=6.00; returnTime=11')
Invoke-Variant 'idle vehicle' '02-dynamic-update' 'DynamicUpdate' { param($d) $d.accepted = @(); $d.incoming = @() } 0 @('0:3 wait D->D', '0 served orders; 0 accepted updates; 0 rejected updates')
Invoke-Variant 'single-site service' '02-dynamic-update' 'DynamicUpdate' {
    param($d)
    $d.links = @(); $d.accepted = @(); $d.now = 0
    $d.incoming = @([pscustomobject]@{id='local';pickup='D';delivery='D';release=0;latestDelivery=5;quantity=1})
} 0 @('ACCEPT local: suffixTravel=0.00; returnTime=2', '0:1 pickup D->D local', '1:2 delivery D->D local')
Invoke-Variant 'single-site idle vehicle' '02-dynamic-update' 'DynamicUpdate' { param($d) $d.links = @(); $d.accepted = @(); $d.incoming = @() } 0 @('0:3 wait D->D', '0 served orders; 0 accepted updates; 0 rejected updates')
Invoke-Variant 'empty links with distinct sites' '02-dynamic-update' 'DynamicUpdate' { param($d) $d.links = @() } 1 @('missing direct travel link')
Invoke-Variant 'update after return' '02-dynamic-update' 'DynamicUpdate' { param($d) $d.now = 10; $d.incoming = @() } 0 @('replanFrom=D@10;', '8:10 wait D->D', '1 served orders; 0 accepted updates; 0 rejected updates')
Invoke-Variant 'travel in progress' '02-dynamic-update' 'DynamicUpdate' { param($d) $d.now = 1; $d.incoming = @() } 0 @('frozenSteps=1; replanFrom=A@2; onboard=', '0:2 move D->A')
Invoke-Variant 'service in progress' '02-dynamic-update' 'DynamicUpdate' { param($d) $d.now = 3; $d.serviceTime = 2; $d.accepted[0].latestDelivery = 12; $d.incoming = @() } 0 @('frozenSteps=2; replanFrom=A@4; onboard=r1', '2:4 pickup A->A r1')
Invoke-Variant 'update at time zero' '02-dynamic-update' 'DynamicUpdate' { param($d) $d.now = 0; $d.incoming = @() } 0 @('frozenSteps=0; replanFrom=D@0; onboard=')
Invoke-Variant 'delivery in progress' '02-dynamic-update' 'DynamicUpdate' { param($d) $d.now = 7; $d.serviceTime = 2; $d.accepted[0].latestDelivery = 12; $d.incoming = @() } 0 @('frozenSteps=4; replanFrom=B@8; onboard=', '6:8 delivery B->B r1')
Invoke-Variant 'new order exceeds capacity' '02-dynamic-update' 'DynamicUpdate' { param($d) $d.incoming[0].quantity = 3 } 0 @('REJECT r2:', '1 served orders; 0 accepted updates; 2 rejected updates')
Invoke-Variant 'accepted order exceeds capacity' '02-dynamic-update' 'DynamicUpdate' { param($d) $d.accepted[0].quantity = 3 } 1 @('Initial accepted orders are infeasible')
Invoke-Variant 'return exceeds horizon' '02-dynamic-update' 'DynamicUpdate' { param($d) $d.horizon = 7 } 1 @('Initial accepted orders are infeasible')
Invoke-Variant 'zero travel duration' '02-dynamic-update' 'DynamicUpdate' { param($d) $d.links[0].duration = 0 } 1 @('invalid directed link')
Invoke-Variant 'negative travel cost' '02-dynamic-update' 'DynamicUpdate' { param($d) $d.links[0].cost = -1 } 1 @('invalid directed link')
Invoke-Variant 'missing travel link' '02-dynamic-update' 'DynamicUpdate' { param($d) $d.links = @($d.links | Select-Object -Skip 1) } 1 @('missing direct travel link')
Invoke-Variant 'negative update time' '02-dynamic-update' 'DynamicUpdate' { param($d) $d.now = -1 } 1 @('invalid planning horizon/capacity/service time')
Invoke-Variant 'zero service time' '02-dynamic-update' 'DynamicUpdate' { param($d) $d.serviceTime = 0 } 1 @('invalid planning horizon/capacity/service time')
Invoke-Variant 'oversized travel time' '02-dynamic-update' 'DynamicUpdate' { param($d) foreach ($link in $d.links) { $link.duration = [int]::MaxValue } } 1 @('Initial accepted orders are infeasible')
Invoke-Variant 'space-time accumulated cost overflow' '01-space-time' 'SpaceTime' {
    param($d)
    $d.arcs[0].cost = 1e308; $d.arcs[1].cost = 1e308
} 1 @('route cost exceeds finite range')
Invoke-Variant 'dynamic accumulated cost overflow' '02-dynamic-update' 'DynamicUpdate' {
    param($d)
    foreach ($link in $d.links) { $link.cost = 1e308 }
} 1 @('Travel cost exceeds finite range')
Invoke-Variant 'dynamic finite alternative to overflowing route' '02-dynamic-update' 'DynamicUpdate' {
    param($d)
    $d.now = 0; $d.horizon = 20; $d.serviceTime = 1; $d.capacity = 2
    $d.accepted = @(
        [pscustomobject]@{id='a';pickup='D';delivery='A';release=0;latestDelivery=20;quantity=1},
        [pscustomobject]@{id='b';pickup='D';delivery='B';release=0;latestDelivery=20;quantity=1})
    $d.incoming = @()
    $d.links = @(
        [pscustomobject]@{from='D';to='A';duration=1;cost=1e308},
        [pscustomobject]@{from='A';to='B';duration=1;cost=1e308},
        [pscustomobject]@{from='B';to='D';duration=1;cost=1},
        [pscustomobject]@{from='D';to='B';duration=1;cost=1},
        [pscustomobject]@{from='B';to='A';duration=1;cost=1},
        [pscustomobject]@{from='A';to='D';duration=1;cost=1})
} 0 @('2 served orders', 'move D->B', 'move B->A', 'move A->D')
Invoke-Variant 'dynamic prefix plus suffix cost overflow' '02-dynamic-update' 'DynamicUpdate' {
    param($d)
    $d.now = 4; $d.horizon = 20; $d.serviceTime = 1; $d.capacity = 2
    $d.accepted = @([pscustomobject]@{id='a';pickup='D';delivery='A';release=0;latestDelivery=20;quantity=1})
    $d.incoming = @([pscustomobject]@{id='b';pickup='D';delivery='B';release=4;latestDelivery=20;quantity=1})
    $d.links = @(
        [pscustomobject]@{from='D';to='A';duration=1;cost=1e308},
        [pscustomobject]@{from='A';to='B';duration=1;cost=1},
        [pscustomobject]@{from='B';to='D';duration=1;cost=0},
        [pscustomobject]@{from='D';to='B';duration=1;cost=1e308},
        [pscustomobject]@{from='B';to='A';duration=1;cost=1},
        [pscustomobject]@{from='A';to='D';duration=1;cost=0})
} 1 @('full-plan travel cost exceeds finite range')
if ($WriteResults) {
    foreach ($record in $recordedOutputs.Keys) {
        $recordedOutputs[$record] | Set-Content (Join-Path $exampleRoot "validation/$record") -Encoding utf8
    }
    $results | ConvertTo-Json -Depth 4 | Set-Content (Join-Path $exampleRoot 'validation/check-results.json') -Encoding utf8
}
Write-Output "PASS: $($results.Count) process-level checks."
