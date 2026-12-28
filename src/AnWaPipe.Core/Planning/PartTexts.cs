using AnWaPipe.Core.Localization;
using AnWaPipe.Core.Parts;

namespace AnWaPipe.Core.Planning;

/// <summary>Descriptions of parts for the parts list, in the language of the application.</summary>
public static class PartTexts
{
    public static string Describe(Fitting fitting) => L.T(fitting.Name);

    public static string Describe(Pipe pipe, CutLength length) => $"{L.T(pipe.Name)}, L = {length.Cut.ToString("0.#", L.Culture)} mm";
}
