param([switch]$Headless)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$cases = @('ModelChecks','VoiceServiceChecks','VoiceDraftChecks','LocalFontChecks','AccountChecks','AccountApiChecks')
if (-not $Headless) {
    $session = [Diagnostics.Process]::GetCurrentProcess().SessionId
    $shell = Get-Process -Name explorer -ErrorAction SilentlyContinue | Where-Object SessionId -eq $session
    if (-not [Environment]::UserInteractive -or -not $shell) {
        throw 'Desktop tests require an interactive Explorer session. Use -Headless for model, calendar and package checks.'
    }
    Write-Warning 'The desktop suite briefly sends keyboard input to its own task editor.'
    $cases += 'DisplayChecks','ButtonMotion','MainWindowFlow','DesktopFlow','WidgetChecks','PreferencesFlow','TrashFlow','SidebarFlow','AccountWindowFlow','TypingFlow'
}
& (Join-Path $project 'build\build.ps1')
& (Join-Path $PSScriptRoot 'fonts\check.ps1')
& (Join-Path $PSScriptRoot 'calendar\check.ps1')
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$refs = @('PresentationFramework','PresentationCore','WindowsBase','UIAutomationTypes') | ForEach-Object { '/r:' + (Join-Path $framework ('WPF\' + $_ + '.dll')) }
$refs += '/r:' + (Join-Path $framework 'System.IO.Compression.dll')
$refs += '/r:' + (Join-Path $framework 'System.Net.Http.dll')
$refs += '/r:' + (Join-Path $framework 'System.Web.Extensions.dll')
$scratch = Join-Path $env:TEMP ('DayfoldCheck-' + [guid]::NewGuid().ToString('N'))
[void](New-Item -ItemType Directory -Path $scratch)
try {
    Copy-Item -LiteralPath (Join-Path $project 'release\CKYTODO.exe') -Destination $scratch
    foreach($name in $cases) {
        $out = Join-Path $scratch ($name + '.exe')
        & $compiler /nologo /codepage:65001 /langversion:5 "/out:$out" "/win32manifest:$project\build\app.manifest" "/r:$scratch\CKYTODO.exe" "/r:$framework\System.Xaml.dll" @refs (Join-Path $project 'build\FrameworkTarget.cs') (Join-Path $PSScriptRoot ($name + '.cs'))
        if ($LASTEXITCODE) { throw "$name did not compile" }
        & $out
        if ($LASTEXITCODE) { throw "$name failed" }
    }
} finally {
    foreach($file in [IO.Directory]::GetFiles($scratch)) { [IO.File]::Delete($file) }
    [IO.Directory]::Delete($scratch)
}
