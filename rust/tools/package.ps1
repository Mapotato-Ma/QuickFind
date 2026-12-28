# Run tests, build release, and copy a standalone preview binary to dist\.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    & cargo test --workspace --offline
    if ($LASTEXITCODE -ne 0) { throw 'cargo test failed' }
    & cargo build --release -p qf-app --offline
    if ($LASTEXITCODE -ne 0) { throw 'cargo build --release failed' }
    $dist = Join-Path $root 'dist'
    [void](New-Item -ItemType Directory -Path $dist -Force)
    $source = Join-Path $root 'target\release\QuickFind.exe'
    $target = Join-Path $dist 'QuickFind-Rust.exe'
    Copy-Item -LiteralPath $source -Destination $target -Force
    & $target --selftest (Join-Path $dist 'selftest.log')
    if ($LASTEXITCODE -ne 0) { throw 'release selftest failed' }
    $item = Get-Item -LiteralPath $target
    $hash = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash
    Write-Host ("Release: {0}  ({1:N0} bytes)  SHA256={2}" -f $item.FullName, $item.Length, $hash)
}
finally {
    Pop-Location
}
