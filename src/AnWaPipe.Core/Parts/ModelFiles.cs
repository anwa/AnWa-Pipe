namespace AnWaPipe.Core.Parts;

/// <summary>File names of the library meshes that are shipped next to the application.</summary>
public static class ModelFiles
{
    public static string FileName(Part part) => $"{part.Id}.stl";

    public static string ShippedPath(Part part) => Path.Combine(AppContext.BaseDirectory, "Data", "Models", FileName(part));
}
