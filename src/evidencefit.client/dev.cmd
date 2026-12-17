@echo off
rem Starts the Vite dev server for the React client.
rem
rem The API's SPA proxy runs this when you press F5 in Visual Studio (see SpaProxyLaunchCommand in
rem EvidenceFit.Api.csproj). It uses Node.js from PATH when one is installed; otherwise it uses the copy
rem of Node.js that ships with Visual Studio, so installing Node.js separately is optional on Windows.
setlocal
cd /d "%~dp0"

set "NODE=node"
where node >nul 2>nul && goto haveNode

set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if not exist "%VSWHERE%" goto noNode
for /f "usebackq delims=" %%i in (`call "%VSWHERE%" -latest -property installationPath`) do set "VSDIR=%%i"
set "NODE=%VSDIR%\MSBuild\Microsoft\VisualStudio\NodeJs\node.exe"
if not exist "%NODE%" goto noNode

:haveNode
if exist "node_modules\vite\bin\vite.js" goto run
echo The client packages are not installed. Build the solution once in Visual Studio: it runs npm install.
exit /b 1

:run
"%NODE%" node_modules\vite\bin\vite.js %*
exit /b %errorlevel%

:noNode
echo Node.js was not found. Install the free Node.js LTS from https://nodejs.org/
echo or the "Node.js development" workload in the Visual Studio Installer, then press F5 again.
exit /b 1
