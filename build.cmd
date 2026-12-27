@echo off
setlocal
cd /d "%~dp0"
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist bin mkdir bin
"%CSC%" /nologo /codepage:65001 /optimize+ /target:winexe /out:bin\AssetFinder.exe Finder.cs RootManager.cs Indexer.cs Thumbnails.cs
if errorlevel 1 exit /b 1
echo Built bin\AssetFinder.exe
