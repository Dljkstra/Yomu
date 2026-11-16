# Documento de Arquitectura y Especificación Técnica
## Stitch Reader — Lector y Organizador de Manga, Cómics y Libros EPUB para Windows

---

## 1. Visión General del Sistema y Ficha Técnica

**Stitch Reader** es una aplicación nativa de alto rendimiento para el sistema operativo Windows, orientada a la organización y lectura local de mangas, cómics occidentales y libros digitales en formato EPUB. El sistema está diseñado bajo una filosofía **100% Offline-First**, garantizando la privacidad absoluta del usuario al no depender de servicios externos, servidores intermedios, microservicios remotos ni telemetría.

### Ficha Técnica
| Atributo | Detalle |
| :--- | :--- |
| **Lenguaje de Programación** | C# 14 / .NET 10 (`net10.0-windows10.0.26100.0`) |
| **Framework de Interfaz de Usuario** | WinUI 3 / Windows App SDK (WinRT Desktop) |
| **Tipo de Aplicación** | Nativa de escritorio Unpackaged (`WindowsPackageType = None`) |
| **Motor de Base de Datos** | SQLite 3 (`Microsoft.Data.Sqlite`) con modo WAL |
| **Patrón de Arquitectura UI** | MVVM (Model-View-ViewModel) con `CommunityToolkit.Mvvm` 8.4.2 |
| **Motor de Cómics / Manga** | Motor propio con descompresión selectiva y caché LRU en dos niveles |
| **Motor de Libros EPUB** | Motor basado en `VersOne.Epub` + renderizado desacoplado con WebView2 |
| **Librerías de Archivos** | `SharpCompress` (CBZ/ZIP, CBR/RAR, CB7/7Z), `System.IO.Compression` |
| **Librería de Renderizado PDF** | `Windows.Data.Pdf` (API nativa de Windows WinRT) |
| **Plataformas Soportadas** | Windows 10 (1809+) y Windows 11 (x64, ARM64) |

---

## 2. Arquitectura de Software (Clean Architecture / N-Capas)

La solución está modularizada en 5 proyectos con separación estricta de responsabilidades, dependencias unidireccionales y aislamiento del núcleo de dominio:

```
                                 ┌─────────────────────────┐
                                 │     MangaReader.UI      │
                                 │  (WinUI 3 / MVVM / Vistas)
                                 └────────────┬────────────┘
                                              │
                      ┌───────────────────────┴───────────────────────┐
                      ▼                                               ▼
       ┌──────────────────────────────┐                ┌──────────────────────────────┐
       │     MangaReader.Engines      │                │  MangaReader.Infrastructure  │
       │  (Lectores Manga & EPUB)     │                │  (SQLite, Escáner, Portadas) │
       └──────────────┬───────────────┘                └──────────────┬───────────────┘
                      │                                               │
                      └───────────────────────┬───────────────────────┘
                                              │
                                              ▼
                               ┌──────────────────────────────┐
                               │      MangaReader.Domain      │
                               │   (Entidades & Interfaces)   │
                               └──────────────────────────────┘
                                              ▲
                                              │
                               ┌──────────────┴───────────────┐
                               │     MangaReader.Tests        │
                               │   (Unitarias e Integración)  │
                               └──────────────────────────────┘
```

---

## 3. Desglose Detallado de Proyectos y Componentes

### 3.1. `MangaReader.Domain` (Núcleo de Dominio)
No posee dependencias de infraestructura ni de UI. Define los modelos fundamentales y contratos:

