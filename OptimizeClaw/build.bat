@echo off
chcp 65001 >nul
setlocal EnableDelayedExpansion
cd /d "%~dp0"

echo ============================================
echo  OptimizeClaw 性能钳 · 编译并部署
echo ============================================

where dotnet >nul 2>nul
if errorlevel 1 (
  echo.
  echo [X] 未找到 dotnet 命令。请先安装 .NET SDK（8.0 或更新）：
  echo     https://dotnet.microsoft.com/download
  echo.
  pause
  exit /b 1
)

set "WBROOT=%~1"
if not "!WBROOT!"=="" (
  if "!WBROOT:~-1!" neq "\" set "WBROOT=!WBROOT!\"
) else (
  set "DIR=%CD%"
  for %%n in (1 2 3 4) do (
    if not defined WBROOT (
      if exist "!DIR!\worldbox_Data\Managed" set "WBROOT=!DIR!\"
      cd /d "!DIR!\.."
      set "DIR=!CD!"
    )
  )
  cd /d "%~dp0"
)

if "!WBROOT!"=="" (
  echo.
  echo [X] 未自动找到游戏根目录。请运行：
  echo     build.bat "E:\SteamLibrary\steamapps\common\worldbox"
  echo.
  pause
  exit /b 2
)

if not exist "!WBROOT!worldbox_Data\Managed" (
  echo [X] 目录看起来不是 WorldBox 游戏根目录：!WBROOT!
  pause
  exit /b 2
)

if not exist "!WBROOT!worldbox_Data\StreamingAssets\mods\NML\Assembly-CSharp-Publicized.dll" (
  echo.
  echo [!] 未找到 Assembly-CSharp-Publicized.dll。请先安装 NML、开启实验模式并启动一次游戏后再编译。
  pause
  exit /b 2
)

echo [1/2] 编译中（游戏根目录：!WBROOT!）...
dotnet build OptimizeClaw.csproj -c Release -v minimal -p:WB="!WBROOT!"
if errorlevel 1 (
  echo.
  echo [X] 编译失败。请查看上面的报错信息。
  echo.
  pause
  exit /b 1
)

echo [2/2] 复制到 !WBROOT!Mods\OptimizeClaw ...
if not exist "!WBROOT!Mods\OptimizeClaw" mkdir "!WBROOT!Mods\OptimizeClaw"
copy /y "bin\Release\net48\OptimizeClaw.dll" "!WBROOT!Mods\OptimizeClaw\OptimizeClaw.dll" >nul
copy /y "mod.json" "!WBROOT!Mods\OptimizeClaw\mod.json" >nul
if exist "icon.png" copy /y "icon.png" "!WBROOT!Mods\OptimizeClaw\icon.png" >nul
if exist "README.md" (
  copy /y "README.md" "!WBROOT!Mods\OptimizeClaw\README.md" >nul
) else if exist "..\README.md" (
  copy /y "..\README.md" "!WBROOT!Mods\OptimizeClaw\README.md" >nul
)

echo.
echo [OK] 完成：!WBROOT!Mods\OptimizeClaw\
echo      请完全退出游戏再启动（NML 只在启动时加载 DLL）。按 F10 或点左侧「性能钳」按钮打开窗口。
echo.
pause
