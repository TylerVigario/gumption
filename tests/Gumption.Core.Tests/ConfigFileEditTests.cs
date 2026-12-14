using System.Text;
using Gumption.Configuration;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// The one change Gumption makes to <c>gumption.jsonc</c> (D14): a station taken out, with
/// the comments inside it and directly above it, and every other byte as it was.
/// </summary>
public sealed class ConfigFileEditTests
{
    private const string Three = """
        // A site's own notes about its stations.
        {
          "defaultStation": "north",
          "designFolder": "designs",

          // Each store's station.
          "stations": [
            // The north store, by the door.
            {
              "id": "north",
              "name": "North Store",
              "template": "standard",
              // Its own design for code B.
              "templateCodes": { "B": "small-footer" },
              "printer": { "dpi": 305 },
              "products": { "path": "items/north.csv" }
            }, // north ends here

            // Not about any one station.

            // The middle store.
            {
              "id": "middle",
              "name": "Middle Store",
              "template": "standard",
              "printer": {},
              "products": { "path": "items/middle.csv" },
              "values": { "packedBy": "Packed by } { , the Middle Store" } // a brace in a string
            },
            /* The south store,
               on two lines. */
            {
              "id": "south",
              "name": "South Store",
              "template": "standard",
              "printer": {},
              "products": { "path": "items/south.csv" }
            }
          ],

          // After the stations.
          "settingsPin": null
        }

        """;

    [Fact]
    public void TheFirstStationGoesWithItsCommentsAndItsComma()
    {
        Assert.Equal("""
            // A site's own notes about its stations.
            {
              "defaultStation": "north",
              "designFolder": "designs",

              // Each store's station.
              "stations": [

                // Not about any one station.

                // The middle store.
                {
                  "id": "middle",
                  "name": "Middle Store",
                  "template": "standard",
                  "printer": {},
                  "products": { "path": "items/middle.csv" },
                  "values": { "packedBy": "Packed by } { , the Middle Store" } // a brace in a string
                },
                /* The south store,
                   on two lines. */
                {
                  "id": "south",
                  "name": "South Store",
                  "template": "standard",
                  "printer": {},
                  "products": { "path": "items/south.csv" }
                }
              ],

              // After the stations.
              "settingsPin": null
            }

            """, Remove(Three, "north"));
    }

    [Fact]
    public void AStationInTheMiddleGoesWithTheCommentDirectlyAboveItButNotOneAfterABlankLine()
    {
        Assert.Equal("""
            // A site's own notes about its stations.
            {
              "defaultStation": "north",
              "designFolder": "designs",

              // Each store's station.
              "stations": [
                // The north store, by the door.
                {
                  "id": "north",
                  "name": "North Store",
                  "template": "standard",
                  // Its own design for code B.
                  "templateCodes": { "B": "small-footer" },
                  "printer": { "dpi": 305 },
                  "products": { "path": "items/north.csv" }
                }, // north ends here

                // Not about any one station.

                /* The south store,
                   on two lines. */
                {
                  "id": "south",
                  "name": "South Store",
                  "template": "standard",
                  "printer": {},
                  "products": { "path": "items/south.csv" }
                }
              ],

              // After the stations.
              "settingsPin": null
            }

            """, Remove(Three, "Middle"));
    }

    [Fact]
    public void TheLastStationGoesWithItsBlockCommentAndTheCommaBeforeIt()
    {
        Assert.Equal("""
            // A site's own notes about its stations.
            {
              "defaultStation": "north",
              "designFolder": "designs",

              // Each store's station.
              "stations": [
                // The north store, by the door.
                {
                  "id": "north",
                  "name": "North Store",
                  "template": "standard",
                  // Its own design for code B.
                  "templateCodes": { "B": "small-footer" },
                  "printer": { "dpi": 305 },
                  "products": { "path": "items/north.csv" }
                }, // north ends here

                // Not about any one station.

                // The middle store.
                {
                  "id": "middle",
                  "name": "Middle Store",
                  "template": "standard",
                  "printer": {},
                  "products": { "path": "items/middle.csv" },
                  "values": { "packedBy": "Packed by } { , the Middle Store" } // a brace in a string
                }
              ],

              // After the stations.
              "settingsPin": null
            }

            """, Remove(Three, "south"));
    }

    [Fact]
    public void EveryStationGoneLeavesTheRestAsItWasWritten()
    {
        string left = Remove(Remove(Remove(Three, "middle"), "south"), "north");

        Assert.Equal("""
            // A site's own notes about its stations.
            {
              "defaultStation": "north",
              "designFolder": "designs",

              // Each store's station.
              "stations": [

                // Not about any one station.

              ],

              // After the stations.
              "settingsPin": null
            }

            """, left);
    }