- **`Models/Book.cs`**: Entidad observable principal (`ObservableObject`). Modela mangas, tomos o libros con propiedades de seguimiento:
  - Identificadores y rutas: `Id` (GUID), `FilePath`, `FileName`, `FileSize`, `QuickHash`.
  - Clasificación: `Format` (`FormatType`: Cbz, Cbr, Cb7, Epub, Pdf, Folder), `ContentType` (`ContentType`: Manga, Book).
  - Metadatos: `Title`, `Author`, `Artist`, `Series`, `Volume`, `Chapter`, `Publisher`, `Genre`, `Description`, `Tags`.
  - Progreso: `CurrentPage`, `TotalPages`, `ReadingPosition` (0-100%), `CurrentChapterId`, `LastRead`, `DateAdded`.
  - Preferencias de lectura: `ReadingDirection` (RTL, LTR, Vertical), `ViewMode` (SinglePage, DoublePage).
  - Estado: `IsFavorite`, `IsHidden`, `IsMissing`.
- **`Models/ComicInfo.cs`**: Esquema de serialización XML compatible con el estándar industrial ComicRack (`ComicInfo.xml`), permitiendo leer automáticamente metadatos incluidos dentro de archivos CBZ/CBR.
- **`Models/SettingsAndEntities.cs`**:
  - `Category`: Categorías independientes por tipo de contenido (`ContentType`).
  - `WatchedFolder`: Carpetas del sistema observadas, con flag `IsPaused`.
  - `ExcludedPattern`: Reglas de omisión por ruta, subcarpeta o extensión.
  - `AppSettings`: Preferencias de tema visual (`Dark`, `Light`, `System`), zoom por defecto, biblioteca inicial y frecuencia de actualización.
- **`Interfaces/`**:
  - `IBookRepository`, `ICategoryRepository`, `ISettingsRepository`: Contratos de persistencia.
  - `IMangaReaderEngine`: Contrato para motores de imagen/cómic (extracción de páginas, renderizado, streaming).
  - `IEpubReaderEngine`: Contrato para el motor EPUB (apertura, spine, navegación de capítulos, búsqueda).
  - `IFileDetectionService`, `ICoverService`, `IFolderScannerService`, `IPdfRendererService`.

---

### 3.2. `MangaReader.Infrastructure` (Persistencia, Archivos y Sistema Operativo)

#### A. Base de Datos SQLite WAL (`Data/SqliteDatabaseContext.cs`)
- La base de datos se almacena en `%LocalAppData%\MangaEpubReader\library.db`.
- **Modo WAL (Write-Ahead Logging)**: Configurado mediante `PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL;`. Permite que múltiples lectores concurrentes lean datos sin bloquear transacciones de escritura durante escaneos intensivos.
- **Claves foráneas activadas**: `PRAGMA foreign_keys = ON;`.
- **Migración automática**: Si la base de datos no existe o está desactualizada, crea e indexa las tablas:
  - `Books`: Índice único en `FilePath`, índices en `ContentType`, `IsHidden`, `IsFavorite`, `Series`, `LastRead`.
  - `Categories`: Clasificación por `ContentType`.
  - `WatchedFolders`: Directorios locales bajo monitoreo.
  - `ExcludedPatterns`: Reglas de descarte.
  - `AppSettings`: Clave/valor tipado para configuración global.

#### B. Repositorios Transaccionales (`Data/SqliteBookRepository.cs`, etc.)
- **Idempotencia**: Implementación con `INSERT OR REPLACE` para prevenir bloqueos por violaciones de clave única (`UNIQUE constraint failed: Books.FilePath`).
- **Consultas con filtros dinámicos**: Soporte para búsqueda textual, filtros por categoría, inclusión o exclusión de títulos ocultos/faltantes y ordenamiento por fecha o título.

#### C. Detección Binaria de Formatos (`Services/FileDetectionService.cs`)
Para evitar fallos por extensiones de archivo renombradas incorrectamente, el servicio inspecciona los primeros bytes del encabezado (*Magic Bytes*):
- **EPUB**: Firma ZIP `0x50 0x4B 0x03 0x04` seguida de la comprobación interna del stream `mimetype` con contenido `application/epub+zip` o existencia de `META-INF/container.xml`.
- **CBZ (ZIP)**: Firma `0x50 0x4B 0x03 0x04` con al menos una entrada de imagen (`.jpg`, `.png`, `.webp`).
- **CBR (RAR)**: Firmas `0x52 0x61 0x72 0x21 0x1A 0x07` (RAR 4.x / 5.x).
- **CB7 (7Z)**: Firma `0x37 0x7A 0xBC 0xAF 0x27 0x1C`.
- **PDF**: Firma `%PDF-` (`0x25 0x50 0x44 0x46 0x2D`).

