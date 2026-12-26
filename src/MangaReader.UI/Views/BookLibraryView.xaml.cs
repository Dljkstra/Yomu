using System;
using System.Linq;
using MangaReader.Domain.Models;
using MangaReader.UI.Services;
using MangaReader.UI.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace MangaReader.UI.Views;

public sealed partial class BookLibraryView : UserControl
{
    public BookLibraryViewModel ViewModel { get; }
    private Common.HeroSliderController? _heroController;

    public BookLibraryView()
    {
        InitializeComponent();
        ViewModel = new BookLibraryViewModel();
        SetupHero();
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
        SetupHero();
        Loaded += async (s, e) =>
        {
            await ViewModel.InitializeAsync();
            ApplyLocalization();
        };
        Services.AppServices.Loc.LanguageChanged += () => DispatcherQueue.TryEnqueue(ApplyLocalization);
    }

    private void SetupHero()
    {
        _heroController = new Common.HeroSliderController(HeroFlip, HeroThumbnails);
        ViewModel.HeroItems.CollectionChanged += (_, _) => _heroController.Rebuild(ViewModel.HeroItems);
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(BookLibraryViewModel.HeroSelectedIndex))
                _heroController.OnSelectionChanged();
        };
    }

    private void OnHeroPointerEntered(object sender, PointerRoutedEventArgs e) => _heroController?.SetAutoAdvance(false);
    private void OnHeroPointerExited(object sender, PointerRoutedEventArgs e) => _heroController?.SetAutoAdvance(true);

    private void OnResumeFromHeroClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Book book })
            ViewModel.OpenBookCommand.Execute(book);
    }

    private void OnDetailFromHeroClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Book book })
            ViewModel.ShowDetail(book);
    }

    private void OnToggleFavoriteFromHeroClicked(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: Book book })
            _ = ViewModel.ToggleFavoriteCommand.ExecuteAsync(book);
    }

    private void ApplyLocalization()
    {
        var loc = Services.AppServices.Loc;
        if (BookFilterTodos != null) BookFilterTodos.Content = loc["Filter_All"];
        if (BookFilterEnCurso != null) BookFilterEnCurso.Content = loc["Filter_InProgress"];
        if (BookFilterFavoritos != null) BookFilterFavoritos.Content = loc["Filter_Favorites"];
        if (BookFilterTerminados != null) BookFilterTerminados.Content = loc["Filter_Completed"];
        if (BookFilterSinEmpezar != null) BookFilterSinEmpezar.Content = loc["Filter_NotStarted"];
        if (BookFilterCasiTerminados != null) BookFilterCasiTerminados.Content = loc["Filter_AlmostDone"];
        if (BookFilterOcultos != null) BookFilterOcultos.Content = loc["Filter_Hidden"];

        if (CollectionHeaderText != null) CollectionHeaderText.Text = loc.IsSpanish ? "Mi Colección" : "My Collection";
        if (BatchConvertPdfBtnText != null) BatchConvertPdfBtnText.Text = loc.IsSpanish ? "Convertir PDFs" : "Convert PDFs";
        if (BatchConvertPdfBtn != null) ToolTipService.SetToolTip(BatchConvertPdfBtn, loc.IsSpanish ? "Convertir varios libros PDF a EPUB (100% offline)" : "Batch convert PDF books to EPUB (100% offline)");
        if (ImportBookBtnText != null) ImportBookBtnText.Text = loc.IsSpanish ? "Importar libro" : "Import book";
        if (ImportFolderBtnText != null) ImportFolderBtnText.Text = loc.IsSpanish ? "Importar carpeta" : "Import folder";
        if (EmptyImportBookBtnText != null) EmptyImportBookBtnText.Text = loc.IsSpanish ? "Importar libro" : "Import book";
        if (NewCategoryBtnText != null) NewCategoryBtnText.Text = loc["MangaLib_NewCategory"];
        if (EmptyLibraryTitleText != null) EmptyLibraryTitleText.Text = loc.IsSpanish ? "Tu biblioteca de libros está vacía" : "Your book library is empty";
        if (EmptyLibraryDescText != null) EmptyLibraryDescText.Text = loc.IsSpanish ? "Configura carpetas supervisadas para que la aplicación indexe tus libros automáticamente o importa archivos EPUB y PDF directamente." : "Configure watched folders to automatically index your books or import EPUB and PDF files directly.";
        if (ConfigureFoldersBtnText != null) ConfigureFoldersBtnText.Text = loc.IsSpanish ? "Configurar carpetas" : "Configure folders";
        Bindings.Update();
    }

    private void OnResumeFeaturedClicked(object sender, RoutedEventArgs e)
    {
        ViewModel.ResumeFeaturedBook();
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

    private async void OnBatchConvertPdfClicked(object sender, RoutedEventArgs e)
    {
        await Services.PdfToEpubWorkflow.RunBatchAsync(ViewModel.GetPdfBooksSnapshot(), this.XamlRoot);
    }

    private void OnClearSearchAndFilterClicked(object sender, RoutedEventArgs e)
    {
        UpdateFilterButtonsVisual("Todos");
        _ = ViewModel.ClearSearchAndFilterAsync();
    }

    private async void OnImportFolderClicked(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker();
        picker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
        picker.FileTypeFilter.Add("*");

        var hwnd = MainWindow.Instance.WindowHandle;
        InitializeWithWindow.Initialize(picker, hwnd);

        var folder = await picker.PickSingleFolderAsync();
        if (folder != null)
        {
            await ViewModel.ImportFolderAsync(folder.Path);
        }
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
            (BookFilterEpub, "EPUB"),
            (BookFilterPdf, "PDF"),
            (BookFilterEnCurso, "En curso"),
            (BookFilterFavoritos, "Favoritos"),
            (BookFilterTerminados, "Terminados"),
            (BookFilterSinEmpezar, "Sin empezar"),
            (BookFilterCasiTerminados, "Casi terminados"),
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

    private Book? _currentContextBook;

    private void OnCardContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        if (sender is FrameworkElement fe && fe.DataContext is Book book)
        {
            _currentContextBook = book;
        }
    }

    private void OnBookContextFlyoutOpening(object sender, object e)
    {
        if (sender is MenuFlyout flyout)
        {
            var book = _currentContextBook
                       ?? flyout.Items.OfType<MenuFlyoutItem>().Select(i => i.Tag as Book).FirstOrDefault(b => b != null);
            if (book == null) return;

            bool isEs = Services.AppServices.Loc.IsSpanish;
            var convertItem = flyout.Items.OfType<MenuFlyoutItem>()
                .FirstOrDefault(i => i.Name == "CtxConvertEpubItem" || i.Icon is FontIcon { Glyph: "\uE82D" });
            if (convertItem != null)
            {
                convertItem.Text = isEs ? "Crear versión EPUB (Offline)" : "Create EPUB version (Offline)";
                convertItem.Visibility = book.Format == FormatType.Pdf ? Visibility.Visible : Visibility.Collapsed;
            }

            var subItem = flyout.Items.OfType<MenuFlyoutSubItem>().FirstOrDefault(i => (string?)i.Tag == "CategorySubMenu");
            if (subItem != null)
            {
                subItem.Items.Clear();
                var loc = Services.AppServices.Loc;
                subItem.Text = loc["Cat_Assign"];

                var noneItem = new MenuFlyoutItem { Text = loc["Cat_None"] };
                if (string.IsNullOrEmpty(book.CategoryId))
                {
                    noneItem.Icon = new FontIcon { Glyph = "\uE73E" };
                }
                noneItem.Click += async (s, args) =>
                {
                    await ViewModel.AssignCategoryAsync(book, null);
                };
                subItem.Items.Add(noneItem);

                foreach (var cat in ViewModel.Categories)
                {
                    var catItem = new MenuFlyoutItem { Text = cat.Name };
                    if (book.CategoryId == cat.Id)
                    {
                        catItem.Icon = new FontIcon { Glyph = "\uE73E" };
                    }
                    else if (!string.IsNullOrEmpty(cat.CoverPath))
                    {
                        catItem.Icon = new FontIcon { Glyph = "\uEB9F" };
                    }
                    string catId = cat.Id;
                    catItem.Click += async (s, args) =>
                    {
                        await ViewModel.AssignCategoryAsync(book, catId);
                    };
                    subItem.Items.Add(catItem);
                }

                subItem.Items.Add(new MenuFlyoutSeparator());
                var newItem = new MenuFlyoutItem { Text = loc["Cat_New"] };
                newItem.Icon = new FontIcon { Glyph = "\uE710" };
                newItem.Click += (s, args) => OnAddCategoryClicked(s, args);
                subItem.Items.Add(newItem);
            }
        }
    }

    private async void OnContextConvertPdfToEpubClicked(object sender, RoutedEventArgs e)
    {
        var book = (sender as MenuFlyoutItem)?.Tag as Book ?? _currentContextBook;
        if (book != null)
        {
            await Services.PdfToEpubWorkflow.RunInteractiveAsync(book, this.XamlRoot);
        }
    }

    private async void OnContextMoveToMangaClicked(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem item && item.Tag is Book book)
        {
            book.ContentType = ContentType.Manga;
            book.CategoryId = null;
            await Services.AppServices.BookRepository.UpdateAsync(book);
            await ViewModel.LoadBooksAsync();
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
        var loc = Services.AppServices.Loc;
        string? selectedImagePath = null;

        var stack = new StackPanel { Spacing = 12 };
        var inputTextBox = new TextBox { PlaceholderText = loc.IsSpanish ? "Nombre de la categoría..." : "Category name..." };
        stack.Children.Add(inputTextBox);

        var pickImageBtn = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children =
                {
                    new FontIcon { Glyph = "\uEB9F", FontSize = 13 },
                    new TextBlock { Text = loc["Cat_SelectImage"] }
                }
            }
        };

        var imagePreviewText = new TextBlock
        {
            Text = "",
            FontSize = 11,
            Foreground = (Microsoft.UI.Xaml.Media.Brush)Microsoft.UI.Xaml.Application.Current.Resources["AppSuccessTextBrush"],
            Visibility = Visibility.Collapsed
        };

        pickImageBtn.Click += async (s, args) =>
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
                var hwnd = MainWindow.Instance.WindowHandle;
                InitializeWithWindow.Initialize(picker, hwnd);

                var file = await picker.PickSingleFileAsync();
                if (file != null)
                {
                    string dest = System.IO.Path.Combine(DataPaths.CoversPath, $"cat_{Guid.NewGuid():N}{System.IO.Path.GetExtension(file.Path)}");
                    System.IO.File.Copy(file.Path, dest, true);
                    selectedImagePath = dest;
                    imagePreviewText.Text = $"✓ {loc["Cat_ImageSelected"]}: {file.Name}";
                    imagePreviewText.Visibility = Visibility.Visible;
                }
            }
            catch { }
        };

        stack.Children.Add(pickImageBtn);
        stack.Children.Add(imagePreviewText);

        var dialog = new ContentDialog
        {
            Title = loc.IsSpanish ? "Nueva categoría de Libros" : "New Book Category",
            Content = stack,
            PrimaryButtonText = loc.IsSpanish ? "Crear" : "Create",
            CloseButtonText = loc["Detail_CancelBtn"],
            DefaultButton = ContentDialogButton.Primary,
            XamlRoot = this.XamlRoot
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(inputTextBox.Text))
        {
            await ViewModel.AddCategoryAsync(inputTextBox.Text, selectedImagePath);
        }
    }

    private async void OnChangeCategoryCoverClicked(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem item && item.Tag is Category cat)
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
                var hwnd = MainWindow.Instance.WindowHandle;
                InitializeWithWindow.Initialize(picker, hwnd);

                var file = await picker.PickSingleFileAsync();
                if (file != null)
                {
                    string dest = System.IO.Path.Combine(DataPaths.CoversPath, $"cat_{cat.Id}{System.IO.Path.GetExtension(file.Path)}");
                    System.IO.File.Copy(file.Path, dest, true);
                    cat.CoverPath = dest;
                    await ViewModel.UpdateCategoryAsync(cat);
                }
            }
            catch { }
        }
    }

    private async void OnRemoveCategoryCoverClicked(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem item && item.Tag is Category cat)
        {
            cat.CoverPath = null;
            await ViewModel.UpdateCategoryAsync(cat);
        }
    }

    private async void OnRenameCategoryClicked(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem item && item.Tag is Category cat)
        {
            var loc = Services.AppServices.Loc;
            var box = new TextBox { Text = cat.Name };
            var dialog = new ContentDialog
            {
                Title = loc["Cat_Rename"],
                Content = box,
                PrimaryButtonText = loc.IsSpanish ? "Guardar" : "Save",
                CloseButtonText = loc["Detail_CancelBtn"],
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = this.XamlRoot
            };

            if (await dialog.ShowAsync() == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(box.Text))
            {
                cat.Name = box.Text.Trim();
                await ViewModel.UpdateCategoryAsync(cat);
            }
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
