param(
    [Parameter(Mandatory)] [int] $ProcessId,
    # The window's title, or the start of it; owned windows are found under their owner.
    [Parameter(Mandatory)] [string] $Window,
    # What is on screen, for the file names and the findings.
    [Parameter(Mandatory)] [string] $View,
    # Screens, as WxH in DIPs. The window is sized to the screen less a 48 px taskbar.
    [Parameter(Mandatory)] [string[]] $Screens,
    [Parameter(Mandatory)] [string] $OutDir,
    [int] $Taskbar = 48,
    [int] $SettleMs = 1500
)

# A touch audit of one window across screen sizes: every target's size, what is cut
# off by the screen's edge, what is hidden with no way to scroll to it, targets that
# overlap, and whether the window will shrink to fit at all. One screenshot per size.
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
if (-not ('AuditWin' -as [type])) {
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class AuditWin {
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hh, bool repaint);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);
}
'@
}
$ae = [System.Windows.Automation.AutomationElement]
$TS = [System.Windows.Automation.TreeScope]
$CT = [System.Windows.Automation.ControlType]
New-Item -ItemType Directory -Force $OutDir | Out-Null
$findings = Join-Path $OutDir 'findings.csv'
if (-not (Test-Path $findings)) { 'view,screen,kind,type,name,x,y,w,h,detail' | Set-Content $findings }

function Find-Window {
    $byProcess = New-Object System.Windows.Automation.PropertyCondition($ae::ProcessIdProperty, $ProcessId)
    $isWindow = New-Object System.Windows.Automation.PropertyCondition($ae::ControlTypeProperty, $CT::Window)
    $all = foreach ($top in $ae::RootElement.FindAll($TS::Children, $byProcess)) { $top; $top.FindAll($TS::Descendants, $isWindow) }
    $w = @($all) | Where-Object { $_.Current.Name -like "$Window*" } | Select-Object -Last 1
    if (-not $w) { throw "no window '$Window'" }
    return $w
}

$targetTypes = @($CT::Button, $CT::CheckBox, $CT::ComboBox, $CT::Edit, $CT::Hyperlink, $CT::ListItem, $CT::MenuItem,
    $CT::RadioButton, $CT::Slider, $CT::Spinner, $CT::SplitButton, $CT::TabItem, $CT::Thumb, $CT::DataItem, $CT::TreeItem)
$conds = $targetTypes | ForEach-Object { New-Object System.Windows.Automation.PropertyCondition($ae::ControlTypeProperty, $_) }
$anyTarget = New-Object System.Windows.Automation.OrCondition(, [System.Windows.Automation.Condition[]]$conds)
$walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker

function Test-Scrollable($el, $root) {
    for ($p = $walker.GetParent($el); $p -and -not $p.Equals($root); $p = $walker.GetParent($p)) {
        $sp = $null
        if ($p.TryGetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern, [ref] $sp)) {
            if ($sp.Current.VerticallyScrollable -or $sp.Current.HorizontallyScrollable) { return $true }
        }
        # A combo box's closed list is offscreen by design.
        if ($p.Current.ControlType -eq $CT::ComboBox) { return $true }
    }
    return $false
}

# The part of a target that what scrolls around it shows, as left, top, right, bottom; null
# when they show none of it. WPF marks nothing scrolled out of view as off screen: a page's
# content scrolled up lies under the window's header, and was reported as overlapping it.
function Get-Shown($el, $root, $b) {
    $left = $b.Left; $top = $b.Top; $right = $b.Right; $bottom = $b.Bottom
    for ($p = $walker.GetParent($el); $p -and -not $p.Equals($root); $p = $walker.GetParent($p)) {
        $sp = $null
        if (-not $p.TryGetCurrentPattern([System.Windows.Automation.ScrollPattern]::Pattern, [ref] $sp)) { continue }
        $v = $p.Current.BoundingRectangle
        if ($v.IsEmpty) { continue }
        $left = [Math]::Max($left, $v.Left); $top = [Math]::Max($top, $v.Top)
        $right = [Math]::Min($right, $v.Right); $bottom = [Math]::Min($bottom, $v.Bottom)
    }
    if ($right -le $left -or $bottom -le $top) { return $null }
    return @($left, $top, $right, $bottom)
}

function Add-Finding($screen, $kind, $type, $name, $x, $y, $w, $h, $detail) {
    $n = ($name -replace '[\r\n,]+', ' ')
    if ($n.Length -gt 60) { $n = $n.Substring(0, 60) + '...' }
    '{0},{1},{2},{3},"{4}",{5},{6},{7},{8},"{9}"' -f $View, $screen, $kind, $type, $n, $x, $y, $w, $h, $detail | Add-Content $findings
}

