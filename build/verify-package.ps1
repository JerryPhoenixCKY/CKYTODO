param(
    [string]$Version,
    [string]$Executable = (Join-Path $PSScriptRoot '..\release\CKYTODO.exe'),
    [string]$Package = (Join-Path $PSScriptRoot '..\release\CKYTODO-Setup.msi')
)

$ErrorActionPreference = 'Stop'
if (!$Version) {
    $source = Get-Content -LiteralPath (Join-Path $PSScriptRoot '..\Planner.cs') -Raw
    if ($source -notmatch 'AssemblyFileVersion\("(\d+\.\d+\.\d+)\.0"\)') { throw 'Cannot read the CKYTODO version from Planner.cs' }
    $Version = $Matches[1]
}
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Expected a three-part product version' }
$app = Get-Item -LiteralPath $Executable
$msi = Get-Item -LiteralPath $Package
if ($app.VersionInfo.FileVersion -ne "$Version.0") { throw "Expected CKYTODO.exe $Version.0, found $($app.VersionInfo.FileVersion)" }

function Get-MsiRows([string]$query, [int]$columns = 1) {
    $view = $db.OpenView($query)
    try {
        [void]$view.Execute()
        while ($record = $view.Fetch()) {
            ,@(for ($i = 1; $i -le $columns; $i++) { $record.StringData($i) })
        }
    } finally { [void]$view.Close() }
}

$installer = New-Object -ComObject WindowsInstaller.Installer
$db = $installer.OpenDatabase($msi.FullName, 0)
try {
    $product = @{}
    foreach ($row in (Get-MsiRows 'SELECT Property, Value FROM Property' 2)) { $product[$row[0]] = $row[1] }
    if ($product.ProductName -ne 'CKYTODO' -or $product.ProductVersion -ne $Version) { throw "Expected CKYTODO $Version in MSI properties" }
    $files = @(Get-MsiRows 'SELECT FileName, Version, FileSize FROM File' 3)
    if ($files.Count -ne 1 -or $files[0][0] -notmatch '(^|\|)CKYTODO\.exe$' -or
        $files[0][1] -ne "$Version.0" -or $files[0][2] -ne [string]$app.Length) { throw 'Unexpected MSI file table' }
    $media = @(Get-MsiRows 'SELECT Cabinet FROM Media')
    if ($media.Count -ne 1 -or !$media[0][0].StartsWith('#')) { throw 'Expected a self-contained MSI' }
    $conditions = @(Get-MsiRows 'SELECT Condition FROM LaunchCondition')
    if (!(($conditions | ForEach-Object { $_[0] }) -match 'WIX_IS_NETFRAMEWORK_48_OR_LATER_INSTALLED')) { throw 'Missing .NET Framework 4.8 prerequisite' }

    $expected = @{
        DesktopShortcut       = @('DesktopFolder', '')
        DesktopWidgetShortcut = @('DesktopFolder', '--widget')
        StartMenuShortcut     = @('ProgramMenuFolder', '')
    }
    foreach ($row in (Get-MsiRows 'SELECT Shortcut, Directory_, Target, Arguments, WkDir FROM Shortcut' 5)) {
        $id = $row[0]
        if (!$expected.ContainsKey($id) -or $row[1] -ne $expected[$id][0] -or $row[2] -ne '[APPDIR]CKYTODO.exe' -or
            $row[3] -cne $expected[$id][1] -or $row[4] -ne 'APPDIR') { throw "Unexpected shortcut $id" }
        $expected.Remove($id)
    }
    if ($expected.Count) { throw "Missing shortcuts $($expected.Keys -join ', ')" }
} finally {
    [void][Runtime.InteropServices.Marshal]::ReleaseComObject($db)
    [void][Runtime.InteropServices.Marshal]::ReleaseComObject($installer)
}

# An administrative image extracts the embedded program without installing it.
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$dir = Join-Path $tempRoot ('CKYTODO-Verify-' + [guid]::NewGuid().ToString('N'))
[void](New-Item -ItemType Directory -Path $dir)
try {
    $argsList = @('/a', ('"' + $msi.FullName + '"'), '/qn', '/norestart', ('TARGETDIR="' + $dir + '"'))
    $extract = Start-Process -FilePath "$env:WINDIR\System32\msiexec.exe" -ArgumentList $argsList -Wait -PassThru -WindowStyle Hidden
    if ($extract.ExitCode) { throw "MSI administrative extraction failed with exit code $($extract.ExitCode)" }
    $payload = Get-Item -LiteralPath (Join-Path $dir 'Programs\CKYTODO\CKYTODO.exe')
    $digest = (Get-FileHash -LiteralPath $app.FullName -Algorithm SHA256).Hash
    if ($payload.VersionInfo.FileVersion -ne "$Version.0" -or
        (Get-FileHash -LiteralPath $payload.FullName -Algorithm SHA256).Hash -ne $digest) { throw 'MSI payload differs from the tested application' }
    Write-Output "PASS  CKYTODO $Version MSI, three shortcuts and extracted CKYTODO.exe SHA-256 $digest"
} finally {
    if ((Resolve-Path -LiteralPath $dir).ProviderPath -eq $dir -and (Split-Path -Leaf $dir) -match '^CKYTODO-Verify-[0-9a-f]{32}$') {
        Remove-Item -LiteralPath $dir -Recurse -Force
    }
}
