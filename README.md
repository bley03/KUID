# KUID — Organizador de Escritorio Gratuito

Alternativa gratuita a Stardock Fences 6, construida con WPF/.NET 8.

---

## Requisitos

| Herramienta | Versión mínima |
|---|---|
| Visual Studio | 2022 (cualquier edición, incluye Community gratis) |
| .NET SDK | 8.0 o superior |
| Windows | 10 / 11 (64-bit) |

---

## Instalación y configuración en Visual Studio

### 1. Abrir el proyecto
1. Abre **Visual Studio 2022**.
2. Selecciona **Abrir una carpeta** → elige la carpeta `KUID`.
3. O crea una nueva solución: **Archivo → Nuevo → Proyecto desde código existente**.

### 2. Verificar la plataforma
- En la barra de herramientas, asegúrate de tener **x64** seleccionado (no Any CPU).
- Esto es importante por las APIs nativas de Shell (SHGetFileInfo, etc.).

### 3. Instalar dependencias NuGet
Las dependencias se instalan automáticamente al compilar.  
Si no lo hacen, abre la **Consola del Administrador de paquetes** y ejecuta:

```
Install-Package Newtonsoft.Json -Version 13.0.3
```

### 4. Compilar y ejecutar
- Presiona **F5** para compilar y ejecutar en modo debug.
- O **Ctrl+F5** para ejecutar sin depurador.

---

## Estructura del proyecto

```
KUID/
├── KUID.sln / KUID.csproj    ← Solución y proyecto (.NET 8 WPF)
├── App.xaml / App.xaml.cs    ← Punto de entrada
├── Models/
│   └── FenceModels.cs        ← FenceData, AppSettings, enums
├── Services/                 ← Lógica sin interfaz (la mayoría con pruebas)
│   ├── StorageService.cs     ← Persistencia en %AppData%\KUID\
│   ├── FenceManager.cs       ← Singleton: gestiona todos los fences
│   ├── IconLoader.cs         ← Carga de iconos (archivos, carpetas, elementos del shell)
│   └── ShellVirtualItems.cs  ← Papelera, Este equipo… (arrastrar, nombre, abrir)
├── Views/
│   ├── FencePanel.xaml / .xaml.cs  ← Panel principal: estado, título, botones, colapsar
│   ├── FencePanel.DragDrop.cs      ← Soltar, reordenar, gestión de accesos, arrastrar fuera
│   ├── FencePanel.Animations.cs    ← Motor de animación, temas de partículas, mods
│   ├── FencePanel.Skin.cs          ← Skin de imagen
│   ├── FencePanel.Portal.cs        ← Portal de carpeta
│   ├── FencePanel.Peek.cs          ← Peek
│   ├── FencePanel.Native.cs        ← P/Invoke de ventana (estilos, posición)
│   ├── FenceTabGroup.cs            ← Grupos de pestañas
│   ├── FenceSettingsDialog.*       ← Configuración individual por fence
│   ├── GlobalSettingsWindow.xaml / .xaml.cs ← Configuración global: carga, navegación, utilidades
│   ├── GlobalSettingsWindow.Visuals.cs      ← Animaciones, diseño del panel, skin, aurora
│   ├── GlobalSettingsWindow.Behavior.cs     ← Rendimiento/Gaming, reposo, iconos, atajo de Peek
│   ├── GlobalSettingsWindow.Handlers.cs     ← Manejadores de las opciones (autoguardado)
│   ├── GlobalSettingsWindow.NewDesign.cs    ← Páginas nuevas, tarjetas, buscador (Ctrl+K), restaurar
│   ├── GlobalSettingsWindow.Preview.cs      ← Vista previa en tiempo real de los paneles
│   ├── RenameDialog.*              ← Dialog para renombrar (reemplaza VB InputBox)
│   └── SearchDialog.*              ← Buscar accesos directos en todos los fences
├── installer/KUID.iss        ← Instalador (Inno Setup 6)
├── tools/publicar.ps1        ← Genera instalador + update.json para las actualizaciones
└── KUID.Tests/               ← Pruebas xUnit (proyecto aparte, no se compila con la app)
```

`FencePanel` es una sola clase repartida en varios archivos (`partial class`): se tocó solo la organización,
no la lógica. Los archivos de `Views/` que no se listan arriba (animador de iconos, overlays, diálogos auxiliares…)
siguen como estaban.

---

## ¿Dónde se guardan los datos?

Los layouts y configuraciones se guardan en:

```
C:\Users\<TuUsuario>\AppData\Roaming\KUID\
├── layout.json      ← Posición y contenido de todos los fences
├── settings.json    ← Configuración global
└── backups\         ← Últimos 5 backups automáticos
```

**Este era el bug principal del proyecto original**: se guardaba en el directorio del ejecutable (se perdía al mover/reinstalar). Ahora usa AppData correctamente.

---

## Cómo usar

### Crear un fence
- Clic derecho en el icono de la bandeja → **➕ Nuevo Fence**

### Crear un Portal de Carpeta (Folder Portal — Fences 6)
- Clic derecho en el icono de la bandeja → **📁 Nuevo Portal de Carpeta...**
- Selecciona cualquier carpeta del disco (Descargas, Documentos, etc.) y se reflejará en vivo dentro del Fence.
- O haz clic derecho en la barra de título de cualquier Fence existente → **📁 Vincular a carpeta (Portal)...**

### Organizar el Escritorio Automáticamente (Rules Engine)
- Clic derecho en el icono de la bandeja → **🧹 Organizar Escritorio Ahora**
- Clasifica automáticamente accesos directos, imágenes, documentos, instaladores y archivos comprimidos en sus respectivos Fences según las reglas configuradas.
- En **Configuración Global → Organización**, activa la casilla para que los nuevos archivos que caigan al escritorio se clasifiquen solos en tiempo real.

### Agregar accesos directos
- Arrastra archivos, carpetas o accesos directos (`.lnk`) al interior del fence

### Renombrar un fence
- Doble clic sobre el título del fence (o clic derecho en la barra de título → **✏ Renombrar Fence**)

### Botones del fence
| Botón | Función |
|---|---|
| 📂 | Abrir carpeta del portal en el Explorador de Windows (solo en Portales) |
| 🔓 / 🔒 | Bloquear / desbloquear movimiento |
| 📌 / 📍 | Anclar expandido (modo AutoRoll) |
| − / + | Colapsar / expandir |
| ⚙ | Configuración del fence |
| 🗑 | Eliminar fence |

### Configuración por fence
- Opacidad con slider
- Color de fondo, borde y título (código hex tipo `#CC1E1E2E` = alfa+RGB)
- Modo: Estático / Auto-Roll / Siempre colapsado

---

## Novedades de esta evolución

### 🎨 Integración real con Windows 11
- El color de acento **ya no está fijo en azul**: `Services/AccentColorService.cs` lee el
  color de personalización real del usuario (registro `HKCU\...\DWM\AccentColor`) y lo
  aplica a botones, sliders, bordes de foco, etc. mediante recursos dinámicos.
