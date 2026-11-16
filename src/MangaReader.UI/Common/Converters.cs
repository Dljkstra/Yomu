using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.UI;

namespace MangaReader.UI.Common;

/// <summary>Cadena a mayúsculas (línea de autor en fichas).</summary>
public class UpperConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
        => (value as string)?.ToUpperInvariant() ?? string.Empty;

    public object ConvertBack(object value, Type targetType, object parameter, string language)
        => throw new NotImplementedException();
}

/// <summary>
/// Limpia los marcadores &lt;b&gt;/&lt;/b&gt; del fragmento OCR de búsqueda para mostrarlo
/// como texto plano en la lista de resultados.
/// </summary>
public class SnippetCleanConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
        => (value as string)?.Replace("<b>", string.Empty).Replace("</b>", string.Empty) ?? string.Empty;

    public object ConvertBack(object value, Type targetType, object parameter, string language)
        => throw new NotImplementedException();
}

/// <summary>Visible cuando la cadena es null o vacía (placeholder de portada ausente).</summary>
public class NullOrEmptyToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
        => string.IsNullOrEmpty(value as string) ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, string language)
        => throw new NotImplementedException();
}

/// <summary>
/// Genera un degradado estable a partir del título (mismo título -> mismo color),
/// como fondo decorativo para los placeholders sin portada.
/// </summary>
public class TitleToCoverBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        string title = value as string ?? string.Empty;

        // FNV-1a: hash determinista entre ejecuciones (GetHashCode no lo es)
        uint hash = 2166136261;
        foreach (char c in title)
        {
            hash ^= char.ToLowerInvariant(c);
            hash *= 16777619;
        }
        double hue = hash % 360;

        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 1) };
        brush.GradientStops.Add(new GradientStop { Color = HslToColor(hue, 0.32, 0.20), Offset = 0 });
        brush.GradientStops.Add(new GradientStop { Color = HslToColor((hue + 40) % 360, 0.38, 0.10), Offset = 1 });
        return brush;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
        => throw new NotImplementedException();

    private static Color HslToColor(double h, double s, double l)
    {
        double c = (1 - Math.Abs(2 * l - 1)) * s;
        double x = c * (1 - Math.Abs((h / 60) % 2 - 1));
        double m = l - c / 2;
        (double r, double g, double b) = h switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x)
        };
        return Color.FromArgb(255,
            (byte)Math.Round((r + m) * 255),
            (byte)Math.Round((g + m) * 255),
            (byte)Math.Round((b + m) * 255));
    }
}

public class BoolToHeartConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is bool b && b)
        {
            return "\uEB52"; // Corazón relleno
        }
        return "\uEB51"; // Corazón contorno
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}

public class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is bool b && b)
        {
            return Visibility.Visible;
        }
        return Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}

public class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is bool b && b)
        {
            return Visibility.Collapsed;
        }
        return Visibility.Visible;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}

public class InverseBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is bool b)
        {
            return !b;
        }
        return true;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        if (value is bool b)
        {
            return !b;
        }
        return true;
    }
}

public class BoolToPauseTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is bool b && b)
        {
            return "Reanudar";
        }
        return "Pausar";
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}

public class PathToImageSourceConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object parameter, string language)
    {
        if (value is string path && !string.IsNullOrWhiteSpace(path))
        {
            try
            {
                if (System.IO.File.Exists(path))
                {
                    return new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri(path));
                }
                if (Uri.TryCreate(path, UriKind.Absolute, out var uri))
                {
                    return new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(uri);
                }
            }
            catch
            {
                return null;
            }
        }
        return null;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Portada "desenfocada" para el fondo del hero: se decodifica a muy baja resolución
