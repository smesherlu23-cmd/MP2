$ErrorActionPreference = 'Stop'
$homeDir = Join-Path $PSScriptRoot '.tools/home'
$settings = @{
    DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    DOTNET_NOLOGO = '1'
    DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
    DOTNET_CLI_HOME = $homeDir
    DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
    APPDATA = Join-Path $homeDir 'Roaming'
    LOCALAPPDATA = Join-Path $homeDir 'Local'
    NUGET_PACKAGES = Join-Path $PSScriptRoot '.tools/packages'
}
$local = Join-Path $PSScriptRoot '.tools/dotnet/dotnet.exe'
if (Test-Path -LiteralPath $local) {
    $settings.DOTNET_ROOT = Split-Path $local
    $settings.Path = "$($settings.DOTNET_ROOT);$env:Path"
} else {
    $local = 'dotnet'
}
$previous = @{}
try {
    foreach ($key in $settings.Keys) {
        $previous[$key] = [Environment]::GetEnvironmentVariable($key)
        [Environment]::SetEnvironmentVariable($key, $settings[$key])
    }
    & $local @args
    $code = $LASTEXITCODE
} finally {
    foreach ($key in $previous.Keys) {
        [Environment]::SetEnvironmentVariable($key, $previous[$key])
    }
}
exit $code
