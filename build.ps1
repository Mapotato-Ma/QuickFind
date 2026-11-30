# QuickFind build script
# Compiles the WPF launcher with the in-box .NET Framework 4.8 C# compiler.
# No .NET SDK / Visual Studio required.

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$src = Join-Path $root 'src'
$assets = Join-Path $root 'assets'
$outDir = Join-Path $root 'bin'
$exe = Join-Path $outDir 'QuickFind.exe'

$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$wpf = Join-Path $fw 'WPF'
$csc = Join-Path $fw 'csc.exe'

if (-not (Test-Path $csc)) {
    throw "找不到 .NET Framework 4.8 编译器: $csc"
}

New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$refs = @(
    (Join-Path $fw 'System.dll'),
    (Join-Path $fw 'System.Core.dll'),
    (Join-Path $fw 'System.Xml.dll'),
    (Join-Path $fw 'System.Drawing.dll'),
    (Join-Path $fw 'System.Windows.Forms.dll'),
    (Join-Path $fw 'Microsoft.CSharp.dll'),
    (Join-Path $fw 'System.Xaml.dll'),
    (Join-Path $wpf 'WindowsBase.dll'),
    (Join-Path $wpf 'PresentationCore.dll'),
    (Join-Path $wpf 'PresentationFramework.dll'),
    (Join-Path $wpf 'UIAutomationTypes.dll')
)

$compilerArgs = @(
    '/nologo',
    '/utf8output',
    '/target:winexe',
    '/platform:anycpu',
    '/optimize+',
    '/debug-',
    ('/out:' + $exe),
    ('/win32icon:' + (Join-Path $assets 'quickfind.ico')),
    ('/win32manifest:' + (Join-Path $src 'app.manifest')),
    ('/resource:' + (Join-Path $assets 'logo.png') + ',logo.png')
)

foreach ($ref in $refs) {
    $compilerArgs += ('/reference:' + $ref)
}

Get-ChildItem -Path $src -Filter '*.cs' | Sort-Object Name | ForEach-Object {
    $compilerArgs += $_.FullName
}

Write-Host 'Compiling QuickFind...'
& $csc $compilerArgs
if ($LASTEXITCODE -ne 0) {
    throw "编译失败 (exit $LASTEXITCODE)"
}

$item = Get-Item $exe
Write-Host ("Build OK: {0}  ({1:N0} bytes)" -f $item.FullName, $item.Length)
