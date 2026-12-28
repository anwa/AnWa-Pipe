using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

using AnWaPipe.Core.Parts;

using AnWaSoft.Design.Wpf.Controls;
using AnWaSoft.Design.Wpf.Status;

using MaterialDesignThemes.Wpf;

namespace AnWaPipe.Windows;

/// <summary>Dimensions of a part that the user measured on a sample.</summary>
public partial class MeasureWindow : ChromeWindow
{
    private readonly Part _shopPart;
    private readonly Dictionary<string, TextBox> _boxes = [];

    public MeasureWindow(Part part)
    {
        InitializeComponent();
        var app = (App)Application.Current;
        _shopPart = app.ShopLibrary![part.Id];
        PartName.Text = part.Name;
        IReadOnlyDictionary<string, double> measured = app.Catalog.Measurements.Of(part.Id);
        foreach (IGrouping<bool, KeyValuePair<string, Dimension>> group in _shopPart.Dimensions.GroupBy(d => Part.IsCutRelevant(d.Key)).OrderByDescending(g => g.Key))
        {
            Fields.Children.Add(new TextBlock
            {
                Text = group.Key ? L.T("Decide the cut lengths") : L.T("Other dimensions"),
                Style = (Style)FindResource("AnWaSoft.Text.SectionLabel"),
                Margin = new Thickness(0, 14, 0, 0)
            });
            foreach ((string name, Dimension dimension) in group)
            {
                var box = new TextBox { Margin = new Thickness(0, 8, 0, 0), Text = measured.TryGetValue(name, out double value) ? value.ToString("0.##", L.Culture) : string.Empty };
                string label = $"{DimensionTexts.Name(name)} ({PartDetails.Shop(dimension, name)})";
                HintAssist.SetHint(box, label);
                HintAssist.SetIsFloating(box, true);
                AutomationProperties.SetName(box, label);
                AutomationProperties.SetAutomationId(box, name);
                _boxes[name] = box;
                Fields.Children.Add(box);
            }
        }
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var measured = new Dictionary<string, double>();
        foreach ((string name, TextBox box) in _boxes.Where(b => !string.IsNullOrWhiteSpace(b.Value.Text)))
        {
            if (!double.TryParse(box.Text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double value) || value <= 0)
            {
                ShowError(L.F($"{box.Text} is not a number greater than zero."));
                box.Focus();
                return;
            }

            measured[name] = value;
        }

        try
        {
            PartLibrary.Measure(_shopPart, measured);
        }
        catch (PartDataException)
        {
            ShowError(L.T("These dimensions do not fit together. Check them."));
            return;
        }

        try
        {
            var app = (App)Application.Current;
            app.Update(app.Catalog with { Measurements = app.Catalog.Measurements.Set(_shopPart.Id, measured) });
            Close();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            MessageDialog.Show(this, exception.Message, L.T("The measured dimensions could not be saved"), StatusKind.Error, L.T("OK"));
        }
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorBanner.Visibility = Visibility.Visible;
    }
}