- Si el usuario cambia su color de acento en Configuración de Windows mientras KUID está
  abierto, la interfaz se actualiza **en vivo** (enganchado en `WindowsIntegrationService`).
- Se agregó `app.manifest` con `dpiAwareness=PerMonitorV2` y declaración de compatibilidad
  con Windows 10/11, para texto e iconos nítidos en cualquier monitor y comportamiento
  correcto de Shell/DWM (antes el sistema podía tratar la app como si fuera de Windows Vista).
- Estilos globales renovados (Fluent 2): esquinas más redondeadas, `ScrollBar` fino tipo
  Windows 11, `ProgressBar` y `ToolTip` con la misma estética del resto de la app.

### 🛡️ Resiliencia a errores (humanos y futuros)
- Nuevo `Services/Logger.cs`: registro de diagnóstico en
  `%AppData%\KUID\logs\kuid_yyyyMMdd.log` (se conservan 14 días). Cualquier excepción no
  controlada ahora queda registrada con su stack trace completo, además de mostrarse al
  usuario — así puedes diagnosticar un reporte sin pedir capturas de pantalla.
- Los manejadores globales de excepción (`App.xaml.cs`) ya guardaban el layout de
  emergencia antes de mostrar el error; ahora además registran el detalle en el log.
- Todo el nuevo código (actualizaciones, acento, logging) está escrito para **no lanzar
  nunca** hacia la UI: cualquier fallo de red o de lectura del registro se degrada
  silenciosamente a un valor por defecto seguro.

### 🔄 Actualizaciones automáticas
- Nuevo `Services/UpdateService.cs`: al iniciar, comprueba (una vez al día como máximo)
  si hay una versión más nueva contra un manifiesto JSON remoto, y si la hay, muestra un
  aviso discreto en la bandeja del sistema.
- Nueva entrada **"🔄 Buscar Actualizaciones"** en el menú de la bandeja para comprobar
  manualmente en cualquier momento.
- El diálogo `Views/UpdateWindow` descarga el instalador con barra de progreso, verifica
  su integridad por SHA-256 (si el manifiesto lo incluye) y lo lanza en modo silencioso,
  cerrando la instancia actual — el usuario nunca necesita ir a una web a buscar la
  última versión.
- **Antes de publicar la app**, configura tu propio endpoint en
  `UpdateService.ManifestUrl` y aloja un `update.json` con este formato:
  ```json
  {
    "version": "1.1.0",
    "notes": "Cambios de esta versión...",
    "downloadUrl": "https://tu-servidor.com/KUID_Setup_1.1.0.exe",
    "sha256": "opcional",
    "mandatory": false
  }
  ```
  Puede alojarse en tu propio servidor o como asset de un GitHub Release.
- Los ajustes `AutoCheckUpdates`, `UpdateChannel` y `LastUpdateCheckUtc` ya están en
  `AppSettings` (Modelos), listos para exponerse como opciones en la ventana de
  configuración global si más adelante quieres dar control manual al usuario.

### Notas de compilación
Este proyecto se editó fuera de Visual Studio (entorno sin SDK de .NET ni Windows), por
lo que **no se pudo compilar ni probar en tiempo de ejecución** desde aquí. Antes de
distribuirlo:
1. Ábrelo en Visual Studio 2022 con la plataforma **x64** seleccionada.
2. Compila en `Debug` primero y revisa que no haya errores (los cambios son aditivos y
   de bajo riesgo, pero conviene verificarlos).
3. Configura `UpdateService.ManifestUrl` con tu endpoint real.
4. Genera tu instalador (Inno Setup, MSIX, etc.) y publica el `update.json` correspondiente.
- Tamaño de iconos: Pequeño (32) / Mediano (48) / Grande (64)
- Temas rápidos: Oscuro, Azul, Verde, Rojo, Morado, Noche
- Eliminar fence

### Configuración global (doble clic en bandeja)
- Iniciar con Windows
- Guardado automático (intervalo configurable)
- Alineamiento magnético (snap) entre fences
- Modo e icono por defecto para nuevos fences
- Botón para abrir la carpeta de datos

### Búsqueda global
- Bandeja → **🔍 Buscar Acceso Directo**
- Busca en todos los fences por nombre o ruta
- Doble clic en el resultado para abrirlo

### Exportar / Importar layout
- Bandeja → **📤 Exportar Layout** — guarda una copia del layout en cualquier ubicación
- Bandeja → **📥 Importar Layout** — carga un layout guardado previamente

---

## Correcciones respecto al proyecto original

1. **Bug de persistencia resuelto** — datos en `%AppData%` no en el directorio del exe
2. **Conflicto de `SendMessage`** — firma única con `IntPtr` en todos los parámetros
3. **`SetParent(workerw)` eliminado** — rompía `DragMove()`. Reemplazado por `WS_EX_TOOLWINDOW` + push a `HWND_BOTTOM`
4. **`Microsoft.VisualBasic.InputBox` eliminado** — reemplazado por `RenameDialog` nativo WPF
5. **Estructura de proyecto completa** — `.csproj` SDK-style, carpetas separadas
6. **Guardado robusto** — auto-save timer, backup automático al importar

---

## Problemas comunes

**Los fences no aparecen detrás de las ventanas**  
→ Haz clic en el escritorio o minimiza las ventanas. Los fences están en la capa inferior (HWND_BOTTOM) y siempre quedan detrás de aplicaciones normales.

**Los iconos se ven grises (icono de pregunta)**  
→ La ruta del archivo no existe o fue movida. Elimina el acceso directo y vuelve a arrastrarlo.

**Error al compilar: SDK no encontrado**  
→ Instala el .NET 8 SDK desde https://dotnet.microsoft.com/download/dotnet/8.0

---

## Persistencia y recuperación (Evolución — Fase 1)

