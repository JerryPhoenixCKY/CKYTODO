param([string]$Executable = "$PSScriptRoot\..\..\release\CKYTODO.exe")
$ErrorActionPreference = 'Stop'
$folder = Join-Path $PSScriptRoot '..\..\third_party\fonts'
$manifest = Get-Content -Raw -LiteralPath "$folder\manifest.json" | ConvertFrom-Json
$expected = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
$expected.Add('brand/icon.png', "$PSScriptRoot\..\..\assets\CKYTODO.png")
$expected.Add('brand/account-sky.png', "$PSScriptRoot\..\..\mac\web\account-sky.png")
foreach ($file in $manifest.faces.PSObject.Properties.Name) {
    $expected.Add("fonts/" + $file.ToLowerInvariant(), (Join-Path $folder $file))
}
foreach ($file in $manifest.noticeSha256.PSObject.Properties.Name) {
    $key = [IO.Path]::GetFileName($file).ToLowerInvariant().Replace('unicode-license.txt','unicode.txt')
    $expected.Add("licenses/$key", (Join-Path $folder $file))
}

$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Get-Item -LiteralPath $Executable).FullName))
$avatars = $assembly.GetManifestResourceStream('avatar-art.js')
try {
    if (!$avatars -or (Get-FileHash -InputStream $avatars).Hash -ne (Get-FileHash -LiteralPath "$PSScriptRoot\..\..\mac\web\avatar-art.js").Hash) {
        throw 'Missing or incorrect avatar catalog'
    }
} finally { if ($avatars) { $avatars.Dispose() } }
$reader = [Resources.ResourceReader]::new($assembly.GetManifestResourceStream('CKYTODO.g.resources'))
try {
    foreach ($entry in $reader) {
        if (!$expected.ContainsKey($entry.Key)) { throw "Unexpected packaged resource $($entry.Key)" }
        $path = $expected[$entry.Key]
        if (!$entry.Key.StartsWith('licenses/')) {
            if ((Get-FileHash -InputStream $entry.Value).Hash -ne (Get-FileHash -LiteralPath $path).Hash) {
                throw "Packaged resource differs from $path"
            }
        } elseif (![string]::Equals($entry.Value, [IO.File]::ReadAllText($path), [StringComparison]::Ordinal)) {
            throw "Packaged notice differs from $path"
        }
        [void]$expected.Remove($entry.Key)
    }
    if ($expected.Count) { throw "Missing packaged resources $($expected.Keys -join ', ')" }
} finally { $reader.Dispose() }
Write-Output 'PASS  Windows embedded font payloads, notices and account artwork'
