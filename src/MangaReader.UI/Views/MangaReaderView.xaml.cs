using System.ComponentModel;
using System.Runtime.InteropServices;
using MangaReader.Domain.Models;
using MangaReader.UI.ViewModels;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace MangaReader.UI.Views;

public sealed partial class MangaReaderView : UserControl
{
    public MangaReaderViewModel ViewModel { get; }

    private DispatcherTimer? _hudTimer;
    private bool _suppressZoomSync;
    private bool _verticalAutoAdvancePending;
    // Valor de slider que el ViewModel escribió de forma programática: evita re-renderizar en bucle
    private double _expectedSliderValue = 1;

    public MangaReaderView()
    {
        InitializeComponent();
        ViewModel = new MangaReaderViewModel();
        SetupHudTimer();
        HookViewModel();
    }

    public MangaReaderView(MangaReaderViewModel viewModel)
    {
        InitializeComponent();
        ViewModel = viewModel;
        SetupHudTimer();
        HookViewModel();
    }

    private void HookViewModel()
    {
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        ViewModel.OnFullScreenToggleRequested += ApplyFullScreen;
        Loaded += (_, _) =>
        {
            _ = this.Focus(FocusState.Programmatic);
            UpdateVerticalImageWidth();
            ApplyLocalization();
        };
        Unloaded += (_, _) =>
        {
            _hudTimer?.Stop();
            SetCursorVisible(true);
        };
        Services.AppServices.Loc.LanguageChanged += () => DispatcherQueue.TryEnqueue(ApplyLocalization);
    }

    private void ApplyLocalization()
    {
        var loc = Services.AppServices.Loc;
        bool isEs = loc.IsSpanish;

        if (BtnLibraryText != null) BtnLibraryText.Text = isEs ? "Biblioteca" : "Library";
        if (BtnSearchText != null) BtnSearchText.Text = isEs ? "Buscar" : "Search";
        if (BtnToggleSearch != null) ToolTipService.SetToolTip(BtnToggleSearch, isEs ? "Buscar en el contenido (Ctrl+F)" : "Search content (Ctrl+F)");
        if (BtnDirection != null) ToolTipService.SetToolTip(BtnDirection, isEs ? "Dirección: RTL (manga) → LTR → Vertical (webtoon)" : "Direction: RTL (manga) → LTR → Vertical (webtoon)");
        if (BtnViewMode != null) ToolTipService.SetToolTip(BtnViewMode, isEs ? "Alternar 1 / 2 páginas (M)" : "Toggle 1 / 2 pages (M)");
        if (BtnZoomOut != null) ToolTipService.SetToolTip(BtnZoomOut, isEs ? "Alejar (-)" : "Zoom out (-)");
        if (BtnZoomReset != null) ToolTipService.SetToolTip(BtnZoomReset, isEs ? "Restablecer zoom (0)" : "Reset zoom (0)");
        if (BtnZoomIn != null) ToolTipService.SetToolTip(BtnZoomIn, isEs ? "Acercar (+)" : "Zoom in (+)");
        if (BtnFullScreen != null) ToolTipService.SetToolTip(BtnFullScreen, isEs ? "Pantalla completa (F11)" : "Full screen (F11)");
        if (SearchBox != null) SearchBox.PlaceholderText = isEs ? "Buscar en este cómic…" : "Search in this comic…";
        if (BtnIndexBookText != null) BtnIndexBookText.Text = isEs ? "Indexar libro" : "Index book";
        if (BtnPrevPage != null) ToolTipService.SetToolTip(BtnPrevPage, isEs ? "Página anterior" : "Previous page");
        if (BtnPrevPageText != null) BtnPrevPageText.Text = isEs ? "Anterior" : "Previous";
        if (BtnNextPage != null) ToolTipService.SetToolTip(BtnNextPage, isEs ? "Página siguiente" : "Next page");
        if (BtnNextPageText != null) BtnNextPageText.Text = isEs ? "Siguiente" : "Next";

        Bindings.Update();
    }

