param(
    [Parameter(Mandatory)][string]$Game,
    [switch]$Test
)

$ErrorActionPreference = 'Stop'
$runtime = Join-Path (Resolve-Path -LiteralPath $Game).Path 'SPT_Runtime'
$homeDir = Join-Path $PSScriptRoot '.tools\server-home'
$environment = @{
    DOTNET_CLI_HOME = $homeDir
    DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
    DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
    DOTNET_NOLOGO = '1'
    NUGET_PACKAGES = Join-Path $homeDir 'packages'
    APPDATA = Join-Path $homeDir 'Roaming'
    LOCALAPPDATA = Join-Path $homeDir 'Local'
}
$previous = @{}
$dotnet = (Get-Command dotnet.exe).Source
$buildOptions = @('-c', 'Release', '--disable-build-servers', '--source', $PSScriptRoot, "-p:Spt5ServerRuntime=$runtime")
try {
    foreach ($key in $environment.Keys) {
        $previous[$key] = [Environment]::GetEnvironmentVariable($key)
        [Environment]::SetEnvironmentVariable($key, $environment[$key])
    }

    if ($Test) {
        & $dotnet build "$PSScriptRoot\Tests\QuestingBots-Tests.csproj" @buildOptions
        if ($LASTEXITCODE) { throw 'Questing Bots server tests failed to build' }
        $testsOutput = "$PSScriptRoot\Tests\bin\Release\net10.0"
        $metadataFixture = "$PSScriptRoot\Tests\Fixtures\ClientMetadata\ClientMetadata.csproj"
        & $dotnet build $metadataFixture @buildOptions -o "$testsOutput\matching"
        if ($LASTEXITCODE) { throw 'Matching client fixture failed to build' }
        & $dotnet build $metadataFixture @buildOptions -p:FixtureSptVersion=4.1.0 -o "$testsOutput\legacy"
        if ($LASTEXITCODE) { throw 'Legacy client fixture failed to build' }
        & $dotnet "$testsOutput\QuestingBots-Tests.dll" $runtime
        if ($LASTEXITCODE) { throw 'Questing Bots server tests failed' }
        return
    }

    & $dotnet build "$PSScriptRoot\Server\QuestingBots-Server.csproj" @buildOptions
    if ($LASTEXITCODE) { throw 'Questing Bots server build failed' }
} finally {
    foreach ($key in $previous.Keys) {
        [Environment]::SetEnvironmentVariable($key, $previous[$key])
    }
}

$stage = Join-Path $PSScriptRoot 'stage\SPT_Runtime\user\mods\QuestingBots'
New-Item -ItemType Directory -Force -Path $stage | Out-Null
Copy-Item -LiteralPath "$PSScriptRoot\Server\bin\Release\QuestingBots-Server\QuestingBots-Server.dll", "$PSScriptRoot\Shared\LICENSE.txt", "$PSScriptRoot\Shared\THIRD-PARTY-NOTICES.txt" -Destination $stage -Force
Get-ChildItem -LiteralPath "$PSScriptRoot\Shared\Config" -Filter '*.json' -File | Copy-Item -Destination $stage -Force
