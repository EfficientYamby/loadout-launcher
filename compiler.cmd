@echo off
rem Compile LoadoutLauncher.exe avec le compilateur C# fourni avec Windows : rien a installer.
cd /d "%~dp0"
set FW=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
set OUT=%~1
if "%OUT%"=="" set OUT=LoadoutLauncher.exe
"%FW%\csc.exe" /nologo /codepage:65001 /optimize+ /target:winexe "/out:%OUT%" /win32icon:src\icone.ico ^
 /lib:"%FW%","%FW%\WPF" /resource:src\Fenetre.xaml,Fenetre.xaml ^
 /r:Microsoft.CSharp.dll /r:System.Xaml.dll /r:WindowsBase.dll /r:PresentationCore.dll /r:PresentationFramework.dll /r:System.Web.Extensions.dll ^
 src\*.cs
