using MangaReader.Domain.Models;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.UI;

namespace MangaReader.UI.Common;

/// <summary>
/// Controlador reutilizable para los carruseles Hero (FlipView + tira de miniaturas + auto-avance).
/// </summary>
public sealed class HeroSliderController
{
    private readonly FlipView _flipView;
    private readonly StackPanel _thumbnailsPanel;
    private readonly DispatcherTimer _timer;
    private readonly List<Border> _thumbBorders = new();
    private bool _autoAdvance = true;
    private int _itemCount;

    public HeroSliderController(FlipView flipView, StackPanel thumbnailsPanel)
    {
        _flipView = flipView;
        _thumbnailsPanel = thumbnailsPanel;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6.5) };
        _timer.Tick += (_, _) => Advance();
    }

    public void SetAutoAdvance(bool enabled) => _autoAdvance = enabled;

    public void OnSelectionChanged()
    {
        UpdateThumbHighlight();
        _timer.Stop();
        if (_itemCount > 1) _timer.Start();
    }

    public void Rebuild(IReadOnlyList<Book> items)
    {
        _timer.Stop();
        _thumbnailsPanel.Children.Clear();
        _thumbBorders.Clear();
        _itemCount = items.Count;

        if (_itemCount <= 1)
        {
            _thumbnailsPanel.Visibility = Visibility.Collapsed;
            return;
        }

        _thumbnailsPanel.Visibility = Visibility.Visible;
        for (int i = 0; i < items.Count; i++)
        {
            var book = items[i];
            var image = new Image
            {
                Stretch = Stretch.UniformToFill,
                Source = ToSource(book.CoverPath)
            };

            var thumb = new Border
            {
                Width = 52,
                Height = 70,
                CornerRadius = new CornerRadius(6),
                BorderThickness = new Thickness(2),
                BorderBrush = new SolidColorBrush(Colors.Transparent),
                Opacity = 0.55,
                Child = image,
                Tag = i
            };

            int captured = i;
            thumb.Tapped += (_, _) => _flipView.SelectedIndex = captured;

            _thumbnailsPanel.Children.Add(thumb);
            _thumbBorders.Add(thumb);
        }

        UpdateThumbHighlight();
        _timer.Start();
    }

    private void Advance()
    {
        if (!_autoAdvance || _itemCount <= 1) return;
        _flipView.SelectedIndex = (_flipView.SelectedIndex + 1) % _itemCount;
    }

    private void UpdateThumbHighlight()
    {
        int selected = _flipView.SelectedIndex;
        foreach (var border in _thumbBorders)
        {
            bool isActive = Equals(border.Tag, selected);
            border.Opacity = isActive ? 1.0 : 0.55;
            border.BorderBrush = isActive
                ? new SolidColorBrush(Color.FromArgb(255, 0, 120, 212))
                : new SolidColorBrush(Colors.Transparent);
        }
    }

    private static ImageSource? ToSource(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            if (File.Exists(path))
                return new BitmapImage(new Uri(path));
        }
        catch { }
        return null;
    }
}
