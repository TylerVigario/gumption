using Gumption.Configuration;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;
using static Gumption.Station.Tests.Waiting;

namespace Gumption.Station.Tests;

/// <summary>
/// A station's product facts, set up on Stations (D82): the file, which of its rows are in
/// use, and how the list's products find theirs.
/// </summary>
public sealed class FactsStationTests
{
    /// <summary>A shop with a list that has no ingredients, and its one station on screen.</summary>
    private static DesignerViewModel Shop(TempFolder temp, params (string Name, string Text)[] files)
    {
        string site = Sites.CopyStarter(temp.File("site"));
        File.WriteAllText(Path.Combine(site, "list.csv"), "itemNumber,name,price\n0071,Roasted Almonds,7.99\n0072,Honey Cashews,8.99\n0073,Gift Box,1.99\n");
        foreach ((string name, string text) in files)
        {
            File.WriteAllText(Path.Combine(site, name), text);
        }

        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc")).Design();
        design.Start(null);
        design.ProductsPath = "list.csv";
        return design;
    }

    /// <summary>The two stores, sharing one table of facts, with north on screen.</summary>
    private static DesignerViewModel TwoStores(TempFolder temp, Action<string>? change = null)
    {
        var running = new RunningStation(temp);
        change?.Invoke(running.Site);
        DesignerViewModel design = TestStation.Own(temp.File("desk"), Path.Combine(running.Site, "gumption.jsonc"), new LocalSettings { Station = "north" }).Design();
        design.Start(null);
        return design;
    }

    private static FactsSpec Facts(DesignerViewModel design) => design.SelectedStation!.Products.Facts!;

    private static PartEntry Part(DesignerViewModel design) => design.Part[nameof(StationPart.Facts)];

    private static string Ingredients(DesignerViewModel design, string code) => design.Products.Single(p => p.Code == code).Get("ingredients");

    /// <summary>From no facts to ingredients on the label, with nothing written by hand.</summary>
    [Fact]
    public async Task AFileOfFactsIsChosenMatchedAndReadOnTheScreen()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Shop(temp, ("facts.csv", "item no,ingredients,allergens,approval\n0071,Almonds.,Contains: Almonds.,yes\n0072,Cashews.,Contains: Cashews.,\n"));
        Assert.False(design.HasFacts);
        Assert.Equal("None.", Part(design).Summary);
        Assert.Empty(design.FactsNote);

        design.ChooseFacts(Path.Combine(design.Config!.BaseDirectory, "facts.csv"));
        Assert.Equal("facts.csv", design.FactsPath);

        // One row for each product, so nothing says which is in use, and every row is.
        Assert.Null(Facts(design).StatusColumn);
        Assert.False(design.HasFactsStatus);
        Assert.Equal(["item no", "ingredients", "allergens", "approval"], design.FactsHeader);
        Assert.Equal(("Choose the column that names the product: the facts have none called \"product\".", NoticeKind.Waiting), (design.FactsNote, design.FactsKind));
        Assert.Equal((design.FactsNote, string.Empty), (design.FactsFileNote, design.FactsLinkNote)); // beside the file, which it is about
        Assert.Equal(("to finish", "facts.csv: not all chosen yet."), (Part(design).Note, Part(design).Summary));

        // They are there to choose from before any product has found its row.
        Assert.Contains("facts.ingredients", design.ListColumns);

