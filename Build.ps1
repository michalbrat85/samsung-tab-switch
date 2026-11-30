$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (!(Test-Path -LiteralPath (Join-Path $framework 'csc.exe'))) {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
}
$compiler = Join-Path $framework 'csc.exe'
$references = @('System', 'System.Core', 'System.Drawing', 'System.Windows.Forms') | ForEach-Object {
    '/reference:' + (Join-Path $framework ($_ + '.dll'))
}
$references += @('UIAutomationClient', 'UIAutomationTypes', 'WindowsBase') | ForEach-Object {
    '/reference:' + (Join-Path $framework ('WPF\' + $_ + '.dll'))
}
$sources = (Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' -File).FullName
$outputDir = Join-Path $PSScriptRoot 'bin'
$null = New-Item -ItemType Directory -Force -Path $outputDir
$executable = Join-Path $outputDir 'SamsungTabSwitch.exe'
$appIcon = Join-Path $PSScriptRoot 'assets\AppIcon.ico'
$trayIcon = Join-Path $PSScriptRoot 'assets\TrayIcon.ico'
& $compiler /nologo /target:winexe /platform:anycpu /codepage:65001 /optimize+ /warn:4 "/out:$executable" "/win32icon:$appIcon" "/resource:$trayIcon,SamsungTabSwitch.TrayIcon.ico" @references @sources
if ($LASTEXITCODE -ne 0) { throw "Compilation failed with exit code $LASTEXITCODE." }
Write-Output $executable
