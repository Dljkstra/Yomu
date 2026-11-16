using MangaReader.Domain.Models;
using MangaReader.UI.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace MangaReader.UI.Views;

public sealed partial class MangaLibraryView : UserControl
{
    public MangaLibraryViewModel ViewModel { get; }

    public MangaLibraryView()
    {
        InitializeComponent();
        ViewModel = new MangaLibraryViewModel();
        Loaded += async (s, e) =>
        {
            await ViewModel.InitializeAsync();
            ApplyLocalization();
        };
        Services.AppServices.Loc.LanguageChanged += () => DispatcherQueue.TryEnqueue(ApplyLocalization);
    }

    public MangaLibraryView(MangaLibraryViewModel viewModel)
    {
        InitializeComponent();
        ViewModel = viewModel;
        Loaded += async (s, e) =>
        {
            await ViewModel.InitializeAsync();
            ApplyLocalization();
        };
        Services.AppServices.Loc.LanguageChanged += () => DispatcherQueue.TryEnqueue(ApplyLocalization);
    }

    private void ApplyLocalization()
    {
        var loc = Services.AppServices.Loc;
        if (FilterBtnTodos != null) FilterBtnTodos.Content = loc["Filter_All"];
        if (FilterBtnEnCurso != null) FilterBtnEnCurso.Content = loc["Filter_InProgress"];
        if (FilterBtnFavoritos != null) FilterBtnFavoritos.Content = loc["Filter_Favorites"];
        if (FilterBtnTerminados != null) FilterBtnTerminados.Content = loc["Filter_Completed"];
        if (FilterBtnOcultos != null) FilterBtnOcultos.Content = loc["Filter_Hidden"];

        if (CollectionHeaderText != null) CollectionHeaderText.Text = loc.IsSpanish ? "Mi Colección" : "My Collection";
        if (ImportMangaBtnText != null) ImportMangaBtnText.Text = loc.IsSpanish ? "Importar manga / PDF" : "Import manga / PDF";
        if (ImportFolderBtnText != null) ImportFolderBtnText.Text = loc.IsSpanish ? "Importar carpeta" : "Import folder";
        if (NewCategoryBtnText != null) NewCategoryBtnText.Text = loc["MangaLib_NewCategory"];
        if (FeaturedResumeText != null) FeaturedResumeText.Text = loc["Home_ResumeReading"];
        if (FeaturedSessionBadge != null) FeaturedSessionBadge.Text = loc.IsSpanish ? "ÚLTIMA SESIÓN" : "LAST SESSION";
        if (StatusOfflineText != null) StatusOfflineText.Text = loc["MangaLib_OfflineStatus"];
        Bindings.Update();
    }

    public event Action? OnNavigateToSettingsRequested;

    private void OnResumeFeaturedClicked(object sender, RoutedEventArgs e)
    {
        ViewModel.ResumeFeaturedBook();
    }

