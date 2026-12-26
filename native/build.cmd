@echo off
rem Builds native\gafmath.lib, which dotnet publish links into the app (see src/GreekAIFlow.Core/Matrix.cs).
for /f "usebackq delims=" %%i in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VS=%%i"
if not defined VS (echo Visual Studio C++ tools not found & exit /b 1)
call "%VS%\VC\Auxiliary\Build\vcvars64.bat" >nul || exit /b 1
cd /d "%~dp0"
cl /nologo /c /O2 /GS- /Zl /W3 gafmath_cpu.c || exit /b 1
cl /nologo /c /O2 /GS- /Zl /W3 /arch:AVX2 gafmath_avx2.c || exit /b 1
lib /nologo /OUT:gafmath.lib gafmath_cpu.obj gafmath_avx2.obj || exit /b 1