#### D. Ordenamiento Natural Win32 (`Common/NaturalSortComparer.cs`)
Los archivos comprimidos con nombres como `1.jpg`, `2.jpg`, `10.jpg` se ordenan mediante la API nativa de Windows `StrCmpLogicalW` (P/Invoke a `shlwapi.dll`), garantizando que la página 10 no aparezca entre la 1 y la 2. Cuenta con implementación administrada de respaldo.

#### E. Servicio de Portadas (`Services/CoverService.cs`)
- Extrae la primera página de cómics, la portada oficial declarada en el manifiesto EPUB, o la primera página de un PDF.
- Las imágenes extraídas se optimizan y guardan en `%LocalAppData%\MangaEpubReader\Covers\`.
- **Generador de Respaldo SVG**: Si el archivo carece de imagen de portada o está corrupto, genera automáticamente una portada vectorizada en SVG basada en el título y autor con gradientes estilizados y tipografía clara.

#### F. Escáner y Monitor Proactivo (`Services/FolderScannerService.cs` y `LibraryWatcherService.cs`)
- Monitorea carpetas autorizadas sin bloquear el hilo principal.
- Descarta automáticamente rutas y carpetas que coincidan con los patrones de exclusión.
- Detecta archivos movidos, eliminados o renombrados marcándolos como `IsMissing` en vez de destruir irreversiblemente las notas o el progreso del usuario.

---

### 3.3. `MangaReader.Engines` (Motores de Lectura Especializados)

#### A. Motor de Manga y Cómics (`MangaReaderEngine.cs`)
- **Descompresión Selectiva**: No descomprime archivos completos de gigabytes a carpetas temporales en disco. Lee directamente el *stream* de la página solicitada desde el archivo contenedor (`SharpCompress`).
- **Caché LRU en Dos Niveles**:
  - Nivel 1: Caché de metadatos y lista de entradas ordenadas.
  - Nivel 2: Caché de bytes de imágenes decodificadas con desalojo de las páginas más antiguas (LRU - Least Recently Used). Precarga asíncrona de páginas adyacentes (`page + 1`, `page + 2`).
- **Detección Automática de Doble Página (*Spreads*)**:
  - En modo doble página, analiza la relación de aspecto (ancho/alto) de las imágenes. Si una página es panorámica (doble pliego del dibujante), la renderiza en pantalla completa individualmente sin emparejarla de forma deformada.
- **Dirección de Lectura**:
  - `RightToLeft` (RTL): Lectura tradicional japonesa (página siguiente a la izquierda).
  - `LeftToRight` (LTR): Cómics occidentales y manhwas.
  - `Vertical`: Lectura continua vertical (estilo Webtoon).

#### B. Motor de Libros EPUB (`EpubReaderEngine.cs`)
- Utiliza `VersOne.Epub` para descomponer el paquete OPF, Spine y Manifiesto.
- **Resolución en Memoria y Seguridad**:
  - Los recursos vinculados (imágenes internas, fuentes, estilos) se resuelven en memoria y se inyectan como Data URIs seguras (`data:image/...;base64,...`).
  - No levanta servidores HTTP locales ni abre puertos de red en el equipo.
  - Sanitiza etiquetas peligrosas (`<script>`, `<iframe>`, enlaces externos) para blindar el visor contra código malicioso embebido en libros no verificados.
- **Inyección Dinámica de Estilos**:
  - Permite alternar en caliente entre temas de lectura: Claro (`#ffffff`), Oscuro (`#141414`) y Sepia (`#fbf0d9` con tipografía `#5f4b32`).
  - Ajuste dinámico de tamaño de fuente (`A-`, `A+`), interlineado y tipografías.
