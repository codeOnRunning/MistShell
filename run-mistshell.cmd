@echo off
setlocal
cd /d "%~dp0"

set "MISTSHELL_HOME=%~dp0data"
if not exist "%MISTSHELL_HOME%" mkdir "%MISTSHELL_HOME%"

if not exist "src\MistShell\bin\Release\net9.0-windows\MistShell.exe" (
    echo Building MistShell...
) else (
    echo Updating MistShell build...
)
dotnet build "src\MistShell\MistShell.csproj" -c Release --nologo
if errorlevel 1 (
    echo Build failed.
    pause
    exit /b 1
)

start "" "src\MistShell\bin\Release\net9.0-windows\MistShell.exe"
