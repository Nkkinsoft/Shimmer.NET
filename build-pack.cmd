@echo off
rem Packs Shimmer.NET (Release, net10.0-android and net11.0-android). Pass --no-pause to run unattended.
rem The behavior tests run on a device: see CLAUDE.md (Shimmer.Sample, ShimmerSelfTest).
cd /d "%~dp0"
if not exist artifacts mkdir artifacts
set LOG=artifacts\pack.log
echo Shimmer.NET build started %DATE% %TIME% > %LOG%
dotnet --version >> %LOG% 2>&1
dotnet build Shimmer.Sample\Shimmer.Sample.csproj -c Release >> %LOG% 2>&1
if errorlevel 1 (echo RESULT=SAMPLE_BUILD_FAILED >> %LOG% & goto end)
dotnet pack Shimmer\Shimmer.csproj -c Release -o artifacts >> %LOG% 2>&1
if errorlevel 1 (echo RESULT=PACK_FAILED >> %LOG%) else (echo RESULT=OK >> %LOG%)
:end
findstr /r /c:"RESULT=" /c:"Warning(s)" /c:"Error(s)" /c:"Successfully created" %LOG%
if /i not "%~1"=="--no-pause" pause
