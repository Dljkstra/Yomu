using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;
using Windows.Foundation;
using Windows.Foundation.Collections;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.UI.Xaml.Shapes;

// To learn more about WinUI, the WinUI project structure,
// and more about our project templates, see: http://aka.ms/winui-project-info.

namespace MangaReader.UI;

public partial class App : Application
{
    private Window? _window;

    private static void LogBoot(string msg)
    {
        try
        {
            string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MangaEpubReader");
            System.IO.Directory.CreateDirectory(dir);
            string path = System.IO.Path.Combine(dir, "boot.log");
            System.IO.File.AppendAllText(path, $"[{DateTime.Now:HH:mm:ss.fff}] {msg}\n");
        }
        catch { }
    }

    public App()
    {
        try
        {
            string webViewFolder = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MangaEpubReader", "WebView2");
            System.IO.Directory.CreateDirectory(webViewFolder);
            Environment.SetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER", webViewFolder);
        }
        catch { }

        LogBoot("App constructor start");
        InitializeComponent();
        LogBoot("App InitializeComponent finished");

        AppDomain.CurrentDomain.UnhandledException += (s, e) =>
        {
            LogBoot($"AppDomain UnhandledException: {e.ExceptionObject}");
        };

        TaskScheduler.UnobservedTaskException += (s, e) =>
        {
            LogBoot($"TaskScheduler UnobservedTaskException: {e.Exception}");
            e.SetObserved();
        };

        UnhandledException += (sender, e) =>
        {
            LogBoot($"UnhandledException: {e.Message} \n{e.Exception}");
            try
            {
                string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MangaEpubReader");
                System.IO.Directory.CreateDirectory(dir);
                string path = System.IO.Path.Combine(dir, "crash.txt");
                System.IO.File.WriteAllText(path, e.Exception?.ToString() ?? e.Message);
            }
            catch { }
        };
    }

    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        LogBoot("OnLaunched started");
        try
        {
            string? startupFilePath = null;

            // 1. Detección en modo empaquetado (MSIX) mediante Windows AppLifecycle
            try
            {
                var activatedArgs = Microsoft.Windows.AppLifecycle.AppInstance.GetCurrent().GetActivatedEventArgs();
                if (activatedArgs?.Kind == Microsoft.Windows.AppLifecycle.ExtendedActivationKind.File &&
                    activatedArgs.Data is Windows.ApplicationModel.Activation.IFileActivatedEventArgs fileArgs &&
                    fileArgs.Files.Count > 0)
                {
                    var path = fileArgs.Files[0].Path;
                    if (System.IO.File.Exists(path))
                    {
                        startupFilePath = path;
                    }
                }
            }
            catch { }

            // 2. Detección en modo desempaquetado mediante argumentos de línea de comandos
            if (string.IsNullOrEmpty(startupFilePath))
            {
                var cmdArgs = Environment.GetCommandLineArgs();
                if (cmdArgs.Length > 1)
                {
                    var candidate = cmdArgs[1].Trim('\"');
                    if (System.IO.File.Exists(candidate))
                    {
                        startupFilePath = candidate;
                    }
                }
            }

            try
            {
                var settings = Services.AppServices.SettingsRepository.GetSettingsAsync().GetAwaiter().GetResult();
                Services.AppServices.Loc.Initialize(settings.Language);
            }
            catch { }

            LogBoot($"Creating MainWindow (Startup file: {startupFilePath ?? "None"})");
            _window = new MainWindow(startupFilePath);
            LogBoot("Activating MainWindow");
            _window.Activate();
            LogBoot("MainWindow Activated");

            Services.AppServices.ThemeService.RegisterWindow(_window);
            _ = Services.AppServices.ThemeService.ApplySavedThemeAsync();
            LogBoot("Theme registered and applied");

            // Registrar Yomu en el menú 'Abrir con...' de Windows
            _ = Task.Run(() => MangaReader.Infrastructure.Services.WindowsIntegrationService.RegisterFileAssociations());
        }
        catch (Exception ex)
        {
            LogBoot($"OnLaunched Exception: {ex}");
            try
            {
                string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MangaEpubReader");
                System.IO.Directory.CreateDirectory(dir);
                string path = System.IO.Path.Combine(dir, "crash.txt");
                System.IO.File.WriteAllText(path, ex.ToString());
            }
            catch { }
        }
    }
}
