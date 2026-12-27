@echo off
setlocal
set "DOTNET=dotnet"
if exist "%~dp0.tools\dotnet\dotnet.exe" set "DOTNET=%~dp0.tools\dotnet\dotnet.exe"
set "APP=%~dp0src\MP.Cli\bin\Release\net10.0\MP.Cli.dll"
if not exist "%APP%" (
    echo Build MP.slnx in Release mode first. See README.md.
    exit /b 1
)
if not "%~1"=="" goto cli
pushd "%~dp0"
"%DOTNET%" "%APP%" menu
set "RESULT=%ERRORLEVEL%"
popd
pause
exit /b %RESULT%
:cli
"%DOTNET%" "%APP%" %*
exit /b %ERRORLEVEL%
