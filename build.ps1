# Builds ClearC Redline with the compiler that comes with Windows. Nothing is downloaded.
param([string]$Out)
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
if (-not $Out) { $Out = "$here\ClearC Redline.exe" }
New-Item -ItemType Directory -Force (Split-Path -Parent $Out) | Out-Null

$manifest = Join-Path $env:TEMP "redline-$PID.manifest"
$level = 'requireAdministrator'
@"
<?xml version="1.0" encoding="utf-8"?>
<assembly manifestVersion="1.0" xmlns="urn:schemas-microsoft-com:asm.v1">
  <assemblyIdentity version="1.0.0.0" name="ClearC.Redline"/>
  <trustInfo xmlns="urn:schemas-microsoft-com:asm.v3"><security><requestedPrivileges><requestedExecutionLevel level="$level" uiAccess="false"/></requestedPrivileges></security></trustInfo>
  <compatibility xmlns="urn:schemas-microsoft-com:compatibility.v1"><application><supportedOS Id="{8e0f7a12-bfb3-4fe8-b9a5-48fd50a15a9a}"/></application></compatibility>
  <application xmlns="urn:schemas-microsoft-com:asm.v3"><windowsSettings>
    <dpiAware xmlns="http://schemas.microsoft.com/SMI/2005/WindowsSettings">true/pm</dpiAware>
    <dpiAwareness xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">PerMonitorV2, PerMonitor</dpiAwareness>
    <longPathAware xmlns="http://schemas.microsoft.com/SMI/2016/WindowsSettings">true</longPathAware>
  </windowsSettings></application>
</assembly>
"@ | Set-Content $manifest -Encoding UTF8

# The font goes in the place where WPF looks for files inside an app.
$fontRes = Join-Path $env:TEMP "redline-$PID.resources"
$w = New-Object Resources.ResourceWriter $fontRes
$w.AddResource('fonts/michroma.ttf', (New-Object IO.MemoryStream (,[IO.File]::ReadAllBytes("$here\assets\font\Michroma.ttf"))))
$w.Close()

$refs = 'System.dll','System.Core.dll','System.Drawing.dll','System.Management.dll','System.ServiceProcess.dll','System.Web.Extensions.dll','System.Windows.Forms.dll','Microsoft.VisualBasic.dll','System.Xaml.dll','WPF\WindowsBase.dll','WPF\PresentationCore.dll','WPF\PresentationFramework.dll','WPF\UIAutomationTypes.dll','WPF\UIAutomationProvider.dll' | ForEach-Object { "/r:$fw\$_" }
$cscArgs = @('/nologo','/noconfig','/target:winexe','/platform:x64','/optimize+','/warn:4','/utf8output',"/out:$Out","/win32manifest:$manifest","/win32icon:$here\assets\redline\redline.ico","/resource:$fontRes,$([IO.Path]::GetFileNameWithoutExtension($Out)).g.resources","/resource:$here\assets\logo.png,logo.png","/resource:$here\assets\zinpod\zinpod-white-clear.png,zinpod.png","/resource:$here\assets\redline\redline-clear.png,redline.png","/resource:$here\assets\sound\redline.wav,redline.wav","/resource:$here\assets\sound\limiter.wav,limiter.wav") + $refs
$cscArgs += Get-ChildItem "$here\src\*.cs" | ForEach-Object FullName
& "$fw\csc.exe" $cscArgs
$code = $LASTEXITCODE
Remove-Item $manifest, $fontRes
if ($code -ne 0) { throw "Build failed" }
"Built $Out ($([math]::Round((Get-Item $Out).Length/1KB)) KB)"