Los datos viven en `%AppData%\KUID\`:

```
layout.json / tabgroups.json / settings.json   ← datos actuales (mismo formato de siempre)
*.bak                                           ← última versión buena anterior
*.corrupt-*                                     ← copia de un archivo dañado (se conservan 3)
meta.json                                       ← versión de esquema de los datos
backups\layout_*.json, tabgroups_*.json         ← respaldos con fecha
backups\pre-schema1_*\                          ← copia íntegra de tus datos antes de la 1.ª migración
logs\kuid_yyyyMMdd.log                          ← registro de diagnóstico (14 días)
```

- **Escritura atómica verificada**: se escribe un temporal, se fuerza a disco, se relee y valida y solo
  entonces reemplaza al archivo. Si el actual estaba dañado, se conserva aparte y **no** pisa al `.bak` bueno.
- **Recuperación al cargar**: archivo → `.bak` → respaldos con fecha (del más nuevo al más antiguo, hasta uno válido).
- **Reparación campo a campo**: tamaños/coordenadas/opacidad/colores/enums inválidos se corrigen sin perder el resto
  (`Services/LayoutValidator.cs`).
- **Respaldos útiles**: máximo uno cada 10 minutos y solo si cambió algo; se conservan los 10 más recientes y el
  más reciente de cada uno de los últimos 7 días. Guardar un layout vacío sobre uno con contenido fuerza antes un respaldo.
- **Sin errores silenciosos**: ya no quedan `catch {}` vacíos; los fallos esperables se anotan solo en Debug y los
  inesperados en el log. Si el guardado falla 3 veces seguidas, aparece un aviso en la bandeja.
- **Exportar** ahora guarda primero el estado actual y avisa si falla (antes decía "correcto" aunque no copiara nada).
- **Corregido**: cada arranque duplicaba las reglas de organización por defecto (5 → 10 → 15…); los datos ya
  duplicados se limpian solos al cargar.

### Pruebas
```
dotnet test KUID.Tests
```
(Windows, x64. Las pruebas usan carpetas temporales, nunca tu `%AppData%` real.)

---

## Integración con Windows (Evolución — Fase 2)

**Ubicación por monitor.** Cada fence/grupo guarda, además de `X/Y` (que se conservan por compatibilidad),
un campo opcional `Placement`: qué monitor y qué fracción de él ocupa. Al cargar, el panel se coloca en
**píxeles físicos** sobre los monitores actuales (`Services/ScreenPlacement.cs`, lógica pura con pruebas):

- Monitor desconectado → el panel pasa temporalmente al principal, **recordando su sitio**; al reconectar
  el monitor vuelve exactamente donde estaba. Lo que se guarda en disco mientras tanto es el sitio original.
- Cambio de resolución (p. ej. un juego) → reparto proporcional y vuelta exacta al restaurar la original.
- Nunca se redimensiona un panel por un cambio de pantalla.
- Monitores a la izquierda o encima del principal (coordenadas negativas) ya no se recortan a 0.

**Vigilante del entorno** (`Services/DesktopEnvironmentWatcher.cs`). Un único aviso, con debounce, ante:
reinicio de Explorer (`TaskbarCreated`), cambio de pantalla/resolución, cambio del área de trabajo,
reanudación tras suspensión y desbloqueo/reconexión de sesión. Reacción: reubicar lo necesario, reaplicar el
cristal DWM y devolver los paneles a la capa del escritorio. **No guarda el layout** en ese momento.

**Otros arreglos**
- El antiguo `EnsureOnScreen` mezclaba píxeles (WinForms) con unidades WPF y solo cubría fences; ahora usa
  la lógica por monitor para fences y grupos. Antes, tras un cambio de pantalla, **guardaba las posiciones
  temporales** y se perdía la ubicación original.
- El snap a bordes y la cuadrícula usan el área de trabajo del monitor donde está el panel (antes, siempre el principal).
- El fence inicial se centra respetando el origen del área de trabajo (barra de tareas a la izquierda/arriba).
- Los eventos estáticos del sistema se desuscriben al cerrar (sin fugas).

### Pruebas manuales recomendadas en Windows (lo único que no se puede automatizar aquí)
1. Reiniciar Explorer: `taskkill /f /im explorer.exe` y luego `explorer.exe` → los paneles siguen en el escritorio.
2. Win+P: «Solo pantalla del PC» y de nuevo «Ampliar» → los paneles del 2.º monitor vuelven a su sitio.
3. Cambiar la resolución a 1280×720 y volver → posiciones originales.
4. Suspender/reanudar y bloquear/desbloquear.
5. Mover un panel entre monitores con distinta escala DPI.
Revisa `%AppData%\KUID\logs` en cada caso: cada reajuste queda anotado.

---

## Rendimiento y guardado (Evolución — Fase 3)

**Guardado automático, fuera del hilo de interfaz.** No hay nada que «aplicar»: cada cambio se guarda solo.
- El hilo de UI solo serializa (una copia inmutable, microsegundos) y entrega; un hilo de escritura dedicado
  hace lo lento (copia de seguridad, fsync, verificación, reemplazo). Si llegan varias entregas seguidas solo se
  escribe la última (`Services/LatestWinsWriter.cs`): el estado final siempre es el correcto y nunca se
  acumula una cola de escrituras obsoletas.
- **Ajustes**: antes cada tecla o movimiento de slider escribía `settings.json` en el hilo de UI y reescribía la
  clave de registro «Iniciar con Windows». Ahora se agrupan (400 ms) y el registro solo se toca si ese valor cambió.
- **Sin escrituras inútiles**: si el contenido es idéntico a lo último escrito y el archivo está intacto, no se
  toca el disco (los autoguardados periódicos ya no reescriben nada si no hubo cambios).
- Al salir, exportar o importar se espera a que el disco confirme (`SaveLayoutNow` / `SaveSettingsNow`).
- La ventana de configuración ya no tiene un botón «Guardar como Defecto» engañoso: ahora es «✓ Listo»
  y explica que todo se guarda solo. **«Aplicar a todos los paneles»** se mantiene a propósito: sobrescribe la
  personalización individual de cada panel y por eso debe ser una acción explícita.

**Errores corregidos**
- **Vigilante del escritorio**: el temporizador reutilizaba los datos del *primer* evento, así que de todo lo que
  pasaba en el escritorio solo se procesaba el primer archivo (auto-organizar, renombrados y borrados se perdían).
  Ahora los eventos se acumulan y se reducen (`DesktopChangeBatch`: p. ej. una descarga creada como `.crdownload`
  y renombrada cuenta como un único archivo nuevo). Además: `Start` es idempotente, el búfer del watcher es 8×
  mayor y un watcher que falla se recrea solo.
- **Cuadrícula**: `ShowGridOverlay` añadía un handler `Tick` nuevo en cada evento de redimensionado; se acumulaban
  sin límite y cada Tick los ejecutaba todos.
- **Paneles**: al cerrarse ahora detienen sus temporizadores de animación, auto-colapso y cuadrícula y el
  `FileSystemWatcher` de los portales (antes seguían vivos y consumiendo CPU).
- Los temporizadores de guardado ya no usan `Dispatcher.Invoke` bloqueante.

---

## Estilo de paneles nuevos y Zero-Error (Evolución — Fase 4A)

**Paneles nuevos con tu estilo.** Un panel nuevo copia el estilo *más común* entre tus paneles actuales
(colores de fondo, borde y título, opacidad, **tamaño del panel**, tamaño de iconos, modo y barra de título;
las animaciones no se heredan). Si no hay paneles, usa los valores por defecto de siempre. Se puede desactivar en
*Configuración Global → Valores por defecto*. (`Services/FenceStyle.cs`)

**Error corregido: los botones de la barra de título.** `Window_Loaded` llamaba a `ApplyShowTitle()` después de
mostrar el panel y esta función forzaba visibles candado, pin, minimizar y ajustes, pisando la preferencia del
usuario. Por eso un panel nuevo (y todos tras reiniciar) mostraba 5 botones aunque los hubieras ocultado. Ahora cada
panel recuerda la preferencia (`TitleButtons.Resolve`).

**Error corregido: texto corrupto.** `FencePanel.xaml` tenía 15 líneas con la codificación doble (UTF-8 leído como
Windows-1252): se veía `â†“ Arrastra accesos aquÃ­`, el tooltip «ConfiguraciÃ³n» y los elementos del menú contextual.

**Drag & drop**
- **Sin riesgo de mover archivos reales:** al arrastrar un icono fuera del panel solo se permiten Copiar/Enlazar.
  Antes, soltarlo en una carpeta del Explorador podía *mover* el archivo o el `.lnk` original.
- **Arrastre entre paneles = mover** (sin duplicar); con **Ctrl** copia. Desde un portal siempre copia.
- **Sin arrastres accidentales:** el icono candidato se fija al *pulsar*, no al mover; pulsar un botón o una zona
  vacía y pasar por encima de iconos ya no arrastra nada.
- **Portales** (`Services/PortalFileOperations.cs`): nunca sobrescriben (se copia como «nombre (2).ext»), una
  carpeta no se copia dentro de sí misma (antes: copia recursiva sin fin), no se siguen enlaces de directorio, un
  fallo en un elemento no detiene a los demás, la copia se hace fuera del hilo de interfaz y se informa de lo omitido.
- Soltar ya no puede fallar en silencio: cualquier error se registra y se muestra.

**Red de seguridad**
- **Restaurar panel eliminado** (menú de la bandeja, hasta 10 paneles de la sesión, con sus accesos, estilo y posición).
- La búsqueda de accesos abre **una sola ventana** (antes, una nueva por cada clic en el menú).

### Pendiente de la Fase 4 (4B)
Reordenar iconos dentro de un panel arrastrando, estados «cargando» y anti-doble-clic en el resto de botones,
carga de iconos asíncrona al soltar muchos archivos, máquina de estados explícita para mover/redimensionar y
arrastre en grupos de pestañas.

---

## Corrección de colores y opacidad (tras la Fase 4A)

Causas encontradas a partir de capturas de uso real:

| Síntoma | Causa | Arreglo |
|---|---|---|
| El borde personalizado desaparece al reabrir la app | `Window_Loaded` → `ApplyAccentColor` sobrescribía SIEMPRE el borde con un tinte azul (alfa 16 %) y el siguiente guardado lo escribía en disco | Solo el borde de fábrica sigue al color de acento; uno elegido por el usuario no se toca |
| Opacidad 10 % vuelve «sólida» al reabrir | `ApplyData` forzaba el alfa del fondo a `0xD2` (82 %) y se guardaba | Solo hay un *suelo* del 4 % para que el panel siga recibiendo clics |
| La opacidad cambia con cada color/tema | Las muestras y temas traen su propio alfa (`CC`, `E8`, `99`…) y reajustaban el deslizador | Elegir muestra, tema o color **conserva** la opacidad (`ColorMath.WithOpacity`) |
| «Aplicar a todos» hacía todo más transparente de lo pedido | La opacidad se aplicaba dos veces: alfa del fondo + `fence.Opacity` de toda la ventana | Solo el alfa del fondo; los iconos ya no se vuelven transparentes |
| Aceptar en el selector no aplica el color | `ShowDialog() == true` nunca se cumplía: el selector cerraba sin asignar `DialogResult` | `Finish()` asigna `DialogResult`; el llamador usa `Confirmed` |
| La barra salta de 0 a 100 | `Slider.LargeChange = 1` en un rango 0–1 | `LargeChange = 0.05`, `IsMoveToPointEnabled` |
| Botones y textos cortados | Altura fija de 420 px en el selector; 3 columnas estrechas en los temas; texto sin ajuste de línea | Altura automática; temas en 2 columnas; `TextWrapping` |
| Rueda de color toda negra con un color negro | Se dibujaba con el brillo actual | Siempre a brillo máximo |

Además: el selector ya no puede **reaplicar tamaño de iconos y modo a todos los paneles** al elegir un color
(`PickColor` llamaba a `ApplyToAllFences`; no se notaba porque Aceptar no funcionaba), el hexadecimal del
selector se aplica con Enter, y el color de borde de reserva era inválido (`#FF285B9CF6`, 10 dígitos).

