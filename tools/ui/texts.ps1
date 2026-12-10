param(
    [Parameter(Mandatory)] [int] $ProcessId,
    # Only texts and list items whose name matches this.
    [string] $Match = '.'
)

# Prints the names of the texts and list items a Gumption window shows, for checking what it says.
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes
$ae = [System.Windows.Automation.AutomationElement]
$TS = [System.Windows.Automation.TreeScope]
$CT = [System.Windows.Automation.ControlType]
$byProcess = New-Object System.Windows.Automation.PropertyCondition($ae::ProcessIdProperty, $ProcessId)
$top = $ae::RootElement.FindFirst($TS::Children, $byProcess)
if (-not $top) { throw "no window for process $ProcessId" }
$kinds = New-Object System.Windows.Automation.OrCondition(
    (New-Object System.Windows.Automation.PropertyCondition($ae::ControlTypeProperty, $CT::Text)),
    (New-Object System.Windows.Automation.PropertyCondition($ae::ControlTypeProperty, $CT::ListItem)))
foreach ($el in $top.FindAll($TS::Descendants, $kinds)) {
    $name = $el.Current.Name
    if ($name -and $name -match $Match -and -not $el.Current.IsOffscreen) {
        "{0,-8} {1}" -f $el.Current.ControlType.ProgrammaticName.Replace('ControlType.', ''), $name
    }
}
