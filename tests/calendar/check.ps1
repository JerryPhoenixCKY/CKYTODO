$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$compiler = Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $env:TEMP ('CKY-calendar-' + [Guid]::NewGuid().ToString('N') + '.exe')
try {
    & $compiler /nologo /langversion:5 /codepage:65001 "/r:System.Web.Extensions.dll" "/resource:$root\mac\web\zh-hant.js,zh-hant.js" "/out:$exe" "$root\UiLang.cs" "$root\CalendarZones.cs" "$root\CalendarEngine.cs" "$PSScriptRoot\CalendarChecks.cs"
    if ($LASTEXITCODE) { throw 'Calendar checks could not compile.' }
    & $exe $PSScriptRoot "$root\docs\examples\spring-timetable.ics"
    if ($LASTEXITCODE) { throw 'Calendar checks failed.' }
    $compression = Join-Path (Split-Path $compiler) 'System.IO.Compression.dll'
    & $compiler /nologo /langversion:5 /codepage:65001 "/r:System.Web.Extensions.dll" "/resource:$root\mac\web\zh-hant.js,zh-hant.js" "/out:$exe" "/r:$compression" "$root\UiLang.cs" "$root\CalendarZones.cs" "$root\CalendarEngine.cs" "$root\ScheduleTransfer.cs" "$root\CalendarZip.cs" "$PSScriptRoot\ZipChecks.cs"
    if ($LASTEXITCODE) { throw 'Calendar ZIP checks could not compile.' }
    & $exe
    if ($LASTEXITCODE) { throw 'Calendar ZIP checks failed.' }
} finally {
    if ([IO.File]::Exists($exe)) { [IO.File]::Delete($exe) }
}
