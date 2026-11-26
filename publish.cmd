@echo off
rem Tek bir exe uretir: dist\ShowMyTemps.exe (.NET kurulu olmasa da calisir)
cd /d "%~dp0"
dotnet publish ShowMyTemps.csproj -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:IncludeAllContentForSelfExtract=true -p:EnableCompressionInSingleFile=true ^
  -p:DebugType=none -p:GenerateDocumentationFile=false -o dist
echo.
echo Hazir: %~dp0dist\ShowMyTemps.exe
pause
