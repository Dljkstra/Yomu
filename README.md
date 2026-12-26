<div align="center">

  <img src="src/MangaReader.UI/Assets/StoreLogo.png" alt="Yomu Logo" width="96" height="96" />

  <h1>Yomu</h1>

  <p>
    <b>Lector profesional, moderno y de alto rendimiento para Manga, Cómics y Libros en Windows 10 y 11.</b><br />
    <i>Arquitectura nativa offline-first, indexación ultrarrápida, biblioteca dual y motores especializados de lectura.</i>
  </p>

  <p>
    <a href="https://apps.microsoft.com/detail/9MXLR5SR5P30?hl=es-es&gl=US&ocid=pdpshare"><img src="https://img.shields.io/badge/Microsoft%20Store-Disponible-0078D4?style=for-the-badge&logo=microsoft&logoColor=white" alt="Disponible en Microsoft Store" /></a>
    <a href="https://dotnet.microsoft.com/download/dotnet/10.0"><img src="https://img.shields.io/badge/.NET-10.0-512BD4?style=for-the-badge&logo=dotnet&logoColor=white" alt=".NET 10" /></a>
    <a href="https://learn.microsoft.com/windows/apps/winui/winui3/"><img src="https://img.shields.io/badge/WinUI-3.0-0078D4?style=for-the-badge&logo=windows&logoColor=white" alt="WinUI 3" /></a>
    <a href="https://www.sqlite.org/"><img src="https://img.shields.io/badge/SQLite-WAL%20Mode-003B57?style=for-the-badge&logo=sqlite&logoColor=white" alt="SQLite" /></a>
    <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-green?style=for-the-badge" alt="MIT License" /></a>
    <img src="https://img.shields.io/badge/Tests-148%20Passed-brightgreen?style=for-the-badge" alt="148 Tests Passed" />
    <img src="https://img.shields.io/badge/Privacidad-100%25%20Offline-blue?style=for-the-badge" alt="100% Offline" />
  </p>

  <p>
    <a href="https://apps.microsoft.com/detail/9MXLR5SR5P30?hl=es-es&gl=US&ocid=pdpshare">
      <img src="https://img.shields.io/badge/Available%20on-Microsoft%20Store-0078D4?style=for-the-badge&logo=microsoft&logoColor=white" height="40" alt="Available on Microsoft Store" />
    </a>
  </p>

  <p>
    <a href="#descargar-e-instalar">Descargar</a> •
    <a href="#vista-previa">Vista Previa</a> •
    <a href="#características-principales">Características</a> •
    <a href="#formatos-compatibles">Formatos</a> •
    <a href="MANUAL_USUARIO.md">Manual de Usuario</a> •
    <a href="PRIVACY_POLICY.md">Privacidad</a> •
    <a href="#arquitectura-del-sistema">Arquitectura</a>
  </p>

  <br />

  <img src="docs/screenshots/home.jpg" alt="Yomu - Pantalla de Inicio y Carrusel Hero" width="100%" />

</div>

---

## Descargar e Instalar

<p>
  <a href="https://apps.microsoft.com/detail/9MXLR5SR5P30?hl=es-es&gl=US&ocid=pdpshare">
    <img src="https://img.shields.io/badge/Available%20on-Microsoft%20Store-0078D4?style=for-the-badge&logo=microsoft&logoColor=white" alt="Available on Microsoft Store" />
  </a>
  &nbsp;&nbsp;
  <a href="https://github.com/Dljkstra/Yomu/releases/latest">
    <img src="https://img.shields.io/badge/GitHub%20Releases-Windows%20x64%20(.zip)-24292F?style=for-the-badge&logo=github&logoColor=white" alt="Descargar desde GitHub Releases" />
  </a>
</p>

