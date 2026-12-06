@echo off
setlocal
chcp 65001 >nul

rem ============================================================
rem  NeoEditor build script (no MSBuild required)
rem    usage:  build.cmd [GameDir] [deploy]
rem    e.g.    build.cmd
rem            build.cmd "D:\Games\ADOFAI" deploy
rem ============================================================

set "GAMEDIR=%~1"
if "%GAMEDIR%"=="" set "GAMEDIR=%ADOFAI_DIR%"
if "%GAMEDIR%"=="" set "GAMEDIR=C:\Program Files (x86)\Steam\steamapps\common\A Dance of Fire and Ice"
set "MANAGED=%GAMEDIR%\A Dance of Fire and Ice_Data\Managed"

if not exist "%MANAGED%\Assembly-CSharp.dll" (
  echo [ERROR] Assembly-CSharp.dll not found under:
  echo         %MANAGED%
  exit /b 1
)

set "CSC="
for /d %%d in ("C:\Program Files\dotnet\sdk\*") do (
  if exist "%%~d\Roslyn\bincore\csc.dll" set "CSC=%%~d\Roslyn\bincore\csc.dll"
)
if "%CSC%"=="" (
  echo [ERROR] Roslyn csc.dll not found. Please install .NET SDK 8+.
  exit /b 1
)

set "OUT=%~dp0bin"
if not exist "%OUT%" mkdir "%OUT%"

set "SOURCES="
for /r "%~dp0NeoEditor" %%f in (*.cs) do call set SOURCES=%%SOURCES%% "%%f"

echo [1/2] compiling with Roslyn...
dotnet exec "%CSC%" -nologo -noconfig -nostdlib+ -target:library -langversion:7.3 -optimize+ ^
 -out:"%OUT%\NeoEditor.dll" ^
 -r:"%MANAGED%\mscorlib.dll" -r:"%MANAGED%\System.dll" -r:"%MANAGED%\System.Core.dll" -r:"%MANAGED%\netstandard.dll" ^
 -r:"%MANAGED%\Assembly-CSharp.dll" -r:"%MANAGED%\RDTools.dll" ^
 -r:"%MANAGED%\UnityEngine.CoreModule.dll" -r:"%MANAGED%\UnityEngine.IMGUIModule.dll" ^
 -r:"%MANAGED%\UnityEngine.InputLegacyModule.dll" -r:"%MANAGED%\UnityEngine.TextRenderingModule.dll" ^
 -r:"%MANAGED%\UnityEngine.UIModule.dll" -r:"%MANAGED%\UnityEngine.UI.dll" -r:"%MANAGED%\UnityEngine.Physics2DModule.dll" ^
 -r:"%MANAGED%\UnityModManager\UnityModManager.dll" -r:"%MANAGED%\UnityModManager\0Harmony.dll" ^
 %SOURCES%

if errorlevel 1 (
  echo [ERROR] compile failed.
  exit /b 1
)

echo [2/2] built: %OUT%\NeoEditor.dll

if /i "%~2"=="deploy" (
  set "DEST=%GAMEDIR%\Mods\NeoEditor"
  if not exist "%DEST%" mkdir "%DEST%"
  copy /y "%OUT%\NeoEditor.dll" "%DEST%\" >nul
  copy /y "%~dp0NeoEditor\Info.json" "%DEST%\" >nul
  echo deployed to: %DEST%
)

endlocal
