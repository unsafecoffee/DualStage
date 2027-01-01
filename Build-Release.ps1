#requires -Version 7.0
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$')]
    [string] $Version
)
$ErrorActionPreference = 'Stop'
$dist = Join-Path $PSScriptRoot 'dist'
$stage = Join-Path $dist ('build-' + [guid]::NewGuid().ToString('N'))
$publish = Join-Path $stage 'Windows'
$asset = 'DualStage-win-x64.zip'
$zip = Join-Path $stage $asset
New-Item -ItemType Directory -Path $publish -Force | Out-Null

$dotnet = (Get-Command dotnet.exe -CommandType Application | Select-Object -First 1).Source
$sdk = & $dotnet --version
$line = & $dotnet --list-sdks | Where-Object { $_.StartsWith("$sdk [") }
if (!$line) { throw 'Cannot locate the selected .NET SDK' }
$root = Split-Path ($line.Split('[')[1].TrimEnd(']')) -Parent
& $dotnet publish "$PSScriptRoot/TouPing.csproj" -c Release -r win-x64 --self-contained true -o $publish "-p:Version=$Version" -p:DebugType=None -p:DebugSymbols=false
if ($LASTEXITCODE) { throw 'dotnet publish failed' }

foreach ($file in 'README.md','LICENSE','LGPL-2.1.txt','NAudio-LICENSE.txt','docs') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $publish -Recurse
}
Copy-Item "$PSScriptRoot/README.md" "$publish/使用说明.txt"
Copy-Item "$root/LICENSE.txt" "$publish/DotNet-LICENSE.txt"
Copy-Item "$root/ThirdPartyNotices.txt" "$publish/DotNet-Notices.txt"

[IO.Compression.ZipFile]::CreateFromDirectory($publish, $zip, [IO.Compression.CompressionLevel]::Fastest, $false)
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    foreach ($file in '双屏演示助手.exe','双屏演示助手.dll','coreclr.dll','PresentationFramework.dll','libvlc/win-x64/libvlc.dll','LICENSE','LGPL-2.1.txt','NAudio.Core.dll','NAudio.Wasapi.dll','NAudio-LICENSE.txt','DotNet-LICENSE.txt','DotNet-Notices.txt','使用说明.txt','docs/main.png') {
        if (!$archive.GetEntry($file).Length) { throw "Missing package file: $file" }
    }
    if ($archive.Entries.FullName -match '\.(pdb|log|pptx?|touping)$') { throw 'Unexpected files in package' }
} finally { $archive.Dispose() }
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content "$zip.sha256" "$hash  $asset" -Encoding ascii
Copy-Item -LiteralPath $zip,"$zip.sha256" -Destination $dist -Force
Write-Host "v$Version $asset SHA256 $hash"
