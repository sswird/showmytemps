@echo off
rem Makes dist\ShowMyTemps.exe: one small file that uses the .NET 10 Desktop Runtime installed in Windows
cd /d "%~dp0"
dotnet publish ShowMyTemps.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o dist
pause
