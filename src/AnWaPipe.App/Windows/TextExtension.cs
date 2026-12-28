using System.Windows.Markup;

namespace AnWaPipe.Windows;

/// <summary>A text in the language of the application: <c>{w:Text 'Parts list'}</c>.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TextExtension(string english) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => L.T(english);
}