/// y el estirado del Image produce un desenfoque suave sin necesidad de Win2D.
/// </summary>
public class BackdropBlurSourceConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object parameter, string language)
    {
        if (value is string path && !string.IsNullOrWhiteSpace(path)
            && !path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)
            && System.IO.File.Exists(path))
        {
            try
            {
                var bmp = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage { DecodePixelWidth = 28 };
                bmp.UriSource = new Uri(path);
                return bmp;
            }
            catch
            {
                return null;
            }
        }
        return null;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
        => throw new NotImplementedException();
}

/// <summary>
/// Convierte un DateTime? (LastRead) en una etiqueta relativa compacta estilo
/// "Hace 23m", "Ayer", "Hace 3 días", "Hace 2 sem". Nulo -> "Sin leer".
/// </summary>
public class LastReadToRelativeConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        bool isEs = Services.LocalizationService.Instance.IsSpanish;
        if (value is not DateTime dt) return isEs ? "Sin leer" : "Unread";

        var span = DateTime.Now - dt;
        if (span.TotalMinutes < 1) return isEs ? "Ahora mismo" : "Just now";
        if (span.TotalHours < 1) return isEs ? $"Hace {(int)span.TotalMinutes}m" : $"{(int)span.TotalMinutes}m ago";
        if (span.TotalDays < 1) return isEs ? $"Hace {(int)span.TotalHours}h" : $"{(int)span.TotalHours}h ago";
        if (span.TotalDays < 2) return isEs ? "Ayer" : "Yesterday";
        if (span.TotalDays < 7) return isEs ? $"Hace {(int)span.TotalDays} días" : $"{(int)span.TotalDays}d ago";
        if (span.TotalDays < 30) return isEs ? $"Hace {(int)(span.TotalDays / 7)} sem" : $"{(int)(span.TotalDays / 7)}w ago";
        if (span.TotalDays < 365) return isEs ? $"Hace {(int)(span.TotalDays / 30)} meses" : $"{(int)(span.TotalDays / 30)}mo ago";
        return isEs ? $"Hace {(int)(span.TotalDays / 365)} años" : $"{(int)(span.TotalDays / 365)}y ago";
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Convierte un FormatType en una etiqueta de badge legible para portadas.
/// </summary>
public class FormatToBadgeConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        bool isEs = Services.LocalizationService.Instance.IsSpanish;
        return value switch
        {
            Domain.Models.FormatType.Cbz => "CBZ",
            Domain.Models.FormatType.Cbr => "CBR",
            Domain.Models.FormatType.Cb7 => "CB7",
            Domain.Models.FormatType.Epub => "EPUB",
            Domain.Models.FormatType.Pdf => "PDF",
            Domain.Models.FormatType.ImageFolder => isEs ? "CARPETA" : "FOLDER",
            Domain.Models.FormatType.SingleImage => isEs ? "IMAGEN" : "IMAGE",
            _ => isEs ? "ARCHIVO" : "FILE"
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Devuelve Visibility.Visible cuando la cadena de entrada no está vacía.
/// </summary>
public class StringToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        return string.IsNullOrWhiteSpace(value as string) ? Visibility.Collapsed : Visibility.Visible;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Devuelve Visibility.Visible cuando un entero (por ejemplo un .Count) es mayor que cero.
/// </summary>
public class CountToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        return value is int count && count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Devuelve Visibility.Visible cuando un entero (por ejemplo un .Count) es cero (estado vacio).
/// </summary>
public class EmptyCountToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        return value is int count && count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}

/// <summary>
/// Convierte la clave de color de un resaltado (yellow|green|blue|pink) en una brocha.
/// Sin color (nota/cita pura) -> brocha transparente (el chip no se muestra).
/// </summary>
public class HighlightColorToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        Color color = (value as string) switch
        {
            "yellow" => Color.FromArgb(255, 255, 235, 59),
            "green" => Color.FromArgb(255, 129, 199, 132),
            "blue" => Color.FromArgb(255, 100, 181, 246),
            "pink" => Color.FromArgb(255, 244, 143, 177),
            _ => Color.FromArgb(0, 0, 0, 0)
        };
        return new SolidColorBrush(color);
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}
