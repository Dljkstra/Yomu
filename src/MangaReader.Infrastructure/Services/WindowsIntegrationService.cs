using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Win32;

namespace MangaReader.Infrastructure.Services;

[SupportedOSPlatform("windows")]
public static class WindowsIntegrationService
{
    private static readonly string[] SupportedExtensions = new[]
    {
        ".cbz", ".cbr", ".cb7", ".epub", ".pdf"
    };

    public static bool RegisterFileAssociations()
    {
        try
        {
            string? exePath = Process.GetCurrentProcess().MainModule?.FileName;
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
            {
                return false;
            }

            string appKeyName = "Yomu";
            string openCommand = $"\"{exePath}\" \"%1\"";

            // 1. Registrar Aplicación en HKCU\Software\Classes\Applications
            using (var appKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\Applications\{Path.GetFileName(exePath)}"))
            {
                appKey.SetValue("FriendlyAppName", "Yomu - Lector Manga y Libros");

                using var cmdKey = appKey.CreateSubKey(@"shell\open\command");
                cmdKey.SetValue("", openCommand);

                using var supportedKey = appKey.CreateSubKey("SupportedTypes");
                foreach (var ext in SupportedExtensions)
                {
                    supportedKey.SetValue(ext, "");
                }
            }

            // 2. Registrar cada extensión y su menú contextual 'Abrir con Yomu'
            foreach (var ext in SupportedExtensions)
            {
                string progId = $"{appKeyName}{ext}";

                // Asociar extensión al ProgID
                using (var extKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{ext}"))
                {
                    using var openWithList = extKey.CreateSubKey("OpenWithList");
                    openWithList.CreateSubKey(Path.GetFileName(exePath));

                    using var openWithProgIds = extKey.CreateSubKey("OpenWithProgids");
                    openWithProgIds.SetValue(progId, "");
                }

                // Configurar el ProgID con su comando 'Abrir con Yomu'
                using (var progKey = Registry.CurrentUser.CreateSubKey($@"Software\Classes\{progId}"))
                {
                    string desc = ext switch
                    {
                        ".cbz" or ".cbr" or ".cb7" => "Cómic / Manga",
                        ".epub" => "Libro digital EPUB",
                        ".pdf" => "Documento / Libro PDF",
                        _ => "Documento"
                    };

                    progKey.SetValue("", $"{desc} (Yomu)");

                    using (var iconKey = progKey.CreateSubKey("DefaultIcon"))
                    {
                        iconKey.SetValue("", $"{exePath},0");
                    }

                    using (var shellKey = progKey.CreateSubKey(@"shell\open"))
                    {
                        shellKey.SetValue("", "Abrir con Yomu");
                        using var cmdKey = shellKey.CreateSubKey("command");
                        cmdKey.SetValue("", openCommand);
                    }
                }
            }

            // 3. Notificar a la shell de Windows para refrescar asociaciones
            SHChangeNotify(0x08000000, 0x0000, IntPtr.Zero, IntPtr.Zero); // SHCNE_ASSOCCHANGED

            return true;
        }
        catch
        {
            return false;
        }
    }

    [System.Runtime.InteropServices.DllImport("shell32.dll", CharSet = System.Runtime.InteropServices.CharSet.Auto, SetLastError = true)]
    private static extern void SHChangeNotify(uint wEventId, uint uFlags, IntPtr dwItem1, IntPtr dwItem2);
}
