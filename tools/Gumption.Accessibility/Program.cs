using System.Globalization;
using System.Windows.Automation;
using Axe.Windows.Automation;
using Axe.Windows.Automation.Data;

// Runs Microsoft's Axe.Windows rules, the automated checks of Accessibility Insights for
// Windows, against a running Gumption's window, and prints what fails.
//
//   Gumption.Accessibility --process <id> [--window <title>] [--label <what was on screen>] [--out <folder>]
//
// --window scans the window whose title starts so, such as "Gumption: Design screen"; without
// it, Axe.Windows picks the process's main window. --out keeps an .a11ytest file of a
// scan with a finding; Accessibility Insights for Windows opens it and shows each element
// in its tree. Exit code: 0 nothing found, 1 something found, 2 the scan could not run.
//
// Axe.Windows sends nothing anywhere: its telemetry is an interface a host fills, and
// this one does not.

int? processId = null;
string? windowTitle = null;
string label = "scan";
string? outFolder = null;
for (int i = 0; i < args.Length; i++)
{
    string? value = i + 1 < args.Length ? args[i + 1] : null;
    switch (args[i])
    {
        case "--process" when int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int id):
            processId = id;
            i++;
            break;
        case "--window" when value is not null:
            windowTitle = value;
            i++;
            break;
        case "--label" when value is not null:
            label = value;
            i++;
            break;
        case "--out" when value is not null:
            outFolder = Path.GetFullPath(value);
            i++;
            break;
        default:
            Console.Error.WriteLine($"Not understood: {args[i]}");
            processId = null;
            i = args.Length;
            break;
    }
}

if (processId is null)
{
    Console.Error.WriteLine("Usage: Gumption.Accessibility --process <id> [--window <title>] [--label <what was on screen>] [--out <folder>]");
    return 2;
}

IntPtr? root = null;
if (windowTitle is not null)
{
    // A window with an owner, such as the Design screen opened from the station, sits
    // under its owner in UI Automation's tree rather than at the top.
    var byProcess = new PropertyCondition(AutomationElement.ProcessIdProperty, processId.Value);
    var isWindow = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Window);
    AutomationElement? window = AutomationElement.RootElement.FindAll(TreeScope.Children, byProcess)
        .Cast<AutomationElement>()
        .SelectMany(top => top.FindAll(TreeScope.Descendants, isWindow).Cast<AutomationElement>().Prepend(top))
        .LastOrDefault(w => w.Current.Name.StartsWith(windowTitle, StringComparison.Ordinal));
    if (window is null)
    {
        Console.Error.WriteLine($"{label}: process {processId} has no window whose title starts \"{windowTitle}\"");
        return 2;
    }

    root = new IntPtr(window.Current.NativeWindowHandle);
}

Config.Builder config = Config.Builder.ForProcessId(processId.Value);
if (outFolder is not null)
{
    Directory.CreateDirectory(outFolder);
    config = config.WithOutputDirectory(outFolder).WithOutputFileFormat(OutputFileFormat.A11yTest);
}

ScanOutput output;
try
{
    string scanId = string.Concat(label.Split(Path.GetInvalidFileNameChars())).Replace(' ', '-');
    output = ScannerFactory.CreateScanner(config.Build()).Scan(new ScanOptions(scanId, root));
}
catch (AxeWindowsAutomationException e)
{
    Console.Error.WriteLine($"{label}: the scan could not run: {e.Message}");
    return 2;
}

// Given a window, Axe.Windows reports the whole of it and then parts of it again, so a
// finding is counted once for its rule and element.
List<ScanResult> findings = output.WindowScanOutputs
    .SelectMany(w => w.Errors)
    .DistinctBy(r => (r.Rule.ID, r.Element.Properties.GetValueOrDefault("RuntimeId")))
    .ToList();
string? saved = output.WindowScanOutputs.Select(w => w.OutputFile.A11yTest).FirstOrDefault(f => !string.IsNullOrEmpty(f));
Console.WriteLine($"{label}: {findings.Count} finding(s){(saved is not null ? $", saved as {saved}" : "")}");
foreach (ScanResult result in findings)
{
    Console.WriteLine($"    {result.Rule.ID}: {result.Rule.Description}");
    if (!string.IsNullOrEmpty(result.Rule.FrameworkIssueLink))
    {
        Console.WriteLine($"        a known issue in the framework itself: {result.Rule.FrameworkIssueLink}");
    }

    Console.WriteLine($"        {Describe(result.Element)}");
    if (result.Element.Parent is { } parent)
    {
        Console.WriteLine($"        in {Describe(parent)}");
    }
}

return findings.Count == 0 ? 0 : 1;

static string Describe(ElementInfo element)
{
    string Get(string key) => element.Properties.TryGetValue(key, out string? v) && !string.IsNullOrEmpty(v) ? v : "";
    string name = Get("Name");
    string id = Get("AutomationId");
    return string.Join(" ", new[]
    {
        Get("ControlType").Replace("ControlType.", "", StringComparison.Ordinal),
        name.Length > 0 ? $"\"{name}\"" : "(no name)",
        id.Length > 0 ? $"#{id}" : Get("ClassName"),
        Get("BoundingRectangle"),
    }.Where(s => s.Length > 0));
}