    // Función usada por las expresiones x:Bind inline del XAML (debe ser de instancia para la clasificación compilada)
    private Visibility Vis(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    private bool Not(bool value) => !value;

    private VerticalAlignment VerticalHostAlignment(bool isVertical)
        => isVertical ? VerticalAlignment.Top : VerticalAlignment.Center;

    private string BookmarkGlyph(bool isBookmarked) => isBookmarked ? "\uE8A5" : "\uE8A4";

    private string BookmarkToolTip(bool isBookmarked) => isBookmarked ? "Página marcada (B) - Clic para desmarcar" : "Marcar página (B)";

    private Microsoft.UI.Xaml.Media.Brush BookmarkBrush(bool isBookmarked)
    {
        if (isBookmarked)
            return new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 255, 185, 0));
        return Application.Current.Resources.TryGetValue("AppTextPrimaryBrush", out var b) && b is Microsoft.UI.Xaml.Media.Brush brush
            ? brush
            : new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.White);
    }

    private Visibility BookmarkEmptyVis(int count) => count == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void SetupHudTimer()
    {
        _hudTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _hudTimer.Tick += (s, e) =>
        {
            if (ViewModel.IsFullScreen)
            {
                ViewModel.IsHudVisible = false;
                SetCursorVisible(false);
            }
            _hudTimer.Stop();
        };
    }

    private void RestartHudTimer()
    {
        _hudTimer?.Stop();
        _hudTimer?.Start();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MangaReaderViewModel.PrimaryImage):
                // Restaurar scroll si se reanuda lectura, o volver al origen en página nueva
                _suppressZoomSync = true;
                if (ViewModel.PendingRestoreScrollOffset.HasValue)
                {
                    double targetOffset = ViewModel.PendingRestoreScrollOffset.Value;
                    ViewModel.PendingRestoreScrollOffset = null;
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        PageScrollViewer.ChangeView(null, targetOffset, null, disableAnimation: true);
                    });
                }
                else
                {
                    PageScrollViewer.ChangeView(0, 0, null);
                }
                _suppressZoomSync = false;
                UpdateVerticalImageWidth();
                break;

            case nameof(MangaReaderViewModel.CurrentPage):
                _expectedSliderValue = ViewModel.CurrentPage;
                break;

            case nameof(MangaReaderViewModel.ZoomFactor):
                ApplyZoomFromViewModel();
                break;

            case nameof(MangaReaderViewModel.IsVerticalMode):
                UpdateVerticalImageWidth();
                break;
        }
    }

    private void ApplyZoomFromViewModel()
    {
        if (_suppressZoomSync) return;

        double target = Math.Clamp(ViewModel.ZoomFactor, PageScrollViewer.MinZoomFactor, PageScrollViewer.MaxZoomFactor);
        if (Math.Abs(PageScrollViewer.ZoomFactor - target) > 0.01)
        {
            _suppressZoomSync = true;
            PageScrollViewer.ChangeView(null, null, (float)target);
            _suppressZoomSync = false;
        }
    }

    private void OnScrollViewerSizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateVerticalImageWidth();
    }

    private void UpdateVerticalImageWidth()
    {
        double width = PageScrollViewer.ViewportWidth;
        if (width > 1)
        {
            // En monitores de escritorio (1080p, 1440p, 4K), estirar la imagen al 100% del ancho del monitor
            // (1920px+) hace que los paneles de manga/webtoon se agranden excesivamente volviéndose ilegibles.
            // Acotamos a un ancho máximo ergonómico de lectura (800px) centrado en pantalla, tal como hacen
            // los visores de Webtoons y Tachiyomi en escritorio.
            double targetWidth = Math.Min(width, 800);
            VerticalImage.Width = targetWidth;
        }
    }

    private void OnScrollViewChanged(object sender, ScrollViewerViewChangedEventArgs e)
    {
        // Sincroniza el zoom del ViewModel con pellizcos / ctrl+rueda (WinUI no expone ZoomChanged)
        if (!_suppressZoomSync && Math.Abs(ViewModel.ZoomFactor - PageScrollViewer.ZoomFactor) > 0.01)
        {
            _suppressZoomSync = true;
            ViewModel.ZoomFactor = PageScrollViewer.ZoomFactor;
            _suppressZoomSync = false;
        }

        // Monitorear y registrar el scroll vertical actual para reanudación exacta
        if (!_suppressZoomSync && Math.Abs(ViewModel.ScrollOffset - PageScrollViewer.VerticalOffset) > 5)
        {
            ViewModel.UpdateScrollPosition(PageScrollViewer.VerticalOffset);
        }

        // Webtoon: al llegar al fondo se pasa a la siguiente página automáticamente
        if (!ViewModel.IsVerticalMode || _verticalAutoAdvancePending) return;
        if (ViewModel.CurrentPage >= ViewModel.TotalPages) return;

        double remaining = PageScrollViewer.ScrollableHeight - PageScrollViewer.VerticalOffset;
        if (remaining < 12)
        {
            _verticalAutoAdvancePending = true;
            _ = AdvanceVerticalPageAsync();
        }
    }

    private async Task AdvanceVerticalPageAsync()
    {
        try
        {
            await ViewModel.NextPageAsync();
            PageScrollViewer.ChangeView(0, 0, null);
        }
        finally
        {
            _verticalAutoAdvancePending = false;
        }
    }

    private bool _cursorVisible = true;
    private void SetCursorVisible(bool visible)
    {
        if (_cursorVisible == visible) return;
        _cursorVisible = visible;
        try
        {
            // Custom (id 0) es el cursor "invisible" estándar de WinUI
            var type = visible ? Windows.UI.Core.CoreCursorType.Arrow : Windows.UI.Core.CoreCursorType.Custom;
            ProtectedCursor = InputCursor.CreateFromCoreCursor(new Windows.UI.Core.CoreCursor(type, 0));
        }
        catch
        {
            // No crítico: algunos entornos de diseño no soportan cursores personalizados
        }
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (ViewModel.IsFullScreen && !ViewModel.IsHudVisible)
        {
            ViewModel.IsHudVisible = true;
        }
        SetCursorVisible(true);
        RestartHudTimer();
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        bool rtl = ViewModel.Direction == ReadingDirection.RightToLeft;

        // Ctrl+F abre el panel de búsqueda de contenido (antes de que F entre a pantalla completa)
        bool ctrlDown = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        if (ctrlDown && e.Key == VirtualKey.F)
        {
            ViewModel.IsSearchOpen = true;
            SearchBox.Focus(FocusState.Programmatic);
            e.Handled = true;
            return;
        }

        // No interceptar atajos de lectura mientras el usuario escribe en un campo de texto
        if (e.Key != VirtualKey.Escape &&
            (e.OriginalSource is TextBox || FocusManager.GetFocusedElement(this.XamlRoot) is TextBox))
        {
            return;
        }

        switch (e.Key)
        {
            case VirtualKey.Left:
            case VirtualKey.A:
            case VirtualKey.GamepadDPadLeft:
            case VirtualKey.GamepadLeftShoulder:
            case VirtualKey.GamepadLeftTrigger:
                if (rtl) _ = ViewModel.NextPageAsync(); else _ = ViewModel.PreviousPageAsync();
                e.Handled = true;
                break;

            case VirtualKey.Right:
            case VirtualKey.D:
            case VirtualKey.Space:
            case VirtualKey.PageDown:
            case VirtualKey.GamepadDPadRight:
            case VirtualKey.GamepadRightShoulder:
            case VirtualKey.GamepadRightTrigger:
            case VirtualKey.GamepadA:
                if (rtl) _ = ViewModel.PreviousPageAsync(); else _ = ViewModel.NextPageAsync();
                e.Handled = true;
                break;

            case VirtualKey.PageUp:
                if (rtl) _ = ViewModel.NextPageAsync(); else _ = ViewModel.PreviousPageAsync();
                e.Handled = true;
                break;

            case VirtualKey.Home:
                _ = ViewModel.GoToFirstPageAsync();
                e.Handled = true;
                break;

            case VirtualKey.End:
                _ = ViewModel.GoToLastPageAsync();
                e.Handled = true;
                break;

            case VirtualKey.B:
                BookmarkFlyout.ShowAt(BtnBookmark);
                e.Handled = true;
                break;

            case VirtualKey.GamepadB:
            case VirtualKey.Escape:
                if (ViewModel.IsFullScreen)
                {
                    ViewModel.ToggleFullScreen();
                }
                else
                {
                    _ = ViewModel.CloseAsync();
                }
                e.Handled = true;
                break;

            case VirtualKey.Add:
                ViewModel.ZoomIn();
                e.Handled = true;
                break;

            case VirtualKey.Subtract:
                ViewModel.ZoomOut();
                e.Handled = true;
                break;

            case VirtualKey.Number0:
            case VirtualKey.NumberPad0:
                ViewModel.ResetZoom();
                e.Handled = true;
                break;

            case VirtualKey.M:
                _ = ViewModel.ToggleViewModeAsync();
                e.Handled = true;
                break;

            case VirtualKey.C:
                ViewModel.ToggleAutoCropBorders();
                e.Handled = true;
                break;

            case VirtualKey.R:
                ViewModel.ToggleDirection();
                e.Handled = true;
                break;

            case VirtualKey.H:
                ViewModel.ToggleHud();
                e.Handled = true;
                break;

            case VirtualKey.F:
            case VirtualKey.F11:
                ViewModel.ToggleFullScreen();
                e.Handled = true;
                break;
        }
    }

    private void OnLeftZoneClicked(object sender, RoutedEventArgs e)
    {
        // En RTL: hacer clic a la izquierda avanza (sentido manga)
        if (ViewModel.Direction == ReadingDirection.RightToLeft)
            _ = ViewModel.NextPageAsync();
        else
            _ = ViewModel.PreviousPageAsync();
    }

    private void OnRightZoneClicked(object sender, RoutedEventArgs e)
    {
        // En RTL: hacer clic a la derecha retrocede
        if (ViewModel.Direction == ReadingDirection.RightToLeft)
            _ = ViewModel.PreviousPageAsync();
        else
            _ = ViewModel.NextPageAsync();
    }

    private void OnCenterZoneClicked(object sender, RoutedEventArgs e)
    {
        // Un toque directo en el centro alterna el HUD sin mover la página
        ViewModel.ToggleHud();
    }

    private void OnPreviousClicked(object sender, RoutedEventArgs e)
    {
        _ = ViewModel.PreviousPageAsync();
    }

    private void OnNextClicked(object sender, RoutedEventArgs e)
    {
        _ = ViewModel.NextPageAsync();
    }

    private void OnPageSliderValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        // Ignora cambios programáticos provenientes del ViewModel
        if (Math.Abs(e.NewValue - _expectedSliderValue) < 0.001) return;

        // Durante el arrastre no se renderiza página por página; se espera a soltar la perilla
        if (PageSlider.IsFocusEngaged) return;

        _ = ViewModel.GoToPageAsync((int)Math.Round(e.NewValue));
    }

    private void OnPageSliderFocusDisengaged(Control sender, FocusDisengagedEventArgs args)
    {
        _ = ViewModel.GoToPageAsync((int)Math.Round(PageSlider.Value));
    }

    private void OnToggleDirectionClicked(object sender, RoutedEventArgs e)
    {
        ViewModel.ToggleDirection();
    }

    private void OnToggleViewModeClicked(object sender, RoutedEventArgs e)
    {
        _ = ViewModel.ToggleViewModeAsync();
    }

    private void OnToggleAutoCropClicked(object sender, RoutedEventArgs e)
    {
        ViewModel.ToggleAutoCropBorders();
    }

    private void OnZoomInClicked(object sender, RoutedEventArgs e) => ViewModel.ZoomIn();

    private void OnZoomOutClicked(object sender, RoutedEventArgs e) => ViewModel.ZoomOut();

    private void OnZoomResetClicked(object sender, RoutedEventArgs e) => ViewModel.ResetZoom();

    private void OnFullScreenClicked(object sender, RoutedEventArgs e) => ViewModel.ToggleFullScreen();

    private void OnCloseClicked(object sender, RoutedEventArgs e)
    {
        _ = ViewModel.CloseAsync();
    }

    private void OnSearchBoxKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == Windows.System.VirtualKey.Enter)
        {
            _ = ViewModel.SearchBookCommand.ExecuteAsync(null);
            e.Handled = true;
        }
        else if (e.Key == Windows.System.VirtualKey.Escape)
        {
            ViewModel.IsSearchOpen = false;
            e.Handled = true;
        }
    }

    private void OnIndexBookClicked(object sender, RoutedEventArgs e)
    {
        _ = ViewModel.IndexWholeBookCommand.ExecuteAsync(null);
    }

    private void OnSearchHitClicked(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is PageTextHit hit)
        {
            _ = ViewModel.GoToHitCommand.ExecuteAsync(hit);
            ViewModel.IsSearchOpen = false;
        }
    }

    private void OnBookmarkFlyoutOpened(object? sender, object e)
    {
        BookmarkFlyoutHeader.Text = $"Marcar página {ViewModel.CurrentPage}";
        BookmarkNoteBox.Text = ViewModel.GetCurrentPageBookmarkNote() ?? string.Empty;
        BookmarkNoteBox.SelectAll();
        BookmarkNoteBox.Focus(FocusState.Programmatic);
    }

    private void OnBookmarkNoteBoxKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            OnSaveBookmarkClicked(sender, e);
            e.Handled = true;
        }
    }

    private async void OnSaveBookmarkClicked(object sender, RoutedEventArgs e)
    {
        BookmarkFlyout.Hide();
        await ViewModel.SaveBookmarkAsync(ViewModel.CurrentPage, BookmarkNoteBox.Text);
    }

    private async void OnRemoveBookmarkClicked(object sender, RoutedEventArgs e)
    {
        BookmarkFlyout.Hide();
        await ViewModel.RemoveBookmarkAsync(ViewModel.CurrentPage);
    }

    private void OnToggleBookmarkClicked(object sender, RoutedEventArgs e) => _ = ViewModel.ToggleBookmarkAsync();

    private void OnGoToBookmarkClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is int page)
        {
            _ = ViewModel.GoToPageAsync(page);
        }
    }

    private void OnDeleteBookmarkClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string bookmarkId)
        {
            var bm = ViewModel.Bookmarks.FirstOrDefault(b => b.Id == bookmarkId);
            if (bm != null)
            {
                _ = ViewModel.DeleteBookmarkAsync(bm);
            }
        }
    }

    private void OnFilterNormalClicked(object sender, RoutedEventArgs e) => _ = ViewModel.SetImageFilterAsync(MangaImageFilter.None);
    private void OnFilterPureInkClicked(object sender, RoutedEventArgs e) => _ = ViewModel.SetImageFilterAsync(MangaImageFilter.PureInk);
    private void OnFilterHighContrastClicked(object sender, RoutedEventArgs e) => _ = ViewModel.SetImageFilterAsync(MangaImageFilter.HighContrast);
    private void OnFilterInvertedClicked(object sender, RoutedEventArgs e) => _ = ViewModel.SetImageFilterAsync(MangaImageFilter.Inverted);
    private void OnFilterWarmPaperClicked(object sender, RoutedEventArgs e) => _ = ViewModel.SetImageFilterAsync(MangaImageFilter.WarmPaper);

    private void ApplyFullScreen(bool isFullScreen)
    {
        try
        {
            MainWindow.Instance?.SetFullScreen(isFullScreen);
            if (isFullScreen)
            {
                RestartHudTimer();
            }
            else
            {
                ViewModel.IsHudVisible = true;
                SetCursorVisible(true);
            }
        }
        catch { }
    }
}
