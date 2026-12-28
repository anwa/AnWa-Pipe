using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;

namespace AnWaPipe.Core.Planning;

/// <summary>Descriptions of parts for the parts list, in the language of the application.</summary>
public static class PartTexts
{
    public static string Describe(Part part) => part.Name;

    public static string Describe(Part pipe, CutLength length) => $"{pipe.Name}, L = {length.Cut.ToString("0.#", L.Culture)} mm";
}
