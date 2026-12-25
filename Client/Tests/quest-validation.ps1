param([string]$ClientDirectory)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../..").Path
$stage = if ($ClientDirectory) { (Resolve-Path $ClientDirectory).Path } else { "$root/stage/BepInEx/plugins/QuestingBots" }
[void][Reflection.Assembly]::LoadFrom("$stage/QuestingBots.Json.dll")
$assembly = [Reflection.Assembly]::LoadFrom("$stage/QuestingBots-Client.dll")
$validator = $assembly.GetType('QuestingBots.Helpers.QuestDefinitionValidator', $true)
$filter = $validator.GetMethod('Filter', [Reflection.BindingFlags]'Static, NonPublic')
$messages = [Collections.Generic.List[string]]::new()
$report = [Action[string]]{ param($message) $messages.Add($message) }

$maps = Get-ChildItem -LiteralPath "$root/Shared/Quests/Standard" -Filter '*.json'
if ($maps.Count -ne 13) { throw "Expected 13 shipped map files, got $($maps.Count)" }
foreach ($map in $maps) {
    $countBefore = $messages.Count
    $parsed = $filter.Invoke($null, @([IO.Path]::GetFileNameWithoutExtension($map.FullName), [IO.File]::ReadAllText($map.FullName), $null, $null, $report))
    if ($parsed.Count -eq 0) { throw "No valid objectives for $($map.BaseName)" }
    if ($messages.Count -ne $countBefore) {
        throw "$($map.BaseName) contains malformed shipped objectives: $($messages[$countBefore])"
    }
}

$fixture = "$PSScriptRoot/mixed-custom-quest.json"
$originalHash = (Get-FileHash -LiteralPath $fixture).Hash
$json = [IO.File]::ReadAllText($fixture)
$switchExists = [Func[string, bool]]{ param($id) $id -ceq 'working-switch' }
$filtered = $filter.Invoke($null, @('factory4_day', $json, $switchExists, $null, $report))
$quest = $filtered.ToString() | ConvertFrom-Json
if ($quest.objectives.Count -ne 1 -or $quest.objectives[0].steps[0].switchID -cne 'working-switch') {
    throw 'The available switch objective must survive independently'
}
if (!$messages.Where({ $_ -like '*factory4_day*obsolete-switch*' }).Count) {
    throw 'The exclusion diagnostic must identify the map and missing target'
}

foreach ($malformed in @(
    $json.Replace('"obsolete-switch"', '{"name":"bad switch"}'),
    $json.Replace('"name": "missing switch",', '"name": "missing switch", "doorIDToUnlock": { "name": "bad door" },'),
    ($json -replace '"stepType": "ToggleSwitch",\s*"switchID": "obsolete-switch"', '"stepType": {"name":"bad action"}, "switchID": "obsolete-switch"')
)) {
    $filtered = $filter.Invoke($null, @('factory4_day', $malformed, $switchExists, $null, $report))
    $quest = $filtered.ToString() | ConvertFrom-Json
    if ($quest.objectives.Count -ne 1 -or $quest.objectives[0].steps[0].switchID -cne 'working-switch') {
        throw 'A malformed objective must leave its valid sibling selectable'
    }
}

$allMissing = [Func[string, bool]]{ param($id) $false }
$filtered = $filter.Invoke($null, @('factory4_day', $json, $allMissing, $null, $report))
if ($filtered.Count -ne 0) { throw 'A file with all invalid objectives must fail validation' }
if ((Get-FileHash -LiteralPath $fixture).Hash -cne $originalHash) { throw 'The quest input file changed' }

$normalize = $validator.GetMethod('NormalizeEftZones', [Reflection.BindingFlags]'Static, NonPublic')
$legacyJson = '{"conditions":{"AvailableForFinish":[{"conditionType":"LeaveItemAtLocation","zoneId":"plant-legacy"},{"conditionType":"PlaceBeacon","zoneId":"beacon-legacy","zoneIds":["canonical"]},{"conditionType":"LaunchFlare","zoneID":"unrelated"}]}}'
$jsonAssembly = [Reflection.Assembly]::LoadFrom("$stage/QuestingBots.Json.dll")
$parser = $jsonAssembly.GetType('Newtonsoft.Json.Linq.JObject', $true).GetMethod('Parse', [type[]]@([string]))
$rawQuest = $parser.Invoke($null, @($legacyJson))
[void]$normalize.Invoke($null, @(,$rawQuest))
$conditions = ($rawQuest.ToString() | ConvertFrom-Json).conditions.AvailableForFinish
if ($conditions[0].zoneIds[0] -cne 'plant-legacy' -or $conditions[1].zoneIds[0] -cne 'canonical' -or $conditions[2].zoneIds) {
    throw 'Legacy EFT zone IDs should be adapted without replacing current or unrelated zones'
}

'Validated all 13 shipped map files, mixed and all-invalid quest targets, diagnostics, source hash and legacy EFT zones'
