param(
    [string]$ClientDirectory,
    [Parameter(Mandatory)][string]$GameDir
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot/../..").Path
$stage = if ($ClientDirectory) { (Resolve-Path $ClientDirectory).Path } else { "$root/stage/BepInEx/plugins/QuestingBots" }
$game = Join-Path (Resolve-Path -LiteralPath $GameDir).Path 'BepInEx'
$fixture = "$root/.tools/client/QuestingBots-MissingSchedulerHook.dll"
Add-Type -Path "$game/core/Mono.Cecil.dll"

$dependencyDirs = @("$game/core", "$game/interop", "$game/plugins/sptushonka", "$game/plugins", $stage)
$cecilResolver = [Mono.Cecil.DefaultAssemblyResolver]::new()
foreach ($directory in $dependencyDirs) { $cecilResolver.AddSearchDirectory($directory) }
$cecilResolver.AddSearchDirectory([IO.Path]::GetDirectoryName([object].Assembly.Location))
$reader = [Mono.Cecil.ReaderParameters]::new()
$reader.AssemblyResolver = $cecilResolver
$compiled = [Mono.Cecil.AssemblyDefinition]::ReadAssembly("$stage/QuestingBots-Client.dll", $reader)
try {
    $method = $compiled.MainModule.GetType('QuestingBots.Patches.Spawning.GameStartPatch').Methods |
        Where-Object Name -ceq GetTargetMethod
    $instructions = @($method.Body.Instructions)
    if (!($instructions | Where-Object { $_.OpCode.Name -ceq 'ldstr' -and $_.Operand -ceq 'SessionRun' })) {
        throw 'Expected the real raid scheduler hook selector'
    }

    $realTarget = $instructions | Where-Object { $_.OpCode.Name -ceq 'ldstr' -and $_.Operand -ceq 'SessionRun' }
    $realTarget.Operand = 'MissingSchedulerFixtureMethod'
    $compiled.Write($fixture)
} finally {
    $compiled.Dispose()
}

$resolver = [Func[Runtime.Loader.AssemblyLoadContext, Reflection.AssemblyName, Reflection.Assembly]]{
    param($context, $name)
    foreach ($directory in $dependencyDirs) {
        $path = "$directory/$($name.Name).dll"
        if (Test-Path -LiteralPath $path) {
            return $context.LoadFromAssemblyPath([IO.Path]::GetFullPath($path))
        }
    }
    return $null
}

$context = [Runtime.Loader.AssemblyLoadContext]::new('QuestingBotsOfflineScheduler', $true)
$context.add_Resolving($resolver)
try {
    $assembly = $context.LoadFromAssemblyPath([IO.Path]::GetFullPath($fixture))
    $patchType = $assembly.GetType('QuestingBots.Patches.Spawning.GameStartPatch', $true)
    $patch = [Activator]::CreateInstance($patchType)
    $exception = $null
    try {
        $patch.Enable()
    } catch {
        $exception = $_.Exception
    }
    if ($exception -notmatch 'GameStartPatch: TargetMethod is null') {
        throw "The missing scheduler hook should fail during patch installation: $exception"
    }

    $guard = $assembly.GetType('QuestingBots.Patches.RaidStartupGuardPatch', $true)
    $staticMembers = [Reflection.BindingFlags]'Static, NonPublic'
    $block = $guard.GetProperty('BlockReason', $staticMembers)
    $report = $guard.GetMethod('ReportStartupFailure', $staticMembers)
    $finish = $guard.GetMethod('FinishInitialization', $staticMembers)
    if ($null -eq $block.GetValue($null)) { throw 'Raids must wait for startup validation' }

    $message = $report.Invoke($null, @($exception, $false))
    if ($block.GetValue($null) -cne $message -or $message -notmatch 'bot_spawns.enabled.*restart both') {
        throw 'A missing scheduler hook must block raid entry with remediation when stock waves may be absent'
    }

    [void]$report.Invoke($null, @($exception, $true))
    if ($null -ne $block.GetValue($null)) { throw 'The startup guard should allow stock waves after rollback' }

    [void]$report.Invoke($null, @($exception, $false))
    $brokenInit = [Action]{ throw [InvalidOperationException]::new('EFT build mismatch') }
    $message = $finish.Invoke($null, @($brokenInit, $false))
    if ($message -notmatch 'EFT build mismatch' -or $block.GetValue($null) -cne $message) {
        throw 'A version or layer initialization failure must keep the raid guard closed'
    }

    $successfulInit = [Action]{}
    [void]$finish.Invoke($null, @($successfulInit, $false))
    if ($null -ne $block.GetValue($null)) { throw 'The startup guard must release a healthy client' }

    'Verified missing scheduler hook installation failure and raid entry policy'
} finally {
    $context.remove_Resolving($resolver)
    $context.Unload()
}
