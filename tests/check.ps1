$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
& (Join-Path $project 'build\build.ps1')
& (Join-Path $PSScriptRoot 'calendar\check.ps1')
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$refs = @('PresentationFramework','PresentationCore','WindowsBase','UIAutomationTypes') | ForEach-Object { '/r:' + (Join-Path $framework ('WPF\' + $_ + '.dll')) }
$refs += '/r:' + (Join-Path $framework 'System.IO.Compression.dll')
$scratch = Join-Path $env:TEMP ('DayfoldCheck-' + [guid]::NewGuid().ToString('N'))
[void](New-Item -ItemType Directory -Path $scratch)
try {
    Copy-Item -LiteralPath (Join-Path $project 'release\CKYTODO.exe') -Destination $scratch
    foreach($name in @('ModelChecks','DisplayChecks','ButtonMotion','MainWindowFlow','DesktopFlow','WidgetChecks','PreferencesFlow','SidebarFlow','TypingFlow')) {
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
