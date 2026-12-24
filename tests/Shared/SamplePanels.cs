using Gumption.Nutrition;

namespace Gumption.Tests;

// What both test projects draw a Nutrition Facts panel from, compiled into each as the rest
// of tests/Shared is.

internal static class SamplePanels
{
    /// <summary>
    /// A standard vertical panel, made up, listing every nutrient the standard display requires.
    /// A new one each time, for a test to change.
    /// </summary>
    public static NutritionPanel Standard()
    {
        var panel = new NutritionPanel
        {
            Format = NutritionPanel.CurrentFormat,
            Display = PanelDisplays.Standard,
            Heading = "Nutrition Facts",
            Servings = "About 6 servings per container",
            ServingSize = new PanelPair { Label = "Serving size", Amount = "1/4 cup (30g)" },
            AmountPerServing = "Amount per serving",
            Calories = new PanelCalories { Label = "Calories", Amount = "170" },
            DailyValueHeading = "% Daily Value*",
            Nutrients =
            [
                new PanelRow { Name = "Total Fat", Amount = "13g", DailyValue = "17%" },
                new PanelRow { Name = "Saturated Fat", Amount = "1.5g", DailyValue = "8%", Level = 1 },
                new PanelRow { Name = "Trans Fat", Amount = "0g", Level = 1 },
                new PanelRow { Name = "Cholesterol", Amount = "0mg", DailyValue = "0%" },
                new PanelRow { Name = "Sodium", Amount = "95mg", DailyValue = "4%" },
                new PanelRow { Name = "Total Carbohydrate", Amount = "7g", DailyValue = "3%" },
                new PanelRow { Name = "Dietary Fiber", Amount = "3g", DailyValue = "11%", Level = 1 },
                new PanelRow { Name = "Total Sugars", Amount = "1g", Level = 1 },
                new PanelRow { Name = "Includes 0g Added Sugars", DailyValue = "0%", Level = 2 },
                new PanelRow { Name = "Protein", Amount = "6g" },
            ],
            VitaminsAndMinerals =
            [
                new PanelRow { Name = "Vitamin D", Amount = "0mcg", DailyValue = "0%" },
                new PanelRow { Name = "Calcium", Amount = "70mg", DailyValue = "6%" },
                new PanelRow { Name = "Iron", Amount = "1.1mg", DailyValue = "6%" },
                new PanelRow { Name = "Potassium", Amount = "210mg", DailyValue = "4%" },
            ],
            Footnote = "*The % Daily Value (DV) tells you how much a nutrient in a serving of food contributes to a daily diet. 2,000 calories a day is used for general nutrition advice.",
        };
        return panel;
    }
}
