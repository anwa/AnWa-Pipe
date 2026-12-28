using System.Globalization;
using System.Windows;
using System.Windows.Controls;

using AnWaPipe.Core.Parts;
using AnWaPipe.Core.Rooms;

using AnWaSoft.Design.Wpf.Controls;
using AnWaSoft.Design.Wpf.Status;

namespace AnWaPipe.Windows;

/// <summary>Name, supplier and price of an own device before it is saved to the library.</summary>
public partial class DeviceWindow : ChromeWindow
{
    private readonly DeviceEntry _device;

    /// <param name="device">The own device to change, or a new one with an empty id.</param>
    public DeviceWindow(DeviceEntry device)
    {
        InitializeComponent();
        _device = device;
        DeviceName.Text = device.Name.ToString();
        Supplier.Text = device.Article?.Supplier ?? string.Empty;
        Number.Text = device.Article?.Number ?? string.Empty;
        Price.Text = device.Article?.Price?.ToString("0.00", L.Culture) ?? string.Empty;
        Link.Text = device.Article?.Url ?? string.Empty;
    }

    /// <summary>Id of the device after it was saved.</summary>
    public string? SavedId { get; private set; }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (Read() is not { } device)
        {
            return;
        }

        UserCatalog catalog = ((App)Application.Current).Catalog;
        string? previous = _device.Id.Length > 0 ? _device.Id : null;
        if (previous is null && catalog.Devices.FirstOrDefault(d => string.Equals(d.Name.ToString(), device.Name.ToString(), StringComparison.OrdinalIgnoreCase)) is { } known)
        {
            if (!MessageDialog.Confirm(this, L.T("The library already has an own device with this name."), L.F($"Replace {known.Name}?"), L.T("Replace"), L.T("Cancel"), StatusKind.Warning))
            {
                return;
            }

            previous = known.Id;
            device = device with { Id = known.Id };
        }

        try
        {
            if (LibraryImport.Save(this, catalog.Set(device, previous)))
            {
                SavedId = device.Id;
                Close();
            }
        }
        catch (PartDataException exception)
        {
            ShowError(L.T(exception.Message), null);
        }
    }

    private DeviceEntry? Read()
    {
        string name = DeviceName.Text.Trim();
        if (name.Length == 0)
        {
            ShowError(L.F($"{L.T("Name")} is missing."), DeviceName);
            return null;
        }

        string supplier = Supplier.Text.Trim();
        string number = Number.Text.Trim();
        string link = Link.Text.Trim();
        decimal? price = null;
        if (!string.IsNullOrWhiteSpace(Price.Text))
        {
            if (!decimal.TryParse(Price.Text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal value) || value is <= 0 or >= 1_000_000)
            {
                ShowError(L.F($"{L.T("Price in €")}: enter a number greater than zero."), Price);
                return null;
            }

            price = Math.Round(value, 2);
        }

        DeviceArticle? article = null;
        if (supplier.Length > 0 || number.Length > 0 || link.Length > 0 || price is not null)
        {
            if (supplier.Length == 0 || number.Length == 0)
            {
                ShowError(L.T("The supplier or the article number of the device is missing."), supplier.Length == 0 ? Supplier : Number);
                return null;
            }

            // The date stays while the price is the same.
            DateOnly? date = price is null ? null : price == _device.Article?.Price ? _device.Article.PriceDate : DateOnly.FromDateTime(DateTime.Today);
            article = new DeviceArticle(number, supplier, price, date, link.Length > 0 ? link : null);
        }

        return _device with
        {
            Id = _device.Id.Length > 0 ? _device.Id : number.Length > 0 ? $"{supplier} {number}" : name,
            Name = name == _device.Name.ToString() ? _device.Name : new LocalText(name, name),
            Article = article
        };
    }

    private void ShowError(string message, TextBox? box)
    {
        ErrorText.Text = message;
        ErrorBanner.Visibility = Visibility.Visible;
        box?.Focus();
    }
}
