# Check just the published set. Local games and the live index are deliberately separate.
[CmdletBinding()]
param(
    [string]$Player = (Join-Path $PSScriptRoot '..\Builds\Arena\ArenaRL.exe'),
    [string]$LogRoot = (Join-Path $PSScriptRoot '..\MatchLogs'),
    [switch]$FilesOnly
)
$ErrorActionPreference = 'Stop'
$LogRoot = (Resolve-Path -LiteralPath $LogRoot).Path
$roster = 'Player', 'FSM', 'BT', 'BT-WR', 'Random'
$examples = @(Import-Csv -LiteralPath (Join-Path $LogRoot 'examples.csv'))
$pairs = @{}
$folders = @()
foreach ($row in $examples) {
    $id = $row.run_id
    if ($id -cnotmatch '^[a-zA-Z0-9_]+$' -or $id -cne $row.folder -or $row.match -cne '0' -or $row.rules_version -cne 'v42') {
        throw "Invalid v42 example $id"
    }
    $a = $row.brain_a
    $b = $row.brain_b
    $pair = (@($a, $b) | Sort-Object) -join ' vs '
    if ($a -cnotin $roster -or $b -cnotin $roster -or $a -ceq $b -or $pairs.ContainsKey($pair)) {
        throw "Unknown, repeated or mirror pairing at $id ($pair)"
    }
    $pairs.Add($pair, $id)
    $folder = Join-Path $LogRoot $id
    $run = Get-Content -LiteralPath "$folder/run.json" -Raw | ConvertFrom-Json
    $header = Get-Content -LiteralPath "$folder/replay.json" -Raw | ConvertFrom-Json
    $matches = @(Import-Csv -LiteralPath "$folder/matches.csv")
    if ($matches.Count -ne 1 -or $run.run_id -cne $id -or $run.rules_version -cne 'v42' -or
        $run.mode -cne $row.mode -or $run.seed -ne [int]$row.seed -or $header.version -ne 1) {
        throw "Expected one completed v42 match in $id"
    }
    foreach ($key in 'match','seed','swapped','brain_a','brain_b','steps','winner','winner_brain','hp_a','hp_b') {
        if ($row.$key -cne $matches[0].$key) { throw "Mismatch in $id ($key)" }
    }
    if ($run.brain_a -cne $a.Replace('BT-WR','BTWR') -or $run.brain_b -cne $b.Replace('BT-WR','BTWR') -or
        $header.brainA -cne $run.brain_a -or $header.brainB -cne $run.brain_b) {
        throw "Mismatched controllers in $id"
    }
    $steps = [int]$row.steps
    $decisions = @(Import-Csv -LiteralPath "$folder/decisions.csv")
    if ($steps -le 0 -or $decisions.Count -ne 2 * [math]::Ceiling($steps / 5)) { throw "Incomplete decisions in $id" }
    $inputs = @(Get-ChildItem -LiteralPath $folder -Recurse -File -Filter '*.bin')
    if ($a -ceq 'Player') {
        $path = Join-Path $folder 'replay\m0000_A.bin'
        $bytes = [IO.File]::ReadAllBytes($path)
        if ($inputs.Count -ne 1 -or $row.mode -cne 'pvai' -or $bytes.Length -ne 4 + 6 * $steps -or
            [BitConverter]::ToInt32($bytes, 0) -ne $steps) { throw "Bad player input in $id" }
    } elseif ($inputs.Count -ne 0 -or $b -ceq 'Player' -or $row.mode -cnotin 'aivai','headless') {
        throw "Expected bots only in $id"
    }
    $folders += $folder
}
# C(5,2) distinct unordered pairs over the roster proves coverage.
if ($pairs.Count -ne 10) { throw "Expected 10 unique pairings, found $($pairs.Count)" }
Write-Output 'Validated 4 player vs bot and 6 distinct bot vs bot examples (v42).'
if ($FilesOnly) { return }

$Player = (Resolve-Path -LiteralPath $Player).Path
$results = Join-Path ([IO.Path]::GetTempPath()) ('ArenaRL-check-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $results | Out-Null
Write-Output "Replay logs in $results"
Push-Location (Split-Path -Parent $Player)
try {
    foreach ($folder in $folders) {
        $id = Split-Path -Leaf $folder
        $log = Join-Path $results "$id.log"
        & $Player -batchmode -nographics -logFile $log -replayCheck $folder | Out-Null
        if ($LASTEXITCODE -ne 0 -or !(Select-String -LiteralPath $log -Pattern 'Replay check .*: 1 match the log, 0 differ, 0 cannot be replayed\.' ) -or
            (Select-String -LiteralPath $log -Pattern 'Exception:|Crash!!!|Shader error|replay mismatch:')) {
            throw "Replay failed for $id. See $log"
        }
        Write-Output "PASS $id"
    }
} finally {
    Pop-Location
}
