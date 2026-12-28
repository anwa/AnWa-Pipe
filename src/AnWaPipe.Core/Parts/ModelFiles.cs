namespace AnWaPipe.Core.Parts;

/// <summary>File names of the library meshes that are shipped next to the application.</summary>
public static class ModelFiles
{
    public static string FileName(Fitting fitting) => $"{fitting.ArticleNumber}.stl";

    public static string ShippedPath(Fitting fitting) => Path.Combine(AppContext.BaseDirectory, "Data", "Models", FileName(fitting));
}