        // The columns that hold the same numbers are offered, and used only when one is pressed.
        FactsMatchOffer offer = Assert.Single(design.FactsOffers);
        Assert.Equal(("item no", "itemNumber", 2, 3), (offer.Pair.Facts, offer.Pair.List, offer.Pair.Matched, offer.Pair.Of));
        Assert.Equal("Found by what is in them: \"item no\" in the facts and \"itemNumber\" in the product list match for 2 of 3 products.", design.FactsOffered);
        Assert.Equal(("Match item no to itemNumber", "Match by code"), (offer.Use, new FactsMatchOffer(new("code", "Code", 1, 1)).Use));
        design.UseFactsMatchCommand.Execute(offer);
        Assert.Equal(("item no", "itemNumber"), (design.FactsProductColumn, design.FactsListColumn));
        Assert.Empty(design.FactsOffers);
        Assert.Empty(design.FactsOffered);
        Assert.Equal(("2 of 3 products have facts. Without: 0073 (the facts table has no current row for 0073).", NoticeKind.Caution), (design.FactsNote, design.FactsKind));
        Assert.Equal((string.Empty, design.FactsNote), (design.FactsFileNote, design.FactsLinkNote)); // and now beside the link
        Assert.Equal(("to check", "facts.csv: for 2 of 3 products."), (Part(design).Note, Part(design).Summary));

        // Their own columns are read into the fields nothing gives, but never the one that stops labels.
        Assert.Equal("The designs read ingredients and allergens, which nothing gives yet, and the facts have columns of those names.", design.FactsFields);
        Assert.Empty(Ingredients(design, "0071"));
        design.ReadFactsFieldsCommand.Execute(null);
        Assert.Equal("Almonds.", Ingredients(design, "0071"));
        Assert.Equal("Contains: Cashews.", design.Products.Single(p => p.Code == "0072").Get("allergens"));
        Assert.False(design.HasFactsFields);
        Assert.DoesNotContain("approval", design.SelectedStation!.Products.Columns.Keys);
        Assert.True(design.Part[nameof(StationPart.Columns)].IsOpen);
        Assert.Equal(StationSection.List, design.Section);

