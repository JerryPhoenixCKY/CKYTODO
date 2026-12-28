param([switch]$Package)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$output = Join-Path $project 'release'
[void](New-Item -ItemType Directory -Force $output)
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (!(Test-Path $framework)) { $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319' }
$refs = @('System','System.Core','System.Xml','System.Xaml','System.Drawing','System.Windows.Forms','System.IO.Compression','System.Security','System.Web.Extensions','System.Net.Http') | ForEach-Object { '/r:' + (Join-Path $framework ($_ + '.dll')) }
$refs += @('PresentationFramework','PresentationCore','WindowsBase','UIAutomationTypes','UIAutomationProvider') | ForEach-Object { '/r:' + (Join-Path $framework ('WPF\' + $_ + '.dll')) }
$files = @(Get-ChildItem -LiteralPath $project -Filter '*.cs' -File | ForEach-Object FullName)
$files += Join-Path $PSScriptRoot 'FrameworkTarget.cs'
$resource = Join-Path $env:TEMP ('CKYTODO-' + [guid]::NewGuid().ToString('N') + '.resources')
try {
    $writer = [Resources.ResourceWriter]::new($resource)
    try {
        $writer.AddResource('brand/account-sky.png', [IO.File]::OpenRead("$project\mac\web\account-sky.png"), $true)
        $writer.AddResource('brand/icon.png', [IO.File]::OpenRead("$project\assets\CKYTODO.png"), $true)
        # WPF resolves font families from lowercase resource paths. Include
        # only the redistributable Latin faces, never the local CJK font.
        foreach ($family in 'SpaceGrotesk','SpaceMono') {
            $styles = if ($family -eq 'SpaceGrotesk') { 'Regular','Medium','SemiBold','Bold' } else { 'Regular','Bold' }
            foreach ($style in $styles) {
                $file = "$family-$style.ttf"
                $writer.AddResource('fonts/' + $file.ToLowerInvariant(), [IO.File]::OpenRead("$project\third_party\fonts\$file"), $true)
            }
            $writer.AddResource('licenses/' + $family.ToLowerInvariant() + '-ofl.txt', [IO.File]::ReadAllText("$project\third_party\fonts\$family-OFL.txt"))
        }
        $writer.AddResource('licenses/unicode.txt', [IO.File]::ReadAllText("$project\third_party\Unicode-LICENSE.txt"))
        $writer.Generate()
    } finally { $writer.Dispose() }
    & (Join-Path $framework 'csc.exe') /nologo /target:winexe /platform:anycpu /optimize+ /langversion:5 /codepage:65001 "/out:$output\CKYTODO.exe" "/resource:$resource,CKYTODO.g.resources" "/resource:$project\assets\accounts.json,accounts.json" "/resource:$project\assets\voice-prompt.txt,voice-prompt.txt" "/resource:$project\mac\web\avatar-art.js,avatar-art.js" "/resource:$project\mac\web\voice-models.js,voice-models.js" "/resource:$project\mac\web\zh-hant.js,zh-hant.js" "/win32icon:$project\assets\CKYTODO.ico" "/win32manifest:$PSScriptRoot\app.manifest" @refs @files
    if ($LASTEXITCODE) { throw "Application build exited with $LASTEXITCODE" }
} finally { if ([IO.File]::Exists($resource)) { [IO.File]::Delete($resource) } }
Write-Output (Join-Path $output 'CKYTODO.exe')
if ($Package) { & (Join-Path $PSScriptRoot 'package.ps1') }
