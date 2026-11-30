# Captures the QuickFind window to a PNG for the README.
# Usage: powershell -ExecutionPolicy Bypass -File tools\capture-window.ps1 -Query "2+2" -Out docs\preview.png
param(
    [Parameter(Mandatory = $true)][string]$Out,
    [string]$Query = "",
    [string]$DataDir = "",
    [int]$Inset = 42,
    [int]$WaitSeconds = 12
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

Add-Type @"
using System;
using System.Text;
using System.Runtime.InteropServices;
public class QfCapture
{
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

    public static IntPtr Find(uint target)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows(delegate(IntPtr h, IntPtr l)
        {
            uint pid;
            GetWindowThreadProcessId(h, out pid);
            if (pid == target && IsWindowVisible(h))
            {
                StringBuilder t = new StringBuilder(256);
                GetWindowText(h, t, 256);
                if (t.ToString() == "QuickFind")
                {
                    found = h;
                    return false;
                }
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static void Raise(IntPtr h)
    {
        SetWindowPos(h, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0040);
        SetForegroundWindow(h);
    }
}
"@

$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'bin\QuickFind.exe'
if (-not (Test-Path $exe)) { throw "找不到 $exe，请先运行 build.ps1" }
if ($DataDir) { $env:QUICKFIND_DATA_DIR = $DataDir }

Get-Process QuickFind -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 700

$launch = 'start "" "' + $exe + '"'
if ($Query) { $launch += ' --query "' + $Query + '"' }
cmd.exe /c $launch

$deadline = (Get-Date).AddSeconds($WaitSeconds)
$handle = [IntPtr]::Zero
$process = $null
while ((Get-Date) -lt $deadline) {
    $process = Get-Process QuickFind -ErrorAction SilentlyContinue | Sort-Object StartTime -Descending | Select-Object -First 1
    if ($process) {
        $handle = [QfCapture]::Find([uint32]$process.Id)
        if ($handle -ne [IntPtr]::Zero) { break }
    }
    Start-Sleep -Milliseconds 300
}
if ($handle -eq [IntPtr]::Zero) { throw "没有找到 QuickFind 窗口" }

$rect = New-Object QfCapture+RECT
[void][QfCapture]::GetWindowRect($handle, [ref]$rect)
$width = $rect.Right - $rect.Left
$height = $rect.Bottom - $rect.Top

# A small dark window sits just behind QuickFind so the transparent margin and
# rounded corners do not show whatever happens to be on the desktop.
Add-Type -AssemblyName System.Windows.Forms
$backdrop = New-Object System.Windows.Forms.Form
$backdrop.FormBorderStyle = [System.Windows.Forms.FormBorderStyle]::None
$backdrop.StartPosition = [System.Windows.Forms.FormStartPosition]::Manual
$backdrop.Bounds = New-Object System.Drawing.Rectangle(($rect.Left - 80), ($rect.Top - 80), ($width + 160), ($height + 160))
$backdrop.BackColor = [System.Drawing.Color]::FromArgb(10, 10, 13)
$backdrop.TopMost = $true
$backdrop.ShowInTaskbar = $false
$backdrop.Show()
[System.Windows.Forms.Application]::DoEvents()
Start-Sleep -Milliseconds 350

[QfCapture]::Raise($handle)
Start-Sleep -Milliseconds 1200

$bitmap = New-Object System.Drawing.Bitmap($width, $height)
$graphics = [System.Drawing.Graphics]::FromImage($bitmap)
$graphics.CopyFromScreen($rect.Left, $rect.Top, 0, 0, (New-Object System.Drawing.Size($width, $height)))

$crop = New-Object System.Drawing.Rectangle($Inset, $Inset, ($width - 2 * $Inset), ($height - 2 * $Inset))
$card = $bitmap.Clone($crop, $bitmap.PixelFormat)
$target = Join-Path $root $Out
$directory = Split-Path -Parent $target
if ($directory -and -not (Test-Path $directory)) { New-Item -ItemType Directory -Path $directory | Out-Null }
$card.Save($target, [System.Drawing.Imaging.ImageFormat]::Png)

$graphics.Dispose()
$bitmap.Dispose()
$card.Dispose()
$backdrop.Close()
$backdrop.Dispose()
Write-Output ("captured " + $target + " (" + $crop.Width + "x" + $crop.Height + ")")
