# QuickFind 卸载脚本
# 删除程序、开始菜单快捷方式和开机自启动项。
# 默认保留配置文件与索引缓存，方便以后重新安装。

$ErrorActionPreference = 'Continue'

$installDir = Join-Path $env:LOCALAPPDATA 'Programs\QuickFind'
$target = Join-Path $installDir 'QuickFind.exe'
$startMenuDir = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
$shortcutPath = Join-Path $startMenuDir 'QuickFind.lnk'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$dataDir = Join-Path $env:LOCALAPPDATA 'QuickFind'

Write-Host '正在关闭 QuickFind...'
Get-Process QuickFind -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400

Write-Host '正在删除开机自启动项...'
if (Get-ItemProperty -Path $runKey -Name 'QuickFind' -ErrorAction SilentlyContinue) {
    Remove-ItemProperty -Path $runKey -Name 'QuickFind' -Force
}

Write-Host '正在删除快捷方式...'
if (Test-Path $shortcutPath) {
    Remove-Item -Path $shortcutPath -Force
}
$desktopShortcut = Join-Path ([Environment]::GetFolderPath('Desktop')) 'QuickFind.lnk'
if (Test-Path $desktopShortcut) {
    Remove-Item -Path $desktopShortcut -Force
}

Write-Host '正在删除程序文件...'
if (Test-Path $installDir) {
    Remove-Item -Path $installDir -Recurse -Force
}

Write-Host ''
Write-Host 'QuickFind 已卸载。' -ForegroundColor Green
if (Test-Path $dataDir) {
    Write-Host ('配置与索引缓存仍保留在: ' + $dataDir)
    Write-Host '如需彻底删除，请手动删除该文件夹。'
}
