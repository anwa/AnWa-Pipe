using System.Globalization;

using AnWaPipe.Core.Automation;
using AnWaPipe.Core.Localization;

namespace AnWaPipe.Core.Tests;

/// <summary>These tests change the language of the whole process, so no other test runs beside them.</summary>
[CollectionDefinition(nameof(LanguageTests), DisableParallelization = true)]
[Collection(nameof(LanguageTests))]
public sealed class LanguageTests : IDisposable
{
    private readonly CultureInfo _culture = CultureInfo.CurrentCulture;

    public void Dispose()
    {
        L.SetLanguage(L.German);
        CultureInfo.CurrentCulture = _culture;
    }

    /// <summary>The numbers follow the language of the program, not the settings of Windows.</summary>
    [Theory]
    [InlineData(L.English, "de-DE", "190.73 €", "10.1 m", "7.5 m³/h", "+21.07 €", "+0.2 m³/h")]
    [InlineData(L.German, "en-US", "190,73 €", "10,1 m", "7,5 m³/h", "+21,07 €", "+0,2 m³/h")]
    public void NumbersFollowTheLanguage(string language, string windows, string price, string length, string flow, string more, string faster)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(windows);
        L.SetLanguage(language);
        var balanced = new PlanFigures(190.73m, 60, 10.1, 7.5, 6.7, 0, 0);
        PlanFigures other = balanced with { Price = 211.80m, Flow = 7.7 };

        string text = balanced.ToText();
        string reason = PlanVariants.Reason(new PlanVariant(null!, other, [], [VariantMerit.MostFlow]), new PlanVariant(null!, balanced, [], [VariantMerit.Balanced]));

        Assert.Contains(price, text, StringComparison.Ordinal);
        Assert.Contains(length, text, StringComparison.Ordinal);
        Assert.Contains(flow, text, StringComparison.Ordinal);
        Assert.Contains(more, reason, StringComparison.Ordinal);
        Assert.Contains(faster, reason, StringComparison.Ordinal);
    }
}
