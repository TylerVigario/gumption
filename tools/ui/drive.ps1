param(
    [Parameter(Mandatory)] [int] $ProcessId,
    # Steps, in order: invoke:<name>, select:<list item>, toggle:<name>, open:<name>, set:<name>=<value>,
    # put:<name>=<value>, scroll:<name>, text:<part of a text shown>, wait:<ms>, windows.
    # A name ending in * is any name that starts so.
    [Parameter(Mandatory)] [string[]] $Steps,
    # A window's title; the process's newest top window if empty. Dialogs are found under their owner.
    [string] $Window = ''
)

# Drives Gumption through UI Automation, by the names its controls show. A step that
# cannot be done stops the script, so nothing after it says "done" for a step that was not.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$ae = [System.Windows.Automation.AutomationElement]
$TS = [System.Windows.Automation.TreeScope]
$CT = [System.Windows.Automation.ControlType]

function Get-Windows {
    $byProcess = New-Object System.Windows.Automation.PropertyCondition($ae::ProcessIdProperty, $ProcessId)
    $isWindow = New-Object System.Windows.Automation.PropertyCondition($ae::ControlTypeProperty, $CT::Window)
    foreach ($top in $ae::RootElement.FindAll($TS::Children, $byProcess)) {
        $top
        foreach ($inner in $top.FindAll($TS::Descendants, $isWindow)) { $inner }
    }
}

function Get-Root {
    $all = @(Get-Windows)
    if ($Window) {
        $w = $all | Where-Object { $_.Current.Name -like "$Window*" } | Select-Object -Last 1
        if (-not $w) { throw "no window titled '$Window' (have: $(($all | ForEach-Object { $_.Current.Name }) -join ', '))" }
        return $w
    }
    return $all | Select-Object -Last 1
}

# Whether a name is the one asked for: the same, or, asked with a * at the end, starting so.
# A card or a row is named by what it shows, which a check cannot always know whole.
function Test-Name([string] $actual, [string] $wanted) {
    if ($wanted.EndsWith('*')) { return $actual.StartsWith($wanted.Substring(0, $wanted.Length - 1), [StringComparison]::Ordinal) }
    return $actual -eq $wanted
}

# The element named $name, of $type if given, that can do $pattern. Several elements can
# share a name: a field takes its name from the label beside it (LabeledBy), and the label
# comes first. The first that can do what the step asks is the one meant.
function Find-Named($root, [string] $name, $type = $null, $pattern = $null) {
    $cond = if ($name.EndsWith('*')) { [System.Windows.Automation.Condition]::TrueCondition } else { New-Object System.Windows.Automation.PropertyCondition($ae::NameProperty, $name) }
    if ($type) {
        $cond = New-Object System.Windows.Automation.AndCondition($cond, (New-Object System.Windows.Automation.PropertyCondition($ae::ControlTypeProperty, $type)))
    }
    $all = @($root.FindAll($TS::Descendants, $cond) | Where-Object { Test-Name $_.Current.Name $name })
    if ($all.Count -eq 0) { throw "no element named '$name'" }
    if ($null -eq $pattern) { return $all[0] }
    foreach ($el in $all) {
        $supported = $null
        if ($el.TryGetCurrentPattern($pattern, [ref] $supported)) { return $el }
    }
    $kinds = ($all | ForEach-Object { $_.Current.ControlType.ProgrammaticName -replace '^ControlType\.', '' }) -join ', '
    throw "no element named '$name' can be used so; there are: $kinds"
}