**Si tus paneles ya guardaron valores dañados** (borde con tinte azul, fondo al 82 %), abre *Configuración Global*
y pulsa **Aplicar a Todos** una vez: desde esta versión esos valores se conservan al reiniciar.

---

## Zero-Error: interacción y robustez (Evolución — Fase 4B)

**Reordenar iconos arrastrando.** Dentro de un panel o de un grupo de pestañas: una línea indica dónde caerá el
icono. La geometría (filas de un `WrapPanel`, bordes, huecos) es lógica pura con pruebas (`Services/ReorderMath.cs`).
En los portales no se reordena: su orden lo marca la carpeta.

**Grupos de pestañas** (antes no admitían arrastre alguno):
- Soltar archivos o iconos en el grupo los añade a la pestaña activa, sin duplicados.
- Arrastrar un icono hacia fuera: solo copiar/enlazar (nunca mueve el archivo real) y funciona entre cualquier
  combinación de panel y grupo (`IShortcutContainer`): **mover** por defecto, **Ctrl** para copiar.
- **Error corregido:** los iconos de los grupos salían siempre en blanco; el código intentaba cargar la ruta del
  `.exe`/`.lnk` como si fuera una imagen. Ahora usan el mismo extractor de iconos que los paneles.

**Máquina de estados del panel** (`Services/PanelInteraction.cs`). Los booleanos sueltos (`_isMoving`,
`_isDragging`, `_isContextMenuOpen`) pasan a un único modelo: mover, redimensionar y arrastrar iconos son
**excluyentes**; Begin/End son **idempotentes**; y un **vigilante** hace caducar una operación cuyo evento de fin se
perdió, de modo que un panel nunca queda bloqueado para siempre. Redimensionar es ahora un estado explícito y, al
terminar con el puntero fuera, el modo AutoRoll vuelve a colapsar (al mover ya ocurría). Esc durante mover o
redimensionar ya lo cancela Windows de forma nativa.

**Botones**
- Estados **deshabilitado** (atenuado, cursor normal) y **pulsado** en todos los estilos; antes un botón
  deshabilitado era idéntico a uno activo. `DangerBtn` tiene su propia plantilla: heredaba la de `PrimaryBtn` y su
  hover/pulsado se veía azul.
- Ventana de actualización: **cerrarla cancela la descarga** (antes terminaba en segundo plano y lanzaba el
  instalador y cerraba KUID sin que lo esperases), una sola descarga a la vez, y los errores de comprobación ya no
  pueden tirar la aplicación (`async void` sin `try/catch`).
- `ExitApplication` con protección de reentrada y cierre forzado si algo falla: nunca te quedas sin poder salir.
- El selector de color ya no puede cerrarse dos veces con un doble clic.

**Soltar muchos archivos** ya no congela el panel: la extracción de iconos cede la CPU a la interfaz cada ~40 ms.

**Codificación:** reparados los 11 comentarios restantes con caracteres rotos de `FencePanel.xaml`.

### Pruebas manuales recomendadas en Windows (la parte WPF no se puede ejecutar aquí)
1. Arrastra un icono a otra posición del mismo panel: debe verse la línea y el orden debe cambiar y persistir.
2. Igual dentro de un grupo de pestañas; suelta además un `.exe` nuevo en el grupo y comprueba que se ve su icono.
3. Arrastra un icono de un panel a un grupo y viceversa: debe quedar en uno solo (con Ctrl, en ambos).
4. Suelta ~50 archivos de golpe en un panel: la interfaz debe seguir respondiendo.
5. Abre «Buscar actualizaciones», inicia la descarga y cierra la ventana: KUID no debe cerrarse ni lanzar el instalador.
6. Redimensiona un panel AutoRoll sacando el puntero fuera: al soltar debe volver a colapsar.

