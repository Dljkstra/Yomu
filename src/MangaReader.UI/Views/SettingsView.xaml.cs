using MangaReader.Domain.Models;
using MangaReader.UI.Services;
using MangaReader.UI.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace MangaReader.UI.Views;

public sealed partial class SettingsView : UserControl
{
    public SettingsViewModel ViewModel { get; }

    public SettingsView()
    {
        InitializeComponent();
        ViewModel = new SettingsViewModel();
        Loaded += async (s, e) =>
        {
            await ViewModel.InitializeAsync();
            ApplyLocalization();
        };
        AppServices.Loc.LanguageChanged += () => DispatcherQueue.TryEnqueue(ApplyLocalization);
    }

    public SettingsView(SettingsViewModel viewModel)
    {
        InitializeComponent();
        ViewModel = viewModel;
        Loaded += async (s, e) =>
        {
            await ViewModel.InitializeAsync();
            ApplyLocalization();
        };
        AppServices.Loc.LanguageChanged += () => DispatcherQueue.TryEnqueue(ApplyLocalization);
    }

    private void OnLanguageSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is RadioButtons rb && rb.SelectedIndex >= 0)
        {
            _ = ViewModel.SetLanguageAsync(rb.SelectedIndex);
        }
    }

    private void ApplyLocalization()
    {
        var loc = AppServices.Loc;
        if (SettingsMainTitle != null) SettingsMainTitle.Text = loc["Settings_Title"];
        if (SettingsLangHeader != null) SettingsLangHeader.Text = loc["Settings_LanguageHeader"];
        if (SettingsLangDesc != null) SettingsLangDesc.Text = loc["Settings_LanguageDesc"];
        if (RbLangSystem != null) RbLangSystem.Content = loc["Settings_LangSystem"];
        if (RbLangSpanish != null) RbLangSpanish.Content = loc["Settings_LangSpanish"];
        if (RbLangEnglish != null) RbLangEnglish.Content = loc["Settings_LangEnglish"];

        if (SettingsThemeHeader != null) SettingsThemeHeader.Text = loc["Settings_ThemeHeader"];
        if (SettingsThemeDesc != null) SettingsThemeDesc.Text = loc["Settings_ThemeDesc"];
        if (RbThemeSystem != null) RbThemeSystem.Content = loc["Settings_ThemeSystem"];
        if (RbThemeLight != null) RbThemeLight.Content = loc["Settings_ThemeLight"];
        if (RbThemeDark != null) RbThemeDark.Content = loc["Settings_ThemeDark"];

        bool isEs = loc.IsSpanish;
        if (SettingsWatchedHeader != null) SettingsWatchedHeader.Text = isEs ? "Carpetas Supervisadas" : "Watched Folders";
        if (SettingsWatchedDesc != null) SettingsWatchedDesc.Text = isEs ? "La aplicación solo examina las carpetas locales que tú autorices expresamente." : "The app only scans local folders that you explicitly authorize.";
        if (SettingsAddFolderText != null) SettingsAddFolderText.Text = isEs ? "Añadir carpeta" : "Add folder";
        if (SettingsNoWatchedText != null) SettingsNoWatchedText.Text = isEs ? "No hay carpetas supervisadas configuradas. Haz clic en 'Añadir carpeta' para que la app indexe cómics y libros automáticamente." : "No watched folders configured. Click 'Add folder' so the app can index comics and books automatically.";
        if (SettingsScanNowText != null) SettingsScanNowText.Text = isEs ? "Escanear carpetas ahora" : "Scan folders now";
        if (SettingsCancelScanText != null) SettingsCancelScanText.Text = isEs ? "Cancelar escaneo" : "Cancel scan";

        if (SettingsExclusionsHeader != null) SettingsExclusionsHeader.Text = isEs ? "Exclusiones de Escaneo" : "Scan Exclusions";
        if (SettingsExclusionsDesc != null) SettingsExclusionsDesc.Text = isEs ? "Omite rutas concretas o extensiones que no deseas importar en la biblioteca." : "Skip specific paths or extensions you don't want to import.";
        if (SettingsExclusionBox != null) SettingsExclusionBox.PlaceholderText = isEs ? "Ej: .tmp o D:\\Comics\\Privado" : "Ex: .tmp or D:\\Comics\\Private";
        if (SettingsExclusionTypeFolder != null) SettingsExclusionTypeFolder.Content = isEs ? "Carpeta" : "Folder";
        if (SettingsExclusionTypeFile != null) SettingsExclusionTypeFile.Content = isEs ? "Archivo" : "File";
        if (SettingsExclusionTypeExt != null) SettingsExclusionTypeExt.Content = isEs ? "Extensión" : "Extension";
        if (SettingsAddExclusionBtn != null) SettingsAddExclusionBtn.Content = isEs ? "Añadir exclusión" : "Add exclusion";
        if (SettingsNoExclusionsText != null) SettingsNoExclusionsText.Text = isEs ? "No hay reglas de exclusión configuradas." : "No exclusion rules configured.";

        if (SettingsHiddenHeader != null) SettingsHiddenHeader.Text = isEs ? "Elementos Ocultos de la Biblioteca" : "Hidden Library Items";
        if (SettingsHiddenDesc != null) SettingsHiddenDesc.Text = isEs ? "Los elementos ocultos permanecen en el disco sin eliminarse. Puedes restaurarlos en cualquier momento." : "Hidden items stay on disk without being deleted. You can restore them anytime.";
        if (SettingsNoHiddenText != null) SettingsNoHiddenText.Text = isEs ? "No hay elementos ocultos en la biblioteca." : "No hidden items in library.";

        if (SettingsBackupHeader != null) SettingsBackupHeader.Text = isEs ? "Copia de Seguridad y Restauración (.yomubackup)" : "Backup & Restore (.yomubackup)";
        if (SettingsBackupDesc != null) SettingsBackupDesc.Text = isEs ? "Exporta toda tu biblioteca (libros, mangas, categorías personalizadas, portadas y progreso) en un solo archivo para proteger tus datos o transferirlos a otro equipo." : "Export your entire library (books, mangas, custom categories, covers, and progress) in a single file to safeguard your data or transfer to another PC.";
        if (SettingsCreateBackupBtnText != null) SettingsCreateBackupBtnText.Text = isEs ? "Crear copia de respaldo..." : "Create backup...";
        if (SettingsRestoreBackupBtnText != null) SettingsRestoreBackupBtnText.Text = isEs ? "Restaurar copia de respaldo..." : "Restore backup...";

        if (SettingsWinIntegrationHeader != null) SettingsWinIntegrationHeader.Text = isEs ? "Integración con Windows ('Abrir con...')" : "Windows Integration ('Open with...')";
        if (SettingsWinIntegrationDesc != null) SettingsWinIntegrationDesc.Text = isEs ? "Registra Yomu en Windows para que puedas hacer clic derecho en cualquier cómic, manga o libro y abrirlo directamente desde el Explorador de Archivos sin permisos de administrador." : "Register Yomu in Windows so you can right-click any comic, manga, or book and open it directly from File Explorer without administrator privileges.";
        if (SettingsWinIntegrationBtnText != null) SettingsWinIntegrationBtnText.Text = isEs ? "Vincular con 'Abrir con...' de Windows" : "Link with Windows 'Open with...'";

        if (SettingsMaintenanceHeader != null) SettingsMaintenanceHeader.Text = isEs ? "Mantenimiento y Optimización" : "Maintenance & Optimization";
        if (SettingsMaintenanceDesc != null) SettingsMaintenanceDesc.Text = isEs ? "Optimiza el rendimiento de la biblioteca compactando la base de datos SQLite y liberando archivos de portadas huérfanas." : "Optimize library performance by compacting SQLite database and freeing orphaned cover files.";
        if (SettingsOptimizeBtnText != null) SettingsOptimizeBtnText.Text = isEs ? "Optimizar biblioteca y portadas" : "Optimize library & covers";
        if (SettingsResetDesc != null) SettingsResetDesc.Text = isEs ? "Si escaneaste por error una carpeta con demasiados archivos o deseas comenzar de cero, puedes restablecer la biblioteca local por completo." : "If you accidentally scanned a folder with too many files or wish to start fresh, you can completely reset the local library.";
        if (SettingsResetDbBtnText != null) SettingsResetDbBtnText.Text = isEs ? "Reiniciar base de datos de la biblioteca" : "Reset library database";

        if (SettingsUpdatesHeader != null) SettingsUpdatesHeader.Text = isEs ? "Acerca de Yomu y Actualizaciones" : "About Yomu & Updates";
        if (SettingsUpdatesDesc != null) SettingsUpdatesDesc.Text = isEs ? $"Yomu - Lector Profesional de Manga, Cómics y Libros (v{Services.UpdateCheckService.CurrentVersion}). Aplicación nativa de código abierto y enfocada en privacidad." : $"Yomu - Professional Manga, Comics & Book Reader (v{Services.UpdateCheckService.CurrentVersion}). Native open-source application focused on privacy.";
        if (SettingsCheckUpdatesBtnText != null) SettingsCheckUpdatesBtnText.Text = isEs ? "Buscar actualizaciones" : "Check for updates";
        if (BtnDownloadUpdate != null) BtnDownloadUpdate.Content = isEs ? "Descargar actualización" : "Download update";
        if (SettingsSupportHeader != null) SettingsSupportHeader.Text = loc["Settings_SupportHeader"];
        if (SettingsSupportDesc != null) SettingsSupportDesc.Text = loc["Settings_SupportDesc"];
        if (SettingsSupportBtnText != null) SettingsSupportBtnText.Text = loc["Settings_SupportBtn"];
        if (SettingsFeedbackHeader != null) SettingsFeedbackHeader.Text = loc["Settings_FeedbackHeader"];
        if (SettingsFeedbackDesc != null) SettingsFeedbackDesc.Text = loc["Settings_FeedbackDesc"];
        if (SettingsFeedbackBtnText != null) SettingsFeedbackBtnText.Text = loc["Settings_FeedbackBtn"];
        if (SettingsCopyEmailBtnText != null) SettingsCopyEmailBtnText.Text = loc["Settings_CopyEmailBtn"];
        Bindings.Update();
    }

    private void OnThemeSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (sender is RadioButtons rb && rb.SelectedIndex >= 0)
        {
            _ = ViewModel.ChangeThemeAsync(rb.SelectedIndex);
        }
    }

    private async void OnAddWatchedFolderClicked(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker();
        picker.SuggestedStartLocation = PickerLocationId.ComputerFolder;
        picker.FileTypeFilter.Add("*");

        var hwnd = MainWindow.Instance.WindowHandle;
        InitializeWithWindow.Initialize(picker, hwnd);

        var folder = await picker.PickSingleFolderAsync();
        if (folder != null)
        {
            await ViewModel.AddWatchedFolderAsync(folder.Path);
            _ = AppServices.WatcherService.RefreshWatchersAsync();
        }
    }

    private void OnTogglePauseFolderClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is WatchedFolder wf)
        {
            _ = ViewModel.TogglePauseFolderAsync(wf);
            _ = AppServices.WatcherService.RefreshWatchersAsync();
        }
    }

    private void OnDeleteFolderClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is WatchedFolder wf)
        {
            _ = ViewModel.DeleteWatchedFolderAsync(wf);
            _ = AppServices.WatcherService.RefreshWatchersAsync();
        }
    }

    private void OnStartScanClicked(object sender, RoutedEventArgs e)
    {
        _ = ViewModel.StartScanAsync();
    }

    private void OnCancelScanClicked(object sender, RoutedEventArgs e)
    {
        ViewModel.CancelScan();
    }

    private void OnAddExclusionClicked(object sender, RoutedEventArgs e)
    {
        _ = ViewModel.AddExclusionAsync();
    }

    private void OnDeleteExclusionClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ExcludedPattern p)
        {
            _ = ViewModel.DeleteExclusionAsync(p);
        }
    }

    private void OnRestoreHiddenBookClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is Book b)
        {
            _ = ViewModel.RestoreHiddenBookAsync(b);
        }
    }

    private async void OnExportBackupClicked(object sender, RoutedEventArgs e)
    {
        var picker = new FileSavePicker();
        picker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
        picker.FileTypeChoices.Add("Copia de seguridad JSON", new List<string> { ".json" });
        picker.SuggestedFileName = $"MangaReader_Backup_{DateTime.Now:yyyyMMdd_HHmmss}.json";

        var hwnd = MainWindow.Instance.WindowHandle;
        InitializeWithWindow.Initialize(picker, hwnd);

        var file = await picker.PickSaveFileAsync();
        if (file != null)
        {
            await ViewModel.ExportBackupAsync(file.Path);
        }
    }

    private async void OnImportBackupClicked(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker();
        picker.ViewMode = PickerViewMode.List;
        picker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
        picker.FileTypeFilter.Add(".json");

        var hwnd = MainWindow.Instance.WindowHandle;
        InitializeWithWindow.Initialize(picker, hwnd);

        var file = await picker.PickSingleFileAsync();
        if (file != null)
        {
            await ViewModel.ImportBackupAsync(file.Path);
        }
    }

    private void OnRegisterWindowsClicked(object sender, RoutedEventArgs e)
    {
        var ok = ViewModel.RegisterWindowsIntegration();
        if (ok)
        {
            WindowsIntegrationStatusText.Text = "✓ Registrado correctamente en Windows (.cbz, .cbr, .cb7, .epub, .pdf).";
        }
        else
        {
            WindowsIntegrationStatusText.Text = "No se pudo registrar la integración.";
        }
    }

    private async void OnResetDatabaseClicked(object sender, RoutedEventArgs e)
    {
        var confirmDialog = new ContentDialog
        {
            Title = "¿Reiniciar base de datos de la biblioteca?",
            Content = "Esta acción eliminará todos los mangas, libros y carpetas supervisadas de la biblioteca (los archivos originales en tu disco no se borrarán). ¿Deseas continuar?",
            PrimaryButtonText = "Sí, reiniciar todo",
            CloseButtonText = "Cancelar",
            DefaultButton = ContentDialogButton.Close,
            XamlRoot = this.XamlRoot
        };

        var result = await confirmDialog.ShowAsync();
        if (result == ContentDialogResult.Primary)
        {
            await ViewModel.ResetDatabaseAsync();
            var successDialog = new ContentDialog
            {
                Title = "Biblioteca reiniciada",
                Content = "La base de datos y la caché de portadas se han restablecido con éxito. Ahora la aplicación iniciará a máxima velocidad.",
                CloseButtonText = "Aceptar",
                XamlRoot = this.XamlRoot
            };
            await successDialog.ShowAsync();
        }
    }

    private void OnOptimizeLibraryClicked(object sender, RoutedEventArgs e)
    {
        _ = ViewModel.OptimizeLibraryCommand.ExecuteAsync(null);
    }

    private void OnCheckUpdatesClicked(object sender, RoutedEventArgs e)
    {
        _ = ViewModel.CheckUpdatesCommand.ExecuteAsync(null);
    }

    private async void OnDownloadUpdateClicked(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(ViewModel.UpdateUrl) && Uri.TryCreate(ViewModel.UpdateUrl, UriKind.Absolute, out var uri))
        {
            try
            {
                await Windows.System.Launcher.LaunchUriAsync(uri);
            }
            catch { }
        }
    }

    private async void OnSupportKofiClicked(object sender, RoutedEventArgs e)
    {
        try
        {
            await Windows.System.Launcher.LaunchUriAsync(new Uri("https://ko-fi.com/d1jkstra"));
        }
        catch { }
    }

    private async void OnCreateBackupClicked(object sender, RoutedEventArgs e)
    {
        var loc = Services.AppServices.Loc;
        bool isEs = loc.IsSpanish;

        try
        {
            var picker = new FileSavePicker();
            picker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
            picker.SuggestedFileName = $"Yomu_Backup_{DateTime.Now:yyyyMMdd_HHmm}";
            picker.FileTypeChoices.Add(isEs ? "Copia de seguridad de Yomu (*.yomubackup)" : "Yomu Backup (*.yomubackup)", new List<string> { ".yomubackup" });
            picker.FileTypeChoices.Add(isEs ? "Archivo comprimido ZIP (*.zip)" : "ZIP Archive (*.zip)", new List<string> { ".zip" });

            var hwnd = MainWindow.Instance.WindowHandle;
            InitializeWithWindow.Initialize(picker, hwnd);

            var file = await picker.PickSaveFileAsync();
            if (file != null)
            {
                bool success = await ViewModel.CreateBackupAsync(file.Path);
                var dialog = new ContentDialog
                {
                    Title = success
                        ? (isEs ? "Copia de seguridad completada" : "Backup Completed")
                        : (isEs ? "Error al crear la copia de seguridad" : "Backup Failed"),
                    Content = success
                        ? (isEs ? $"Se ha guardado tu copia de seguridad correctamente en:\n{file.Path}" : $"Your backup has been saved successfully at:\n{file.Path}")
                        : (isEs ? "No se pudo generar el archivo de respaldo. Verifica los permisos de escritura." : "Could not create the backup file. Check write permissions."),
                    CloseButtonText = isEs ? "Aceptar" : "OK",
                    XamlRoot = this.XamlRoot
                };
                await dialog.ShowAsync();
            }
        }
        catch (Exception ex)
        {
            var errDialog = new ContentDialog
            {
                Title = isEs ? "Error" : "Error",
                Content = ex.Message,
                CloseButtonText = isEs ? "Aceptar" : "OK",
                XamlRoot = this.XamlRoot
            };
            await errDialog.ShowAsync();
        }
    }

    private async void OnRestoreBackupClicked(object sender, RoutedEventArgs e)
    {
        var loc = Services.AppServices.Loc;
        bool isEs = loc.IsSpanish;

        try
        {
            var picker = new FileOpenPicker();
            picker.ViewMode = PickerViewMode.List;
            picker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
            picker.FileTypeFilter.Add(".yomubackup");
            picker.FileTypeFilter.Add(".zip");

            var hwnd = MainWindow.Instance.WindowHandle;
            InitializeWithWindow.Initialize(picker, hwnd);

            var file = await picker.PickSingleFileAsync();
            if (file != null)
            {
                var confirmDialog = new ContentDialog
                {
                    Title = isEs ? "¿Restaurar copia de seguridad?" : "Restore Backup?",
                    Content = isEs
                        ? "Esta acción reemplazará la biblioteca, categorías y progreso actuales con los datos del archivo seleccionado. ¿Deseas continuar?"
                        : "This action will replace the current library, categories, and progress with the data from the selected backup file. Do you wish to proceed?",
                    PrimaryButtonText = isEs ? "Sí, restaurar" : "Yes, restore",
                    CloseButtonText = isEs ? "Cancelar" : "Cancel",
                    DefaultButton = ContentDialogButton.Close,
                    XamlRoot = this.XamlRoot
                };

                if (await confirmDialog.ShowAsync() == ContentDialogResult.Primary)
                {
                    bool ok = await ViewModel.RestoreBackupAsync(file.Path);
                    var dialog = new ContentDialog
                    {
                        Title = ok
                            ? (isEs ? "Restauración completada" : "Restore Completed")
                            : (isEs ? "Error al restaurar" : "Restore Failed"),
                        Content = ok
                            ? (isEs ? "Tu biblioteca, categorías y portadas se han restaurado con éxito." : "Your library, categories, and covers have been restored successfully.")
                            : (isEs ? "El archivo seleccionado no es un respaldo válido de Yomu o está dañado." : "The selected file is not a valid Yomu backup or is corrupted."),
                        CloseButtonText = isEs ? "Aceptar" : "OK",
                        XamlRoot = this.XamlRoot
                    };
                    await dialog.ShowAsync();
                }
            }
        }
        catch (Exception ex)
        {
            var errDialog = new ContentDialog
            {
                Title = isEs ? "Error" : "Error",
                Content = ex.Message,
                CloseButtonText = isEs ? "Aceptar" : "OK",
                XamlRoot = this.XamlRoot
            };
            await errDialog.ShowAsync();
        }
    }

    private async void OnSendFeedbackClicked(object sender, RoutedEventArgs e)
    {
        await FeedbackService.SendFeedbackEmailAsync();
    }

    private async void OnCopyFeedbackEmailClicked(object sender, RoutedEventArgs e)
    {
        FeedbackService.CopyEmailToClipboard();
        if (SettingsCopyEmailBtnText != null)
        {
            var isEs = LocalizationService.Instance.IsSpanish;
            SettingsCopyEmailBtnText.Text = isEs ? "✓ Correo copiado" : "✓ Email copied";
            await Task.Delay(2000);
            SettingsCopyEmailBtnText.Text = isEs ? "Copiar correo" : "Copy email";
        }
    }
}