- **Búsqueda Interactiva**: Ejecuta algoritmos de búsqueda dentro del DOM del capítulo actual, resaltando las ocurrencias visualmente y permitiendo saltar entre coincidencias (*Find Next* / *Find Previous*).

---

### 3.4. `MangaReader.UI` (Capa de Presentación WinUI 3)

La interfaz gráfica replica con fidelidad milimétrica el diseño del sistema **Stitch Reader**:

#### A. Componentes y Vistas
- **`MainWindow.xaml` / `.cs`**:
  - Ventana Win32 nativa (`WinUIDesktopWin32WindowClass`) configurada a 1380x880 centrada en la pantalla primaria.
  - Control de foco y visibilidad mediante llamadas directas a Win32 `ShowWindow` y `SetForegroundWindow`.
- **`MainPage.xaml` / `.cs`**:
  - Barra superior con identidad Stitch Reader, caja de búsqueda global, selector de secciones (*Mangas* / *Libros*), botón de sugerencias inteligentes, selector de tema visual y acceso directo a Ajustes.
  - `NavigationView` lateral colapsable con accesos a Biblioteca, Lector Manga, Lector EPUB, Carpetas y Ajustes.
  - Contenedor de vistas principales (`MangaLibraryView`, `BookLibraryView`, `SettingsView`) y visores superpuestos a pantalla completa (`MangaReaderView`, `EpubReaderView`).
- **`MangaLibraryView.xaml` / `MangaLibraryViewModel.cs`**:
  - **Hero Banner (Última Sesión)**: Tarjeta destacada de *Chainsaw Man: Parte 2* con progreso al 75%, insignias técnicas, miniaturas en cascada y botón `REANUDAR LECTURA`.
  - **Continuar Leyendo**: 3 tarjetas de lectura activa (*Chainsaw Man*, *Mundo Anillo*, *Berserk*) con progreso individual y accesos rápidos.
  - **Mi Colección**: Chips de filtro por categorías (`Todos`, `Shonen`, `Seinen`, `Novelas Sci-Fi`, `Fantasía & Isekai`, `En Curso`, `Completados`, `Favoritos`), selector de ordenación y cuadrícula de portadas interactivas.
  - **Panel de Métricas**: Indicadores de rendimiento (*Ritmo de lectura*, *Tiempo total*, *Volumen indexado*, *Escaneo rápido*).
  - **Barra de Estado**: Versión del motor, títulos indexados, directorios supervisados y almacenamiento SSD disponible.
- **`MangaReaderView.xaml` / `MangaReaderViewModel.cs`**:
  - Visor a pantalla completa con HUD auto-ocultable.
  - Zonas de clic transparentes izquierda/derecha para pasar páginas, atajos de teclado (`Flechas`, `A`/`D`, `Escape`), barra inferior con Slider de progreso y cambio de modo (1 pág / 2 págs / RTL / LTR).
- **`EpubReaderView.xaml` / `EpubReaderViewModel.cs`**:
  - Visor basado en WebView2 con barra de herramientas para tabla de contenidos (TOC), selector de temas (Claro, Oscuro, Sepia), buscador en capítulo y control de tamaño tipográfico.
- **`SettingsView.xaml` / `SettingsViewModel.cs`**:
  - Gestión de carpetas observadas, escaneo manual forzado, agregado de patrones de exclusión, gestión de títulos ocultos y exportación/importación de copias de seguridad JSON.

#### B. Convertidores XAML Seguros (`Common/Converters.cs`)
- `PathToImageSourceConverter`: Evita excepciones `ArgumentException` al enlazar imágenes con rutas vacías o rutas locales no formateadas, validando la existencia en disco y retornando `BitmapImage` seguro.
- `BoolToHeartConverter`: Mapea el estado de favoritos al glifo correspondiente del corazón.
- `BoolToVisibilityConverter` e `InverseBoolToVisibilityConverter`: Control reactivo de elementos visuales.

---

## 4. Esquema de Base de Datos SQLite (DDL)

