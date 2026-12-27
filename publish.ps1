param([switch]$Offline, [switch]$SkipCheck)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $sourceArgs = @()
    if ($Offline) { $sourceArgs = @('--source', '.tools/packages') }
    function Invoke-MpBuildStep {
        & .\mp.ps1 @args
        if ($LASTEXITCODE -ne 0) { throw "MP build failed ($LASTEXITCODE)" }
    }
    Invoke-MpBuildStep restore MP.slnx --locked-mode '-m:1' @sourceArgs
    Invoke-MpBuildStep build MP.slnx -c Release --no-restore '-m:1' '-p:UseSharedCompilation=false'
    Invoke-MpBuildStep test tests/MP.Engine.Tests -c Release --no-build
    foreach ($project in 'MP.Cli', 'MP.Desktop') {
        $path = "src/$project/$project.csproj"
        $destination = if ($project -eq 'MP.Cli') { 'dist/cli' } else { 'dist' }
        $properties = @('-p:Standalone=true','-p:NuGetLockFilePath=obj/packages.win-x64.lock.json','-m:1')
        Invoke-MpBuildStep restore $path -r win-x64 '-p:SelfContained=true' @properties @sourceArgs
        Invoke-MpBuildStep publish $path -c Release -r win-x64 --self-contained true --no-restore @properties '-p:UseSharedCompilation=false' '-p:DebugType=embedded' -o $destination
    }
    if (-not $SkipCheck) {
        $folder = '.tools/verify-' + [Guid]::NewGuid().ToString('N')
        $process = Start-Process -FilePath '.\dist\MP.exe' -WindowStyle Hidden -ArgumentList '--check',$folder -Wait -PassThru
        if ($process.ExitCode -ne 0 -or -not (Test-Path -LiteralPath "$folder/ok.txt")) {
            throw "Desktop check failed. See $folder/error.log"
        }
        Write-Output "Desktop verification: $folder"
    }
    Get-Item -LiteralPath dist/MP.exe,dist/cli/MP.exe | Select-Object FullName, Length
}
finally { Pop-Location }