foreach ($step in $Steps) {
    $kind, $arg = $step -split ':', 2
    if ($kind -eq 'windows') { Get-Windows | ForEach-Object { 'window {0} "{1}"' -f $_.Current.NativeWindowHandle, $_.Current.Name }; continue }
    if ($kind -eq 'wait') { Start-Sleep -Milliseconds ([int]$arg); continue }
    $root = Get-Root
    if ($kind -eq 'text') {
        $cond = New-Object System.Windows.Automation.PropertyCondition($ae::ControlTypeProperty, $CT::Text)
        $shown = @($root.FindAll($TS::Descendants, $cond) | ForEach-Object { $_.Current.Name } | Where-Object { $_ -like "*$arg*" })
        if ($shown.Count -eq 0) { throw "no text shown has '$arg' in it" }
        $shown | ForEach-Object { "text: $_" }
        continue
    }
    switch ($kind) {
        'invoke' {
            $invoke = [System.Windows.Automation.InvokePattern]::Pattern
            (Find-Named $root $arg -pattern $invoke).GetCurrentPattern($invoke).Invoke()
        }
        'tab' {
            $select = [System.Windows.Automation.SelectionItemPattern]::Pattern
            (Find-Named $root $arg $CT::TabItem $select).GetCurrentPattern($select).Select()
        }
        'toggle' {
            $toggle = [System.Windows.Automation.TogglePattern]::Pattern
            (Find-Named $root $arg -pattern $toggle).GetCurrentPattern($toggle).Toggle()
        }
        'open' {
            $opens = [System.Windows.Automation.ExpandCollapsePattern]::Pattern
            $it = (Find-Named $root $arg -pattern $opens).GetCurrentPattern($opens)
            if ($it.Current.ExpandCollapseState -eq 'Expanded') { $it.Collapse() } else { $it.Expand() }
        }
        'select' {
            $cond = New-Object System.Windows.Automation.PropertyCondition($ae::ControlTypeProperty, $CT::ListItem)
            $el = @($root.FindAll($TS::Descendants, $cond)) | Where-Object { (Test-Name $_.Current.Name $arg) -or $_.Current.Name -like "*Label = $arg,*" } | Select-Object -First 1
            if (-not $el) { throw "no list item '$arg'" }
            $el.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        }
        'set' {
            # Focused first, so a field that takes its value when it loses focus takes it at
            # the next step. Focusing brings the window to the front, and keys typed on the
            # desktop meanwhile go to it.
            $name, $value = $arg -split '=', 2
            $valuePattern = [System.Windows.Automation.ValuePattern]::Pattern
            $el = Find-Named $root $name -pattern $valuePattern
            $el.SetFocus()
            $el.GetCurrentPattern($valuePattern).SetValue($value)
        }
        'scroll' {
            # The nearest page or list that scrolls up and down is scrolled so the element's
            # top is at the top of what it shows, through its Scroll pattern; nothing is
            # focused. An element's own ScrollItem pattern did not move Stations' pages.
            # A page that shows all of itself at this size is left as it is.
            $el = Find-Named $root $arg
            $scroll = [System.Windows.Automation.ScrollPattern]::Pattern
            $walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker
            $page = $walker.GetParent($el)
            $sp = $null
            $inPage = $false
            while ($page) {
                if ($page.TryGetCurrentPattern($scroll, [ref] $sp)) {
                    $inPage = $true
                    if ($sp.Current.VerticallyScrollable) { break }
                }
                $page = $walker.GetParent($page)
            }
            if ($page) {
                $view = $page.Current.BoundingRectangle
                $hidden = $view.Height / ($sp.Current.VerticalViewSize / 100) - $view.Height
                $percent = $sp.Current.VerticalScrollPercent + ($el.Current.BoundingRectangle.Top - $view.Top - 8) / $hidden * 100
                $sp.SetScrollPercent([System.Windows.Automation.ScrollPattern]::NoScroll, [Math]::Max(0, [Math]::Min(100, $percent)))
            }
            elseif ($inPage) { "shown whole: $arg" }
            else { throw "'$arg' is in nothing that scrolls" }
        }
        'put' {
            # As set, without focusing: the window stays where it is and the keyboard with
            # whoever is using the desktop. For a field that takes a change as it is typed.
            $name, $value = $arg -split '=', 2
            $valuePattern = [System.Windows.Automation.ValuePattern]::Pattern
            $el = Find-Named $root $name -pattern $valuePattern
            $el.GetCurrentPattern($valuePattern).SetValue($value)
        }
        default { throw "unknown step $step" }
    }
    "done $step"
    Start-Sleep -Milliseconds 700
}
