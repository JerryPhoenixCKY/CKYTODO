$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $env:TEMP ('CKY-calendar-' + [Guid]::NewGuid().ToString('N') + '.exe')
try {
    & $compiler /nologo /langversion:5 /codepage:65001 "/out:$exe" "$root\CalendarZones.cs" "$root\CalendarEngine.cs" "$PSScriptRoot\CalendarChecks.cs"
    if ($LASTEXITCODE) { throw 'Calendar checks could not compile.' }
    & $exe $PSScriptRoot
    if ($LASTEXITCODE) { throw 'Calendar checks failed.' }
} finally {
    if ([IO.File]::Exists($exe)) { [IO.File]::Delete($exe) }
}