        await design.SaveCommand.ExecuteAsync(null);
        Assert.False(design.IsDirty, design.Status);
        FactsSpec saved = ConfigLoader.Load(Path.Combine(design.Config.BaseDirectory, "gumption.jsonc")).Config!.Stations[0].Products.Facts!;
        Assert.Equal(("facts.csv", "item no", "itemNumber", null, null), (saved.Table, saved.KeyColumn, saved.ProductColumn, saved.StatusColumn, saved.Keys));
    }

    [Fact]
    public void AStationThatGoesByALinkingFileChoosesItsStoreFromTheOnesInIt()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = TwoStores(temp);
        Assert.True(design.LinksByFile);
        Assert.Equal(DesignerViewModel.ByLinkingFile, design.FactsLink);
        Assert.Equal(["north", "south"], design.Stores);
        Assert.Equal(["current", "superseded"], design.FactsStatuses);
        Assert.Equal(("facts/keys.csv", "site", "code", "product", "north"), (design.KeysPath, design.KeysStoreColumn, design.KeysItemColumn, design.KeysProductColumn, design.FactsStore));
        Assert.Equal("4 of 5 products have facts. Without: 100003 (no facts mapping for this code).", design.FactsNote);
        Assert.Empty(design.FactsOffers);
        Assert.False(Part(design).IsOpen); // some have none on purpose, which is not something to do

        design.FactsStore = "south";
        Assert.Equal("2 of 5 products have facts. Without: 100003, 100004 and 100005 (no facts mapping for this code).", design.FactsNote);

        design.FactsStore = " ";
        Assert.Null(Facts(design).Site);
        Assert.Equal(("Choose which store this is.", NoticeKind.Waiting), (design.FactsNote, design.FactsKind));
        Assert.Contains(Part(design).Problems, p => p.Blocks && p.Text.Contains("a keys file needs this station's store", StringComparison.Ordinal));
        Assert.Equal(("1 problem", NoticeKind.Problem), (Part(design).Note, Part(design).NoteKind));
    }

    /// <summary>A linking file can head its columns any way, each chosen here.</summary>
    [Fact]
    public void ALinkingFilesColumnsAreChosenByTheirNames()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = TwoStores(temp, site => File.WriteAllText(Path.Combine(site, "facts", "keys.csv"), "shop,item,makes\nnorth,100001,almonds\nnorth,100002,cashews\n"));
        Assert.Equal(("Choose the linking file's columns: it has none called \"site\", \"code\" and \"product\".", NoticeKind.Waiting), (design.FactsNote, design.FactsKind));
        Assert.Empty(design.Stores);
        Assert.Equal(["shop", "item", "makes"], design.KeysHeader);

        design.KeysStoreColumn = "shop";
        Assert.Equal(["north"], design.Stores);
        Assert.Equal("Choose the linking file's columns: it has none called \"code\" and \"product\".", design.FactsNote);
        design.KeysItemColumn = "item";
        design.KeysProductColumn = "makes";
        Assert.StartsWith("2 of 5 products have facts.", design.FactsNote, StringComparison.Ordinal);

        // A name that is the usual one is not written, and one left blank is no choice.
        design.KeysStoreColumn = "site";
        Assert.Equal(["code", "product"], Facts(design).KeysColumns.Keys.Order());
        design.KeysItemColumn = "";
        Assert.Equal("item", design.KeysItemColumn);
    }

    [Fact]
    public void WhatWasSetComesBackWithTheFileOrTheLinkTakenOut()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = TwoStores(temp);
        string before = StationStore.Serialize(design.SelectedStation!);

        design.FactsPath = "";
        Assert.Null(design.SelectedStation!.Products.Facts);
        Assert.Equal("None.", Part(design).Summary);
        Assert.Contains(design.Problems, p => p.Part == StationPart.Columns && p.Text.Contains("facts.ingredients", StringComparison.Ordinal));
        design.FactsPath = "facts/products.csv";
        Assert.Equal(before, StationStore.Serialize(design.SelectedStation));

        design.FactsLink = DesignerViewModel.ByListColumn;
        Assert.True(design.LinksByColumn);
        Assert.Null(Facts(design).Keys);
        Assert.Equal(("Choose the column of the product list that matches: it has none called \"product\".", NoticeKind.Waiting), (design.FactsNote, design.FactsKind));
        design.FactsLink = DesignerViewModel.ByLinkingFile;
        Assert.Equal(before, StationStore.Serialize(design.SelectedStation));
        Assert.Contains("4 of 5", design.FactsNote, StringComparison.Ordinal);
    }

    /// <summary>A linking file can be wanted before it is chosen, and the station's file has nothing of it until then.</summary>
    [Fact]
    public void ALinkingFileIsAskedForUntilOneIsChosen()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Shop(temp,
            ("facts.csv", "product,ingredients\nalmonds,Almonds.\ncashews,Cashews.\n"), ("links.csv", "site,code,product\nours,0071,almonds\nours,0072,cashews\n"));
        design.FactsPath = "facts.csv";
        string file = StationStore.Serialize(design.SelectedStation!);
        design.FactsLink = DesignerViewModel.ByLinkingFile;
        Assert.Equal(file, StationStore.Serialize(design.SelectedStation!));
        Assert.True(design.LinksByFile);
        Assert.Equal(("Choose the linking file.", NoticeKind.Waiting), (design.FactsNote, design.FactsKind));
        Assert.Equal("to finish", Part(design).Note);

        design.ChooseKeys(Path.Combine(design.Config!.BaseDirectory, "links.csv"));
        Assert.Equal("Choose which store this is.", design.FactsNote);
        design.FactsStore = design.Stores.Single();
        Assert.StartsWith("2 of 3 products have facts.", design.FactsNote, StringComparison.Ordinal);

    }

    /// <summary>Cleared, it is still a linking file that is wanted, until a column of the list is chosen in its place.</summary>
    [Fact]
    public void ALinkingFileClearedIsAskedForAgain()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = TwoStores(temp);
        design.KeysPath = "";
        Assert.Null(Facts(design).Keys);
        Assert.True(design.LinksByFile);
        Assert.Equal("Choose the linking file.", design.FactsNote);
        design.FactsLink = DesignerViewModel.ByListColumn;
        Assert.True(design.LinksByColumn);
    }

    /// <summary>A list's column that is there and empty gives nothing, so the facts are offered for it; one that gives some of it is left as it is.</summary>
    [Fact]
    public void AFieldTheListGivesSomeOfIsNotTakenFromIt()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Shop(temp, ("facts.csv", "itemNumber,ingredients,allergens\n0071,Almonds.,None.\n"),
            ("list.csv", "itemNumber,name,ingredients,allergens\n0071,Roasted Almonds,,\n0072,Honey Cashews,Cashews.,\n"));
        design.FactsPath = "facts.csv";
        design.UseFactsMatchCommand.Execute(design.FactsOffers.First());
        Assert.Equal("The designs read allergens, which nothing gives yet, and the facts have a column of that name.", design.FactsFields);
        design.ReadFactsFieldsCommand.Execute(null);
        Assert.Equal("facts.allergens", design.SelectedStation!.Products.Columns["allergens"]);
        Assert.Equal("Cashews.", Ingredients(design, "0072"));
    }

    /// <summary>A list with a "product" column goes by it, whatever the linking file says, and the screen says so, and can change it.</summary>
    [Fact]
    public void AListWithTheProductColumnShowsThatItGoesByIt()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = TwoStores(temp, site =>
        {
            string list = Path.Combine(site, "items", "north.csv");
            string[] lines = File.ReadAllLines(list);
            File.WriteAllLines(list, lines.Select((l, i) => i == 0 ? "product," + l : "Name," + l));
        });
        Assert.Equal(DesignerViewModel.ByListColumn, design.FactsLink);
        Assert.StartsWith("0 of 5 products have facts. Without: 100001, 100002, 100003, 100004 and 100005 (the facts table has no current row for Name).", design.FactsNote, StringComparison.Ordinal);

        design.FactsLink = DesignerViewModel.ByLinkingFile;
        Assert.Null(Facts(design).ProductColumn);
        Assert.Equal("facts/keys.csv", design.KeysPath);
        Assert.StartsWith("4 of 5 products have facts.", design.FactsNote, StringComparison.Ordinal);

        design.FactsLink = DesignerViewModel.ByListColumn;
        Assert.Equal("product", design.FactsListColumn);
    }

    [Fact]
    public void WhichRowsAreInUseIsChosenFromWhatTheColumnSays()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Shop(temp, ("facts.csv", "itemNumber,state,ingredients\n0071,live,Almonds.\n0071,old,Almond.\n0072,live,Cashews.\n"));
        design.FactsPath = "facts.csv";
        design.FactsProductColumn = "itemNumber";
        design.FactsListColumn = "itemNumber";
        design.ReadFactsFieldsCommand.Execute(null);

        // With nothing to tell the old row by, the first is read, and that is said.
        Assert.EndsWith("(the facts table has no current row for 0073). 0071 has more than one row in use in the facts, and the first is read.", design.FactsNote, StringComparison.Ordinal);

        design.FactsStatusColumn = "state";
        Assert.Equal(["live", "old"], design.FactsStatuses);
        Assert.StartsWith("0 of 3 products have facts.", design.FactsNote, StringComparison.Ordinal);
        design.FactsInUse = "old";
        Assert.Equal("Almond.", Ingredients(design, "0071"));
        design.FactsInUse = "live";
        Assert.Equal("Almonds.", Ingredients(design, "0071"));
        Assert.EndsWith("for 0073).", design.FactsNote, StringComparison.Ordinal);
        design.FactsInUse = " ";
        Assert.Equal("live", design.FactsInUse);

        design.FactsStatusColumn = "";
        Assert.Null(Facts(design).StatusColumn);
        Assert.Empty(design.FactsStatuses);
    }

    /// <summary>A file just chosen sets the status aside when it has none; one that loses it later is said, since old rows would print.</summary>
    [Fact]
    public void AStatusColumnThatGoesMissingIsSaidAndNotPassedOver()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = TwoStores(temp);
        string facts = Path.Combine(design.Config!.BaseDirectory, "facts", "products.csv");
        File.WriteAllText(facts, File.ReadAllText(facts).Replace("status", "state", StringComparison.Ordinal));
        design = TestStation.Own(temp.File("desk"), Path.Combine(design.Config.BaseDirectory, "gumption.jsonc"), new LocalSettings { Station = "north" }).Design();
        design.Start(null);
        Assert.Equal("status", Facts(design).StatusColumn);
        Assert.Equal(("Choose the column that says a row is in use, or leave it empty: the facts have none called \"status\".", NoticeKind.Waiting), (design.FactsNote, design.FactsKind));
        Assert.True(Part(design).IsOpen);

        // Chosen again, it is a file like any other just chosen.
        design.FactsPath = "facts\\products.csv";
        Assert.Null(Facts(design).StatusColumn);
    }

    [Fact]
    public void AWorkbooksSheetsAreChosenAndForgottenWithTheFile()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Shop(temp, ("facts.csv", "product,ingredients\nalmonds,Almonds.\n"));
        string site = design.Config!.BaseDirectory;
        new TestWorkbook().Sheet("Notes", ["Ask Sam"]).Sheet("Facts", [["itemNumber", "ingredients"], ["0071", "Almonds."]])
            .Sheet("Links", [["site", "code", "product"], ["ours", "0072", "0071"]]).Save(Path.Combine(site, "book.xlsx"));

        design.FactsPath = "book.xlsx";
        Assert.True(design.FactsIsWorkbook);
        Assert.False(design.FactsIsText);
        Assert.Equal(["Notes", "Facts", "Links"], design.FactsSheets);
        Assert.Null(design.FactsSheet);
        Assert.Equal(("Choose the sheet with the facts.", NoticeKind.Waiting), (design.FactsNote, design.FactsKind));

        design.FactsSheet = "Facts";
        Assert.Null(Facts(design).StatusColumn);
        design.UseFactsMatchCommand.Execute(Assert.Single(design.FactsOffers));
        Assert.StartsWith("1 of 3 products have facts.", design.FactsNote, StringComparison.Ordinal);

        design.FactsLink = DesignerViewModel.ByLinkingFile;
        design.KeysPath = "book.xlsx";
        Assert.Equal("Choose the sheet with the links.", design.FactsNote);
        design.KeysSheet = "Links";
        design.FactsStore = "ours";
        Assert.Contains("Without: 0071 and 0073 (no facts mapping for this code).", design.FactsNote, StringComparison.Ordinal);

        // Another sheet is another table, which may have no such column either.
        design.FactsStatusColumn = "ingredients";
        design.FactsSheet = "Links";
        Assert.Null(Facts(design).StatusColumn);

        design.FactsPath = "facts.csv";
        Assert.Null(Facts(design).Sheet);
        Assert.Empty(design.FactsSheets);
        Assert.Equal("Links", Facts(design).KeysSheet);
        Assert.True(design.FactsIsText);
        design.KeysPath = "other.xlsx";
        Assert.Null(Facts(design).KeysSheet);
    }

    /// <summary>Once every product has its facts there is nothing to look at.</summary>
    [Fact]
    public void WithFactsForEveryProductItSaysSoAndNothingIsToCheck()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Shop(temp, ("facts.csv", "product,ingredients\n0071,Almonds.\n0072,Cashews.\n0073,Ribbon.\n"));
        design.FactsPath = "facts.csv";
        design.FactsListColumn = "itemNumber";
        Assert.Equal(("All 3 products of the station have facts.", NoticeKind.Good), (design.FactsNote, design.FactsKind));
        Assert.Equal((string.Empty, "facts.csv: for 3 of 3 products."), (Part(design).Note, Part(design).Summary));

        Assert.True(design.HasFactsFields);

        // With no list read there is nothing to count, or to say nothing gives.
        design.ProductsPath = string.Empty;
        Assert.False(design.HasFactsFields);
        Assert.Equal(("Once the station's product list is read, how many of its products have facts is said here.", NoticeKind.None), (design.FactsNote, design.FactsKind));
        Assert.Equal("facts.csv.", Part(design).Summary);
    }

    /// <summary>What no screen sets is said on it, so a row it leaves out is no riddle.</summary>
    [Fact]
    public void WhatIsSetInTheFileAloneIsSaid()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = TwoStores(temp);
        Assert.Empty(design.FactsAlso);
        Facts(design).Include["label"] = "^house$";
        Facts(design).Expect["label"] = "^house$";
                Facts(design).Encoding = "windows-1252";
        design.SelectedStation = design.Stations.Single(s => s.Id == "south");
        design.SelectedStation = design.Stations.Single(s => s.Id == "north");
        Assert.Equal("Set in the station's file: only rows whose label matches ^house$ are used; a product whose label does not match ^house$ is marked to check.", design.FactsAlso);
        Assert.Equal(["utf-8", "windows-1252"], design.FactsEncodings);
        design.FactsEncoding = "utf-8";
        Assert.Equal("utf-8", Facts(design).Encoding);
    }

    /// <summary>A filter of the list's that is no pattern stops the list, and not the window that matches the facts to it.</summary>
    [Fact]
    public void AFilterThatIsNoPatternIsSaidWhereItIs()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Shop(temp, ("facts.csv", "sku,ingredients\n0071,Almonds.\n0072,Cashews.\n"));
        design.FactsPath = "facts.csv";
        Assert.Single(design.FactsOffers);

        design.SelectedStation!.Products.Include["name"] = "(";
        design.FactsEncoding = "windows-1252"; // any change, to show it all again
        Assert.DoesNotContain(design.Products, p => p.Code == "0071");
        Assert.Empty(design.FactsOffers);
        Assert.Contains(design.Problems, p => p.Part == StationPart.RowsRead && p.Blocks);
    }

    /// <summary>A file on another computer is read away from the screen, and one that cannot be is said, and left as it is set.</summary>
    [Fact]
    public void FactsOnAnotherComputerAreNotWaitedFor() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Shop(temp, ("facts.csv", "product,ingredients\nalmonds,Almonds.\n"));
        design.FactsPath = @"\\localhost\gumption-test-no-such-share\facts.csv";
        Assert.Equal(("Reading the facts...", NoticeKind.None), (design.FactsNote, design.FactsKind));
        Assert.EndsWith("facts.csv: being read.", Part(design).Summary, StringComparison.Ordinal);
        Assert.False(Part(design).HasToDo);

        await design.FactsBeingRead;
        await design.ListBeingRead;
        Assert.StartsWith("The facts cannot be read here: ", design.FactsNote, StringComparison.Ordinal);
        Assert.Equal(NoticeKind.Caution, design.FactsKind);
        Assert.EndsWith("facts.csv: not read here.", Part(design).Summary, StringComparison.Ordinal);
        Assert.Equal("status", Facts(design).StatusColumn); // not known to be missing

        // Another file chosen before the first is read: what comes of the first is not shown as the other's.
        design.FactsPath = @"\\localhost\gumption-test-no-such-share\other.csv";
        Task first = design.FactsBeingRead;
        design.FactsPath = "facts.csv";
        Assert.Null(Facts(design).StatusColumn);
        string said = design.FactsNote;
        await first;
        Assert.Equal(["product", "ingredients"], design.FactsHeader);
        design.FactsInUse = "now"; // shows it all again
        Assert.Equal(said, design.FactsNote);
    });
}
