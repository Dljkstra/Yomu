using System;
using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;
using WinRT.Interop;

namespace MangaReader.UI;

public sealed partial class MainWindow : Window
{
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    private bool _exitFlushDone;

    public static MainWindow Instance { get; private set; } = null!;
    public IntPtr WindowHandle => WindowNative.GetWindowHandle(this);

    public MainWindow(string? startupFilePath = null)
    {
        Instance = this;
        InitializeComponent();
        UpdateTitle();
        Services.AppServices.Loc.LanguageChanged += () => DispatcherQueue.TryEnqueue(UpdateTitle);

        try
        {
            var appWindow = this.AppWindow;
            appWindow.Closing += OnAppWindowClosing;
            UpdateTitle();
            appWindow.Resize(new SizeInt32(1380, 880));

            var displayArea = DisplayArea.GetFromWindowId(appWindow.Id, DisplayAreaFallback.Primary);
            if (displayArea != null)
            {
                var centeredX = (displayArea.WorkArea.Width - 1380) / 2;
                var centeredY = (displayArea.WorkArea.Height - 880) / 2;
                appWindow.Move(new PointInt32(Math.Max(0, centeredX), Math.Max(0, centeredY)));
            }

            var hwnd = WindowHandle;
            ShowWindow(hwnd, 9); // SW_RESTORE
            SetForegroundWindow(hwnd);
        }
        catch { }

        Closed += (s, e) =>
        {
            try { Application.Current.Exit(); } catch { }
        };

        RootFrame.Navigate(typeof(MainPage), startupFilePath);
    }

    private async void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (_exitFlushDone || MainPage.Instance == null || !MainPage.Instance.HasActiveReaderOpen)
        {
            return;
        }

        args.Cancel = true;
        _exitFlushDone = true;

        try
        {
            var flushTask = MainPage.Instance.FlushActiveSessionOnExitAsync();
            await System.Threading.Tasks.Task.WhenAny(flushTask, System.Threading.Tasks.Task.Delay(1500));
        }
        catch { }

        try { Close(); } catch { }
    }

    public bool IsFullScreen => AppWindow?.Presenter?.Kind == AppWindowPresenterKind.FullScreen;

    public void ToggleFullScreen()
    {
        if (AppWindow == null) return;
        if (AppWindow.Presenter?.Kind == AppWindowPresenterKind.FullScreen)
        {
            AppWindow.SetPresenter(AppWindowPresenterKind.Default);
        }
        else
        {
            AppWindow.SetPresenter(AppWindowPresenterKind.FullScreen);
        }
    }

    public void SetFullScreen(bool fullScreen)
    {
        if (AppWindow == null) return;
        AppWindow.SetPresenter(fullScreen ? AppWindowPresenterKind.FullScreen : AppWindowPresenterKind.Default);
    }

    private void UpdateTitle()
    {
        string t = Services.AppServices.Loc.IsSpanish ? "Yomu - Lector de Manga y Libros" : "Yomu - Manga & Book Reader";
        Title = t;
        try { if (AppWindow != null) AppWindow.Title = t; } catch { }
    }
}
