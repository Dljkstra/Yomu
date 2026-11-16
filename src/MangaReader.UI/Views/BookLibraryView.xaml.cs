using MangaReader.Domain.Models;
using MangaReader.UI.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace MangaReader.UI.Views;

public sealed partial class BookLibraryView : UserControl
{
    public BookLibraryViewModel ViewModel { get; }

    public BookLibraryView()
    {
        InitializeComponent();
        ViewModel = new BookLibraryViewModel();
        Loaded += async (s, e) =>
        {
            await ViewModel.InitializeAsync();
            ApplyLocalization();
        };
        Services.AppServices.Loc.LanguageChanged += () => DispatcherQueue.TryEnqueue(ApplyLocalization);
    }

    public BookLibraryView(BookLibraryViewModel viewModel)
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
        if (BookFilterTodos != null) BookFilterTodos.Content = loc["Filter_All"];
        if (BookFilterEnCurso != null) BookFilterEnCurso.Content = loc["Filter_InProgress"];
        if (BookFilterFavoritos != null) BookFilterFavoritos.Content = loc["Filter_Favorites"];
        if (BookFilterTerminados != null) BookFilterTerminados.Content = loc["Filter_Completed"];
        if (BookFilterOcultos != null) BookFilterOcultos.Content = loc["Filter_Hidden"];

        if (BookLibraryTitleText != null) BookLibraryTitleText.Text = loc["Nav_Books"];
        if (BookSearchBox != null) BookSearchBox.PlaceholderText = loc.IsSpanish ? "Buscar por título, autor, género..." : "Search by title, author, genre...";
        if (ImportBookBtnText != null) ImportBookBtnText.Text = loc.IsSpanish ? "Importar libro EPUB" : "Import EPUB book";
        if (EmptyImportBookBtnText != null) EmptyImportBookBtnText.Text = loc.IsSpanish ? "Importar libro EPUB" : "Import EPUB book";
        if (NewCategoryBtnText != null) NewCategoryBtnText.Text = loc["MangaLib_NewCategory"];
        if (EmptyLibraryTitleText != null) EmptyLibraryTitleText.Text = loc.IsSpanish ? "Tu biblioteca de libros está vacía" : "Your book library is empty";
        if (EmptyLibraryDescText != null) EmptyLibraryDescText.Text = loc.IsSpanish ? "Importa libros en formato EPUB o configura tus carpetas supervisadas para escanearlos automáticamente." : "Import EPUB books or configure watched folders to scan them automatically.";
        if (ConfigureFoldersBtnText != null) ConfigureFoldersBtnText.Text = loc.IsSpanish ? "Configurar carpetas" : "Configure folders";
        Bindings.Update();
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
            (BookFilterTodos, "Todos"),
            (BookFilterEnCurso, "En curso"),
            (BookFilterFavoritos, "Favoritos"),
            (BookFilterTerminados, "Terminados"),
            (BookFilterOcultos, "Ocultos")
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
            Title = "Nueva categoría de Libros",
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

    private async void OnImportBookClicked(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker();
        picker.ViewMode = PickerViewMode.Thumbnail;
        picker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
        picker.FileTypeFilter.Add(".epub");
        picker.FileTypeFilter.Add(".pdf");

        var hwnd = MainWindow.Instance.WindowHandle;
        InitializeWithWindow.Initialize(picker, hwnd);

        var file = await picker.PickSingleFileAsync();
        if (file != null)
        {
            await ViewModel.ImportFileAsync(file.Path);
        }
    }

    public event Action? OnNavigateToSettingsRequested;

    private void OnGoToSettingsClicked(object sender, RoutedEventArgs e)
    {
        OnNavigateToSettingsRequested?.Invoke();
    }

    private void OnClearSearchClicked(object sender, RoutedEventArgs e)
    {
        _ = ViewModel.ClearSearchAndFilterAsync();
    }
}
