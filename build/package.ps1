param(
    [string]$WixBin = (Join-Path $env:LOCALAPPDATA 'DayfoldBuildTools\wix3141'),
    [string]$Executable,
    [string]$Icon,
    [string]$Output,
    [string]$Version
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $Executable) { $Executable = Join-Path $root 'release\CKYTODO.exe' }
if (-not $Icon) { $Icon = Join-Path $root 'assets\CKYTODO.ico' }
if (-not $Output) { $Output = Join-Path $root 'release\CKYTODO-Setup.msi' }
$Executable = (Get-Item -LiteralPath $Executable).FullName
$Icon = (Get-Item -LiteralPath $Icon).FullName
$Output = [IO.Path]::GetFullPath($Output)

if (-not $Version) {
    $v = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($Executable)
    $Version = '{0}.{1}.{2}' -f $v.FileMajorPart, $v.FileMinorPart, $v.FileBuildPart
}
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw "Expected a three-part MSI product version, got $Version." }
if (-not (Test-Path -LiteralPath (Join-Path $WixBin 'candle.exe'))) {
    if ($env:WIX -and (Test-Path -LiteralPath (Join-Path $env:WIX 'bin\candle.exe'))) {
        $WixBin = Join-Path $env:WIX 'bin'
    } else {
        $available = Get-Command 'candle.exe' -ErrorAction SilentlyContinue
        if (-not $available) { throw 'WiX Toolset 3.14 is required. Pass its directory using -WixBin.' }
        $WixBin = Split-Path -Parent $available.Source
    }
}

$scratch = Join-Path ([IO.Path]::GetTempPath()) ('DayfoldPackage-' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($scratch) | Out-Null
try {
    $obj = Join-Path $scratch 'installer.wixobj'
    & (Join-Path $WixBin 'candle.exe') -nologo "-dProductVersion=$Version" "-dExecutable=$Executable" "-dAppIcon=$Icon" -out $obj (Join-Path $PSScriptRoot 'installer.wxs')
    if ($LASTEXITCODE) { throw "WiX compiler exited with code $LASTEXITCODE." }
    $msi = Join-Path $scratch 'CKYTODO-Setup.msi'
    & (Join-Path $WixBin 'light.exe') -nologo -spdb -cultures:zh-cn -ext WixUIExtension -ext WixUtilExtension -ext WixNetFxExtension -out $msi $obj
    if ($LASTEXITCODE) { throw "WiX linker exited with code $LASTEXITCODE." }
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Output)) | Out-Null
    [IO.File]::Copy($msi, $Output, $true)
    Write-Output $Output
} finally {
    # Only remove files produced by this invocation.
    foreach ($name in @('installer.wixobj', 'CKYTODO-Setup.msi')) {
        $generated = Join-Path $scratch $name
        if (Test-Path -LiteralPath $generated) { Remove-Item -LiteralPath $generated -Force }
    }
    [IO.Directory]::Delete($scratch, $false)
}
