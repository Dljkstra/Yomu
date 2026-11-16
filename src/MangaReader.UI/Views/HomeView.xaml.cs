using MangaReader.Domain.Models;
using MangaReader.UI.ViewModels;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.UI;

namespace MangaReader.UI.Views;

public sealed partial class HomeView : UserControl
{
    public HomeViewModel ViewModel { get; }

    private readonly DispatcherTimer? _heroTimer;
    private readonly List<Border> _thumbBorders = new();
    private bool _autoAdvanceEnabled = true;
    private bool _isLoaded;

    public HomeView()
    {
        InitializeComponent();
        ViewModel = new HomeViewModel();

        _heroTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6.5) };
        _heroTimer.Tick += (_, _) => AdvanceHero();

        ApplyLocalization();
        Services.AppServices.Loc.LanguageChanged += () => DispatcherQueue.TryEnqueue(async () =>
        {
            ApplyLocalization();
            Bindings.Update();
            await ViewModel.LoadAsync();
            Bindings.Update();
        });

        Loaded += OnLoaded;
    }

    private void ApplyLocalization()
    {
        var loc = Services.AppServices.Loc;
        if (HomeActivitySummaryHeader != null) HomeActivitySummaryHeader.Text = loc["Home_ActivitySummary"];
        if (HomeTitlesInLibraryLabel != null) HomeTitlesInLibraryLabel.Text = loc["Home_TitlesInLibrary"];
        if (HomeInProgressLabel != null) HomeInProgressLabel.Text = loc["Home_InProgress"];
        if (HomeInProgressSubtitle != null) HomeInProgressSubtitle.Text = loc["Home_InProgressSubtitle"];
        if (HomeCompletedLabel != null) HomeCompletedLabel.Text = loc["Home_Completed"];
        if (HomeCompletedSubtitle != null) HomeCompletedSubtitle.Text = loc["Home_CompletedSubtitle"];
        if (HomeFavoritesLabel != null) HomeFavoritesLabel.Text = loc["Home_Favorites"];
        if (HomeFavoritesSubtitle != null) HomeFavoritesSubtitle.Text = loc["Home_FavoritesSubtitle"];
        if (HomeAddedThisWeekLabel != null) HomeAddedThisWeekLabel.Text = loc["Home_AddedThisWeek"];
        if (HomeContinueReadingHeader != null) HomeContinueReadingHeader.Text = loc["Home_ContinueReadingHeader"];
        if (HomeRecentProgressBadge != null) HomeRecentProgressBadge.Text = loc["Home_RecentProgressBadge"];
        if (HomeFullHistoryButton != null) HomeFullHistoryButton.Content = loc["Home_FullHistory"];
        if (HomeRecentlyAddedHeader != null) HomeRecentlyAddedHeader.Text = loc["Home_RecentlyAddedHeader"];
        if (HomeEmptyTitleBlock != null) HomeEmptyTitleBlock.Text = loc["Home_EmptyTitle"];
        if (HomeEmptyDescBlock != null) HomeEmptyDescBlock.Text = loc["Home_EmptyDesc"];
        if (HomeEmptyAddBtn != null) HomeEmptyAddBtn.Content = loc["Home_EmptyAddButton"];
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_isLoaded) return;
        _isLoaded = true;

        ViewModel.HeroItems.CollectionChanged += (_, _) => RebuildThumbnails();
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        await ViewModel.LoadAsync();

        RebuildThumbnails();
        _heroTimer?.Start();
    }

    private void AdvanceHero()
    {
        if (!_autoAdvanceEnabled || HeroFlip == null || ViewModel.HeroItems.Count <= 1) return;
        HeroFlip.SelectedIndex = (HeroFlip.SelectedIndex + 1) % ViewModel.HeroItems.Count;
    }

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HomeViewModel.HeroSelectedIndex))
        {
            UpdateThumbHighlight();
            // Reinicia la cuenta atrás para que el elemento recién mostrado tenga su tiempo completo
            _heroTimer?.Stop();
            _heroTimer?.Start();
        }
    }

    private void OnHeroPointerEntered(object sender, PointerRoutedEventArgs e) => _autoAdvanceEnabled = false;

    private void OnHeroPointerExited(object sender, PointerRoutedEventArgs e) => _autoAdvanceEnabled = true;

    private void OnCardPointerEntered(object sender, PointerRoutedEventArgs e) => _autoAdvanceEnabled = false;

    private void OnCardPointerExited(object sender, PointerRoutedEventArgs e) => _autoAdvanceEnabled = true;

    private void RebuildThumbnails()
    {
        if (HeroThumbnails == null) return;

        _heroTimer?.Stop();
        HeroThumbnails.Children.Clear();
        _thumbBorders.Clear();

        if (ViewModel.HeroItems.Count <= 1)
        {
            HeroThumbnails.Visibility = Visibility.Collapsed;
            return;
        }

        HeroThumbnails.Visibility = Visibility.Visible;
        int index = 0;
        foreach (var book in ViewModel.HeroItems)
        {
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
                Tag = index
            };

            int captured = index;
            thumb.Tapped += (_, _) =>
            {
                if (HeroFlip != null) HeroFlip.SelectedIndex = captured;
            };

            HeroThumbnails.Children.Add(thumb);
            _thumbBorders.Add(thumb);
            index++;
        }

        UpdateThumbHighlight();
        if (_isLoaded && ViewModel.HeroItems.Count > 1) _heroTimer?.Start();
    }

    private void UpdateThumbHighlight()
    {
        int selected = HeroFlip?.SelectedIndex ?? -1;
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
            if (System.IO.File.Exists(path))
            {
                return new BitmapImage(new Uri(path));
            }
        }
        catch
        {
            // Portada no disponible: se muestra el fondo del velo
        }
        return null;
    }

    #region Controladores de interacción

    private void OnResumeFromHeroClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Book book })
        {
            ViewModel.OpenBook(book);
        }
    }

    private void OnLibraryFromHeroClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ContentType contentType })
        {
            ViewModel.GoToLibrary(contentType);
        }
    }

    private void OnToggleFavoriteFromHeroClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Book book })
        {
            _ = ViewModel.ToggleFavoriteAsync(book);
        }
    }

    private void OnResumeFromCardClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Book book })
        {
            ViewModel.OpenBook(book);
        }
    }

    private void OnOpenMangaLibraryClicked(object sender, RoutedEventArgs e)
    {
        ViewModel.GoToLibrary(ContentType.Manga);
    }

    private void OnRecentItemClicked(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is Book book)
        {
            ViewModel.ShowDetail(book);
        }
    }

    private void OnEmptyAddClicked(object sender, RoutedEventArgs e)
    {
        ViewModel.RequestOpenScanner();
    }

    #endregion
}