```sql
-- Configuración de alto rendimiento
PRAGMA journal_mode = WAL;
PRAGMA synchronous = NORMAL;
PRAGMA foreign_keys = ON;

-- Tabla de Categorías
CREATE TABLE IF NOT EXISTS Categories (
    Id TEXT PRIMARY KEY,
    Name TEXT NOT NULL,
    ContentType INTEGER NOT NULL,
    DisplayOrder INTEGER NOT NULL DEFAULT 0
);

-- Tabla Principal de Libros y Mangas
CREATE TABLE IF NOT EXISTS Books (
    Id TEXT PRIMARY KEY,
    FilePath TEXT NOT NULL UNIQUE,
    FileName TEXT NOT NULL,
    FileSize INTEGER NOT NULL,
    DateAdded TEXT NOT NULL,
    LastRead TEXT,
    Format INTEGER NOT NULL,
    ContentType INTEGER NOT NULL,
    Title TEXT NOT NULL,
    Author TEXT,
    Artist TEXT,
    Series TEXT,
    Volume TEXT,
    Chapter TEXT,
    Language TEXT,
    Publisher TEXT,
    Genre TEXT,
    Description TEXT,
    CoverPath TEXT,
    Tags TEXT,
    CurrentPage INTEGER NOT NULL DEFAULT 1,
    TotalPages INTEGER NOT NULL DEFAULT 1,
    CurrentChapterId TEXT,
    ReadingPosition REAL NOT NULL DEFAULT 0.0,
    IsFavorite INTEGER NOT NULL DEFAULT 0,
    IsHidden INTEGER NOT NULL DEFAULT 0,
    IsMissing INTEGER NOT NULL DEFAULT 0,
    CategoryId TEXT,
    ReadingDirection INTEGER NOT NULL DEFAULT 0,
    ViewMode INTEGER NOT NULL DEFAULT 0,
    QuickHash TEXT,
    FOREIGN KEY (CategoryId) REFERENCES Categories(Id) ON DELETE SET NULL
);

-- Índices de búsqueda y rendimiento
CREATE INDEX IF NOT EXISTS IX_Books_ContentType ON Books(ContentType);
CREATE INDEX IF NOT EXISTS IX_Books_IsHidden ON Books(IsHidden);
CREATE INDEX IF NOT EXISTS IX_Books_IsFavorite ON Books(IsFavorite);
CREATE INDEX IF NOT EXISTS IX_Books_Series ON Books(Series);
CREATE INDEX IF NOT EXISTS IX_Books_LastRead ON Books(LastRead);

-- Carpetas Supervisadas
CREATE TABLE IF NOT EXISTS WatchedFolders (
    Id TEXT PRIMARY KEY,
    Path TEXT NOT NULL UNIQUE,
    ContentType INTEGER NOT NULL,
    Recursive INTEGER NOT NULL DEFAULT 1,
    IsPaused INTEGER NOT NULL DEFAULT 0,
    LastScan TEXT
);

-- Patrones de Exclusión
CREATE TABLE IF NOT EXISTS ExcludedPatterns (
    Id TEXT PRIMARY KEY,
    Pattern TEXT NOT NULL UNIQUE,
    Description TEXT
);

-- Configuración General
CREATE TABLE IF NOT EXISTS AppSettings (
    Key TEXT PRIMARY KEY,
    Value TEXT NOT NULL
);
```

---

## 5. Lecciones Técnicas y Problemas Resueltos en la Construcción

Durante el ciclo de estabilización y despliegue nativo de la aplicación se diagnosticaron y solucionaron los siguientes desafíos críticos de la plataforma WinUI 3 y .NET:

