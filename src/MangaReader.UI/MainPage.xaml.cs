using MangaReader.Domain.Models;
using MangaReader.UI.Services;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.UI;

namespace MangaReader.UI;

public sealed partial class MainPage : Page
{
    public static MainPage? Instance { get; private set; }

    private int _currentViewIndex = 5; // 5 = Inicio (centro de actividad)
    private static bool _hasShownFirstRunSuggestions = false;
    private string? _pendingStartupFile;

    protected override void OnNavigatedTo(Microsoft.UI.Xaml.Navigation.NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (e.Parameter is string startupPath && !string.IsNullOrWhiteSpace(startupPath))
        {
            _pendingStartupFile = startupPath;
        }
    }

    public MainPage()
    {
        Instance = this;
        InitializeComponent();

        AppServices.Loc.LanguageChanged += () => DispatcherQueue.TryEnqueue(ApplyLocalization);
        ApplyLocalization();

        // Enlazar eventos de apertura desde las bibliotecas
        MangaLibraryViewControl.ViewModel.OnOpenBookRequested += OpenMangaReader;
        MangaLibraryViewControl.ViewModel.OnOpenBookAtPageRequested += (book, page) => OpenMangaReader(book, page);
        BookLibraryViewControl.ViewModel.OnOpenBookRequested += (book) =>
        {
            if (book.Format == FormatType.Pdf)
            {
                OpenMangaReader(book);
            }
            else
            {
                OpenEpubReader(book);
            }
        };

        // Enlazar navegación hacia ajustes desde los estados vacíos
        MangaLibraryViewControl.OnNavigateToSettingsRequested += () => SwitchMainView(3);
        BookLibraryViewControl.OnNavigateToSettingsRequested += () => SwitchMainView(3);

        // Enlazar el centro de inicio (Home): apertura de libros y navegación
        HomeViewControl.ViewModel.OnOpenBookRequested += book =>
        {
            if (book.Format == FormatType.Epub)
            {
                OpenEpubReader(book);
            }
            else
            {
                OpenMangaReader(book);
            }
        };
        HomeViewControl.ViewModel.OnNavigateToLibraryRequested += contentType =>
            SwitchMainView(contentType == ContentType.Book ? 2 : 0);
        HomeViewControl.ViewModel.OnNavigateToScannerRequested += () => SwitchMainView(3);

        // Importador de Google Drive: al añadir un archivo refrescar las bibliotecas.
        GoogleDriveImportControl.OnLibraryChanged += () =>
            DispatcherQueue.TryEnqueue(() =>
            {
                _ = MangaLibraryViewControl.ViewModel.LoadBooksAsync();
                _ = BookLibraryViewControl.ViewModel.LoadBooksAsync();
                _ = HomeViewControl.ViewModel.LoadAsync();
            });

        // Ficha de detalle: el clic en un manga/libro lleva a su portada-ficha
        MangaLibraryViewControl.ViewModel.OnShowDetailRequested += book =>
            ShowBookDetail(book, MangaLibraryViewControl.ViewModel.Books);
        BookLibraryViewControl.ViewModel.OnShowDetailRequested += book =>
            ShowBookDetail(book, BookLibraryViewControl.ViewModel.Books);
        HomeViewControl.ViewModel.OnShowDetailRequested += book =>
            ShowBookDetail(book, HomeViewControl.ViewModel.VisibleSnapshot);

        BookDetailOverlay.ViewModel.RequestOpenReader += book =>
        {
            BookDetailOverlay.Visibility = Visibility.Collapsed;
            BookDetailOverlay.ViewModel.Reset();
            if (book.Format == FormatType.Epub)
            {
                OpenEpubReader(book);
            }
            else
            {
                OpenMangaReader(book);
            }
        };
        BookDetailOverlay.ViewModel.RequestClose += () =>
        {
            BookDetailOverlay.Visibility = Visibility.Collapsed;
            BookDetailOverlay.ViewModel.Reset();
            RefreshAllLibraries();
        };

        MangaDetailOverlay.ViewModel.RequestOpenReader += book =>
        {
            MangaDetailOverlay.Visibility = Visibility.Collapsed;
            MangaDetailOverlay.ViewModel.Reset();
            if (book.Format == FormatType.Epub)
            {
                OpenEpubReader(book);
            }
            else
            {
                OpenMangaReader(book);
            }
        };
        MangaDetailOverlay.ViewModel.RequestClose += () =>
        {
            MangaDetailOverlay.Visibility = Visibility.Collapsed;
            MangaDetailOverlay.ViewModel.Reset();
            RefreshAllLibraries();
        };

        // Enlazar eventos de cierre desde los lectores
        MangaReaderOverlay.ViewModel.OnCloseRequested += CloseReaders;
        EpubReaderOverlay.ViewModel.OnCloseRequested += CloseReaders;

        // Enlazar actualización proactiva de fondo
        AppServices.WatcherService.OnLibraryChanged += () =>
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                _ = MangaLibraryViewControl.ViewModel.LoadBooksAsync();
                _ = BookLibraryViewControl.ViewModel.LoadBooksAsync();
                _ = HomeViewControl.ViewModel.LoadAsync();
            });
        };

        Loaded += async (s, e) =>
        {
            await AppServices.WatcherService.StartAsync();

            // Si se abrió la app con un archivo por argumento o menú 'Abrir con', abrirlo directamente
            if (!string.IsNullOrWhiteSpace(_pendingStartupFile))
            {
                var fileToOpen = _pendingStartupFile;
                _pendingStartupFile = null;
                await OpenDroppedItemAsync(fileToOpen);
                return;
            }

            // Primera vez: entregar sugerencias inteligentes
            var books = await AppServices.BookRepository.GetAllAsync();
            if (books.Count == 0 && !_hasShownFirstRunSuggestions)
            {
                _hasShownFirstRunSuggestions = true;
                await Task.Delay(500);
                await ShowSuggestionsDialogAsync(isFirstRun: true);
            }
        };
    }

    private void OnTopBarMangaClicked(object sender, RoutedEventArgs e)
    {
        SwitchMainView(0);
    }

    private void OnTopBarBooksClicked(object sender, RoutedEventArgs e)
    {
        SwitchMainView(2);
    }

    private void OnGlobalSearchTextChanged(object sender, TextChangedEventArgs e)
    {
        if (sender is TextBox tb)
        {
            DismissActiveReaders();
            var text = tb.Text;
            MangaLibraryViewControl.ViewModel.SearchText = text;
            BookLibraryViewControl.ViewModel.SearchText = text;

            if (_currentViewIndex == 2)
            {
                _ = BookLibraryViewControl.ViewModel.LoadBooksAsync();
            }
            else
            {
                if (_currentViewIndex != 0)
                {
                    SwitchMainView(0);
                }
                else
                {
                    _ = MangaLibraryViewControl.ViewModel.LoadBooksAsync();
                }
            }
        }
    }

    private void OnNavViewSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.IsSettingsSelected)
        {
            SwitchMainView(4);
            return;
        }

        var item = args.SelectedItemContainer as NavigationViewItem;
        if (item?.Tag is string tagStr && int.TryParse(tagStr, out var tag))
        {
            if (_currentViewIndex != tag)
            {
                SwitchMainView(tag);
            }
        }
    }

    private void OnNavItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
    {
        if (args.IsSettingsInvoked)
        {
            SwitchMainView(4);
            return;
        }

        var item = (args.InvokedItemContainer ?? args.InvokedItem) as NavigationViewItem;
        if (item?.Tag is string tagStr && int.TryParse(tagStr, out var tag))
        {
            SwitchMainView(tag);
            return;
        }

        if (args.InvokedItem is string itemText)
        {
            if (itemText == "Ajustes" || itemText == "Configuración" || itemText == "Carpetas y Escáner")
                SwitchMainView(4);
            else if (itemText == "Importar desde Drive")
                SwitchMainView(6);
            else if (itemText == "Inicio")
                SwitchMainView(5);
            else if (itemText.Contains("Manga") || itemText == "Biblioteca")
                SwitchMainView(0);
            else if (itemText.Contains("EPUB") || itemText.Contains("Libros"))
                SwitchMainView(2);
        }
    }

    public void SwitchMainView(int viewIndex)
    {
        if (viewIndex != 1)
        {
            DismissActiveReaders();
        }

        _currentViewIndex = viewIndex;
        BookDetailOverlay.Visibility = Visibility.Collapsed; // cambiar de sección cierra la ficha
        BookDetailOverlay.ViewModel.Reset();
        MangaDetailOverlay.Visibility = Visibility.Collapsed;
        MangaDetailOverlay.ViewModel.Reset();

        UpdateTopBarButtons(viewIndex);
        UpdateNavViewSelection(viewIndex);

        // El índice 1 (Lector Manga) abre el lector encima de la vista actual sin cambiarla.
        if (viewIndex == 1)
        {
            if (MangaLibraryViewControl.ViewModel.FeaturedBook != null)
            {
                OpenMangaReader(MangaLibraryViewControl.ViewModel.FeaturedBook);
            }
            else if (MangaLibraryViewControl.ViewModel.Books.Count > 0)
            {
                OpenMangaReader(MangaLibraryViewControl.ViewModel.Books[0]);
            }
            return;
        }

        HomeViewControl.Visibility = viewIndex == 5 ? Visibility.Visible : Visibility.Collapsed;
        MangaLibraryViewControl.Visibility = viewIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
        BookLibraryViewControl.Visibility = viewIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
        SettingsViewControl.Visibility = (viewIndex == 3 || viewIndex == 4) ? Visibility.Visible : Visibility.Collapsed;
        GoogleDriveImportControl.Visibility = viewIndex == 6 ? Visibility.Visible : Visibility.Collapsed;

        switch (viewIndex)
        {
            case 0:
                _ = MangaLibraryViewControl.ViewModel.LoadBooksAsync();
                break;
            case 2:
                _ = BookLibraryViewControl.ViewModel.LoadBooksAsync();
                break;
            case 3:
            case 4:
                _ = SettingsViewControl.ViewModel.InitializeAsync();
                break;
            case 5:
                _ = HomeViewControl.ViewModel.LoadAsync();
                break;
        }
    }

    private void UpdateTopBarButtons(int viewIndex)
    {
        if (TopBarMangaButton == null || TopBarBooksButton == null) return;

        var activeBg = new SolidColorBrush(Color.FromArgb(255, 0, 120, 212));
        var transparentBg = new SolidColorBrush(Colors.Transparent);
        var whiteFg = new SolidColorBrush(Colors.White);

        var secondaryBrush = Application.Current.Resources.TryGetValue("AppTextSecondaryBrush", out var sBrush) && sBrush is Brush b
            ? b
            : new SolidColorBrush(Color.FromArgb(255, 154, 165, 181));

        if (viewIndex == 0)
        {
            TopBarMangaButton.Background = activeBg;
            TopBarMangaButton.Foreground = whiteFg;

            TopBarBooksButton.Background = transparentBg;
            TopBarBooksButton.Foreground = secondaryBrush;
        }
        else if (viewIndex == 2)
        {
            TopBarBooksButton.Background = activeBg;
            TopBarBooksButton.Foreground = whiteFg;

            TopBarMangaButton.Background = transparentBg;
            TopBarMangaButton.Foreground = secondaryBrush;
        }
        else
        {
            TopBarMangaButton.Background = transparentBg;
            TopBarMangaButton.Foreground = secondaryBrush;

            TopBarBooksButton.Background = transparentBg;
            TopBarBooksButton.Foreground = secondaryBrush;
        }
    }

    private void UpdateNavViewSelection(int viewIndex)
    {
        if (NavView == null) return;

        if (viewIndex == 5) NavView.SelectedItem = NavHomeItem;
        else if (viewIndex == 0) NavView.SelectedItem = NavMangaItem;
        else if (viewIndex == 2) NavView.SelectedItem = NavEpubItem;
        else if (viewIndex == 6) NavView.SelectedItem = NavDriveItem;
        else if (viewIndex == 3 || viewIndex == 4) NavView.SelectedItem = NavView.SettingsItem;
    }

    private void OnThemeButtonClick(object sender, RoutedEventArgs e)
    {
        // Alternar modo de tema: Automático -> Claro -> Oscuro
        var currentTheme = (int)SettingsViewControl.ViewModel.SelectedThemeIndex;
        var nextTheme = (currentTheme + 1) % 3;
        _ = SettingsViewControl.ViewModel.ChangeThemeAsync(nextTheme);

        if (ThemeButtonLabel != null)
        {
            ThemeButtonLabel.Text = nextTheme switch
            {
                1 => "Claro",
                2 => "Oscuro",
                _ => "Auto"
            };
        }
    }

    private void ApplyLocalization()
    {
        var loc = AppServices.Loc;
        if (TopBarMangaText != null) TopBarMangaText.Text = loc["TopBar_Manga"];
        if (TopBarBooksText != null) TopBarBooksText.Text = loc["TopBar_Books"];
        if (GlobalSearchBox != null) GlobalSearchBox.PlaceholderText = loc["TopBar_SearchPlaceholder"];
        if (TopBarOpenFileText != null) TopBarOpenFileText.Text = loc["TopBar_OpenFile"];
        if (TopBarOpenFileButton != null) ToolTipService.SetToolTip(TopBarOpenFileButton, loc["TopBar_OpenFileToolTip"]);
        if (SuggestionsButtonText != null) SuggestionsButtonText.Text = loc["TopBar_Suggestions"];
        if (SuggestionsButton != null) ToolTipService.SetToolTip(SuggestionsButton, loc["TopBar_SuggestionsToolTip"]);
        if (TopBarOfflineBadgeText != null) TopBarOfflineBadgeText.Text = loc["TopBar_OfflineBadge"];
        if (ThemeButtonLabel != null) ThemeButtonLabel.Text = loc["TopBar_Theme"];
        if (NavHeaderText != null) NavHeaderText.Text = loc["Nav_Header"];
        if (NavHomeItem != null) NavHomeItem.Content = loc["Nav_Home"];
        if (NavMangaItem != null) NavMangaItem.Content = loc["Nav_Manga"];
        if (NavEpubItem != null) NavEpubItem.Content = loc["Nav_Books"];
        if (NavDriveItem != null) NavDriveItem.Content = loc["Nav_Drive"];
        if (NavView?.SettingsItem is NavigationViewItem sItem) sItem.Content = loc["Nav_Settings"];
        if (DragDropOverlayTitle != null) DragDropOverlayTitle.Text = loc.IsSpanish ? "Suelta tu archivo aquí para abrirlo" : "Drop your file here to open it";
        if (DragDropOverlaySub != null) DragDropOverlaySub.Text = loc.IsSpanish ? "Compatible con .CBZ, .CBR, .EPUB, .PDF, .ZIP y .RAR" : "Compatible with .CBZ, .CBR, .EPUB, .PDF, .ZIP and .RAR";
    }

    private void OnSettingsButtonClick(object sender, RoutedEventArgs e)
    {
        SwitchMainView(4);
    }

    private async void OnSuggestionsButtonClick(object sender, RoutedEventArgs e)
    {
        await ShowSuggestionsDialogAsync(isFirstRun: false);
    }

    public async Task ShowSuggestionsDialogAsync(bool isFirstRun)
    {
        var loc = AppServices.Loc;
        var panel = new StackPanel { Spacing = 14, MaxWidth = 460 };

        var introText = new TextBlock
        {
            Text = loc["Suggestions_Intro"],
            TextWrapping = TextWrapping.Wrap,
            FontSize = 13
        };
        panel.Children.Add(introText);

        // Opción 0: Enviar sugerencias o reportar un error
        var feedbackCard = new Border
        {
            Background = Application.Current.Resources.TryGetValue("AppCardBackgroundBrush", out var fBg) && fBg is Brush fb ? fb : new SolidColorBrush(Color.FromArgb(255, 22, 26, 34)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(255, 0, 120, 212)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14)
        };
        var feedbackStack = new StackPanel { Spacing = 8 };
        var fbHeader = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        fbHeader.Children.Add(new FontIcon { Glyph = "\uE715", FontSize = 16, Foreground = new SolidColorBrush(Color.FromArgb(255, 0, 120, 212)) });
        fbHeader.Children.Add(new TextBlock
        {
            Text = loc["Suggestions_FeedbackTitle"],
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            FontSize = 14
        });
        feedbackStack.Children.Add(fbHeader);

        feedbackStack.Children.Add(new TextBlock
        {
            Text = loc["Suggestions_FeedbackDesc"],
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
            Foreground = Application.Current.Resources.TryGetValue("TextFillColorSecondaryBrush", out var secBrush) && secBrush is Brush sb ? sb : new SolidColorBrush(Color.FromArgb(255, 160, 160, 160))
        });

        var fbButtonRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };

        var sendEmailBtn = new Button
        {
            Background = new SolidColorBrush(Color.FromArgb(255, 0, 120, 212)),
            Foreground = new SolidColorBrush(Colors.White),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 6, 12, 6)
        };
        var sendEmailContent = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        sendEmailContent.Children.Add(new FontIcon { Glyph = "\uE715", FontSize = 12, Foreground = new SolidColorBrush(Colors.White) });
        sendEmailContent.Children.Add(new TextBlock { Text = loc["Suggestions_FeedbackBtn"], FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        sendEmailBtn.Content = sendEmailContent;

        sendEmailBtn.Click += async (s, e) =>
        {
            await FeedbackService.SendFeedbackEmailAsync();
        };
        fbButtonRow.Children.Add(sendEmailBtn);

        var copyEmailBtn = new Button
        {
            Background = Application.Current.Resources.TryGetValue("AppSubtleBackgroundBrush", out var sBg) && sBg is Brush sub ? sub : new SolidColorBrush(Color.FromArgb(255, 30, 36, 46)),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 6, 12, 6)
        };
        var copyBtnText = new TextBlock { Text = loc["Suggestions_FeedbackCopyBtn"], FontSize = 12 };
        var copyBtnContent = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        copyBtnContent.Children.Add(new FontIcon { Glyph = "\uE8C8", FontSize = 12 });
        copyBtnContent.Children.Add(copyBtnText);
        copyEmailBtn.Content = copyBtnContent;

        copyEmailBtn.Click += async (s, e) =>
        {
            FeedbackService.CopyEmailToClipboard();
            copyBtnText.Text = loc["Suggestions_FeedbackCopied"];
            await Task.Delay(2000);
            copyBtnText.Text = loc["Suggestions_FeedbackCopyBtn"];
        };
        fbButtonRow.Children.Add(copyEmailBtn);

        feedbackStack.Children.Add(fbButtonRow);
        feedbackCard.Child = feedbackStack;
        panel.Children.Add(feedbackCard);

        // Opción 1: Crear carpetas dedicadas recomendadas
        var folderCard = new Border
        {
            Background = Application.Current.Resources.TryGetValue("AppCardBackgroundBrush", out var cBg) && cBg is Brush cb ? cb : new SolidColorBrush(Color.FromArgb(255, 22, 26, 34)),
            BorderBrush = Application.Current.Resources.TryGetValue("AppCardBorderBrush", out var cBd) && cBd is Brush bd ? bd : new SolidColorBrush(Color.FromArgb(255, 37, 43, 55)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14)
        };
        var folderStack = new StackPanel { Spacing = 8 };
        folderStack.Children.Add(new TextBlock
        {
            Text = loc["Suggestions_Opt1Title"],
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            FontSize = 14
        });
        folderStack.Children.Add(new TextBlock
        {
            Text = loc["Suggestions_Opt1Desc"],
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12
        });

        var createFolderBtn = new Button
        {
            Content = loc["Suggestions_Opt1Button"],
            Background = new SolidColorBrush(Color.FromArgb(255, 0, 120, 212)),
            Foreground = new SolidColorBrush(Colors.White),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 6, 12, 6)
        };
        folderStack.Children.Add(createFolderBtn);
        folderCard.Child = folderStack;
        panel.Children.Add(folderCard);

        // Opción 2: Arrastrar y Soltar (Drag & Drop)
        var dndCard = new Border
        {
            Background = Application.Current.Resources.TryGetValue("AppCardBackgroundBrush", out var cBg2) && cBg2 is Brush cb2 ? cb2 : new SolidColorBrush(Color.FromArgb(255, 22, 26, 34)),
            BorderBrush = Application.Current.Resources.TryGetValue("AppCardBorderBrush", out var cBd2) && cBd2 is Brush bd2 ? bd2 : new SolidColorBrush(Color.FromArgb(255, 37, 43, 55)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14)
        };
        var dndStack = new StackPanel { Spacing = 6 };
        dndStack.Children.Add(new TextBlock
        {
            Text = loc["Suggestions_Opt2Title"],
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            FontSize = 14
        });
        dndStack.Children.Add(new TextBlock
        {
            Text = loc["Suggestions_Opt2Desc"],
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12
        });
        dndCard.Child = dndStack;
        panel.Children.Add(dndCard);

        // Opción 3: Apoyar al desarrollador en Ko-fi
        var supportCard = new Border
        {
            Background = Application.Current.Resources.TryGetValue("AppCardBackgroundBrush", out var cBg3) && cBg3 is Brush cb3 ? cb3 : new SolidColorBrush(Color.FromArgb(255, 22, 26, 34)),
            BorderBrush = Application.Current.Resources.TryGetValue("AppCardBorderBrush", out var cBd3) && cBd3 is Brush bd3 ? bd3 : new SolidColorBrush(Color.FromArgb(255, 37, 43, 55)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14)
        };
        var supportStack = new StackPanel { Spacing = 6 };
        supportStack.Children.Add(new TextBlock
        {
            Text = loc["Suggestions_SupportTitle"],
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            FontSize = 14
        });
        supportStack.Children.Add(new TextBlock
        {
            Text = loc["Suggestions_SupportDesc"],
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12
        });
        var supportBtn = new Button
        {
            Content = loc["Suggestions_SupportBtn"],
            Background = new SolidColorBrush(Color.FromArgb(255, 255, 94, 91)),
            Foreground = new SolidColorBrush(Colors.White),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 6, 12, 6),
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        };
        supportBtn.Click += async (s, e) =>
        {
            try
            {
                await Windows.System.Launcher.LaunchUriAsync(new Uri("https://ko-fi.com/d1jkstra"));
            }
            catch { }
        };
        supportStack.Children.Add(supportBtn);
        supportCard.Child = supportStack;
        panel.Children.Add(supportCard);

        var dialog = new ContentDialog
        {
            Title = isFirstRun ? loc["Suggestions_WelcomeTitle"] : loc["Suggestions_TipsTitle"],
            Content = panel,
            CloseButtonText = loc["Suggestions_CloseBtn"],
            XamlRoot = this.XamlRoot
        };

        createFolderBtn.Click += async (s, args) =>
        {
            createFolderBtn.IsEnabled = false;
            createFolderBtn.Content = loc["Suggestions_Opt1Creating"];
            var (mangaFolder, booksFolder) = await AppServices.WatcherService.SetupDefaultRecommendedFoldersAsync();
            createFolderBtn.Content = loc["Suggestions_Opt1Success"];
            await Task.Delay(1000);
            dialog.Hide();
            _ = MangaLibraryViewControl.ViewModel.LoadBooksAsync();
            _ = BookLibraryViewControl.ViewModel.LoadBooksAsync();
        };

        await dialog.ShowAsync();
    }

    #region Apertura Directa y Drag & Drop

    private async void OnTopBarOpenFileClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new Windows.Storage.Pickers.FileOpenPicker();
            picker.ViewMode = Windows.Storage.Pickers.PickerViewMode.List;
            picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.ComputerFolder;
            picker.FileTypeFilter.Add(".cbz");
            picker.FileTypeFilter.Add(".cbr");
            picker.FileTypeFilter.Add(".cb7");
            picker.FileTypeFilter.Add(".epub");
            picker.FileTypeFilter.Add(".pdf");
            picker.FileTypeFilter.Add(".zip");
            picker.FileTypeFilter.Add(".rar");

            var hwnd = MainWindow.Instance.WindowHandle;
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);

            var file = await picker.PickSingleFileAsync();
            if (file != null)
            {
                await OpenDroppedItemAsync(file.Path);
            }
        }
        catch (Exception ex)
        {
            var errorDialog = new ContentDialog
            {
                Title = "Error al abrir selector",
                Content = $"No se pudo abrir el selector de archivos: {ex.Message}",
                CloseButtonText = "Cerrar",
                XamlRoot = this.XamlRoot
            };
            await errorDialog.ShowAsync();
        }
    }

    private void OnMainGridDragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            e.AcceptedOperation = DataPackageOperation.Copy;
            e.DragUIOverride.Caption = AppServices.Loc["TopBar_DragCaption"];
            e.DragUIOverride.IsCaptionVisible = true;
            e.DragUIOverride.IsContentVisible = true;

            DragDropVisualOverlay.Visibility = Visibility.Visible;
        }
    }

    private void OnMainGridDragLeave(object sender, DragEventArgs e)
    {
        DragDropVisualOverlay.Visibility = Visibility.Collapsed;
    }

    private async void OnMainGridDrop(object sender, DragEventArgs e)
    {
        var deferral = e.GetDeferral();
        try
        {
            DragDropVisualOverlay.Visibility = Visibility.Collapsed;

            if (e.DataView.Contains(StandardDataFormats.StorageItems))
            {
                var items = await e.DataView.GetStorageItemsAsync();
                if (items.Count > 0)
                {
                    var item = items[0];
                    await OpenDroppedItemAsync(item.Path);
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Drop Error] {ex}");
        }
        finally
        {
            deferral.Complete();
        }
    }

    public async Task OpenDroppedItemAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;

        try
        {
            var detection = await AppServices.DetectionService.DetectFileAsync(path);
            if (detection.Format == FormatType.Unknown)
            {
                var errorDialog = new ContentDialog
                {
                    Title = "Formato no compatible",
                    Content = $"El archivo '{System.IO.Path.GetFileName(path)}' no es un formato de manga o libro compatible (.cbz, .cbr, .epub, .pdf, .zip, .rar).",
                    CloseButtonText = "Entendido",
                    XamlRoot = this.XamlRoot
                };
                await errorDialog.ShowAsync();
                return;
            }

            var book = await AppServices.BookRepository.GetByPathAsync(path);
            if (book == null)
            {
                var fileInfo = new System.IO.FileInfo(path);
                book = new Book
                {
                    FilePath = path,
                    FileName = fileInfo.Name,
                    FileSize = fileInfo.Exists ? fileInfo.Length : 0,
                    DateAdded = DateTime.UtcNow,
                    Format = detection.Format,
                    ContentType = detection.SuggestedContentType,
                    Title = System.IO.Path.GetFileNameWithoutExtension(fileInfo.Name),
                    QuickHash = AppServices.DetectionService.ComputeQuickHash(path)
                };

                try
                {
                    // Extraer metadatos reales (autor, descripción, páginas...) igual que el escáner
                    await AppServices.ScannerService.PopulateMetadataAsync(book);
                    book.CoverPath = await AppServices.CoverService.GetOrCreateCoverAsync(book);
                }
                catch { /* metadatos/portada no críticos */ }
                await AppServices.BookRepository.AddAsync(book);
            }

            if (book.ContentType == ContentType.Manga ||
                book.Format == FormatType.Cbz ||
                book.Format == FormatType.Cbr ||
                book.Format == FormatType.Cb7 ||
                book.Format == FormatType.Pdf)
            {
                OpenMangaReader(book);
            }
            else
            {
                OpenEpubReader(book);
            }
        }
        catch (Exception ex)
        {
            var errorDialog = new ContentDialog
            {
                Title = "Error al abrir archivo",
                Content = $"No se pudo abrir el archivo: {ex.Message}",
                CloseButtonText = "Cerrar",
                XamlRoot = this.XamlRoot
            };
            await errorDialog.ShowAsync();
        }
    }

    #endregion

    private void ShowBookDetail(Book book, IEnumerable<Book> shelfContext)
    {
        var shelf = shelfContext.ToList();
        if (book.ContentType == ContentType.Manga)
        {
            BookDetailOverlay.Visibility = Visibility.Collapsed;
            BookDetailOverlay.ViewModel.Reset();
            MangaDetailOverlay.ViewModel.Reset();
            MangaDetailOverlay.Visibility = Visibility.Visible;
            _ = MangaDetailOverlay.ViewModel.SetBookAsync(book, shelf);
        }
        else
        {
            MangaDetailOverlay.Visibility = Visibility.Collapsed;
            MangaDetailOverlay.ViewModel.Reset();
            BookDetailOverlay.ViewModel.Reset();
            BookDetailOverlay.Visibility = Visibility.Visible;
            _ = BookDetailOverlay.ViewModel.SetBookAsync(book, shelf);
        }
    }

    private void RefreshAllLibraries()
    {
        _ = MangaLibraryViewControl.ViewModel.LoadBooksAsync();
        _ = BookLibraryViewControl.ViewModel.LoadBooksAsync();
        _ = HomeViewControl.ViewModel.LoadAsync();
    }

    public void RequestRefreshLibraries() => RefreshAllLibraries();

    public void OpenConvertedEpub(Book epubBook)
    {
        BookDetailOverlay.Visibility = Visibility.Collapsed;
        BookDetailOverlay.ViewModel.Reset();
        MangaDetailOverlay.Visibility = Visibility.Collapsed;
        MangaDetailOverlay.ViewModel.Reset();
        RefreshAllLibraries();
        OpenEpubReader(epubBook);
    }

    private void OpenMangaReader(Book book) => OpenMangaReader(book, null);

    private void OpenMangaReader(Book book, int? jumpToPage)
    {
        if (EpubReaderOverlay.Visibility == Visibility.Visible)
        {
            EpubReaderOverlay.StopAllAudio();
            _ = EpubReaderOverlay.ViewModel.FlushOnAppExitAsync();
        }
        if (MangaReaderOverlay.Visibility == Visibility.Visible)
        {
            _ = MangaReaderOverlay.ViewModel.FlushOnAppExitAsync();
        }

        NavView.Visibility = Visibility.Collapsed;
        EpubReaderOverlay.Visibility = Visibility.Collapsed;
        MangaReaderOverlay.Visibility = Visibility.Visible;
        _ = MangaReaderOverlay.ViewModel.OpenBookAsync(book, jumpToPage);
    }

    private void OpenEpubReader(Book book)
    {
        EpubReaderOverlay.StopAllAudio();
        if (EpubReaderOverlay.Visibility == Visibility.Visible)
        {
            _ = EpubReaderOverlay.ViewModel.FlushOnAppExitAsync();
        }
        if (MangaReaderOverlay.Visibility == Visibility.Visible)
        {
            _ = MangaReaderOverlay.ViewModel.FlushOnAppExitAsync();
        }

        NavView.Visibility = Visibility.Collapsed;
        MangaReaderOverlay.Visibility = Visibility.Collapsed;
        EpubReaderOverlay.Visibility = Visibility.Visible;
        _ = EpubReaderOverlay.ViewModel.OpenBookAsync(book);
    }

    private void DismissActiveReaders()
    {
        bool anyOpen = EpubReaderOverlay.Visibility == Visibility.Visible ||
                       MangaReaderOverlay.Visibility == Visibility.Visible;
        if (!anyOpen) return;

        if (EpubReaderOverlay.Visibility == Visibility.Visible)
        {
            EpubReaderOverlay.StopAllAudio();
            EpubReaderOverlay.Visibility = Visibility.Collapsed;
            _ = EpubReaderOverlay.ViewModel.CloseAsync();
        }

        if (MangaReaderOverlay.Visibility == Visibility.Visible)
        {
            MangaReaderOverlay.Visibility = Visibility.Collapsed;
            _ = MangaReaderOverlay.ViewModel.CloseAsync();
        }

        if (MainWindow.Instance?.IsFullScreen == true)
        {
            MainWindow.Instance.SetFullScreen(false);
        }

        NavView.Visibility = Visibility.Visible;
    }

    public bool HasActiveReaderOpen =>
        EpubReaderOverlay.Visibility == Visibility.Visible ||
        MangaReaderOverlay.Visibility == Visibility.Visible;

    public async Task FlushActiveSessionOnExitAsync()
    {
        try { EpubReaderOverlay.StopAllAudio(); } catch { }
        try { await EpubReaderOverlay.ViewModel.FlushOnAppExitAsync(); } catch { }
        try { await MangaReaderOverlay.ViewModel.FlushOnAppExitAsync(); } catch { }
    }

    private void CloseReaders()
    {
        MangaReaderOverlay.Visibility = Visibility.Collapsed;
        EpubReaderOverlay.Visibility = Visibility.Collapsed;
        NavView.Visibility = Visibility.Visible;

        _ = MangaLibraryViewControl.ViewModel.LoadBooksAsync();
        _ = BookLibraryViewControl.ViewModel.LoadBooksAsync();
        _ = HomeViewControl.ViewModel.LoadAsync();
    }
}
