$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$framework = [Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()
if (!(Test-Path -LiteralPath (Join-Path $framework 'csc.exe'))) {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    if (!(Test-Path -LiteralPath (Join-Path $framework 'csc.exe'))) {
        $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
    }
}
$references = @('UIAutomationClient','UIAutomationTypes','WindowsBase') | ForEach-Object {
    '/reference:' + (Join-Path $framework ('WPF\' + $_ + '.dll'))
}
$output = Join-Path $repo 'bin'
$null = New-Item -ItemType Directory -Path $output -Force
$exe = Join-Path $output 'ReleaseRegression.exe'
$sources = (Get-ChildItem -File -Filter '*.cs' -LiteralPath (Join-Path $repo 'src')).FullName
$tests = (Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File).FullName
$trayIcon = Join-Path $repo 'assets\TrayIcon.ico'
& (Join-Path $framework 'csc.exe') /nologo /codepage:65001 /target:exe /main:ReleaseRegression "/out:$exe" "/resource:$trayIcon,SamsungTabSwitch.TrayIcon.ico" @references @sources @tests
if ($LASTEXITCODE -ne 0) { throw 'Could not compile the test.' }
& $exe
if ($LASTEXITCODE -ne 0) { throw 'Regression test failed.' }