---

## Gaming Mode y perfiles de rendimiento (Evolución — Fase 5A: núcleo)

**Perfiles** (`Models/PerformanceProfile.cs`, ajuste `PerformanceProfile`; los datos antiguos arrancan en *Balanced*):

| Perfil | Animaciones / efectos | Vigilancia en segundo plano | Avisos de bandeja | Actualizaciones |
|---|---|---|---|---|
| **Balanced** | sí | sí | sí | sí |
| **Gaming** | no | no (escritorio y portales en pausa) | no | no |
| **PowerSaver** | no | sí | sí | no |

El autoguardado y el vigilante del entorno (reinicio de Explorer, cambios de pantalla, suspensión) **no** se apagan en ningún perfil.

**Gaming automático** (`AutoGamingMode`, activo por defecto): en *Balanced*, KUID pasa solo a Gaming mientras hay un juego delante y vuelve al salir.
Detección (`Services/GameDetection.cs`): ventana a pantalla completa **sin barra de título** (borderless/exclusivo) + lista propia
de juegos (`GamingProcesses`) + lista de ignorados (`GamingIgnoredProcesses`, p. ej. un reproductor). Una ventana maximizada normal no cuenta.
Con histéresis (entra tras 2 muestras seguidas, sale tras 3) para que un Alt+Tab breve no lo haga parpadear.

**Coste real:** el sondeo (`Services/GamingModeService.cs`, una lectura ligera de la ventana en primer plano cada 2 s) solo existe en
*Balanced + automático*. En cualquier otro caso no hay temporizador. `SampleCount` permite medirlo. El sensor (`ForegroundProbe.cs`) solo
consulta user32 (sin hooks ni inyección), así que es seguro con juegos con anti-trampas.

## Gaming Mode — Fase 5B/5C: integración completa

`PerformanceCoordinator` (`Services/PerformanceCoordinator.cs`) arranca en `FenceManager.Initialize` **antes de cargar los paneles**, guarda el
plan vigente en `PerformanceState.Current` y lo aplica en el hilo de interfaz. Qué hace cada perfil en la práctica:

| Plan | Dónde se aplica |
|---|---|
| Animaciones | `FencePanel.ApplyAnimation` no arranca la animación temática (ni sus temporizadores de 50–80 ms) y la pausada se recuerda y se reanuda al salir; `FenceTabGroup` cambia de pestaña y aparece sin fundidos |
| Efectos | se quita el brillo exterior (`PanelGlow`) de los paneles y el de los grupos de pestañas |
| Vigilancia de escritorio | `DesktopWatcherService.Stop()/Start()` |
| Portales | cada portal suelta su `FileSystemWatcher`; al salir recarga el contenido y vuelve a vigilar |
| Actualizaciones / avisos | no se comprueban en segundo plano; el globo de «nueva versión» no se muestra (los avisos que provoca el usuario o de error de guardado **siguen**) |

**Interfaz:** nueva página **Rendimiento** en la configuración (perfil, Gaming automático, pantalla completa, listas de juegos/ignorados) y submenú
**🎮 Rendimiento** en la bandeja con el estado actual y cambio rápido de perfil. El icono de la bandeja indica «KUID — Gaming / Ahorro» cuando no es Balanced.

**Limitaciones conocidas (a propósito, para no arriesgar estabilidad):**
- La sombra individual de cada icono (en la plantilla de `FencePanel.xaml`) no se desactiva: es estática y no cuesta nada mientras nada cambia.
- Lo que cambie en el escritorio mientras el vigilante está en pausa (renombrar/borrar accesos) no se refleja hasta que lo vuelvas a tocar; no se «repara» solo
  porque marcar como perdidos los accesos a unidades desconectadas dañaría datos.

**Verificación:** la lógica pura (36 casos) compila y pasa fuera de Windows. La parte WPF (paneles, bandeja, ventana de configuración) **requiere probarse en Windows**.

---

## Temas animados con partículas (Fase 5D)

Hasta ahora los temas animados solo hacían pulsar el brillo del borde. Ahora hay **animación real** con un motor de partículas liviano
(`Services/ParticleField.cs`, lógica pura y probada; `Views/ParticleOverlay.cs`, una capa que lo dibuja con un solo temporizador de ~30 fps,
pinceles congelados reutilizados y pausa automática cuando el panel no es visible).

**Dónde está:** Configuración Global (la tuerca ⚙ de cualquier panel) → **Tema y Colores**. El diálogo individual por panel (`FenceSettingsDialog`)
sigue sin abrirse desde ningún sitio (la tuerca lo reemplazó por la configuración global), así que **la animación se aplica a todos los paneles a la vez**.

- **Temas animados** (nuevos presets junto a los *Temas rápidos*): Lluvia neón, Brasas, Nieve, Aurora y Cielo estrellado. Cada uno pone colores + animación en todos los paneles.
  «Quitar animación» apaga la animación sin tocar los colores.
- **Animación de los paneles** (recuadro de ajuste fino): tema (✦ partículas, los 3 antiguos de brillo y tus mods 📦), color, velocidad y cantidad.

| Ajuste | Rango | Notas |
|---|---|---|
| Color | cualquier `#RRGGBB` / `#RGB`, o *Auto* | 7 colores rápidos + campo hexadecimal |
| Velocidad | 0.2× – 3× | se aplica en vivo al arrastrar el deslizador |
| Cantidad | 0× – 2.5× | máximo 220 partículas por panel; 0 = ninguna |

Los valores se guardan en cada panel con el layout (los datos antiguos cargan con los valores por defecto). Los paneles **nuevos** nacen sin animación.

**Mods propios** (`Mods/*.kuid`): cada archivo aparece ahora en la lista de temas del panel (📦). Para un mod de partículas:

```json
{ "Type": "rain", "Color": "#00D4FF", "ParticleSpeed": 1.2, "ParticleDensity": 1.0 }
```

`Type`: `rain`, `snow`, `embers`, `starfield` o `aurora`. Sin `Type`, el mod sigue siendo el brillo de borde de siempre. El botón de ejemplo en
Configuración → Mods crea `mi_lluvia_neon.kuid`. La personalización del panel se combina con la del mod (la velocidad y la cantidad se multiplican; el color del panel manda).

**Rendimiento:** en Gaming y Ahorro las animaciones se detienen (la capa se elimina del panel) y vuelven al salir. Cuesta 0 con «Sin animación».

---

## Fase 6A: modo ahorro, botones de título limpios y menús Fluent

