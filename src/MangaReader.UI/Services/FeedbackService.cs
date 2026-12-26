using System;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using MangaReader.Domain.Models;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;

namespace MangaReader.UI.Services;

/// <summary>
/// Servicio para gestionar el envío de sugerencias, comentarios y reportes de errores al desarrollador.
/// </summary>
public static class FeedbackService
{
    public const string DeveloperEmail = "emanuelrojasrivas@gmail.com";

    /// <summary>
    /// Genera un informe técnico compacto y detallado del sistema para diagnóstico.
    /// Diseñado para mantenerse dentro de los límites seguros de longitud de URI para clientes de correo.
    /// </summary>
    public static async Task<string> BuildDiagnosticReportAsync(string? contextInfo = null)
    {
        var sb = new StringBuilder();
        bool isEs = LocalizationService.Instance.IsSpanish;

        sb.AppendLine("---");
        sb.AppendLine(isEs ? "DIAGNÓSTICO TÉCNICO YOMU:" : "YOMU TECHNICAL DIAGNOSTICS:");

        // App & Runtime
        sb.AppendLine($"• App: Yomu v{UpdateCheckService.CurrentVersion} (.NET {Environment.Version.Major}.{Environment.Version.Minor} | WinUI 3)");
        sb.AppendLine($"• SO: Windows {Environment.OSVersion.Version.Major}.{Environment.OSVersion.Version.Minor} (Build {Environment.OSVersion.Version.Build}) | {RuntimeInformation.ProcessArchitecture}");

        try
        {
            var proc = Process.GetCurrentProcess();
            var uptime = DateTime.Now - proc.StartTime;
            sb.AppendLine($"• Hardware: {Environment.ProcessorCount} CPUs | RAM: {proc.WorkingSet64 / (1024 * 1024)} MB | Uptime: {uptime.Hours:D2}:{uptime.Minutes:D2}:{uptime.Seconds:D2}");
        }
        catch
        {
            sb.AppendLine($"• Hardware: {Environment.ProcessorCount} CPUs");
        }

        try
        {
            sb.AppendLine($"• Idioma: {(isEs ? "Español" : "English")} ({CultureInfo.CurrentUICulture.Name})");
        }
        catch { }

        // Configuración Yomu
        try
        {
            var settings = await AppServices.SettingsRepository.GetSettingsAsync();
            var folders = await AppServices.SettingsRepository.GetWatchedFoldersAsync();
            sb.AppendLine($"• Config: Tema {settings.Theme} | {folders.Count} carpetas | Manga: {settings.MangaDefaultDirection}, {settings.MangaDefaultViewMode}");
        }
        catch { }

        // Biblioteca local
        try
        {
            var allMangas = await AppServices.BookRepository.GetAllAsync(ContentType.Manga);
            var allBooks = await AppServices.BookRepository.GetAllAsync(ContentType.Book);
            var categories = await AppServices.CategoryRepository.GetAllAsync();
            sb.AppendLine($"• Biblioteca: {allMangas.Count + allBooks.Count} títulos ({allMangas.Count} mangas, {allBooks.Count} libros) | {categories.Count} categorías");
        }
        catch { }

        if (!string.IsNullOrWhiteSpace(contextInfo))
        {
            sb.AppendLine($"• Contexto: {contextInfo}");
        }

        return sb.ToString();
    }

    /// <summary>
    /// Abre el cliente de correo predeterminado del sistema con plantilla prellenada hacia el desarrollador.
    /// Utiliza ProcessStartInfo con UseShellExecute y fallback a Launcher.LaunchUriAsync.
    /// </summary>
    public static async Task SendFeedbackEmailAsync(string? contextInfo = null)
    {
        try
        {
            bool isEs = LocalizationService.Instance.IsSpanish;
            string subject = isEs
                ? $"Yomu - Sugerencia / Reporte de error (v{UpdateCheckService.CurrentVersion})"
                : $"Yomu - Feedback / Bug Report (v{UpdateCheckService.CurrentVersion})";

            string prompt = isEs
                ? "Hola,\n\n[Describe tu sugerencia o el error encontrado aquí]:\n\n\n"
                : "Hello,\n\n[Describe your suggestion or bug report here]:\n\n\n";

            string diagReport = await BuildDiagnosticReportAsync(contextInfo);
            string body = prompt + diagReport;

            string mailtoUri = $"mailto:{DeveloperEmail}?subject={Uri.EscapeDataString(subject)}&body={Uri.EscapeDataString(body)}";

            bool launched = false;

            // Método 1: Process.Start con UseShellExecute (método nativo Win32 más directo y fiable para protocolos de escritorio)
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = mailtoUri,
                    UseShellExecute = true
                };
                Process.Start(psi);
                launched = true;
            }
            catch
            {
                launched = false;
            }

            // Método 2: Windows.System.Launcher como fallback si Process.Start fue bloqueado
            if (!launched)
            {
                try
                {
                    await Launcher.LaunchUriAsync(new Uri(mailtoUri));
                }
                catch
                {
                    // Fallback seguro: copiar correo al portapapeles
                    CopyEmailToClipboard();
                }
            }
        }
        catch
        {
            // Fallback final: copiar dirección al portapapeles
            CopyEmailToClipboard();
        }
    }

    /// <summary>
    /// Copia la dirección de correo al portapapeles de Windows.
    /// </summary>
    public static bool CopyEmailToClipboard()
    {
        try
        {
            var dataPackage = new DataPackage();
            dataPackage.SetText(DeveloperEmail);
            Clipboard.SetContent(dataPackage);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
