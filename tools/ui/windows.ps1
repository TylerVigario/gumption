param([Parameter(Mandatory)] [int] $ProcessId)
# The process's windows, by UI Automation: handle and title. Owned windows (dialogs)
# appear under their owner, so windows inside windows are listed too.
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$ae = [System.Windows.Automation.AutomationElement]
$byProcess = New-Object System.Windows.Automation.PropertyCondition($ae::ProcessIdProperty, $ProcessId)
$isWindow = New-Object System.Windows.Automation.PropertyCondition($ae::ControlTypeProperty, [System.Windows.Automation.ControlType]::Window)
foreach ($top in $ae::RootElement.FindAll([System.Windows.Automation.TreeScope]::Children, $byProcess)) {
    '{0} {1}' -f $top.Current.NativeWindowHandle, $top.Current.Name
    foreach ($inner in $top.FindAll([System.Windows.Automation.TreeScope]::Descendants, $isWindow)) {
        '{0} {1}' -f $inner.Current.NativeWindowHandle, $inner.Current.Name
    }
}
