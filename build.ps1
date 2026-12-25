param(
    [switch]$ClientOnly,
    [Parameter(Mandatory)][string]$GameDir,
    [string]$BigBrainPath = "$GameDir\BepInEx\plugins\DrakiaXYZ-BigBrain.dll"
)

$ErrorActionPreference = 'Stop'
$game = (Resolve-Path -LiteralPath $GameDir).Path
$bigBrain = (Resolve-Path -LiteralPath $BigBrainPath).Path
$dotnet = (Get-Command dotnet.exe).Source
$privateJson = "$PSScriptRoot\.tools\client\QuestingBots.Json.dll"

if ((Get-Item -LiteralPath "$game\EscapeFromTarkov.exe").VersionInfo.FilePrivatePart -ne 48982) {
    throw 'Expected EFT build 48982'
}
if ([Reflection.AssemblyName]::GetAssemblyName("$game\SPT_Runtime\SPTarkov.Server.Core.dll").Version -ne [version]'5.0.0.0') {
    throw 'Expected SPT 5.0.0'
}
if ([Reflection.AssemblyName]::GetAssemblyName($bigBrain).Version -ne [version]'2.0.0.0') {
    throw 'Expected BigBrain 2.0.0'
}

$homeDir = "$PSScriptRoot\.tools\client"
$buildEnvironment = @{
    DOTNET_CLI_HOME = $homeDir
    DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
    DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
    DOTNET_NOLOGO = '1'
    NUGET_PACKAGES = "$homeDir\packages"
    APPDATA = "$homeDir\Roaming"
    LOCALAPPDATA = "$homeDir\Local"
}
$previous = @{}
try {
    foreach ($key in $buildEnvironment.Keys) {
        $previous[$key] = [Environment]::GetEnvironmentVariable($key)
        [Environment]::SetEnvironmentVariable($key, $buildEnvironment[$key])
    }
    $sdk = (& $dotnet --version).Trim()
    $sdkJson = Join-Path (Split-Path $dotnet) "sdk\$sdk\Containers\containerize\Newtonsoft.Json.dll"
    if (!(Test-Path -LiteralPath $sdkJson -PathType Leaf)) {
        throw "The selected .NET SDK does not have the managed Newtonsoft.Json reference at $sdkJson"
    }
    Add-Type -Path "$game\BepInEx\core\Mono.Cecil.dll"
    New-Item -ItemType Directory -Force -Path $homeDir | Out-Null
    $jsonAssembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($sdkJson)
    try {
        $jsonAssembly.Name.Name = 'QuestingBots.Json'
        $jsonAssembly.Name.HasPublicKey = $false
        $jsonAssembly.Name.PublicKey = [byte[]]@()
        $jsonAssembly.Name.PublicKeyToken = [byte[]]@()
        $jsonAssembly.MainModule.Attributes = $jsonAssembly.MainModule.Attributes -band (-bnot [int][Mono.Cecil.ModuleAttributes]::StrongNameSigned)
        $jsonAssembly.Write($privateJson)
    } finally {
        $jsonAssembly.Dispose()
    }

    & $dotnet build "$PSScriptRoot\Client\QuestingBots-Client.csproj" -c Release --disable-build-servers --source $homeDir "-p:Spt5GameDir=$game" "-p:Spt5BigBrainDll=$bigBrain" "-p:QuestingBotsJsonDll=$privateJson"
    if ($LASTEXITCODE) { throw 'Questing Bots client build failed' }
} finally {
    foreach ($key in $previous.Keys) {
        [Environment]::SetEnvironmentVariable($key, $previous[$key])
    }
}

$clientOutput = "$PSScriptRoot\Client\bin\Release\net10.0"
$clientStage = "$PSScriptRoot\stage\BepInEx\plugins\QuestingBots"
New-Item -ItemType Directory -Force -Path $clientStage | Out-Null
Copy-Item -LiteralPath "$clientOutput\QuestingBots-Client.dll", "$clientOutput\QuestingBots.Json.dll", "$PSScriptRoot\Client\Newtonsoft.Json.LICENSE.txt", "$PSScriptRoot\Shared\LICENSE.txt" -Destination $clientStage -Force
$quests = "$PSScriptRoot\Shared\Quests"
Get-ChildItem -LiteralPath $quests -File -Recurse | ForEach-Object {
    $relative = [IO.Path]::GetRelativePath($quests, $_.FullName)
    $target = Join-Path "$clientStage\Quests" $relative
    if ($relative.StartsWith("Standard\", [StringComparison]::OrdinalIgnoreCase) -or !(Test-Path -LiteralPath $target)) {
        New-Item -ItemType Directory -Force -Path (Split-Path $target) | Out-Null
        Copy-Item -LiteralPath $_.FullName -Destination $target -Force
    }
}
if (!$ClientOnly) {
    & "$PSScriptRoot\server-build.ps1" -Game $game
}