    private void OnContentHitClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: PageTextHit hit })
        {
            _ = ViewModel.OpenContentHitAsync(hit);
        }
    }

    private void OnToggleFavoriteFeaturedClicked(object sender, RoutedEventArgs e)
    {
        if (ViewModel.FeaturedBook != null)
        {
            _ = ViewModel.ToggleFavoriteAsync(ViewModel.FeaturedBook);
        }
    }

    private void OnResumeBookClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is Book book)
        {
            ViewModel.OpenBook(book);
        }
    }

    private void OnGoToSettingsClicked(object sender, RoutedEventArgs e)
    {
        OnNavigateToSettingsRequested?.Invoke();
    }

    private void OnClearSearchAndFilterClicked(object sender, RoutedEventArgs e)
    {
        UpdateFilterButtonsVisual("Todos");
        _ = ViewModel.ClearSearchAndFilterAsync();
    }

    private void OnRefreshClicked(object sender, RoutedEventArgs e)
    {
        _ = ViewModel.LoadCategoriesAsync();
        _ = ViewModel.LoadBooksAsync();
    }

    private void OnBookItemClicked(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is Book book)
        {
            ViewModel.ShowDetail(book);
        }
    }

    private void OnFilterClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string filter)
        {
            ViewModel.SelectedFilter = filter;
            UpdateFilterButtonsVisual(filter);
            _ = ViewModel.LoadBooksAsync();
        }
    }

    private void UpdateFilterButtonsVisual(string activeFilter)
    {
        var buttons = new[]
        {
            (FilterBtnTodos, "Todos"),
            (FilterBtnEnCurso, "En curso"),
            (FilterBtnFavoritos, "Favoritos"),
            (FilterBtnTerminados, "Terminados"),
            (FilterBtnOcultos, "Ocultos")
        };

        var activeBg = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 120, 212));
        var whiteFg = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.White);

        var inactiveBg = Application.Current.Resources.TryGetValue("AppSubtleBackgroundBrush", out var bg) && bg is Microsoft.UI.Xaml.Media.Brush b ? b : new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 23, 27, 35));
        var inactiveFg = Application.Current.Resources.TryGetValue("AppTextSecondaryBrush", out var fg) && fg is Microsoft.UI.Xaml.Media.Brush f ? f : new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 133, 144, 162));

        foreach (var (btn, tag) in buttons)
        {
            if (btn == null) continue;
            bool isActive = string.Equals(tag, activeFilter, StringComparison.OrdinalIgnoreCase);
            btn.Background = isActive ? activeBg : inactiveBg;
            btn.Foreground = isActive ? whiteFg : inactiveFg;
            btn.FontWeight = isActive ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
        }
    }

    private void OnCategoryClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is Category cat)
        {
            ViewModel.SelectedCategory = ViewModel.SelectedCategory?.Id == cat.Id ? null : cat;
            _ = ViewModel.LoadBooksAsync();
        }
    }

    private void OnDeleteCategoryClicked(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem item && item.Tag is Category cat)
        {
            _ = ViewModel.DeleteCategoryAsync(cat);
        }
    }

    private async void OnAddCategoryClicked(object sender, RoutedEventArgs e)
    {
        var inputTextBox = new TextBox { PlaceholderText = "Nombre de la categoría..." };
        var dialog = new ContentDialog
        {
            Title = "Nueva categoría de Manga",
            Content = inputTextBox,
            PrimaryButtonText = "Crear",
            CloseButtonText = "Cancelar",
            XamlRoot = this.XamlRoot
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
        {
            await ViewModel.AddCategoryAsync(inputTextBox.Text);
        }
    }

    private void OnToggleFavoriteBookClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is Book book)
        {
            _ = ViewModel.ToggleFavoriteAsync(book);
        }
    }

    private void OnContextOpenClicked(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem item && item.Tag is Book book)
        {
            ViewModel.OpenBook(book);
        }
    }

    private void OnContextFavoriteClicked(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem item && item.Tag is Book book)
        {
            _ = ViewModel.ToggleFavoriteAsync(book);
        }
    }

    private void OnContextSearchCoverClicked(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem item && item.Tag is Book book)
        {
            _ = ViewModel.SearchCoverOnlineAsync(book);
        }
    }

    private void OnContextHideClicked(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem item && item.Tag is Book book)
        {
            _ = ViewModel.HideBookAsync(book);
        }
    }

    private async void OnImportFileClicked(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker();
        picker.ViewMode = PickerViewMode.Thumbnail;
        picker.SuggestedStartLocation = PickerLocationId.Downloads;
        // PDF primero — el formato más usado para manga y cómics
        picker.FileTypeFilter.Add(".pdf");
        // Formatos de cómic nativos
        picker.FileTypeFilter.Add(".cbz");
        picker.FileTypeFilter.Add(".cbr");
        picker.FileTypeFilter.Add(".cb7");
        // Archivos comprimidos con imágenes
        picker.FileTypeFilter.Add(".zip");
        picker.FileTypeFilter.Add(".rar");
        picker.FileTypeFilter.Add(".7z");
        // Imágenes sueltas
        picker.FileTypeFilter.Add(".jpg");
        picker.FileTypeFilter.Add(".png");
        picker.FileTypeFilter.Add(".webp");

        var hwnd = MainWindow.Instance.WindowHandle;
        InitializeWithWindow.Initialize(picker, hwnd);

        var file = await picker.PickSingleFileAsync();
        if (file != null)
        {
            await ViewModel.ImportFileAsync(file.Path);
        }
    }

    private async void OnImportFolderClicked(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker();
        picker.SuggestedStartLocation = PickerLocationId.PicturesLibrary;
        picker.FileTypeFilter.Add("*");

        var hwnd = MainWindow.Instance.WindowHandle;
        InitializeWithWindow.Initialize(picker, hwnd);

        var folder = await picker.PickSingleFolderAsync();
        if (folder != null)
        {
            await ViewModel.ImportFileAsync(folder.Path);
        }
    }
}