**Pausar animaciones en reposo** (*Configuración → Rendimiento*, **desactivado por defecto**: las animaciones se ven siempre; `AnimationIdleSleep`). Sin ratón sobre el panel durante
10 s, las partículas se desvanecen (1,5 s) y la capa **deja de pedir fotogramas**: 0 % de GPU en reposo. Al acercar el ratón despiertan con un
fundido. Con uso reciente se comportan como siempre; en reposo (antes de dormir) lluvia y meteoros bajan de 60 a 30 fps.
Es opcional, para quien prefiera ahorrar GPU. (`ParticleOverlay.SetEnergySaver / Poke`)

**Fluidez de las animaciones** (*Configuración → Rendimiento*, `AnimationFpsCap`). *Automática* (por defecto) deja a cada efecto a su ritmo de siempre;
*Económica* limita todos a 30 fps. Las animaciones nunca se apagan: solo lluvia y meteoros notan el cambio (de 60 a 30 fps).

**Botones de la barra de título que aparecen al pasar el ratón** (*Configuración → Comportamiento*, desactivado por defecto, `AutoHideTitleButtons`).
Fundido de 120 ms al entrar y 220 ms al salir. Los grupos de pestañas todavía no lo usan.

**Menús contextuales Fluent** (`App.xaml`): esquinas redondeadas, sombra, resalte con el color de acento de Windows, separadores finos, marca de
verificación y submenús. Se aplican a todos los menús de WPF de la aplicación (paneles, iconos, objetos decorativos).

**Cifras reales en Rendimiento.** La página mostraba «18.4 MB» y «0.2 %» como texto fijo. Ahora muestra la memoria privada real del proceso y
cuántas animaciones están activas y cuántas en reposo.

**Corregido:** `Eliminar` en el menú de cada icono salía como `ðŸ—‘` (doble codificación que quedaba en `FencePanel.xaml`).

**Pendiente de verificar en Windows:** el aspecto de los menús (esquinas y sombra del popup), el fundido de los botones y el consumo real de GPU
con el modo ahorro. Esta fase no se pudo compilar ni ejecutar fuera de Windows.

---

## Fase 6B: modos de visibilidad, animaciones de iconos y correcciones

**Visibilidad en reposo** (*Configuración → Comportamiento*, `RestMode`, por defecto *Normal*). Dos modos nuevos que se suman a Estático / Auto-Roll / Colapsado:
*Fantasma* atenúa el panel entero (`GhostRestOpacity`, 0–80 %; **0 % = invisible del todo**, pensado para pantallas OLED) y *Barra limpia* oculta
solo la barra de título. Por debajo del 5 % una ventana en capas deja pasar el ratón, así que mientras el panel está tan tenue se vigila el cursor desde fuera (10 Hz)
y las animaciones se pausan si está invisible (0 % de GPU). Con el ratón fuera 1,2 s se atenúan; al entrar vuelven con un fundido de 140 ms. No se atenúan mientras se mueve el panel, se arrastra
algo o hay un menú abierto. Lógica pura en `Services/BehaviorModes.cs` (con tests).

**Animaciones de iconos** (*Configuración → Iconos y Diseño*, `IconHoverAnim` / `IconLaunchAnim`):
al pasar el ratón *Zoom* (el de siempre), *Elevar*, *Rebote*, *Inclinar* o *Ninguna*; al abrir una app *Pulso* (por defecto), *Salto*, *Onda* o *Ninguna*.
Se desactivan solas en modo Gaming. Implementación en `Views/IconAnimator.cs`.

**Globo de los iconos** (*Configuración → Iconos y Diseño*, `IconTooltipMode`): *Ruta del archivo* (por defecto), *Solo el nombre* o *Sin globo*. La casilla antigua `ShowPathTooltip` se migra sola
(desactivada = *Solo el nombre*). El globo es ahora propio (un único Popup que se re-apunta al instante), porque el de WPF dejaba el texto del primer icono al pasar rápido
al siguiente; tras cerrarse, el siguiente icono lo muestra sin esperar 300 ms.

**Corregido:** la X de borrar icono ya está anclada a la esquina del *icono* (antes lo estaba a la de la celda, así que con iconos pequeños quedaba separada). Además es un círculo rojo más visible y ya no se recorta por arriba (la fila superior empieza pegada al borde del contenido).
**Corregido:** con nombres visibles la caja de hover ya envuelve icono + nombre con el mismo aire arriba y abajo (antes el nombre, anclado abajo, podía pisar el icono con dos líneas).
**Corregido:** con los nombres ocultos el icono queda centrado en vertical dentro de su celda y de la caja de hover (antes ~2 px arriba y ~18 px abajo, por el hueco reservado a la etiqueta).
**Corregido:** la ventana de Configuración abierta desde la tuerca ya no es «siempre encima»; sube al frente al abrirla y otra aplicación puede taparla después.

**Pendiente de verificar en Windows** (no se pudo compilar ni ejecutar fuera de Windows): la X en los tres tamaños de icono, el modo Fantasma sobre el fondo real,
que el globo sin ruta no parpadee, y las animaciones de apertura. Los grupos de pestañas todavía no usan estos ajustes.

---

## Fase 6C: pantalla de carga y guía de inicio renovada

**Pantalla de carga** (`Views/StartupSplash.cs`, ajuste `ShowSplash`, activado por defecto; *Configuración → Sistema*). Logo de KUID (desde `KUID.ico`, a 256 px) con anillo
giratorio, destello que lo recorre, título «KUID» letra a letra, texto de estado y barra de progreso («Preparando el entorno…», «Cargando tus paneles…», «Aplicando temas y
animaciones…», «Listo»). Corre en **su propio hilo** con su propio Dispatcher, así la animación sigue fluida mientras el hilo principal crea los paneles. Se queda al menos
~1,7 s para que se aprecie, se cierra con una salida animada y tiene un temporizador de seguridad de 25 s. Respeta «Mostrar animaciones» de Windows (si está desactivado,
aparece sin movimiento). Es una ventana de herramientas: sin Alt+Tab y sin robar el foco. La guía de bienvenida espera a que se cierre (`StartupSplash.RunWhenClosed`).

**Guía de inicio** (`Views/OnboardingWindow.cs`, reescrita): 5 páginas (bienvenida, primer panel, personalizar, atajos y trucos, listo) con logo, transición lateral, filas que
entran escalonadas, indicador de progreso, teclado (← → Enter Esc) y «Omitir». Usa el color de acento de Windows. La última página crea el primer panel solo si no hay ninguno.
Ya no es solo de primer arranque: se reabre desde la bandeja («📖 Guía de inicio») y desde *Configuración → Sistema → Ver guía*.

**Pendiente de verificar en Windows** (no se pudo compilar ni ejecutar fuera de Windows): que la pantalla de carga anime fluida mientras se cargan los paneles, que los iconos de la guía
(Segoe MDL2 Assets) se vean bien y que la guía no se solape con el splash en el primer arranque.

---

## Fase 6D: guía de inicio completa y Peek con atajo configurable

