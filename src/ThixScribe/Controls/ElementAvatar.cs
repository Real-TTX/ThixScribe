using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using MatDesktop;
using ThixScribe.Core.Infrastructure;

namespace ThixScribe.Controls;

/// <summary>
/// The face of an element of the world (a character, a place …) in a list or a form: a rounded square with its picture, or – without one –
/// its initials on a soft fill of its palette colour (<see cref="DataColors.Soft"/>). Follows light and dark.
/// </summary>
public sealed class ElementAvatar : Border
{
    private readonly TextBlock _initials = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold };
    private readonly MatIcon _icon = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
    private readonly Image _image = new() { Stretch = Stretch.UniformToFill, IsVisible = false };
    private byte[]? _picture;
    private int _colorIndex;

    public ElementAvatar(double size = 44)
    {
        Width = size;
        Height = size;
        CornerRadius = new CornerRadius(Math.Round(size * 0.24));
        ClipToBounds = true;
        _initials.FontSize = Math.Max(11, Math.Round(size * 0.36));
        _initials.Use(TextBlock.ForegroundProperty, "Mat.Text");
        _icon.Size = Math.Round(size * 0.4);
        _icon.Use(MatIcon.ForegroundProperty, "Mat.TextMuted");
        Child = new Panel { Children = { _initials, _icon, _image } };
        ActualThemeVariantChanged += (_, _) => ApplyFill();
        ApplyFill();
    }

    /// <summary>Whether a picture is shown (otherwise the initials).</summary>
    public bool HasPicture => _image.IsVisible;

    /// <summary>The initials shown when there is no picture.</summary>
    public string Initials => _initials.Text ?? "";

    /// <summary>
    /// Shows an element: its picture (PNG bytes) when it has one, else its initials on its colour – or, while the name has no letter yet (a new
    /// element), <paramref name="icon"/> (the icon of its kind) when given.
    /// </summary>
    public void Show(string name, int colorIndex, byte[]? picture, string? icon = null)
    {
        _colorIndex = colorIndex;
        _initials.Text = InitialsOf(name);
        if (!ReferenceEquals(picture, _picture))
        {
            // decoded only when the picture changes (not for every letter typed into the name of the form)
            _picture = picture;
            (_image.Source as IDisposable)?.Dispose();
            _image.Source = picture is null ? null : Decode(picture, (int)Math.Ceiling(Width * 2));
        }

        var bitmap = _image.Source;
        _image.IsVisible = bitmap is not null;
        var useIcon = bitmap is null && icon is not null && _initials.Text == "?";
        _icon.Icon = icon;
        _icon.IsVisible = useIcon;
        _initials.IsVisible = bitmap is null && !useIcon;
        ApplyFill();
    }

    /// <summary>"Mara Jensen" → "MJ", "Oles Logbuch" → "OL", "Watt" → "W"; "?" without a letter.</summary>
    public static string InitialsOf(string name)
    {
        var letters = name.Split([' ', '-', '_', '/'], StringSplitOptions.RemoveEmptyEntries)
            .Select(word => word.FirstOrDefault(char.IsLetterOrDigit))
            .Where(letter => letter != default)
            .ToList();
        if (letters.Count == 0)
        {
            return "?";
        }

        var initials = letters.Count == 1 ? $"{letters[0]}" : $"{letters[0]}{letters[^1]}";
        return initials.ToUpper(System.Globalization.CultureInfo.CurrentCulture);
    }

    private void ApplyFill() => Background = DataColors.Soft(_colorIndex, ActualThemeVariant == ThemeVariant.Dark);

    private static Bitmap? Decode(byte[] png, int width)
    {
        try
        {
            using var stream = new MemoryStream(png);
            return Bitmap.DecodeToWidth(stream, Math.Max(16, width), BitmapInterpolationMode.HighQuality);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or IOException or NotSupportedException)
        {
            Log.Warning($"A picture of an element could not be read: {exception.Message}");
            return null;
        }
    }
}