1. **Incompatibilidad de Empaquetado MSIX vs Unpackaged**:
   - *Problema*: `dotnet run` se bloqueaba indefinidamente intentando resolver la identidad de paquete MSIX debido al analizador `Microsoft.Windows.SDK.BuildTools.WinApp`.
   - *Solución*: Se deshabilitó el interceptor con `<EnableWinAppRunSupport>false</EnableWinAppRunSupport>`, fijando `<WindowsPackageType>None</WindowsPackageType>` y activando `<WindowsAppSDKSelfContained>true</WindowsAppSDKSelfContained>` en [MangaReader.UI.csproj](file:///c:/Users/USER/Documents/Lector%20manga/src/MangaReader.UI/MangaReader.UI.csproj).

2. **Resolución de Recursos XAML (`resources.pri`) en Modo Unpackaged**:
   - *Problema*: WinUI 3 unpackaged requiere un archivo `resources.pri` en la raíz del ejecutable. El compilador generaba `MangaReader.UI.pri`, lo que provocaba una excepción `XamlParseException: XAML parsing failed` en `LoadComponent`.
   - *Solución*: Se implementaron metas de compilación automáticas `CopyPriToResourcesPriAfterBuild` y `CopyPriToResourcesPriAfterPublish` en el archivo de proyecto para copiar automáticamente el índice PRI a `resources.pri`.

3. **Incompatibilidad de Sintaxis de Color CSS (`rgba()`) en XAML**:
   - *Problema*: La sintaxis CSS `rgba(0,0,0,0.7)` no es reconocida por el analizador nativo de pinceles de WinUI 3 y generaba un cierre inmediato de la aplicación.
   - *Solución*: Se migraron todos los pinceles al formato hexadecimal estándar ARGB de XAML (por ejemplo, `#B3000000`, `#D9141414`).

4. **Violación de Restricción en `RangeBase.Minimum` de Slider**:
   - *Problema*: En el control `Slider`, definir `Minimum="1"` en XAML provocaba un fallo nativo si `Maximum` aún no había sido evaluado por el binding y permanecía en su valor por defecto (0), violando la regla interna de WinUI donde `Minimum` no puede superar a `Maximum`.
   - *Solución*: Se inicializó con `Minimum="0"`, manejando la conversión de base 1 en la capa ViewModel.

5. **Excepción de Conversión de Rutas en `ImageSource`**:
   - *Problema*: Enlazar cadenas vacías `""` o nulas a `Image.Source` disparaba un `System.ArgumentException: El parámetro no es correcto` en el convertidor interno de WinRT.
   - *Solución*: Se desarrolló el convertidor tolerante a fallos [PathToImageSourceConverter](file:///c:/Users/USER/Documents/Lector%20manga/src/MangaReader.UI/Common/Converters.cs).

6. **Idempotencia en Inserción de Semillas SQLite**:
   - *Problema*: Al iniciar la app habiendo registros previos, reinsertar la semilla provocaba `SQLite Error 19: UNIQUE constraint failed: Books.FilePath`.
   - *Solución*: Se cambió la consulta base a `INSERT OR REPLACE INTO Books` en [SqliteBookRepository.cs](file:///c:/Users/USER/Documents/Lector%20manga/src/MangaReader.Infrastructure/Data/SqliteBookRepository.cs) protegiendo el arranque ante cualquier condición de carrera.

---

## 6. Procedimientos de Compilación, Pruebas y Ejecución

### Compilación de la Solución
```powershell
# Compilar toda la solución en modo Release optimizado para x64
dotnet build MangaReader.slnx -c Release -r win-x64
```

### Ejecución de Pruebas Automatizadas
```powershell
# Ejecutar las 17 pruebas unitarias e integración
dotnet test
```

### Publicación Autónoma (Self-Contained)
```powershell
# Generar paquete autocontenido sin dependencias externas
dotnet publish src/MangaReader.UI/MangaReader.UI.csproj -c Release -r win-x64 --self-contained true -o "publish"
```

### Lanzamiento Directo
```powershell
# Iniciar la aplicación directamente desde PowerShell
Start-Process "src\MangaReader.UI\bin\Release\net10.0-windows10.0.26100.0\win-x64\MangaReader.UI.exe"
```
O hacer doble clic en el acceso directo del escritorio: `C:\Users\USER\Desktop\Stitch Reader.lnk`.
