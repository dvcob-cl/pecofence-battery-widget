param(
    [switch]$DebugBuild,
    [switch]$LegacyDotnet
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

if ($LegacyDotnet) {
    $csproj = Join-Path $root "daemon\src\PecoBatteryDaemon\PecoBatteryDaemon.csproj"
    $config = if ($DebugBuild) { "Debug" } else { "Release" }
    $outDir = Join-Path $root "daemon\publish"
    Write-Host "Publishing legacy .NET PecoBatteryDaemon ($config) -> $outDir" -ForegroundColor Cyan
    dotnet publish $csproj -c $config -r win-x64 --self-contained false --nologo -o $outDir
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }
    exit 0
}

$vcvars = "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars64.bat"
if (-not (Test-Path $vcvars)) {
    throw "MSVC 2022 BuildTools vcvars64.bat not found at $vcvars"
}

$srcDir = Join-Path $root "daemon-native\src"
$testsCpp = Join-Path $root "daemon-native\tests\tests.cpp"
$buildDir = Join-Path $root "daemon-native\build"
New-Item -ItemType Directory -Force -Path $buildDir | Out-Null

$optFlag = if ($DebugBuild) { "/Od /Zi" } else { "/O2" }
$exeOut = Join-Path $buildDir "PecoBatteryDaemonNative.exe"
$testOut = Join-Path $buildDir "PecoBatteryDaemonNativeTests.exe"
$mainCpp = Join-Path $srcDir "main.cpp"

$cmdPath = Join-Path $buildDir "compile.cmd"
$bat = @"
@echo off
call "$vcvars" >nul
cl /nologo /std:c++17 $optFlag /EHsc /utf-8 /DNOMINMAX /D_WIN32_WINNT=0x0A00 /I "$srcDir" /Fe:"$exeOut" /Fo:"$buildDir\\" "$mainCpp" ws2_32.lib setupapi.lib hid.lib cfgmgr32.lib user32.lib ole32.lib oleaut32.lib advapi32.lib /link /SUBSYSTEM:WINDOWS /ENTRY:wmainCRTStartup
if errorlevel 1 exit /b 1
cl /nologo /std:c++17 $optFlag /EHsc /utf-8 /DNOMINMAX /D_WIN32_WINNT=0x0A00 /I "$srcDir" /Fe:"$testOut" /Fo:"$buildDir\\" "$testsCpp" setupapi.lib hid.lib cfgmgr32.lib user32.lib ole32.lib oleaut32.lib advapi32.lib
"@
Set-Content -Path $cmdPath -Value $bat -Encoding ASCII

Write-Host "Building native C++17 PecoBatteryDaemonNative.exe..." -ForegroundColor Cyan
cmd /c "`"$cmdPath`""
if ($LASTEXITCODE -ne 0) {
    throw "MSVC native build failed with exit code $LASTEXITCODE"
}

$destDir = Join-Path $env:LOCALAPPDATA "PecoBatteryDaemon"
New-Item -ItemType Directory -Force -Path $destDir | Out-Null
Copy-Item $exeOut (Join-Path $destDir "PecoBatteryDaemonNative.exe") -Force
Copy-Item $testOut (Join-Path $destDir "PecoBatteryDaemonNativeTests.exe") -Force

Write-Host "Native build succeeded: $destDir\PecoBatteryDaemonNative.exe" -ForegroundColor Green