foreach ($screen in $Screens) {
    $sw, $sh = $screen -split 'x' | ForEach-Object { [int]$_ }
    $wantH = $sh - $Taskbar
    $el = Find-Window
    $h = [IntPtr]$el.Current.NativeWindowHandle
    # SW_SHOWNOACTIVATE: restored from maximized or minimized like SW_RESTORE, but not
    # activated, so the window never takes the keyboard from what someone is typing in.
    [AuditWin]::ShowWindow($h, 4) | Out-Null
    [AuditWin]::MoveWindow($h, 0, 0, $sw, $wantH, $true) | Out-Null
    Start-Sleep -Milliseconds $SettleMs
    $r = New-Object AuditWin+RECT
    [AuditWin]::GetWindowRect($h, [ref] $r) | Out-Null
    $gotW = $r.R - $r.L; $gotH = $r.B - $r.T
    if ($gotW -gt $sw -or $gotH -gt $wantH) {
        Add-Finding $screen 'window-too-big' 'Window' $el.Current.Name 0 0 $gotW $gotH "asked ${sw}x${wantH}, stays ${gotW}x${gotH}"
    }

    # The screenshot, of the window alone.
    $bmp = New-Object System.Drawing.Bitmap $gotW, $gotH
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $hdc = $g.GetHdc()
    [AuditWin]::PrintWindow($h, $hdc, 2) | Out-Null
    $g.ReleaseHdc($hdc); $g.Dispose()
    $bmp.Save((Join-Path $OutDir "$View-$screen.png"), [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()

    $el = Find-Window
    $win = $el.Current.BoundingRectangle
    $onscreen = New-Object System.Collections.Generic.List[object]
    $count = 0
    foreach ($t in $el.FindAll($TS::Descendants, $anyTarget)) {
        $c = $t.Current
        $b = $c.BoundingRectangle
        $type = $c.ControlType.ProgrammaticName -replace 'ControlType\.', ''
        $name = if ($c.Name) { $c.Name } elseif ($c.AutomationId) { "#$($c.AutomationId)" } else { "($($c.ClassName))" }
        if ($c.IsOffscreen) {
            if (-not (Test-Scrollable $t $el)) { Add-Finding $screen 'hidden-unscrollable' $type $name '' '' '' '' 'offscreen with nothing to scroll it into view' }
            continue
        }
        if ($b.IsEmpty -or $b.Width -le 0 -or $b.Height -le 0) { continue }
        $count++
        $x = [int]($b.X - $win.X); $y = [int]($b.Y - $win.Y); $w = [int]$b.Width; $hh = [int]$b.Height
        if ($x + $w -gt $sw + 1 -or $y + $hh -gt $wantH + 1) {
            # Below the fold of something that scrolls is fine; WPF does not mark it offscreen.
            if (-not (Test-Scrollable $t $el)) { Add-Finding $screen 'cut-off' $type $name $x $y $w $hh 'past the screen edge' }
        }
        if ($c.ControlType -ne $CT::Thumb -and ($w -lt 48 -or $hh -lt 48)) {
            Add-Finding $screen 'small' $type $name $x $y $w $hh "under 48 px"
        }
        # Overlaps are measured on what is shown: the part of it its page or list shows.
        $shown = Get-Shown $t $el $b
        if ($shown) {
            $sx = [int]($shown[0] - $win.X); $sy = [int]($shown[1] - $win.Y)
            $onscreen.Add([pscustomobject]@{ Type = $type; Name = $name; X = $sx; Y = $sy; W = [int]($shown[2] - $shown[0]); H = [int]($shown[3] - $shown[1]) })
        }
    }

    # Targets that partly overlap, as shown: one under a finger hides part of another. Nested
    # ones (a list item holding a button, a combo box its parts) are not counted.
    for ($i = 0; $i -lt $onscreen.Count; $i++) {
        for ($j = $i + 1; $j -lt $onscreen.Count; $j++) {
            $a = $onscreen[$i]; $o = $onscreen[$j]
            $ix = [Math]::Min($a.X + $a.W, $o.X + $o.W) - [Math]::Max($a.X, $o.X)
            $iy = [Math]::Min($a.Y + $a.H, $o.Y + $o.H) - [Math]::Max($a.Y, $o.Y)
            if ($ix -le 2 -or $iy -le 2) { continue }
            $aInO = $a.X -ge $o.X - 1 -and $a.Y -ge $o.Y - 1 -and $a.X + $a.W -le $o.X + $o.W + 1 -and $a.Y + $a.H -le $o.Y + $o.H + 1
            $oInA = $o.X -ge $a.X - 1 -and $o.Y -ge $a.Y - 1 -and $o.X + $o.W -le $a.X + $a.W + 1 -and $o.Y + $o.H -le $a.Y + $a.H + 1
            if ($aInO -or $oInA) { continue }
            Add-Finding $screen 'overlap' "$($a.Type)+$($o.Type)" "$($a.Name) / $($o.Name)" $a.X $a.Y $ix $iy "overlap ${ix}x${iy}"
        }
    }
    "{0} {1}: window {2}x{3}, {4} targets on screen" -f $View, $screen, $gotW, $gotH, $count
}
