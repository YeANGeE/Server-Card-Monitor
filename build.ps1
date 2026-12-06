param([string]$Destination = (Join-Path $PSScriptRoot 'dist'))
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
$refs = @('System','System.Core','System.Drawing','System.Windows.Forms','System.Web.Extensions','System.Xaml','WPF\PresentationFramework','WPF\PresentationCore','WPF\WindowsBase')
$argsList = @('/nologo','/target:winexe','/platform:x64','/optimize+','/debug-','/utf8output','/codepage:65001',"/resource:$PSScriptRoot\src\SettingsStyles.xaml,SettingsStyles.xaml","/out:$Destination\ResourceMonitor.exe","/win32icon:$PSScriptRoot\resources\monitor.ico","/win32manifest:$PSScriptRoot\src\app.manifest")
New-Item -ItemType Directory -Force -Path $Destination | Out-Null
foreach($ref in $refs){ $argsList += "/reference:$framework\$ref.dll" }
$argsList += (Get-ChildItem -LiteralPath "$PSScriptRoot\src" -Filter '*.cs').FullName
& $csc @argsList
if($LASTEXITCODE -ne 0){throw 'Compilation failed'}
Copy-Item -Path "$PSScriptRoot\resources\*" -Destination $Destination -Force
Copy-Item -LiteralPath "$PSScriptRoot\README.md" -Destination $Destination -Force

