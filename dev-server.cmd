@echo off
rem dev-server.cmd - build the C# server and launch it from game/ (script CWD).
rem Reads KEY=VALUE lines from the repo-root .env (gitignored) into the environment.
setlocal
set "ROOT=%~dp0"

if exist "%ROOT%.env" (
    for /f "usebackq eol=# tokens=1,* delims==" %%a in ("%ROOT%.env") do set "%%a=%%b"
)

if "%MUD_DATABASE_URL%"=="" (
    echo dev-server: MUD_DATABASE_URL not set. Put it in %ROOT%.env
    exit /b 1
)

echo dev-server: building...
dotnet build "%ROOT%MudServer\MudServer.sln" -c Debug --nologo -v q
if errorlevel 1 (
    echo dev-server: build failed.
    exit /b 1
)

cd /d "%ROOT%game"
echo dev-server: launching...
"%ROOT%MudServer\src\MudServer\bin\Debug\net10.0\MudServer.exe"
