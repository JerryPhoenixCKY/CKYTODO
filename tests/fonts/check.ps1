param([string]$Executable = "$PSScriptRoot\..\..\release\CKYTODO.exe")
$ErrorActionPreference = 'Stop'
$folder = Join-Path $PSScriptRoot '..\..\third_party\fonts'
$manifest = Get-Content -Raw -LiteralPath "$folder\manifest.json" | ConvertFrom-Json
$expected = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
foreach ($file in $manifest.faces.PSObject.Properties.Name) {
    $expected.Add("fonts/" + $file.ToLowerInvariant(), (Join-Path $folder $file))
}
foreach ($file in $manifest.noticeSha256.PSObject.Properties.Name) {
    $key = [IO.Path]::GetFileName($file).ToLowerInvariant().Replace('unicode-license.txt','unicode.txt')
    $expected.Add("licenses/$key", (Join-Path $folder $file))
}

$assembly = [Reflection.Assembly]::Load([IO.File]::ReadAllBytes((Get-Item -LiteralPath $Executable).FullName))
$reader = [Resources.ResourceReader]::new($assembly.GetManifestResourceStream('CKYTODO.g.resources'))
try {
    foreach ($entry in $reader) {
        if ($entry.Key -ceq 'brand/icon.png') { continue }
        if (!$expected.ContainsKey($entry.Key)) { throw "Unexpected packaged resource $($entry.Key)" }
        $path = $expected[$entry.Key]
        if ($entry.Key.StartsWith('fonts/')) {
            if ((Get-FileHash -InputStream $entry.Value).Hash -ne (Get-FileHash -LiteralPath $path).Hash) {
                throw "Packaged face differs from $path"
            }
        } elseif (![string]::Equals($entry.Value, [IO.File]::ReadAllText($path), [StringComparison]::Ordinal)) {
            throw "Packaged notice differs from $path"
        }
        [void]$expected.Remove($entry.Key)
    }
    if ($expected.Count) { throw "Missing packaged resources $($expected.Keys -join ', ')" }
} finally { $reader.Dispose() }
Write-Output 'PASS  Windows embedded font payloads and notices'
