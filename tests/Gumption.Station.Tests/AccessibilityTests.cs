using System.Xml.Linq;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>What screen readers, and tools/ui, can reach on the station's screens.</summary>
public sealed class AccessibilityTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>
    /// Controls a person fills in, chooses from or reads through, which a screen reader
    /// announces by name alone: a document's name says what it is before its text is read.
    /// </summary>
    private static readonly string[] Fields = ["TextBox", "PasswordBox", "ComboBox", "ListBox", "Slider", "FlowDocumentScrollViewer"];

    private static IEnumerable<(string File, XDocument Xaml)> Screens() =>
        Directory.EnumerateFiles(Path.Combine(Repo.Root, "src", "Gumption.Station"), "*.xaml", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(file => (Path.GetFileName(file), XDocument.Load(file, LoadOptions.SetLineInfo)));

    /// <summary>
    /// Every field and list has a name for UI Automation: the label a person sees beside it
    /// (AutomationProperties.LabeledBy), or, with none, AutomationProperties.Name. Without
    /// one, a screen reader says only "edit" or "list", and Axe.Windows fails the screen, as
    /// it failed every screen before 2026-12-10. Parts of a control's own template are not
    /// fields.
    /// </summary>
    [Fact]
    public void EveryFieldIsNamedForScreenReaders()
    {
        var fields = Screens()
            .SelectMany(s => s.Xaml.Descendants()
                .Where(e => Fields.Contains(e.Name.LocalName) && !e.Ancestors().Any(a => a.Name.LocalName == "ControlTemplate"))
                .Select(e => (s.File, Line: ((System.Xml.IXmlLineInfo)e).LineNumber, Element: e)))
            .ToList();

        Assert.True(fields.Count > 60, $"only {fields.Count} fields found: is the search looking in the right place?");
        Assert.All(fields, f => Assert.True(
            f.Element.Attribute("AutomationProperties.LabeledBy") is not null || f.Element.Attribute("AutomationProperties.Name") is not null,
            $"{f.File}:{f.Line}: a {f.Element.Name.LocalName} with no AutomationProperties.LabeledBy or AutomationProperties.Name"));
    }

    /// <summary>
    /// A field labelled by an element names one in the same file, and that element is a
    /// label. A part of a control's template that takes its control's label, as a
    /// drop-down's text does, names no element of its own.
    /// </summary>
    [Fact]
    public void EveryLabelAFieldNamesIsThere()
    {
        var references = Screens()
            .SelectMany(s => s.Xaml.Descendants()
                .Select(e => (string?)e.Attribute("AutomationProperties.LabeledBy"))
                .OfType<string>()
                .Where(binding => !binding.Contains("RelativeSource TemplatedParent", StringComparison.Ordinal))
                .Select(binding => (s.File, s.Xaml, Target: System.Text.RegularExpressions.Regex.Match(binding, @"ElementName=(\w+)").Groups[1].Value)))
            .ToList();

        Assert.NotEmpty(references);
        Assert.All(references, r =>
        {
            XElement? label = r.Xaml.Descendants().SingleOrDefault(e => (string?)e.Attribute(Xaml + "Name") == r.Target);
            Assert.True(label is not null, $"{r.File}: a field is labelled by '{r.Target}', which is not there");
            Assert.Equal("TextBlock", label.Name.LocalName);
            Assert.False(string.IsNullOrWhiteSpace((string?)label.Attribute("Text")), $"{r.File}: the label '{r.Target}' has no text");
        });
    }

    /// <summary>
    /// A label, heading or button names what it is, such as "Station name" or "Other rules",
    /// and never says "its". Each is read on its own: a person scans down the labels, and a
    /// screen reader announces a field by its label alone, so "Its name, edit" says nothing
    /// of whose name. A sentence of help may say "its" where it names what "its" points to.
    /// Until 2026-12-17 Stations' labels read "Its name", "Its parts" and "What its labels say".
    /// </summary>
    [Fact]
    public void NoLabelHeadingOrButtonSaysIts()
    {
        string[] labelStyles = ["SettingLabel", "FieldLabel", "SectionHeader"];
        string[] buttons = ["Button", "ToggleButton", "RadioButton", "CheckBox"];
        var texts = new List<(string Where, string Text)>();
        foreach ((string file, XDocument xaml) in Screens())
        {
            var labelledBy = xaml.Descendants()
                .Select(e => (string?)e.Attribute("AutomationProperties.LabeledBy"))
                .OfType<string>()
                .Select(binding => System.Text.RegularExpressions.Regex.Match(binding, @"ElementName=(\w+)").Groups[1].Value)
                .ToHashSet(StringComparer.Ordinal);
            foreach (XElement e in xaml.Descendants())
            {
                string? text = e.Name.LocalName switch
                {
                    "TextBlock" when labelStyles.Any(style => ((string?)e.Attribute("Style") ?? string.Empty).Contains(style, StringComparison.Ordinal))
                        || labelledBy.Contains((string?)e.Attribute(Xaml + "Name") ?? string.Empty) => (string?)e.Attribute("Text"),
                    _ when buttons.Contains(e.Name.LocalName) => (string?)e.Attribute("Content"),
                    "TabItem" => (string?)e.Attribute("Header"),
                    "Window" => (string?)e.Attribute("Title"),
                    _ => null,
                };
                if (text is { Length: > 0 } && !text.StartsWith('{'))
                {
                    texts.Add(($"{file}:{((System.Xml.IXmlLineInfo)e).LineNumber}", text));
                }
            }
        }

        texts.AddRange(ViewModels.DesignerViewModel.WeightSources.Select(source => ("DesignerViewModel.WeightSources", source)));

        Assert.True(texts.Count > 100, $"only {texts.Count} labels, headings and buttons found: is the search looking in the right place?");
        Assert.All(texts, t => Assert.False(
            System.Text.RegularExpressions.Regex.IsMatch(t.Text, @"\bits\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase),
            $"{t.Where}: \"{t.Text}\" says \"its\"; name what it is, as \"Station name\" does"));
    }

    /// <summary>
    /// A screen reader says a change only when the program raises an event for it, which
    /// AutomationProperties.LiveSetting does not: six texts had it on 2026-12-27, and none
    /// was ever said (D55). Announce sets the one and raises the other.
    /// </summary>
    [Fact]
    public void AMessageIsAnnouncedRatherThanOnlyMarkedLive() => Assert.All(Screens(), s =>
        Assert.DoesNotContain(s.Xaml.Descendants().Attributes(), a => a.Name.LocalName == "AutomationProperties.LiveSetting"));

    /// <summary>What an action did, or why it could not, is said as well as shown (D55).</summary>
    [Fact]
    public void EveryMessageOnAScreenIsAnnounced()
    {
        string[] messages = ["Status", "StatusMessage", "Problem", "Waiting", "Note", "RunNote", "PictureNote", "SiteStatus", "PreflightSummary", "PreflightNote", "RenderSummary", "LoadErrorTitle", "StationError", "ListTest", "PinStatus"];
        string[] named = ["Note", "Message", "Prompt", "Dots"];
        var said = Screens()
            .SelectMany(s => s.Xaml.Descendants()
                .Where(e => e.Name.LocalName == "TextBlock")
                // In a list, it is read with its row; a Notice announces itself.
                .Where(e => !e.Ancestors().Any(a => a.Name.LocalName == "DataTemplate" && (string?)a.Attribute(Xaml + "Key") != "RemoteEditor"))
                .Where(e => messages.Contains(((string?)e.Attribute("Text") ?? string.Empty).Replace("{Binding ", string.Empty, StringComparison.Ordinal).TrimEnd('}'))
                    || named.Contains((string?)e.Attribute(Xaml + "Name")))
                .Select(e => (s.File, Line: ((System.Xml.IXmlLineInfo)e).LineNumber, Element: e)))
            .ToList();

        Assert.True(said.Count > 15, $"only {said.Count} found: is the search looking in the right place?");
        Assert.All(said, m => Assert.True(m.Element.Attributes().Any(a => a.Name.LocalName == "Announce.Changes"), $"{m.File}:{m.Line}: a message nothing announces"));
    }

    /// <summary>
    /// What stops something, or is worth a look, has its mark beside it on every screen
    /// (D63): words in red or amber alone are told from the others by color only. A Notice
    /// draws both; a heading in red has the mark drawn before it.
    /// </summary>
    [Fact]
    public void NoWordsAreInAColorOfTroubleWithoutAMark()
    {
        string[] trouble = ["{DynamicResource Danger}", "{DynamicResource Caution}"];
        var colored = Screens()
            .SelectMany(s => s.Xaml.Descendants()
                .Where(e => (e.Name.LocalName == "TextBlock" && trouble.Contains((string?)e.Attribute("Foreground")))
                    || (e.Name.LocalName == "Setter" && (string?)e.Attribute("Property") == "Foreground" && trouble.Contains((string?)e.Attribute("Value"))))
                .Select(e => (s.File, Line: ((System.Xml.IXmlLineInfo)e).LineNumber, Element: e)))
            .ToList();

        Assert.NotEmpty(colored);
        Assert.All(colored, c =>
        {
            // A style of its own is held to it where it is used.
            string? key = (string?)c.Element.Ancestors().FirstOrDefault(a => a.Name.LocalName == "Style")?.Attribute(Xaml + "Key");
            XElement[] words = key is not null
                ? [.. c.Element.Document!.Descendants().Where(e => (string?)e.Attribute("Style") == $"{{StaticResource {key}}}")]
                : [c.Element.AncestorsAndSelf().First(a => a.Name.LocalName == "TextBlock")];
            Assert.NotEmpty(words);
            Assert.True(words.All(w => w.ElementsBeforeSelf().Concat(w.Descendants()).Any(b => b.Name.LocalName == "ContentControl")),
                $"{c.File}:{c.Line}: words in the color of trouble with no mark beside them: use a Notice");
        });
    }

    /// <summary>A Notice nothing announces is one a row, or the text beside it, is read with.</summary>
    [Fact]
    public void ANoticeIsSaidUnlessItsRowIs()
    {
        var notices = Screens().SelectMany(s => s.Xaml.Descendants().Where(e => e.Name.LocalName == "Notice")
            .Select(e => (s.File, Line: ((System.Xml.IXmlLineInfo)e).LineNumber, Element: e))).ToList();

        Assert.True(notices.Count > 20, $"only {notices.Count} found: is the search looking in the right place?");
        Assert.All(notices.Where(n => (string?)n.Element.Attribute("Said") == "Off" && (string?)n.Element.Attribute("Text") != "{Binding ListSummary}"), n =>
            Assert.True(n.Element.Ancestors().Any(a => a.Name.LocalName == "DataTemplate"), $"{n.File}:{n.Line}: a message nothing announces"));
    }

    /// <summary>A line that says what an action did has the mark of trouble when it did not do it.</summary>
    [Fact]
    public void EveryLineOfOutcomesMarksAFailure()
    {
        string[] outcomes = ["{Binding Status}", "{Binding StatusMessage}", "{Binding RunNote}"];
        var lines = Screens().SelectMany(s => s.Xaml.Descendants()
            .Where(e => e.Name.LocalName == "TextBlock" && outcomes.Contains((string?)e.Attribute("Text")))
            .Select(e => (s.File, Line: ((System.Xml.IXmlLineInfo)e).LineNumber, Element: e))).ToList();

        Assert.True(lines.Count >= 6, $"only {lines.Count} found: is the search looking in the right place?");
        Assert.All(lines, l => Assert.True(l.Element.ElementsBeforeSelf().Any(b => (string?)b.Attribute("Style") == "{StaticResource FailedMark}"),
            $"{l.File}:{l.Line}: what an action did, with no mark for when it did not"));
    }

    /// <summary>Each screen has one title, which a screen reader can go to as a heading (D55).</summary>
    [Fact]
    public void EveryScreensTitleIsItsFirstHeading()
    {
        var titled = Screens()
            .Where(s => s.Xaml.Root!.Name.LocalName == "Window" && s.Xaml.Descendants().Any(e => (string?)e.Attribute("Background") == "{DynamicResource Header}"))
            .ToList();

        Assert.True(titled.Count > 10, $"only {titled.Count} found: is the search looking in the right place?");
        Assert.All(titled, s =>
        {
            var levels = s.Xaml.Descendants().Attributes().Where(a => a.Name.LocalName == "AutomationProperties.HeadingLevel").Select(a => a.Value).ToList();
            Assert.True(levels.Count(l => l == "Level1") == 1 && levels[0] == "Level1", $"{s.File}: {string.Join(", ", levels)}");
        });
    }

    /// <summary>A picture says what it shows: the label's is the words on it.</summary>
    [Fact]
    public void EveryPictureIsDescribed() => Assert.All(
        Screens().SelectMany(s => s.Xaml.Descendants().Where(e => e.Name.LocalName == "Image" && e.Name.Namespace == s.Xaml.Root!.Name.Namespace)
            .Where(e => !e.Ancestors().Any(a => a.Name.LocalName == "ControlTemplate"))
            .Select(e => (s.File, Line: ((System.Xml.IXmlLineInfo)e).LineNumber, Element: e))),
        i => Assert.True(i.Element.Attribute("AutomationProperties.Name") is not null, $"{i.File}:{i.Line}: a picture with no AutomationProperties.Name"));

    /// <summary>
    /// A button that shows a sign, such as − or ⌫, has a name in words: a screen reader says
    /// the sign's own name, or nothing, and Settings has a − and a + for each of three
    /// things. Axe.Windows found those on 2026-12-27, once the Tab key reached them (D54).
    /// So has one with a sign beside its word: the sign is in what a screen reader is given
    /// as the button's name, and in what a person using their voice would have to say (D59).
    /// </summary>
    [Fact]
    public void EveryButtonThatShowsASignIsNamed()
    {
        var signs = Screens()
            .SelectMany(s => s.Xaml.Descendants()
                .Where(e => e.Name.LocalName is "Button" or "ToggleButton" or "RepeatButton")
                .Select(e => (s.File, Line: ((System.Xml.IXmlLineInfo)e).LineNumber, Content: (string?)e.Attribute("Content") ?? string.Empty, Element: e)))
            .Where(b => b.Content.Length > 0 && !b.Content.StartsWith('{') && !b.Content.All(char.IsAsciiDigit) && (b.Content.Count(char.IsAsciiLetter) < 2 || b.Content.Any(c => c > 127 && char.IsSymbol(c))))
            .ToList();

        Assert.True(signs.Count > 30, $"only {signs.Count} found: is the search looking in the right place?");
        Assert.All(signs, b => Assert.True(b.Element.Attribute("AutomationProperties.Name") is not null,
            $"{b.File}:{b.Line}: \"{b.Content}\" has no AutomationProperties.Name"));
    }

    /// <summary>
    /// A drop-down restyled with a template of its own, as every one is (App.xaml), names
    /// the text a person types into as the drop-down itself is named. That text,
    /// PART_EditableTextBox, is what a screen reader lands in, and Axe.Windows fails a
    /// focusable element with no name: on 2026-12-18 the new template failed it once for
    /// each drop-down on Stations' Rules that takes typing, until its text took the
    /// drop-down's Name and LabeledBy.
    /// </summary>
    [Fact]
    public void EveryRestyledDropDownNamesTheTextItTakes()
    {
        var texts = Screens()
            .SelectMany(s => s.Xaml.Descendants()
                .Where(e => e.Name.LocalName == "TextBox" && (string?)e.Attribute(Xaml + "Name") == "PART_EditableTextBox")
                .Select(e => (s.File, Line: ((System.Xml.IXmlLineInfo)e).LineNumber, Element: e)))
            .ToList();

        Assert.NotEmpty(texts);
        Assert.All(texts, t =>
        {
            foreach (string property in new[] { "AutomationProperties.Name", "AutomationProperties.LabeledBy" })
            {
                Assert.True(((string?)t.Element.Attribute(property))?.Contains("TemplatedParent", StringComparison.Ordinal) == true,
                    $"{t.File}:{t.Line}: a drop-down's text does not take its {property} from the drop-down");
            }
        });
    }

    /// <summary>
    /// WPF exposes a tab's contents to UI Automation through the content presenter named
    /// PART_SelectedContentHost. A restyled TabControl without that name shows its tabs to
    /// a screen reader and nothing in them: the Design screen's whole Properties panel was
    /// hidden that way, and the touch audit measured around it without saying so.
    /// </summary>
    [Fact]
    public void EveryRestyledTabControlShowsItsContentsToUiAutomation()
    {
        var presenters = Screens()
            .SelectMany(s => s.Xaml.Descendants()
                .Where(e => e.Name.LocalName == "ContentPresenter" && (string?)e.Attribute("ContentSource") == "SelectedContent")
                .Select(e => (s.File, Name: (string?)e.Attribute(Xaml + "Name"))))
            .ToList();

        Assert.NotEmpty(presenters);
        Assert.All(presenters, p => Assert.True(p.Name == "PART_SelectedContentHost",
            $"{p.File}: a tab's content presenter is named '{p.Name}', not PART_SelectedContentHost"));
    }
}
