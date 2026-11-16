using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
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
    /// Genera un informe técnico completo del sistema para facilitar el diagnóstico de errores.
    /// </summary>
    public static async Task<string> BuildDiagnosticReportAsync(string? contextInfo = null)
    {
        var sb = new StringBuilder();
        bool isEs = LocalizationService.Instance.IsSpanish;

        sb.AppendLine("--- DETALLES TÉCNICOS PARA DIAGNÓSTICO (YOMU) ---");
        sb.AppendLine($"Fecha/Hora: {DateTime.Now:yyyy-MM-dd HH:mm:ss} (UTC {TimeZoneInfo.Local.BaseUtcOffset:+\\-hh\\:mm})");

        // Aplicación y Runtime
        sb.AppendLine("[Aplicación]");
        sb.AppendLine($"- Versión: Yomu v1.0.0 (WinUI 3 / Windows App SDK 1.6)");
        sb.AppendLine($"- Runtime: .NET {Environment.Version}");
        sb.AppendLine($"- Arquitectura: {RuntimeInformation.ProcessArchitecture} ({(Environment.Is64BitProcess ? "64-bit" : "32-bit")})");

        try
        {
            var proc = Process.GetCurrentProcess();
            var uptime = DateTime.Now - proc.StartTime;
            sb.AppendLine($"- Tiempo de sesión: {uptime.Hours:D2}h {uptime.Minutes:D2}m {uptime.Seconds:D2}s");
            sb.AppendLine($"- Memoria RAM en uso: {proc.WorkingSet64 / 1024 / 1024:N0} MB");
            sb.AppendLine($"- Memoria administrada (GC): {GC.GetTotalMemory(false) / 1024 / 1024:N0} MB");
        }
        catch { }

        // Sistema Operativo
        sb.AppendLine("[Sistema Operativo]");
        sb.AppendLine($"- SO: Windows {Environment.OSVersion.Version}");
        sb.AppendLine($"- Versión descriptiva: {RuntimeInformation.OSDescription}");
        sb.AppendLine($"- SO de 64-bit: {Environment.Is64BitOperatingSystem}");
        sb.AppendLine($"- Núcleos lógicos CPU: {Environment.ProcessorCount}");
        sb.AppendLine($"- Idioma de Windows: {CultureInfo.CurrentCulture.Name} (UI: {CultureInfo.CurrentUICulture.Name})");

        // Configuración Yomu
        sb.AppendLine("[Configuración]");
        sb.AppendLine($"- Idioma activo: {(isEs ? "Español" : "English")}");

        try
        {
            var settings = await AppServices.SettingsRepository.GetSettingsAsync();
            var watchedFolders = await AppServices.SettingsRepository.GetWatchedFoldersAsync();
            sb.AppendLine($"- Tema visual: {settings.Theme}");
            sb.AppendLine($"- Idioma configurado: {settings.Language}");
            sb.AppendLine($"- Carpetas supervisadas: {watchedFolders.Count}");
            sb.AppendLine($"- Modo de vista manga: {settings.MangaDefaultViewMode}");
            sb.AppendLine($"- Dirección lectura manga: {settings.MangaDefaultDirection}");
            sb.AppendLine($"- Dividir páginas dobles: {settings.SplitDoublePages}");
            sb.AppendLine($"- Comportamiento PDF: {settings.PdfDefaultBehavior}");
            sb.AppendLine($"- Tema EPUB: {settings.EpubDefaultTheme}");
        }
        catch { }

        // Biblioteca local
        try
        {
            var allMangas = await AppServices.BookRepository.GetAllAsync(ContentType.Manga, includeHidden: true);
            var allBooks = await AppServices.BookRepository.GetAllAsync(ContentType.Book, includeHidden: true);
            var categories = await AppServices.CategoryRepository.GetAllAsync();

            sb.AppendLine("[Biblioteca]");
            sb.AppendLine($"- Mangas: {allMangas.Count} (En progreso: {allMangas.Count(m => m.ReadingPosition > 0 && !m.IsCompleted)}, Terminados: {allMangas.Count(m => m.IsCompleted)}, Favoritos: {allMangas.Count(m => m.IsFavorite)}, Ocultos: {allMangas.Count(m => m.IsHidden)})");
            sb.AppendLine($"- Libros: {allBooks.Count} (En progreso: {allBooks.Count(b => b.ReadingPosition > 0 && !b.IsCompleted)}, Terminados: {allBooks.Count(b => b.IsCompleted)}, Favoritos: {allBooks.Count(b => b.IsFavorite)}, Ocultos: {allBooks.Count(b => b.IsHidden)})");
            sb.AppendLine($"- Categorías personalizadas: {categories.Count}");
        }
        catch { }

        if (!string.IsNullOrWhiteSpace(contextInfo))
        {
            sb.AppendLine("[Contexto]");
            sb.AppendLine($"- {contextInfo}");
        }

        sb.AppendLine("-------------------------------------------------");
        return sb.ToString();
    }

    /// <summary>
    /// Abre el cliente de correo predeterminado del sistema con plantilla prellenada hacia el desarrollador.
    /// </summary>
    public static async Task SendFeedbackEmailAsync(string? contextInfo = null)
    {
        try
        {
            bool isEs = LocalizationService.Instance.IsSpanish;
            string subject = isEs
                ? "Yomu - Sugerencia / Reporte de error (v1.0.0)"
                : "Yomu - Feedback / Bug Report (v1.0.0)";

            string prompt = isEs
                ? "Hola,\n\n[Describe tu sugerencia o el error encontrado aquí]:\n\n\n"
                : "Hello,\n\n[Describe your suggestion or bug report here]:\n\n\n";

            string diagReport = await BuildDiagnosticReportAsync(contextInfo);
            string body = prompt + diagReport;

            string mailtoUri = $"mailto:{DeveloperEmail}?subject={Uri.EscapeDataString(subject)}&body={Uri.EscapeDataString(body)}";
            await Launcher.LaunchUriAsync(new Uri(mailtoUri));
        }
        catch
        {
            // Fallback si no hay cliente de correo registrado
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
