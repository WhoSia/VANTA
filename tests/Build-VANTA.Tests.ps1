param(
    [Parameter(Mandatory)][string]$PublishedDirectory,
    [Parameter(Mandatory)][string]$Version
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$build = Join-Path (Split-Path -Parent $PSScriptRoot) 'scripts/Build-VANTA-Package.ps1'
$published = [IO.Path]::GetFullPath($PublishedDirectory)
$root = Join-Path ([IO.Path]::GetTempPath()) ('VANTA-build-test-' + [Guid]::NewGuid().ToString('N'))
$required = @('Vanta.App.exe','Vanta.App.dll','Vanta.App.runtimeconfig.json','Vanta.App.deps.json','Vanta.Core.dll','Start-VANTA.ps1')
function New-Published([string]$Name,[switch]$Empty) {
    $dir = Join-Path $root $Name
    [IO.Directory]::CreateDirectory($dir) | Out-Null
    if (-not $Empty) { foreach ($file in $required) { Copy-Item -LiteralPath (Join-Path $published $file) -Destination $dir } }
    return $dir
}
function Expect-Failure([scriptblock]$Action,[string]$Label) {
    $failed = $false
    try { & $Action } catch { $failed = $true; Write-Host "$Label rejected: $($_.Exception.Message)" }
    if (-not $failed) { throw "$Label unexpectedly succeeded" }
}
$commit = 'a' * 40
try {
    [IO.Directory]::CreateDirectory($root) | Out-Null
    # Build enforces the installer's required-file contract before any output exists.
    # The contract is checked before any copy, so an empty folder is enough.
    $missing = New-Published 'missing' -Empty
    $outMissing = Join-Path $root 'out-missing'
    Expect-Failure { & $build -PublishedDirectory $missing -OutputDirectory $outMissing -Version $Version -Commit $commit } 'Missing launcher'
    if (Test-Path -LiteralPath $outMissing) { throw 'Missing-contract failure created output.' }

    $source = New-Published 'source'
    Set-Content -LiteralPath (Join-Path $source 'package.json') -Value '{"sentinel":true}' -Encoding UTF8

    # An existing destination is refused and never deleted.
    $existing = Join-Path $root 'existing'
    [IO.Directory]::CreateDirectory($existing) | Out-Null
    Set-Content -LiteralPath (Join-Path $existing 'keep.txt') -Value 'keep' -Encoding UTF8
    Expect-Failure { & $build -PublishedDirectory $source -OutputDirectory $existing -Version $Version -Commit $commit } 'Existing destination'
    if ((Get-Content -LiteralPath (Join-Path $existing 'keep.txt') -Raw).Trim() -ne 'keep') { throw 'Existing destination was modified.' }

    # The manifest is written to staging only: a mid-build failure leaves the original untouched.
    $small = Join-Path $root 'out-small'
    Expect-Failure { & $build -PublishedDirectory $source -OutputDirectory $small -Version $Version -Commit $commit -MaxArchiveBytes 1 } 'Archive size limit'
    if ((Get-Content -LiteralPath (Join-Path $source 'package.json') -Raw) -notmatch 'sentinel') { throw 'Archive limit failure overwrote original package.json.' }
    if (Test-Path -LiteralPath $small) { throw 'Archive limit failure left its claimed output directory.' }
    $expanded = Join-Path $root 'out-expanded'
    Expect-Failure { & $build -PublishedDirectory $source -OutputDirectory $expanded -Version $Version -Commit $commit -MaxExpandedBytes 1 } 'Expanded size limit'
    if ((Get-Content -LiteralPath (Join-Path $source 'package.json') -Raw) -notmatch 'sentinel') { throw 'Expanded limit failure overwrote original package.json.' }
    if (Test-Path -LiteralPath $expanded) { throw 'Expanded limit failure created output.' }

    # A successful build packages the generated manifest and leaves the published directory intact.
    $out = Join-Path $root 'out-ok'
    & $build -PublishedDirectory $source -OutputDirectory $out -Version $Version -Commit $commit
    if ((Get-Content -LiteralPath (Join-Path $source 'package.json') -Raw) -notmatch 'sentinel') { throw 'Successful build modified original package.json.' }
    $zipPath = Join-Path $out "VANTA-$Version-win-x64.zip"
    $zip = [IO.Compression.ZipFile]::OpenRead($zipPath)
    try {
        $entry = $zip.GetEntry('package.json')
        if (-not $entry) { throw 'Package lost its manifest.' }
        $reader = [IO.StreamReader]::new($entry.Open())
        try { $manifest = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
        if ($manifest.version -ne $Version -or $manifest.commit -ne $commit -or $manifest.rid -ne 'win-x64') { throw 'Staged manifest does not match requested build.' }
    } finally { $zip.Dispose() }
    foreach ($file in @('SHA256SUMS.txt','Install-VANTA.ps1','START-HERE.txt')) {
        if (-not (Test-Path -LiteralPath (Join-Path $out $file) -PathType Leaf)) { throw "Package output missing: $file" }
    }
    Write-Host 'Atomic package output, staged manifest, size limits and required-file contract passed.'
} finally {
    if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
}
