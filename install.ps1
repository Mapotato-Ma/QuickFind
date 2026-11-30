# QuickFind 安装脚本
# 将程序安装到当前用户目录，创建开始菜单快捷方式并设置开机自启动。
# 无需管理员权限。

$ErrorActionPreference = 'Stop'

$source = Join-Path $PSScriptRoot 'bin\QuickFind.exe'
if (-not (Test-Path $source)) {
    Write-Host '未找到编译产物，正在构建...'
    & (Join-Path $PSScriptRoot 'build.ps1')
    if (-not (Test-Path $source)) {
        throw '构建失败，找不到 bin\QuickFind.exe'
    }
}

$installDir = Join-Path $env:LOCALAPPDATA 'Programs\QuickFind'
$target = Join-Path $installDir 'QuickFind.exe'
$startMenuDir = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
$shortcutPath = Join-Path $startMenuDir 'QuickFind.lnk'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$runValue = '"' + $target + '" --startup'

Write-Host '正在关闭已运行的 QuickFind...'
Get-Process QuickFind -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400

Write-Host "正在安装到 $installDir ..."
New-Item -ItemType Directory -Force -Path $installDir | Out-Null
Copy-Item -Path $source -Destination $target -Force

Write-Host '正在设置开机自启动...'
New-Item -Path $runKey -Force | Out-Null
Set-ItemProperty -Path $runKey -Name 'QuickFind' -Value $runValue -Type String

Write-Host '正在创建开始菜单快捷方式...'
New-Item -ItemType Directory -Force -Path $startMenuDir | Out-Null
$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $target
$shortcut.WorkingDirectory = $installDir
$shortcut.IconLocation = $target + ',0'
$shortcut.Description = 'QuickFind - 按 Alt + Space 快速搜索应用和文件'
$shortcut.Save()

Write-Host ''
Write-Host '安装完成！' -ForegroundColor Green
Write-Host ('程序位置: ' + $target)
Write-Host ('开机启动: 已启用（当前用户，无需管理员权限）')
Write-Host ('呼出快捷键: Alt + Space')
Write-Host ''

Start-Process -FilePath $target
Start-Sleep -Milliseconds 600
Write-Host 'QuickFind 已启动，按 Alt + Space 试试看。'
