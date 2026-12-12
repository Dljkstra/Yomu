using MangaReader.Domain.Models;
using MangaReader.UI.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace MangaReader.UI.Views;

/// <summary>
/// Ficha de detalle (portada) de un manga/libro: hero con la portada de fondo,
/// badges, progreso, acciones de lectura, estante conmutador y opciones.
/// </summary>
public sealed partial class BookDetailView : UserControl
{
    public BookDetailViewModel ViewModel { get; }

    public BookDetailView()
    {
        InitializeComponent();
        ViewModel = new BookDetailViewModel();
        ViewModel.PropertyChanged += (s, e) =>
        {
            if (e.PropertyName == nameof(BookDetailViewModel.Current))
            {
                RebuildShelf();
                UpdateCategoryCombo();
                UpdatePdfOptionsVisibility();
                DetailScroller?.ChangeView(0, 0, 1.0f, true);
                Bindings.Update();
            }
        };
        ViewModel.AvailableCategories.CollectionChanged += (s, e) =>
        {
            DispatcherQueue.TryEnqueue(UpdateCategoryCombo);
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
        if (ValidatedText != null) ValidatedText.Text = isEs ? "Validado" : "Validated";
        if (RunReadLabel != null) RunReadLabel.Text = isEs ? " leído ·" : " read ·";
        if (InYourShelfHeader != null) InYourShelfHeader.Text = isEs ? "En tu estante" : "In your shelf";
        if (InYourShelfSubtitle != null) InYourShelfSubtitle.Text = isEs ? "Toca una portada para cambiar de título" : "Tap a cover to switch book";
        if (EditionSpecsHeader != null) EditionSpecsHeader.Text = isEs ? "Especificaciones de la edición" : "Edition specs";
        if (OptionsHeader != null) OptionsHeader.Text = isEs ? "Opciones" : "Options";
        if (OptConvertEpubText != null) OptConvertEpubText.Text = isEs ? "Crear versión EPUB (Offline)" : "Create EPUB version (Offline)";
        if (OptSearchCoverText != null) OptSearchCoverText.Text = isEs ? "Buscar portada en línea" : "Search cover online";
        if (OptPickCoverText != null) OptPickCoverText.Text = isEs ? "Elegir portada propia" : "Choose custom cover";
        if (OptResetProgressText != null) OptResetProgressText.Text = isEs ? "Marcar como no leído" : "Mark as unread";
        if (OptFavoriteText != null) OptFavoriteText.Text = isEs ? "Alternar favorito" : "Toggle favorite";
        if (OptHideText != null) OptHideText.Text = isEs ? "Ocultar de la biblioteca" : "Hide from library";
        if (OptDeleteText != null) OptDeleteText.Text = isEs ? "Eliminar de la biblioteca" : "Remove from library";
        if (OptMoveToMangaText != null) OptMoveToMangaText.Text = loc["Lib_MoveToManga"];
        if (DetailCategoryHeader != null) DetailCategoryHeader.Text = isEs ? "Categoría" : "Category";
        UpdateCategoryCombo();
        UpdatePdfOptionsVisibility();
        Bindings.Update();
    }

    private void UpdatePdfOptionsVisibility()
    {
        if (ConvertPdfToEpubButton != null)
        {
            ConvertPdfToEpubButton.Visibility = ViewModel.Current?.Format == FormatType.Pdf
                ? Visibility.Visible
                : Visibility.Collapsed;
        }
    }

    private async void OnConvertPdfToEpubClicked(object sender, RoutedEventArgs e)
    {
        await Services.PdfToEpubWorkflow.RunInteractiveAsync(ViewModel.Current, this.XamlRoot);
    }

    // ------- Estante conmutador (esquina del hero) -------

    private void RebuildShelf()
    {
        ShelfHost.Children.Clear();
        var current = ViewModel.Current;
        if (current == null || ViewModel.ShelfItems.Count <= 1)
        {
            ShelfHostCard.Visibility = Visibility.Collapsed;
            return;
        }
        ShelfHostCard.Visibility = Visibility.Visible;

        foreach (var book in ViewModel.ShelfItems)
        {
            bool isCurrent = book.Id == current.Id;

            var cover = new Border
            {
                Width = 56,
                Height = 78,
                CornerRadius = new CornerRadius(8),
                Clip = new RectangleGeometry { Rect = new Windows.Foundation.Rect(0, 0, 56, 78) },
                BorderBrush = isCurrent ? new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 120, 212)) : new SolidColorBrush(Windows.UI.Color.FromArgb(40, 255, 255, 255)),
                BorderThickness = new Thickness(isCurrent ? 2 : 1),
                Opacity = isCurrent ? 1.0 : 0.65,
                Tag = book,
                Child = new Image
                {
                    Source = ToSource(book.CoverPath),
                    Stretch = Stretch.UniformToFill
                }
            };

            var tile = new StackPanel { Width = 72 };
            tile.Children.Add(cover);
            tile.Children.Add(new TextBlock
            {
                Text = book.Title,
                FontSize = 10,
                MaxLines = 1,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 5, 0, 0),
                Foreground = isCurrent
                    ? (SolidColorBrush)Microsoft.UI.Xaml.Application.Current.Resources["AppAccentTextBrush"]
                    : (SolidColorBrush)Microsoft.UI.Xaml.Application.Current.Resources["AppTextMutedBrush"]
            });

            var captured = book;
            cover.Tapped += async (s, e2) =>
            {
                if (captured.Id == ViewModel.Current?.Id) return;
                await ViewModel.SwitchToAsync(captured);
            };

            ShelfHost.Children.Add(tile);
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

    private async void OnMoveToMangaClicked(object sender, RoutedEventArgs e)
    {
        await ViewModel.MoveToOtherLibraryAsync();
    }
}