- **Opción recomendada (Microsoft Store):** Instala [**Yomu desde Microsoft Store**](https://apps.microsoft.com/detail/9MXLR5SR5P30?hl=es-es&gl=US&ocid=pdpshare) en un clic, con firma oficial de Microsoft y actualizaciones automáticas.
- **Opción alternativa (GitHub Releases):** Descarga el paquete `.zip` desde [**GitHub Releases**](https://github.com/Dljkstra/Yomu/releases/latest), descomprímelo y ejecuta `Install.ps1` (clic derecho → *Ejecutar con PowerShell*) para instalar en **Windows 10 (1809+) / Windows 11**.
- Consulta el [**Manual de Usuario**](MANUAL_USUARIO.md) para ver todas las funciones de lectura, TTS neuronal, ambiente sonoro y atajos.

---

## Vista Previa

<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/home.jpg" alt="Inicio con Carrusel Hero y Resumen de Actividad" width="100%" />
      <br />
      <sub><b>Inicio unificado:</b> Carrusel Hero interactivo, acceso rápido y resumen de actividad.</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/epub-reader.png" alt="Lector EPUB con Lectura en Voz Alta (TTS)" width="100%" />
      <br />
      <sub><b>Lector EPUB inmersivo:</b> Tipografía personalizable, resaltado activo y narración TTS offline.</sub>
    </td>
  </tr>
</table>

---

## Características Principales

<table>
  <thead>
    <tr>
      <th width="34%">Módulo</th>
      <th width="66%">Descripción Funcional</th>
    </tr>
  </thead>
  <tbody>
    <tr>
      <td><b>Biblioteca Dual Unificada</b></td>
      <td>
        Separación estricta y navegación optimizada para <b>Mangas/Cómics</b> y <b>Libros Digitales</b>.<br />
        Incluye carrusel Hero en Inicio, Manga y Libros, sección "Continuar Leyendo" con arrastre por ratón, estadísticas semanales con racha diaria, categorización personalizada y colecciones inteligentes (<i>Todos, EPUB, PDF, En curso, Favoritos, Terminados, Sin empezar, Casi terminados &gt;50%, Ocultos</i>).
      </td>
    </tr>
    <tr>
      <td><b>Motor de Manga y Cómics</b></td>
      <td>
        • Streaming de páginas directo desde archivos comprimidos sin extracción completa en disco.<br />
        • Caché LRU de bytes y pre-decodificación de <code>ImageSource</code> para cambios de página instantáneos.<br />
        • Lectura derecha a izquierda (<b>RTL tradicional japonés</b>), izquierda a derecha (<b>LTR occidental</b>) y modo <b>Webtoon vertical</b>.<br />
        • Vista de 1 o 2 páginas, recorte automático inteligente de bordes por píxeles, filtros visuales (<i>Tinta Pura, Alto Contraste, Invertido, Sepia</i>) y marcadores con nota.<br />
        • Búsqueda de texto en páginas mediante <b>Windows OCR nativo</b> y navegación completa con mando (<b>Gamepad</b>).
      </td>
    </tr>
    <tr>
      <td><b>Motor de Libros EPUB, TTS Neuronal y Ambiente Sonoro</b></td>
      <td>
        • Parseo estructurado de especificaciones <b>EPUB 2 y EPUB 3</b> mediante <code>VersOne.Epub</code> con renderizado en <b>WebView2</b> (temas Claro, Oscuro y Sepia).<br />
        • Control total de tipografía, interlineado, márgenes, tabla de contenidos (TOC) interactiva, resaltados, marcadores y notas.<br />
        • <b>Voces neuronales 100% offline</b> integradas con <code>Sherpa-ONNX</code> + modelos Piper (<i>Dave, Claude, Daniela, Lessac</i>) y respaldo nativo de Windows SpeechSynthesizer.<br />
        • <b>Ambiente Sonoro Offline</b> integrado para lectura de libros (<i>Lluvia suave, Chimenea, Brisa / Bosque, Enfoque</i>) con síntesis procedural sin archivos externos ni conexión.
      </td>
    </tr>
    <tr>
      <td><b>Conversor Offline PDF → EPUB 3</b></td>
      <td>
        • Conversión individual o por lotes 100% offline manteniendo el PDF original intacto (solo lectura).<br />
        • Preserva cursivas, negritas, citas en bloque, listas (<code>ul</code>/<code>ol</code>), separadores de escena, notas al pie, imágenes embebidas deduplicadas, índice navegable y lectura en 2 columnas.<br />
        • Ficha editable previa de título/autor/idioma, detección de PDFs escaneados (con respaldo Windows OCR) o protegidos con contraseña, y copia de seguridad WAL-safe (<code>.yomubackup</code>).
      </td>
    </tr>
    <tr>
      <td><b>Supervisión Automática de Carpetas</b></td>
      <td>
        Servicio en segundo plano (<code>LibraryWatcherService</code>) que monitoriza el sistema de archivos como un launcher moderno: cualquier archivo nuevo agregado, descargado o renombrado en las carpetas vigiladas se indexa y procesa automáticamente sin intervención manual.
      </td>
    </tr>
    <tr>
      <td><b>Importación desde Google Drive</b></td>
      <td>
        Explorador integrado para carpetas compartidas públicas y enlaces directos a archivos individuales (<code>/file/d/...</code>) de Google Drive, permitiendo descargar e incorporar mangas o libros directamente a la biblioteca local sin requerir autenticación OAuth ni almacenar credenciales.
      </td>
    </tr>
    <tr>
      <td><b>Privacidad Estricta (Offline-First)</b></td>
      <td>
        Base de datos local transaccional <b>SQLite en modo WAL</b> alojada en <code>%LocalAppData%\Yomu\</code>.<br />
        Cero telemetría de usuario, cero publicidad, cero rastreo y funcionamiento 100% autónomo sin necesidad de conexión a internet.
      </td>
    </tr>
    <tr>
      <td><b>Soporte Bilingüe Instantáneo</b></td>
      <td>
        Conmutación en tiempo de ejecución entre <b>Español</b> e <b>Inglés</b> en toda la interfaz sin necesidad de reiniciar el ejecutable.
      </td>
    </tr>
  </tbody>
</table>

---

## Formatos Compatibles

<table>
  <thead>
    <tr>
      <th>Categoría</th>
      <th>Formato</th>
      <th>Extensiones</th>
      <th>Metadatos y Portadas</th>
      <th>Capacidades Especiales</th>
    </tr>
  </thead>
  <tbody>
    <tr>
      <td rowspan="3"><b>Cómics y Manga</b></td>
      <td>Archivos Comprimidos</td>
      <td><code>.cbz</code>, <code>.cbr</code>, <code>.cb7</code>, <code>.zip</code>, <code>.rar</code>, <code>.7z</code></td>
      <td>Extracción automática de <code>ComicInfo.xml</code></td>
      <td>Streaming directo LRU, vista simple/doble, RTL/LTR</td>
    </tr>
    <tr>
      <td>Documentos PDF</td>
      <td><code>.pdf</code></td>
      <td>Renderizado vectorial vía Windows PDF API</td>
      <td>Lectura continua y ajuste responsivo</td>
    </tr>
    <tr>
      <td>Carpetas de Imágenes</td>
      <td>Carpetas con <code>.jpg</code>, <code>.png</code>, <code>.webp</code>, <code>.avif</code></td>
      <td>Ordenamiento natural inteligente de capítulos</td>
      <td>Indexación sin compresión previa</td>
    </tr>
    <tr>
      <td><b>Libros Digitales</b></td>
      <td>Libro Electrónico</td>
      <td><code>.epub</code> (EPUB 2 / EPUB 3)</td>
      <td>Metadatos completos (Autor, Título, Sinopsis, Editorial)</td>
      <td>Motor WebView2, temas Claro/Oscuro/Sepia, TTS neuronal y ambiente sonoro</td>
    </tr>
  </tbody>
</table>

---

## Atajos de Teclado

<details>
<summary><b>Ver tabla completa de atajos de teclado (Manga y Libros EPUB)</b></summary>

<br />

<table>
  <thead>
    <tr>
      <th width="30%">Acción</th>
      <th width="35%">Lector de Manga</th>
      <th width="35%">Lector de Libros (EPUB)</th>
    </tr>
  </thead>
  <tbody>
    <tr>
      <td>Página Siguiente</td>
      <td><kbd>→</kbd> / <kbd>D</kbd> / <kbd>Espacio</kbd> / <kbd>AvPág</kbd></td>
      <td><kbd>→</kbd> / <kbd>Espacio</kbd> / <kbd>AvPág</kbd></td>
    </tr>
    <tr>
      <td>Página Anterior</td>
      <td><kbd>←</kbd> / <kbd>A</kbd> / <kbd>RePág</kbd></td>
      <td><kbd>←</kbd> / <kbd>RePág</kbd></td>
    </tr>
    <tr>
      <td>Pantalla Completa</td>
      <td><kbd>F11</kbd></td>
      <td><kbd>F11</kbd></td>
    </tr>
    <tr>
      <td>Salir / Volver a Biblioteca</td>
      <td><kbd>Esc</kbd></td>
      <td><kbd>Esc</kbd></td>
    </tr>
    <tr>
      <td>Buscar en el Texto</td>
      <td><kbd>Ctrl</kbd> + <kbd>F</kbd> (Búsqueda OCR)</td>
      <td><kbd>Ctrl</kbd> + <kbd>F</kbd></td>
    </tr>
    <tr>
      <td>Alternar Modo de Lectura</td>
      <td><kbd>M</kbd> (1 Página / 2 Páginas)</td>
      <td>N/A</td>
    </tr>
    <tr>
      <td>Invertir Dirección</td>
      <td><kbd>R</kbd> (RTL ⇄ LTR)</td>
      <td>N/A</td>
    </tr>
  </tbody>
</table>

</details>

---

## Arquitectura del Sistema

<details>
<summary><b>Ver diagrama de capas (Clean Architecture) y detalle técnico</b></summary>

<br />

El proyecto sigue los principios de **Clean Architecture** con separación estricta de responsabilidades en cuatro capas:

```
┌──────────────────────────────────────────────────────────────┐
│                    MangaReader.UI (WinUI 3)                  │
│       Vistas XAML, ViewModels (MVVM Toolkit), Controles      │
└──────────────────────────────┬───────────────────────────────┘
                               │
┌──────────────────────────────▼───────────────────────────────┐
│                    MangaReader.Engines                       │
│  EpubReaderEngine (WebView2) • MangaReaderEngine (LRU)       │
│  SherpaOnnxTtsEngine • AmbientSoundscapeService (PCM)        │
└──────────────────────────────┬───────────────────────────────┘
                               │
┌──────────────────────────────▼───────────────────────────────┐
│                 MangaReader.Infrastructure                   │
│   SQLite Repositories • SharpCompress • Windows OCR & PDF    │
│   FolderWatcher • CoverService • GoogleDriveService          │
└──────────────────────────────┬───────────────────────────────┘
                               │
┌──────────────────────────────▼───────────────────────────────┐
│                     MangaReader.Domain                       │
│       Entidades, Enums, Modelos, Interfaces y Reglas         │
└──────────────────────────────────────────────────────────────┘
```

<table>
  <thead>
    <tr>
      <th>Capa</th>
      <th>Tecnologías Clave</th>
      <th>Responsabilidad</th>
    </tr>
  </thead>
  <tbody>
    <tr>
      <td><b>MangaReader.Domain</b></td>
      <td>.NET 10, C# 13</td>
      <td>Entidades de dominio (<code>Book</code>, <code>Category</code>, <code>Annotation</code>), interfaces base y enumeraciones. Independiente de frameworks de UI o base de datos.</td>
    </tr>
    <tr>
      <td><b>MangaReader.Infrastructure</b></td>
      <td><code>sqlite-net-pcl</code>, <code>SharpCompress</code>, <code>Windows.Media.Ocr</code></td>
      <td>Persistencia local SQLite en modo WAL, lectura de contenedores comprimidos, renderizado PDF y supervisión del sistema de archivos.</td>
    </tr>
    <tr>
      <td><b>MangaReader.Engines</b></td>
      <td><code>VersOne.Epub</code>, <code>Microsoft.Web.WebView2</code>, <code>Sherpa-ONNX</code></td>
      <td>Extracción de páginas de cómic con caché en memoria, renderizado EPUB, síntesis de voz neuronal offline y mezcla de ambiente sonoro PCM.</td>
    </tr>
    <tr>
      <td><b>MangaReader.UI</b></td>
      <td>WinUI 3, Windows App SDK, <code>CommunityToolkit.Mvvm</code></td>
      <td>Interfaz de usuario nativa moderna para Windows 10/11 con navegación fluida, controles personalizados y enlace bidireccional de datos.</td>
    </tr>
    <tr>
      <td><b>MangaReader.Tests</b></td>
      <td>xUnit, .NET 10</td>
      <td>Suite automatizada de 121 pruebas unitarias y de integración que cubren repositorios, estadísticas, recorte por píxeles, ordenamiento natural, normalización, motores de extracción, importación de Drive y síntesis sonora.</td>
    </tr>
  </tbody>
</table>

</details>

---

## Compilación y Despliegue

### Requisitos Previos

- **Sistema Operativo**: Windows 10 (versión 1809 o posterior) / Windows 11.
- **SDK**: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) instalado.
- **Herramientas**: Visual Studio 2022 / 2025 o Visual Studio Code con extensiones de C#.

### Comandos de Compilación

```powershell
# 1. Clonar el repositorio
git clone https://github.com/Dljkstra/Yomu.git
cd Yomu

# 2. Restaurar dependencias y compilar la solución en Release
dotnet build MangaReader.slnx -c Release

# 3. Ejecutar la suite completa de pruebas unitarias
dotnet test tests/MangaReader.Tests/MangaReader.Tests.csproj

# 4. Iniciar la aplicación
dotnet run --project src/MangaReader.UI/MangaReader.UI.csproj
```

### Empaquetado MSIX para Distribución

Para generar un instalador empaquetado `.msix` autocontenido para Windows:

```powershell
dotnet build src/MangaReader.UI/MangaReader.UI.csproj -c Release `
  -p:WindowsPackageType=MSIX `
  -p:GenerateAppxPackageOnBuild=true `
  -p:AppxPackageDir="AppPackages\"
```

---

## Soporte, Reporte de Errores y Privacidad

- **Bugs y sugerencias desde GitHub:** Abre un ticket en [**GitHub Issues**](https://github.com/Dljkstra/Yomu/issues).
- **Desde la aplicación:** Haz clic en **`Sugerencias y Bugs`** en la barra superior o ve a **Configuración** y pulsa **`Enviar correo`** para generar un informe de diagnóstico técnico prellenado (versión de Windows, uso de memoria, arquitectura y configuración activa).
- **Privacidad y Microsoft Store:** Consulta la [**Política de Privacidad**](PRIVACY_POLICY.md) (100% offline, cero telemetría).

---

## Apoyo al Proyecto

Yomu es un proyecto independiente, gratuito y de código abierto. Si disfrutas de la experiencia de lectura y deseas apoyar su mantenimiento y desarrollo continuo:

<p align="center">
  <a href="https://ko-fi.com/d1jkstra" target="_blank">
    <img src="https://ko-fi.com/img/githubbutton_sm.svg" alt="Apoyar en Ko-fi" />
  </a>
</p>

---

## Licencia

Distribuido bajo la Licencia **MIT**. Consulta el archivo [LICENSE](LICENSE) para más información.