    [Fact]
    public void TheStartersStationAsItWasBeforeStationFilesComesOutAlone()
    {
        string starter = """
            // Gumption's starter configuration.
            {
              "defaultStation": "station",
              "designFolder": "designs",

              // "updates": { "check": true, "checkHours": 24, "source": null },

              "stations": [
                {
                  "id": "station",
                  "name": "Label station",
                  "printer": {
                    // Until a printer is picked on the Settings screen, labels are saved as pictures.
                    "output": "auto",
                    "dpi": 203
                  },
                  "template": "product-4x6",
                  "products": { "path": "sample/products.csv" }
                }
              ]
            }

            """;

        Assert.Equal("""
            // Gumption's starter configuration.
            {
              "defaultStation": "station",
              "designFolder": "designs",

              // "updates": { "check": true, "checkHours": 24, "source": null },

              "stations": [
              ]
            }

            """, Remove(starter, "station"));
    }

    [Theory]
    [InlineData("a", """{ "stations": [ { "id": "b", "name": "B", "template": "t", "printer": {}, "products": { "path": "p" } } ] }""")]
    [InlineData("b", """{ "stations": [ { "id": "a", "name": "A", "template": "t", "printer": {}, "products": { "path": "p" } } ] }""")]
    public void StationsWrittenOnOneLineComeOutCleanly(string id, string expected)
    {
        const string oneLine = """{ "stations": [ { "id": "a", "name": "A", "template": "t", "printer": {}, "products": { "path": "p" } }, { "id": "b", "name": "B", "template": "t", "printer": {}, "products": { "path": "p" } } ] }""";

        Assert.Equal(expected, Remove(oneLine, id));
    }

    [Fact]
    public void LineEndsAndAByteOrderMarkStayAsTheyWere()
    {
        byte[] file = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(Three.ReplaceLineEndings("\r\n"))];

        byte[] after = ConfigFileEdit.RemoveStation(file, "middle");

        Assert.Equal([0xEF, 0xBB, 0xBF], after[..3]);
        Assert.Equal(Remove(Three, "middle").ReplaceLineEndings("\r\n"), Encoding.UTF8.GetString(after[3..]));
    }

    [Fact]
    public void AStationTheFileDoesNotHaveIsRefusedAndTheFileIsLeftAsItWas()
    {
        using var temp = new TempFolder();
        string path = temp.File("gumption.jsonc");
        File.WriteAllText(path, Three);

        InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => ConfigFileEdit.RemoveStation(path, "east"));

        Assert.Equal("the configuration has no station \"east\" to take out", refused.Message);
        Assert.Equal(Three, File.ReadAllText(path));
        Assert.Equal(["gumption.jsonc"], Directory.GetFiles(temp.Path).Select(Path.GetFileName));
    }

    [Fact]
    public void TheFileIsChangedInPlace()
    {
        using var temp = new TempFolder();
        string path = temp.File("gumption.jsonc");
        File.WriteAllText(path, Three);

        ConfigFileEdit.RemoveStation(path, "south");

        Assert.Equal(Remove(Three, "south"), File.ReadAllText(path));
        Assert.Equal(["gumption.jsonc"], Directory.GetFiles(temp.Path).Select(Path.GetFileName));
    }

    [Fact]
    public void AnEditThatChangedMoreThanTheStationOrLeftTheFileUnreadableIsRefused()
    {
        byte[] before = Encoding.UTF8.GetBytes(Three);
        string without = Remove(Three, "north");

        InvalidOperationException more = Assert.Throws<InvalidOperationException>(() => ConfigFileEdit.Check(
            before, Encoding.UTF8.GetBytes(without.Replace("\"designFolder\": \"designs\"", "\"designFolder\": \"elsewhere\"", StringComparison.Ordinal)), "north"));
        Assert.Equal("taking station \"north\" out would have changed more than the station; the configuration is left as it was", more.Message);

        Assert.Throws<InvalidOperationException>(() => ConfigFileEdit.Check(before, Encoding.UTF8.GetBytes(Three), "north"));

        InvalidOperationException unreadable = Assert.Throws<InvalidOperationException>(() => ConfigFileEdit.Check(
            before, Encoding.UTF8.GetBytes(without.Replace("\"stations\": [", "\"stations\": ", StringComparison.Ordinal)), "north"));
        Assert.StartsWith("taking station \"north\" out would leave the configuration unreadable", unreadable.Message, StringComparison.Ordinal);

        ConfigFileEdit.Check(before, Encoding.UTF8.GetBytes(without), "north");
    }

    private static string Remove(string text, string id) =>
        Encoding.UTF8.GetString(ConfigFileEdit.RemoveStation(Encoding.UTF8.GetBytes(text), id));
}