**Guía de inicio** (`Views/OnboardingWindow.cs`, reescrita): 9 páginas, cada una con una mini animación (bienvenida, crear un panel, llenar y ordenar, controlar cada panel, personalizar,
Peek, rendimiento y juegos, más herramientas, cierre). **Todo lo que cuenta existe en la aplicación y se verificó contra el código**; se quitó el «doble clic en el escritorio para crear un
panel», que no existía (los paneles se crean desde la bandeja → ➕ Nuevo Fence). Botones de acción en las páginas (*Abrir Configuración*, *Probar Peek ahora*), puntos de progreso clicables,
teclado (← → Enter Esc).
**Saltar guía:** botón siempre visible arriba a la derecha (y Esc). Se cierre como se cierre, queda registrado (`OnboardingSeen`) y la guía **no vuelve a salir sola** al arrancar; si se salta sin
ningún panel, un aviso de la bandeja recuerda el primer paso. Se reabre desde la bandeja («📖 Guía de inicio») y desde *Configuración → Sistema → Ver guía*.

**Peek: atajo configurable** (`PeekHotkey`, `PeekToggle`; *Configuración → Comportamiento*). Por defecto **Ctrl + Alt + Espacio** (Win + Espacio es el cambio de idioma de Windows). Se cambia con
*Cambiar atajo…* (pulsa la combinación; Esc cancela) y se restablece con *Restablecer*. Modo *mantener* (se ve mientras lo pulsas) o *alternar* (pulsar una vez y otra). Lógica pura en
`Services/PeekHotkey.cs` (con pruebas).
Errores corregidos en `PeekService`: (1) las **repeticiones** de la tecla principal pasaban al sistema y Windows las tomaba por Win+Espacio (cambio de idioma); ahora se tragan también las repeticiones y el soltado;
(2) con Peek **desactivado** el gancho seguía tragándose el atajo; (3) al soltar el modificador Windows veía «Win pulsado y soltado a solas» y **abría el menú Inicio** (o activaba la barra de menús con Alt);
ahora se enmascara con una pulsación de una tecla sin asignar (marcada para que el propio gancho la ignore); (4) el estado de los modificadores se lee con `GetAsyncKeyState` (ya no puede quedarse «pegado»).
**Bandeja:** el ítem «👁 Peek (Win+Espacio)» estaba deshabilitado y no hacía nada; ahora es **«Mostrar paneles (Peek)»**, los enseña unos segundos y muestra el atajo vigente a la derecha.

**Pendiente de verificar en Windows** (no se pudo compilar ni ejecutar fuera de Windows): que el atajo funcione sin abrir el menú Inicio ni cambiar el idioma, que no choque con atajos de otras apps (se
traga a nivel global mientras Peek esté activo; Ctrl + K no se puede elegir porque la ventana de Configuración lo usa para buscar), los iconos Segoe MDL2 de la guía y las mini animaciones.

---

## Fase 6E: menú de Configuración reorganizado por tareas

Antes, «Iconos y Diseño» mezclaba tamaño de iconos, animaciones, bordes, barra de título, botones y skins; «Comportamiento» juntaba modo, reposo, Peek, snap y cuadrícula; y la página de rendimiento
estaba dedicada al modo Gaming (con el selector de perfil **oculto**). Ahora el menú se organiza por lo que el usuario quiere hacer, con lo común primero y lo técnico plegado o al final:

| Grupo | Página | Contenido |
|---|---|---|
| **EMPEZAR** | **Inicio** (nueva, página por defecto) | Tarjetas por tarea: aspecto, iconos, marco, comportamiento, Peek, rendimiento, copias y guía. |
| **PERSONALIZAR** | Tema y Colores | Vista previa → temas rápidos → colores → temas animados → efecto y color; los 5 deslizadores finos van plegados («Ajuste fino»). |
| | Iconos | Tamaño y nombres · colocación · animaciones y globo de ruta. |
| | **Marco y Título** (nueva) | Bordes y esquinas · barra de título (alineación, texto, acento, botones visibles, ocultar botones) · skin de imagen y galería de decoración. |
| **COMPORTAMIENTO** | Comportamiento | Modo por defecto · visibilidad en reposo (Fantasma/OLED, barra limpia) · imán y cuadrícula. |
| | **Peek y Atajos** (nueva) | Activar Peek, cambiar atajo, modo alternar. |
| | Organización | Reglas de clasificación automática. |
| **SISTEMA** | General (antes «Sistema») | Inicio con Windows, pantalla de carga, guía · copias automáticas. |
| | Rendimiento | **Perfil visible** (Equilibrado / Ahorro / Gaming; antes oculto) · animaciones (fluidez, pausar en reposo) · «Para jugadores» (pantalla completa, detección automática, listas de procesos plegadas) · estado actual. |
| | Datos y Copias | Rutas y copias de seguridad. |
| | Mods | Temas y complementos. |
| **ACCIONES** | Aplicar a Todos | Propagar el estilo a todos los paneles. |

- **Ningún control se perdió ni se duplicó**: se verificó que los 162 `x:Name` originales y todos los manejadores siguen en el XAML (ver `docs/historial/Fase6_cambios.patch`). Solo se añadieron los de las páginas nuevas.
- **Rendimiento**: los tres perfiles (`RbPerfBalanced`, `RbPerfSaver`, `RbPerfGaming`) y las dos listas de procesos (`TbGamingProcesses`, `TbGamingIgnored`) ya existían pero estaban en un panel oculto; ahora se pueden usar. El modo Gaming deja de ser lo primero que ve el usuario común.
- **Buscador (Ctrl + K)**: ahora lee el texto visible de cada página (más sinónimos como «imán» o «oled»), así encuentra lo que se ve y sigue funcionando si un ajuste cambia de página. Varias palabras = deben coincidir todas.
- **Secciones plegables** (`AdvancedExpander`): estilo propio de la ventana, se usa para lo técnico.
- La guía de inicio y los textos que mencionaban «Iconos y Diseño», «Sistema» o «Almacenamiento» se actualizaron a los nombres nuevos.

**Pendiente de verificar en Windows** (no se pudo compilar ni ejecutar fuera de Windows): el aspecto de las páginas nuevas y de las secciones plegables, que los iconos de la barra lateral (formas nuevas) se vean bien y que el menú quepa en pantallas de poca altura (ahora hay 12 entradas; la barra lateral se desplaza).

---

## Fase 7: orden del código, elementos del sistema y barra de desplazamiento

