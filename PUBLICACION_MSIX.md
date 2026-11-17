# Publicar Stitch Reader en Microsoft Store

Guía paso a paso para llevar esta app de un build local a la Tienda.
Todo lo técnico del repo **ya está preparado** (empaquetado MSIX, manifiesto,
asociaciones de fichero, rutas de datos). Lo que queda es el proceso de
**Partner Center**, que requiere tu cuenta.

---

## 0. Qué está ya hecho en el repo

- `src/MangaReader.UI/MangaReader.UI.csproj`
  - `EnableMsixTooling=true` y `WindowsPackageType` **sobreescribible**
    (por defecto `None` para desarrollo; MSIX al publicar).
- `src/MangaReader.UI/Package.appxmanifest`
  - `DisplayName`/`PublisherDisplayName` = "Stitch Reader".
  - `FileTypeAssociations` para `.cbz/.cbr/.cb7/.pdf` y `.epub`.
  - Capacidad `runFullTrust` (OCR en CPU; `systemAIModels` ya eliminada).
  - Nota: `Identity.Publisher="CN=AppPublisher"` y `Name=DF37E83C-...` son **provisionales**.
- `src/MangaReader.UI/Properties/PublishProfiles/win-x64-msix.pubxml`
  - Genera un `.msix` x64 self-contained firmado con un **certificado de prueba**.
- `src/MangaReader.UI/Services/DataPaths.cs`
  - En modo empaquetado usa `ApplicationData.Current.LocalFolder`.

Comando para producir el `.msix` local (prueba):

```powershell
dotnet publish src\MangaReader.UI\MangaReader.UI.csproj -c Release `
  -p:PublishProfile=Properties\PublishProfiles\win-x64-msix.pubxml
# Salida: src\MangaReader.UI\AppPackages\MangaReader.UI_1.0.0.0_x64_Test\*.msix
```

---

## 1. Prerrequisitos

1. Cuenta de desarrollador en Partner Center (https://partner.microsoft.com).
   - Individual o empresa. La empresa exige **verificación de identidad**.
2. Instalar en tu PC: .NET 10 SDK, Windows App SDK, Windows SDK (makeappx/signtool).

---

## 2. Reservar el nombre y la identidad (esto reemplaza el CN provisional)

1. Partner Center → **Dashboard → New product → Other → App**.
2. Introduce el **nombre** que verá la gente (ej. "Stitch Reader").
3. En **Product identity / Package name**, Partner Center te da un `Name` único
   (ej. `51230TuNombre.StitchReader`) y tu **Publisher** real
   (ej. `CN=XXXX\AppData...` o `CN=TuEmpresa`).
4. Actualiza `Package.appxmanifest` con esos valores **exactos**:

   ```xml
   <Identity Name="EL-NAME-DE-PARTNER-CENTER"
             Publisher="CN=EL-PUBLISHER-REAL"
             Version="1.0.0.0" />
   <Properties>
     <PublisherDisplayName>Tu nombre público</PublisherDisplayName>
   </Properties>
   ```

> A partir de aquí el `CN=AppPublisher` y el GUID actual **ya no se usan**.

---

## 3. Construir el paquete para subir a la Tienda

La Tienda **re-firma** tu paquete, así que puedes subirlo firmado con el
certificado de prueba o sin firmar. Cambia el modo del perfil a `StoreUpload`:

En `win-x64-msix.pubxml`:

```xml
<UapAppxPackageBuildMode>StoreUpload</UapAppxPackageBuildMode>
```

Luego:

```powershell
dotnet publish src\MangaReader.UI\MangaReader.UI.csproj -c Release `
  -p:PublishProfile=Properties\PublishProfiles\win-x64-msix.pubxml
```

- Para **una sola arquitectura**: sube el `.msix` generado.
- Recomendado **multi-arquitectura (x64 + ARM64)**: genera un `.msixbundle`.
  Publica ambas arquitecturas y empaquétalas:

  ```powershell
  # 1) publica x64 y arm64 (cambia Platform/RuntimeIdentifier o usa perfiles gemelos)
  # 2) crea el bundle:
  makeappx bundle /p StitchReader_1.0.0.0\*.msix /bv 1.0.0 /l StitchReader.msixbundle
  ```

> Si tu PC no puede generar ARM64, empieza solo con **x64**: es suficiente para
> aceptar la primera versión.

---

## 4. Sideload local (opcional, antes de subir)

Para instalar el `.msix` de prueba en TU PC necesitas confiar el certificado de
prueba **una vez, con PowerShell como Administrador**:

```powershell
# Exporta el .cer desde el almacén (CN=AppPublisher) e impórtalo a nivel de máquina:
Import-Certificate -FilePath AppPublisher.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
Import-Certificate -FilePath AppPublisher.cer -CertStoreLocation Cert:\LocalMachine\Root
Add-AppxPackage -Path .\MangaReader.UI_1.0.0.0_x64.msix
```

(Activa el **Modo de desarrollador** en Configuración → Privacidad y seguridad →
Para desarrolladores.)

---

## 5. Ficha de la Tienda (Partner Center)

En la página del producto, completa:

- **Metadatos**: descripción, palabras clave, categoría (Productivity /
  Entertainment), idioma predeterminado (es-ES) y traducciones si quieres.
- **Capturas de pantalla e icono**: son **imágenes que subes aquí**, no archivos
  del repo. Necesitas al menos:
  - PC: 1366×768 (u otros tamaños admitidos).
  - Opcional: móvil/Xbox/Hub.
- **Precio**: Gratis o de pago.
- **Distribución**: mercados disponibles.
- **Política de privacidad**: **obligatoria** (URL pública accesible). Aunque la
  app sea 100% offline y sin telemetría, la Tienda exige una URL.
- **Cuestionario de edad y clasificaciones** (IARC) → obtains la edición de edad.
- **Uso de capacidades restringidas**: justifica `runFullTrust`
  (lector local de archivos del usuario + motor de documentos; sin telemetría ni
  red).

---

## 6. Enviar y probar

1. **Packages** → sube el `.msix`/`.msixbundle` → Partner Center valida firma y
   manifiesto (revisa los avisos de certificación).
2. **Submission properties → Rings and flight groups**: crea un **anillo de
   prueba** o un *flight* e invítate para instalarla desde la Tienda antes del
   público.
3. **Review + submit** → **Submit for certification**.

Tiempo de revisión típico: de unas horas a 3 días.

---

## 7. Checklist rápido antes de "Submit"

- [ ] `Identity.Name` y `Publisher` = los de Partner Center (no `CN=AppPublisher`).
- [ ] `Version` incrementada en cada envío (1.0.0.0 → 1.0.1.0 …).
- [ ] `UapAppxPackageBuildMode=StoreUpload`.
- [ ] Todos los logos referenciados existen (scale-100 y scale-200 ya incluidos).
- [ ] Política de privacidad publicada en una URL.
- [ ] Capturas subidas.
- [ ] Justificación de `runFullTrust` redactada.
- [ ] Prueba instalada desde flight/anillo funciona en Windows 10 1809 y 11.
