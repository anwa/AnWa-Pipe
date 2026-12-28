using System.Windows;

using AnWaPipe.Core.Parts;

using AnWaSoft.Design.Wpf.Controls;
using AnWaSoft.Design.Wpf.Status;

namespace AnWaPipe.Windows;

/// <summary>Takes over parts and devices into the library of the user and tells what happened.</summary>
internal static class LibraryImport
{
    /// <summary>Adds the parts and devices of a file; asks before it replaces own ones.</summary>
    /// <returns>Id of the first one that was added, or null.</returns>
    public static string? Import(Window? owner, LibraryFile file)
    {
        var app = (App)Application.Current;
        bool replace = app.Catalog.Knows(file) && MessageDialog.Confirm(
            owner,
            L.T("The file contains parts or devices that are already in your library. Without replacing, they are left out."),
            L.T("Replace your own parts and devices?"),
            L.T("Replace"),
            L.T("Leave out"),
            StatusKind.Warning);
        (UserCatalog catalog, int added, IReadOnlyList<PartProblem> left) = app.Catalog.Import(app.ShopLibrary!, file, replace);
        if (added > 0 && !Save(owner, catalog))
        {
            return null;
        }

        string details = string.Concat(left.Select(p => $"{Environment.NewLine}{p.PartId}: {L.T(p.Message)}"));
        MessageDialog.Show(owner, L.F($"Added: {added}. Left out: {left.Count}.") + details, L.T("Import"), left.Count > 0 ? StatusKind.Warning : StatusKind.Neutral, L.T("OK"));
        return (file.Devices ?? []).Select(d => d.Id).Concat((file.Parts ?? []).Select(p => p.Id)).FirstOrDefault(id => left.All(l => l.PartId != id));
    }

    public static bool Save(Window? owner, UserCatalog catalog)
    {
        try
        {
            ((App)Application.Current).Update(catalog);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            MessageDialog.Show(owner, exception.Message, L.T("The library could not be saved"), StatusKind.Error, L.T("OK"));
            return false;
        }
    }
}
