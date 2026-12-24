param(
    [Parameter(Mandatory)] [int] $ProcessId,
    [Parameter(Mandatory)] [string] $Out,
    [int] $Width = 1024,
    [int] $Height = 768,
    # A particular window of the process (from windows.ps1); its main window if 0.
    [long] $Handle = 0,
    # Capture as it is, without restoring or resizing it.
    [switch] $NoResize
)

# Captures only the given process's own window (PrintWindow), never the screen, so
# whatever else is open on the desktop stays out of the picture.
Add-Type -AssemblyName System.Drawing
if (-not ('ShotWin' -as [type])) {
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class ShotWin {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hh, bool repaint);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
}
'@
}

$p = Get-Process -Id $ProcessId
$deadline = (Get-Date).AddSeconds(30)
while ($p.MainWindowHandle -eq 0 -and (Get-Date) -lt $deadline) {
    Start-Sleep -Milliseconds 500
    $p.Refresh()
}
if ($p.MainWindowHandle -eq 0) { throw "no main window for process $ProcessId" }

$h = if ($Handle -ne 0) { [IntPtr]$Handle } else { $p.MainWindowHandle }
if (-not $NoResize) {
    # SW_SHOWNOACTIVATE: restored from maximized or minimized like SW_RESTORE, but not
    # activated, so the window does not take the keyboard from whoever is typing.
    [ShotWin]::ShowWindow($h, 4) | Out-Null
    [ShotWin]::MoveWindow($h, 0, 0, $Width, $Height, $true) | Out-Null
}
Start-Sleep -Seconds 2

$r = New-Object ShotWin+RECT
[ShotWin]::GetWindowRect($h, [ref] $r) | Out-Null
$w = $r.R - $r.L; $hh = $r.B - $r.T
$bmp = New-Object System.Drawing.Bitmap $w, $hh
$g = [System.Drawing.Graphics]::FromImage($bmp)
$hdc = $g.GetHdc()
$ok = [ShotWin]::PrintWindow($h, $hdc, 2)   # PW_RENDERFULLCONTENT
$g.ReleaseHdc($hdc)
$g.Dispose()
if (-not $ok) { $bmp.Dispose(); throw 'PrintWindow failed' }
$bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
"saved $Out ($w x $hh)"

