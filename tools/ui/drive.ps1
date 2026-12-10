param(
    [Parameter(Mandatory)] [int] $ProcessId,
    # Steps, in order: invoke:<name>, select:<list item>, toggle:<name>, set:<name>=<value>,
    # text:<part of a text shown>, wait:<ms>, windows
    [Parameter(Mandatory)] [string[]] $Steps,
    # A window's title; the process's newest top window if empty. Dialogs are found under their owner.
    [string] $Window = ''
)

# Drives Gumption through UI Automation, by the names its controls show.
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

function Find-Named($root, [string] $name, $type = $null) {
    $cond = New-Object System.Windows.Automation.PropertyCondition($ae::NameProperty, $name)
    if ($type) {
        $cond = New-Object System.Windows.Automation.AndCondition($cond, (New-Object System.Windows.Automation.PropertyCondition($ae::ControlTypeProperty, $type)))
    }
    $el = $root.FindFirst($TS::Descendants, $cond)
    if ($null -eq $el) { throw "no element named '$name'" }
    return $el
}

foreach ($step in $Steps) {
    $kind, $arg = $step -split ':', 2
    if ($kind -eq 'windows') { Get-Windows | ForEach-Object { 'window {0} "{1}"' -f $_.Current.NativeWindowHandle, $_.Current.Name }; continue }
    if ($kind -eq 'wait') { Start-Sleep -Milliseconds ([int]$arg); continue }
    $root = Get-Root
    if ($kind -eq 'text') {
        $cond = New-Object System.Windows.Automation.PropertyCondition($ae::ControlTypeProperty, $CT::Text)
        $root.FindAll($TS::Descendants, $cond) | ForEach-Object { $_.Current.Name } | Where-Object { $_ -like "*$arg*" } | ForEach-Object { "text: $_" }
        continue
    }
    switch ($kind) {
        'invoke' { (Find-Named $root $arg).GetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern).Invoke() }
        'tab' { (Find-Named $root $arg $CT::TabItem).GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select() }
        'toggle' { (Find-Named $root $arg).GetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern).Toggle() }
        'select' {
            $cond = New-Object System.Windows.Automation.PropertyCondition($ae::ControlTypeProperty, $CT::ListItem)
            $el = @($root.FindAll($TS::Descendants, $cond)) | Where-Object { $_.Current.Name -eq $arg -or $_.Current.Name -like "*Label = $arg,*" } | Select-Object -First 1
            if (-not $el) { throw "no list item '$arg'" }
            $el.GetCurrentPattern([System.Windows.Automation.SelectionItemPattern]::Pattern).Select()
        }
        'set' {
            $name, $value = $arg -split '=', 2
            $el = Find-Named $root $name
            $el.SetFocus()
            $el.GetCurrentPattern([System.Windows.Automation.ValuePattern]::Pattern).SetValue($value)
        }
        default { throw "unknown step $step" }
    }
    "done $step"
    Start-Sleep -Milliseconds 700
}