**Renombrado a KUID.** El proyecto, la solución, los tests y todos los namespaces pasaron de `FencesWPF` a `KUID`
(`KUID.sln`, `KUID.csproj`, `KUID.Tests`). La carpeta de datos no cambia: siempre fue `%AppData%\KUID\`.
Como el ejecutable ahora se llama `KUID.exe`, la opción *Iniciar con Windows* hay que desactivarla y volver a activarla una vez
para que la entrada del registro apunte al nuevo.

**`FencePanel` partido.** `FencePanel.xaml.cs` bajó de ~3.700 a ~1.500 líneas; el resto vive en `FencePanel.DragDrop.cs`,
`.Animations.cs`, `.Skin.cs`, `.Portal.cs`, `.Peek.cs` y `.Native.cs`. Se movió el código sin reescribirlo.

**`GlobalSettingsWindow` partido.** `GlobalSettingsWindow.xaml.cs` bajó de ~2.200 a ~350 líneas, repartido en `.Visuals.cs`,
`.Behavior.cs`, `.Handlers.cs`, `.NewDesign.cs` y `.Preview.cs`; mismo criterio que `FencePanel`: se mueve el código tal cual.
Los `.patch` históricos de las fases 5, 5D y 6 pasaron a `docs/historial/`.

**`IconLoader`.** La cadena de carga de iconos (icono del `.lnk`, miniatura del shell, lista de imágenes del sistema,
`ExtractIconEx`, recorte de lienzo) salió de `FencePanel` a `Services/IconLoader.cs` junto con sus P/Invoke y sus interfaces COM.
La usan los paneles, los grupos de pestañas, la configuración global y el diagnóstico.

**Elementos del sistema en los fences.** Ahora se pueden arrastrar la **Papelera de reciclaje**, *Este equipo*, *Panel de control* y *Red*.
Windows los arrastra con el formato `Shell IDList Array` (no `FileDrop`), porque no son archivos reales: se guardan por su nombre de análisis
(`::{GUID}`), el nombre sale localizado del shell, el icono lo da el propio shell (la Papelera cambia entre vacía y llena) y se abren con
`explorer.exe shell:::{GUID}`. Con una selección mixta (iconos + Papelera) Windows puede no enviar `FileDrop`, así que los archivos reales
también se leen de esa lista. Los portales de carpeta ignoran estos elementos (solo copian archivos reales) y *Abrir ubicación* no aplica.

**Soltar varios iconos, más rápido.** `AddShortcut` acepta `refresh: false`; al soltar muchos, el panel se refresca por tandas
y una vez al final, en lugar de recalcular todos los iconos por cada uno que entra.

**Título del fence.** El título abarca toda la barra, así que *Centro* es el centro real del panel (los márgenes se calculan según el ancho
de los botones). El cuadro de edición ya no recorta el texto con letra grande y respeta la alineación elegida.

**Barra de desplazamiento.** Nueva opción *Mostrar la barra de desplazamiento* (*Configuración global*, junto a la barra de acento).
Por defecto está **oculta**: no se dibuja ni ocupa ancho, y la rueda del mouse sigue desplazando el contenido. Se aplica a los paneles y a los
grupos de pestañas (en estos, al cambiar de pestaña).

---

## Actualizaciones automáticas

**Cómo funciona (ya está en el código):** cada 24 horas (si `AutoCheckUpdates` está activo y el perfil de rendimiento lo permite)
KUID descarga `update.json` desde `UpdateService.ManifestUrl`. Si la versión es mayor que la instalada, avisa desde la bandeja; al aceptar,
descarga el instalador con barra de progreso, **verifica su SHA-256**, lo ejecuta en silencio, se cierra y el instalador lo vuelve a abrir.
Solo se aceptan manifiestos con `https` y un SHA-256 válido. Los datos del usuario (`%AppData%\KUID`) no se tocan.

**Una sola vez, antes de la primera publicación**
1. Instalar [Inno Setup 6](https://jrsoftware.org/isdl.php) (gratis).
2. Poner la URL real del manifiesto en `UpdateService.ManifestUrl` (mientras contenga `USUARIO`, la comprobación se omite).
   Esa URL queda dentro de cada versión que publiques: elígela bien y cámbiala lo menos posible.
3. Con GitHub Releases la URL tiene la forma `https://github.com/USUARIO/REPOSITORIO/releases/latest/download/update.json`.

**Publicar una versión nueva**
```
powershell -ExecutionPolicy Bypass -File tools\publicar.ps1 -Version 1.1.0 -Repo usuario/repositorio -Notas "Qué cambió."
```
(con hosting propio: `-BaseUrl https://midominio.com/kuid` en lugar de `-Repo`). El script sube la versión en `KUID.csproj`
(única fuente: `AssemblyVersion` y `FileVersion` se derivan de `<Version>`), publica, compila el instalador y deja en `dist\` el
instalador y `update.json`. Súbelos a tu hosting (en GitHub: un release con la etiqueta `v1.1.0` y los dos archivos adjuntos).

**Notas**
- El instalador es por usuario (`%LocalAppData%\Programs\KUID`): no pide administrador, y el inicio con Windows sigue apuntando a la misma ruta tras actualizar.
- No cambies el `AppId` de `installer\KUID.iss`: es lo que hace que una versión nueva reemplace a la anterior.
- Sin firma de código, Windows SmartScreen puede mostrar un aviso al ejecutar el instalador la primera vez. Se quita firmando el instalador con un certificado (de pago).
- El instalador es autocontenido (no exige tener .NET instalado), por eso pesa ~70-100 MB. Si algún día quieres que sea pequeño, se puede pasar a dependiente del runtime.
- Para probar sin internet: sirve `dist\` en local (`python -m http.server 8000`) y usa `http://localhost:8000/update.json` (http solo se permite hacia localhost).

---

## Motor de efectos v2 (recetas)

Los efectos ya no son «tipos» fijos con otro color: cada efecto es una **receta** (JSON) con capas de partículas
y efectos de superficie. El motor solo aplica reglas, así que combinándolas salen efectos muy distintos sin tocar código.

```
Services/Fx/FxRecipe.cs       ← formato de la receta + validación (JSON hostil queda acotado)
Services/Fx/FxSimulation.cs   ← simulación pura: emisores, fuerzas, ratón, ráfagas (con pruebas)
Services/Fx/FxLibrary.cs      ← los 13 efectos incluidos (ids «fxr-…») + carga de efectos propios
Services/Fx/FxStoreRecipes.cs ← recetas exclusivas de la tienda
Views/FxOverlay.cs            ← dibujo WPF (mismo regulador FxThrottle, modo ahorro y pausas que el motor clásico)
```

**Efectos propios:** crea `Mods\mi_efecto.kuidfx` (JSON). Aparece en Configuración como «📦 nombre» y se usa como tema
`fxr-mi_efecto`. Si el nombre coincide con uno incluido (p. ej. `sonar.kuidfx`), **sustituye** al incluido.
También vale un `.kuid` con `"Layers"`. Los `.kuid` antiguos (`Type`/`Color`) siguen funcionando igual.

Bloques de una receta: `Colors` (paleta), `Layers` (partículas) y `Surfaces` (barrido, cometa en el marco, respiración).
Formas: `Dot, Glow, Streak, Ring, Spark, Poly, Glyph`. Zonas de emisión: `Area, Top, Bottom, Left, Right, Edges, Center, Cursor`.
Fuerzas: `Gravity, Drag, Turbulence, Swirl, CenterPull, Attract` (+ atrae / − repele el cursor), `Wind`.
Ratón: `Attract`, `HoverBoost`, `OnlyWhenHover`, `BurstOnClick`. Extras: `Trail` (estela), `LinkDistance` (hilos entre partículas).

Ejemplo mínimo:

```json
{
  "Name": "Mi enjambre",
  "Colors": ["#FF6EC7", "#6EC7FF"],
  "Layers": [
    { "Shape": "Dot", "Trail": 8, "Rate": 30, "Max": 50, "Turbulence": 120,
      "Attract": 500, "CursorRadius": 160, "Wrap": true, "LifeMin": 6, "LifeMax": 10 }
  ]
}
```
