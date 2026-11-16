using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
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

            string osVersion = Environment.OSVersion.VersionString;
            string arch = RuntimeInformation.ProcessArchitecture.ToString();

            string body = isEs
                ? $"Hola Emanuel,\n\n[Escribe aquí tu sugerencia o describe el error que encontraste]:\n\n\n---\nDetalles técnicos del sistema:\n- Aplicación: Yomu v1.0.0 (WinUI 3)\n- Sistema Operativo: {osVersion}\n- Arquitectura: {arch}\n{(string.IsNullOrEmpty(contextInfo) ? "" : $"- Contexto: {contextInfo}\n")}"
                : $"Hello Emanuel,\n\n[Write your suggestion or describe the issue here]:\n\n\n---\nTechnical details:\n- App: Yomu v1.0.0 (WinUI 3)\n- OS: {osVersion}\n- Architecture: {arch}\n{(string.IsNullOrEmpty(contextInfo) ? "" : $"- Context: {contextInfo}\n")}";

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
