[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PublishedDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+$')][string]$Version,
    [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{40}$')][string]$Commit,
    [long]$MaxArchiveBytes = 64MB,
    [long]$MaxExpandedBytes = 128MB
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$source = [IO.Path]::GetFullPath($PublishedDirectory)
$destination = [IO.Path]::GetFullPath($OutputDirectory)
if ($destination.StartsWith($source.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase) -or $destination -eq $source) { throw 'Package output must be outside the published application directory.' }
# Build must satisfy the same required-file contract the installer enforces.
foreach ($required in @('Vanta.App.exe','Vanta.App.dll','Vanta.App.runtimeconfig.json','Vanta.App.deps.json','Vanta.Core.dll','Start-VANTA.ps1')) {
    if (-not (Test-Path -LiteralPath (Join-Path $source $required) -PathType Leaf)) { throw "Published app is missing required file: $required" }
}
if ([Reflection.AssemblyName]::GetAssemblyName((Join-Path $source 'Vanta.App.dll')).Version.ToString(3) -ne $Version) { throw 'Package version differs from application assembly.' }
if (Test-Path -LiteralPath $destination) { throw 'Package output directory already exists.' }
$manifest = [ordered]@{ version=$Version; rid='win-x64'; commit=$Commit; deployment='framework-dependent'; externalDependencies=@('.NET 10 Desktop Runtime','FFmpeg and FFprobe') }
$staging = $null
$created = $false
try {
    # Package a GUID staging copy: the published directory and any package.json
    # it already holds are never modified by a build, successful or failed.
    $staging = Join-Path ([IO.Path]::GetTempPath()) ('vanta-package-' + [Guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($staging) | Out-Null
    foreach ($item in (Get-ChildItem -LiteralPath $source -Force)) {
        Copy-Item -LiteralPath $item.FullName -Destination $staging -Recurse -Force
    }
    $expanded = (Get-ChildItem -LiteralPath $staging -Recurse -File -Force | Measure-Object Length -Sum).Sum
    if ($expanded -gt $MaxExpandedBytes) { throw "Expanded package exceeds the application-only limit of $MaxExpandedBytes bytes." }
    $manifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $staging 'package.json') -Encoding UTF8
    # Claim the output directory atomically; only a directory this run created is ever removed.
    New-Item -ItemType Directory -Path $destination -ErrorAction Stop | Out-Null
    $created = $true
    $name = "VANTA-$Version-win-x64.zip"
    $zip = Join-Path $destination $name
    [IO.Compression.ZipFile]::CreateFromDirectory($staging,$zip,[IO.Compression.CompressionLevel]::Optimal,$false)
    $zipBytes = (Get-Item -LiteralPath $zip).Length
    if ($zipBytes -gt $MaxArchiveBytes) { throw "Archive exceeds the application-only package limit of $MaxArchiveBytes bytes." }
    $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $name" | Set-Content -LiteralPath (Join-Path $destination 'SHA256SUMS.txt') -Encoding ASCII
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Install-VANTA.ps1') -Destination $destination
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'START-HERE.txt') -Destination $destination
    Write-Host "PACKAGE $name $zipBytes bytes SHA256=$hash"
} catch {
    if ($created -and (Test-Path -LiteralPath $destination)) { Remove-Item -LiteralPath $destination -Recurse -Force }
    throw
} finally {
    if ($staging -and (Test-Path -LiteralPath $staging)) { Remove-Item -LiteralPath $staging -Recurse -Force }
}
