using MangaReader.Domain.Models;
using MangaReader.UI.ViewModels;
using Microsoft.UI;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace MangaReader.UI.Views;

/// <summary>
/// Ficha de detalle para manga: hero inmersivo a ancho completo,
/// badges, progreso inline, acciones y mini shelf carousel.
/// </summary>
public sealed partial class MangaDetailView : UserControl
{
    public MangaDetailViewModel ViewModel { get; }

    public MangaDetailView()
    {
        InitializeComponent();
        ViewModel = new MangaDetailViewModel();

        // Al cambiar los capítulos de la serie, reconstruir la lista de tarjetas de inmediato
        ViewModel.Chapters.CollectionChanged += (s, e) =>
        {
            RebuildChapters();
        };

        // Al cargar o cambiar las categorías disponibles, reconstruir el combobox de inmediato
        ViewModel.AvailableCategories.CollectionChanged += (s, e) =>
        {
            DispatcherQueue.TryEnqueue(UpdateCategoryCombo);
        };

        ViewModel.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == nameof(MangaDetailViewModel.Current))
            {
                RebuildMiniShelf();
                RebuildChapters();
                UpdateCategoryCombo();
                DetailScroller?.ChangeView(0, 0, 1.0f, true);
                Bindings.Update();
            }
            else if (e.PropertyName == nameof(MangaDetailViewModel.ProfileTitle) ||
                     e.PropertyName == nameof(MangaDetailViewModel.ProfileCoverPath) ||
                     e.PropertyName == nameof(MangaDetailViewModel.ProfileDescription) ||
                     e.PropertyName == nameof(MangaDetailViewModel.ProfileAuthor))
            {
                Bindings.Update();
            }
            else if (e.PropertyName == nameof(MangaDetailViewModel.HasChaptersList))
            {
                if (ChaptersSection != null)
                {
                    ChaptersSection.Visibility = ViewModel.HasChaptersList
                        ? Visibility.Visible : Visibility.Collapsed;
                    RebuildChapters();
                }
            }
        };
        ViewModel.RequestScrollToChapters += () =>
        {
            ChaptersSection?.StartBringIntoView();
        };
        ViewModel.RequestScrollToDetails += () =>
        {
            SpecsSection?.StartBringIntoView();
        };

        Loaded += (s, e) => ApplyLocalization();
        Services.AppServices.Loc.LanguageChanged += () => DispatcherQueue.TryEnqueue(ApplyLocalization);
    }

    private void ApplyLocalization()
    {
        var loc = Services.AppServices.Loc;
        bool isEs = loc.IsSpanish;

        if (BackButtonText != null) BackButtonText.Text = isEs ? "Volver" : "Back";
        if (SessionBadgeText != null) SessionBadgeText.Text = isEs ? "ÚLTIMA SESIÓN" : "LAST SESSION";
        if (LocalCacheText != null) LocalCacheText.Text = isEs ? "Caché local" : "Local cache";
        if (BtnScrollChaptersText != null) BtnScrollChaptersText.Text = isEs ? "Capítulos" : "Chapters";
        if (BtnScrollDetailsText != null) BtnScrollDetailsText.Text = isEs ? "Detalles" : "Details";
        if (ChaptersSectionHeader != null) ChaptersSectionHeader.Text = isEs ? "Capítulos" : "Chapters";
        if (ChaptersSectionSubtitle != null) ChaptersSectionSubtitle.Text = isEs ? "Toca un capítulo para abrirlo en el lector" : "Tap a chapter to open in reader";
        if (SeriesDetailsHeader != null) SeriesDetailsHeader.Text = isEs ? "Detalles de la serie" : "Series details";
        if (OptionsHeader != null) OptionsHeader.Text = isEs ? "Opciones" : "Options";
        if (OptSearchCoverText != null) OptSearchCoverText.Text = isEs ? "Buscar portada en línea" : "Search cover online";
        if (OptPickCoverText != null) OptPickCoverText.Text = isEs ? "Elegir portada propia" : "Choose custom cover";
        if (OptResetProgressText != null) OptResetProgressText.Text = isEs ? "Marcar como no leído" : "Mark as unread";
        if (OptFavoriteText != null) OptFavoriteText.Text = isEs ? "Alternar favorito" : "Toggle favorite";
        if (OptHideText != null) OptHideText.Text = isEs ? "Ocultar de la biblioteca" : "Hide from library";
        if (OptDeleteText != null) OptDeleteText.Text = isEs ? "Eliminar de la biblioteca" : "Remove from library";
        if (OptMoveToBooksText != null) OptMoveToBooksText.Text = loc["Lib_MoveToBooks"];
        if (DetailCategoryHeader != null) DetailCategoryHeader.Text = isEs ? "Categoría" : "Category";
        UpdateCategoryCombo();
        Bindings.Update();
    }

    // ------- Lista de capítulos poseídos (bajo el hero) -------

    private void RebuildChapters()
    {
        ChaptersHost.Children.Clear();
        if (ViewModel.Chapters.Count == 0) return;

        foreach (var ch in ViewModel.Chapters)
        {
            ChaptersHost.Children.Add(BuildChapterCard(ch));
        }
    }

    private UIElement BuildChapterCard(Book ch)
    {
        bool isCurrent = ch.Id == ViewModel.Current?.Id;

        var grid = new Grid
        {
            ColumnSpacing = 14,
            Padding = new Thickness(14, 12, 14, 12),
            Background = (Brush)Microsoft.UI.Xaml.Application.Current.Resources["AppCardBackgroundBrush"],
            BorderBrush = isCurrent
                ? new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 120, 212))
                : (Brush)Microsoft.UI.Xaml.Application.Current.Resources["AppCardBorderBrush"],
            BorderThickness = new Thickness(isCurrent ? 2 : 1),
            CornerRadius = new CornerRadius(12),
            Tag = ch
        };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        // Miniatura de portada
        var thumb = new Border
        {
            Width = 60,
            Height = 84,
            CornerRadius = new CornerRadius(6),
            Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, 60, 84) },
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x18, 0x1B, 0x20))
        };
        if (!string.IsNullOrEmpty(ch.CoverPath) && File.Exists(ch.CoverPath))
        {
            thumb.Child = new Image { Source = ToSource(ch.CoverPath), Stretch = Stretch.UniformToFill };
        }
        else
        {
            thumb.Child = new TextBlock
            {
                Text = ch.Title.Length > 0 ? ch.Title.Substring(0, Math.Min(2, ch.Title.Length)).ToUpperInvariant() : "?",
                FontSize = 20,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x60, 0xCD, 0xFF)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }
        Grid.SetColumn(thumb, 0);
        grid.Children.Add(thumb);

        // Info central: capítulo, título, autor, progreso
        var info = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        var chapLabel = new TextBlock
        {
            Text = ch.Chapter.HasValue ? $"Capítulo {ch.Chapter.Value:0.#}" : (ch.Volume.HasValue ? $"Tomo {ch.Volume}" : "Capítulo"),
            FontSize = 10,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)Microsoft.UI.Xaml.Application.Current.Resources["AppAccentTextBrush"],
            CharacterSpacing = 40
        };
        info.Children.Add(chapLabel);
        info.Children.Add(new TextBlock
        {
            Text = ch.Title,
            FontSize = 14,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)Microsoft.UI.Xaml.Application.Current.Resources["AppTextPrimaryBrush"],
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 2
        });
        var subText = new List<string>();
        if (!string.IsNullOrWhiteSpace(ch.Author)) subText.Add(ch.Author);
        if (ch.TotalPages > 1) subText.Add($"{ch.TotalPages} páginas");
        if (ch.LastRead.HasValue) subText.Add($"Leído {ch.LastRead.Value:dd/MM}");
        if (subText.Count > 0)
        {
            info.Children.Add(new TextBlock
            {
                Text = string.Join(" · ", subText),
                FontSize = 11,
                Foreground = (Brush)Microsoft.UI.Xaml.Application.Current.Resources["AppTextMutedBrush"]
            });
        }
        if (ch.ReadingPosition > 0 && ch.TotalPages > 1)
        {
            var bar = new ProgressBar
            {
                Value = ch.ReadingPosition,
                Maximum = 100,
                Height = 3,
                CornerRadius = new CornerRadius(2),
                Margin = new Thickness(0, 4, 0, 0),
                Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x00, 0x78, 0xD4)),
                Background = new SolidColorBrush(Windows.UI.Color.FromArgb(32, 255, 255, 255))
            };
            info.Children.Add(bar);
        }
        Grid.SetColumn(info, 1);
        grid.Children.Add(info);

        // Estado + play button
        var right = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center
        };
        string state = ch.IsCompleted ? "Completado"
            : (ch.ReadingPosition > 0 ? ch.FormattedProgress : "Sin leer");
        right.Children.Add(new TextBlock
        {
            Text = state,
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = ch.IsCompleted
                ? (Brush)Microsoft.UI.Xaml.Application.Current.Resources["AppSuccessTextBrush"]
                : (ch.ReadingPosition > 0
                    ? (Brush)Microsoft.UI.Xaml.Application.Current.Resources["AppAccentTextBrush"]
                    : (Brush)Microsoft.UI.Xaml.Application.Current.Resources["AppTextMutedBrush"]),
            VerticalAlignment = VerticalAlignment.Center
        });
        var playBtn = new Button
        {
            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x00, 0x78, 0xD4)),
            Foreground = new SolidColorBrush(Microsoft.UI.Colors.White),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(20),
            Width = 36,
            Height = 36,
            Padding = new Thickness(0),
            Content = new FontIcon { Glyph = "\uE768", FontSize = 14, Foreground = new SolidColorBrush(Microsoft.UI.Colors.White) },
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Tag = ch
        };
        var captured = ch;
        playBtn.Click += (s, e) => ViewModel.OpenChapter(captured);
        right.Children.Add(playBtn);
        Grid.SetColumn(right, 2);
        grid.Children.Add(right);

        // Tap en toda la tarjeta abre el capítulo
        grid.Tapped += (s, e) => ViewModel.OpenChapter(captured);

        return grid;
    }

    // ------- Mini shelf carousel (esquina derecha del hero) -------

    private void RebuildMiniShelf()
    {
        MiniShelfHost.Children.Clear();
        var current = ViewModel.Current;
        if (current == null || ViewModel.ShelfItems.Count <= 1)
            return;

        foreach (var book in ViewModel.ShelfItems.Take(5))
        {
            bool isCurrent = book.Id == current.Id;

            var cover = new Border
            {
                Width = isCurrent ? 56 : 48,
                Height = isCurrent ? 76 : 64,
                CornerRadius = new CornerRadius(8),
                Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, isCurrent ? 56 : 48, isCurrent ? 76 : 64) },
                BorderBrush = isCurrent
                    ? new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 120, 212))
                    : new SolidColorBrush(Windows.UI.Color.FromArgb(40, 255, 255, 255)),
                BorderThickness = new Thickness(isCurrent ? 2 : 1),
                Opacity = isCurrent ? 1.0 : 0.6,
                Tag = book,
                Child = new Grid
                {
                    Children =
                    {
                        new Image
                        {
                            Source = ToSource(book.CoverPath),
                            Stretch = Stretch.UniformToFill
                        },
                        // Format label bottom-right
                        new Border
                        {
                            Background = new SolidColorBrush(Windows.UI.Color.FromArgb(220, 12, 14, 18)),
                            CornerRadius = new CornerRadius(3),
                            Padding = new Thickness(3, 1, 3, 1),
                            HorizontalAlignment = HorizontalAlignment.Right,
                            VerticalAlignment = VerticalAlignment.Bottom,
                            Margin = new Thickness(0, 0, 2, 2),
                            Child = new TextBlock
                            {
                                Text = book.Format.ToString().ToUpperInvariant(),
                                FontSize = 8,
                                FontWeight = FontWeights.SemiBold,
                                Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0xE2, 0xE2, 0xE8))
                            }
                        }
                    }
                }
            };

            // Active overlay tint
            if (isCurrent)
            {
                var overlay = new Border
                {
                    Background = new SolidColorBrush(Windows.UI.Color.FromArgb(30, 0, 120, 212)),
                    CornerRadius = new CornerRadius(8),
                    IsHitTestVisible = false
                };
                ((Grid)cover.Child).Children.Add(overlay);
            }

            var captured = book;
            cover.Tapped += async (s, e2) =>
            {
                if (captured.Id == ViewModel.Current?.Id) return;
                await ViewModel.SwitchToAsync(captured);
            };

            MiniShelfHost.Children.Add(cover);
        }
    }

    private static ImageSource? ToSource(string? path)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)
            || path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        try
        {
            return new BitmapImage(new Uri(path));
        }
        catch
        {
            return null;
        }
    }

    // ------- Acciones -------

    private void OnBackClicked(object sender, RoutedEventArgs e) => ViewModel.GoBack();

    private void OnDetailKeyDown(object sender, Microsoft.UI.Xaml.Input.KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.GamepadB ||
            (e.Key == Windows.System.VirtualKey.Escape && e.OriginalSource is not TextBox))
        {
            ViewModel.GoBack();
            e.Handled = true;
        }
    }

    private void OnOpenClicked(object sender, RoutedEventArgs e) => ViewModel.OpenCurrent();

    private void OnScrollToChaptersClicked(object sender, RoutedEventArgs e) => ViewModel.ScrollToChapters();

    private void OnScrollToDetailsClicked(object sender, RoutedEventArgs e) => ViewModel.ScrollToDetails();

    private void OnToggleFavoriteClicked(object sender, RoutedEventArgs e)
        => _ = ViewModel.ToggleFavoriteAsync();

    private void OnSearchCoverClicked(object sender, RoutedEventArgs e)
        => _ = ViewModel.SearchCoverOnlineAsync();

    private void OnResetProgressClicked(object sender, RoutedEventArgs e)
        => _ = ViewModel.ResetProgressAsync();

    private void OnHideClicked(object sender, RoutedEventArgs e)
        => _ = ViewModel.HideAsync();

    private async void OnDeleteClicked(object sender, RoutedEventArgs e)
    {
        var book = ViewModel.Current;
        if (book == null) return;

        bool isEs = Services.AppServices.Loc.IsSpanish;
        var confirm = new ContentDialog
        {
            Title = isEs ? "Eliminar de la biblioteca" : "Remove from library",
            Content = isEs 
                ? $"«{book.Title}» se eliminará de Yomu. El archivo en disco no se borra."
                : $"\"{book.Title}\" will be removed from Yomu. The file on disk will not be deleted.",
            PrimaryButtonText = isEs ? "Eliminar" : "Remove",
            CloseButtonText = isEs ? "Cancelar" : "Cancel",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = this.XamlRoot
        };

        if (await confirm.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.DeleteAsync();
        }
    }

    private async void OnPickCoverClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FileOpenPicker();
            picker.ViewMode = PickerViewMode.Thumbnail;
            picker.SuggestedStartLocation = PickerLocationId.PicturesLibrary;
            picker.FileTypeFilter.Add(".jpg");
            picker.FileTypeFilter.Add(".jpeg");
            picker.FileTypeFilter.Add(".png");
            picker.FileTypeFilter.Add(".webp");
            picker.FileTypeFilter.Add(".bmp");

            var hwnd = MainWindow.Instance.WindowHandle;
            InitializeWithWindow.Initialize(picker, hwnd);

            var file = await picker.PickSingleFileAsync();
            if (file != null)
            {
                await ViewModel.SetCustomCoverAsync(file.Path);
            }
        }
        catch { /* el usuario canceló o el picker falló */ }
    }

    private void UpdateCategoryCombo()
    {
        if (DetailCategoryCombo == null) return;
        DetailCategoryCombo.SelectionChanged -= OnCategorySelectionChanged;
        DetailCategoryCombo.Items.Clear();

        var loc = Services.AppServices.Loc;
        DetailCategoryCombo.Items.Add(new ComboBoxItem { Content = loc["Cat_None"], Tag = null });

        var book = ViewModel.Current;
        int selectedIdx = 0;
        int i = 1;
        foreach (var cat in ViewModel.AvailableCategories)
        {
            var item = new ComboBoxItem { Content = cat.Name, Tag = cat.Id };
            DetailCategoryCombo.Items.Add(item);
            if (book?.CategoryId == cat.Id)
            {
                selectedIdx = i;
            }
            i++;
        }
        DetailCategoryCombo.SelectedIndex = selectedIdx;
        DetailCategoryCombo.SelectionChanged += OnCategorySelectionChanged;
    }

    private async void OnCategorySelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DetailCategoryCombo.SelectedItem is ComboBoxItem item)
        {
            string? catId = item.Tag as string;
            await ViewModel.SetCategoryAsync(catId);
        }
    }

    private async void OnMoveToBooksClicked(object sender, RoutedEventArgs e)
    {
        await ViewModel.MoveToOtherLibraryAsync();
    }
}
