using System;
using System.Collections.Generic;
using System.Windows.Media;
using KUID.Services.Fx;

namespace KUID.Models
{
    public enum FenceMode { Static, AutoRoll, Collapsed }
    public enum IconSize { Small = 32, Medium = 48, Large = 64 }

    /// <summary>Runtime shortcut (includes loaded ImageSource icon).</summary>
    public class FenceShortcut : System.ComponentModel.INotifyPropertyChanged
    {
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
        private void Raise(string name) =>
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(name));

        public const string RecycleBinPath = "::{645FF040-5081-101B-9F08-00AA002F954E}";

        private string _name = string.Empty;
        public string Name
        {
            get => _name;
            set { if (_name == value) return; _name = value; Raise(nameof(Name)); Raise(nameof(DisplayName)); }
        }

        /// <summary>Ruta original del acceso (la que el usuario arrastró).</summary>
        public string Path { get; set; } = string.Empty;

        /// <summary>Copia privada del .lnk/.url en %AppData%\KUID\Shortcuts: sigue funcionando aunque el usuario lo borre del escritorio.</summary>
        public string BackupPath { get; set; } = string.Empty;

        /// <summary>ID interno de Windows del archivo/carpeta: permite encontrarlo si el usuario lo mueve dentro del mismo disco.</summary>
        public string FileId { get; set; } = string.Empty;

        private ImageSource? _icon;
        public ImageSource? Icon
        {
            get => _icon;
            set { _icon = value; Raise(nameof(Icon)); }
        }

        private bool _isMissing;
        /// <summary>true cuando ni la ruta original ni la copia privada existen (o el .lnk apunta a algo desinstalado).</summary>
        public bool IsMissing
        {
            get => _isMissing;
            set { if (_isMissing == value) return; _isMissing = value; Raise(nameof(IsMissing)); Raise(nameof(DisplayName)); }
        }

        /// <summary>Nombre que se pinta bajo el icono: el nombre real queda limpio, el aviso ⚠ solo es visual.</summary>
        public string DisplayName => _isMissing ? "⚠ " + _name : _name;

        public bool IsRecycleBin =>
            string.Equals(Path, RecycleBinPath, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Serializable shortcut (only name + path, no ImageSource).</summary>
    public class ShortcutData
    {
        public string Name { get; set; } = string.Empty;
        public string Path { get; set; } = string.Empty;
        /// <summary>Copia privada del acceso (.lnk/.url). Opcional: los layouts antiguos no la tienen.</summary>
        public string? BackupPath { get; set; }
        /// <summary>ID interno de Windows (ver FileIdentity). Opcional: los layouts antiguos no lo tienen.</summary>
        public string? FileId { get; set; }
    }

    /// <summary>Complete serializable state of one fence panel.</summary>
    /// <summary>
    /// Dónde está un panel, relativo a SU monitor (no coordenadas absolutas). Permite reconstruir la
    /// posición tras cambiar de resolución, de escala DPI o de monitor, y devolver el panel a su sitio
    /// cuando se reconecta un monitor. Es opcional: los archivos antiguos no lo tienen y se siguen
    /// leyendo con X/Y.
    /// </summary>
    public class PlacementAnchor
    {
        public string? MonitorDevice { get; set; }   // p. ej. DISPLAY2 (nombre de dispositivo de Windows)
        public int     MonitorWidth  { get; set; }   // resolución del monitor al guardar (px)
        public int     MonitorHeight { get; set; }
        public double  RelX          { get; set; }   // fracción del ancho del monitor (0 = borde izquierdo)
        public double  RelY          { get; set; }   // fracción del alto del monitor  (0 = borde superior)
    }

    public class FenceData
    {
        public string Title          { get; set; } = "Nuevo Fence";
        public bool   ShowTitle      { get; set; } = true;   // hide/show panel title
        public string Id             { get; set; } = "";     // identificador estable del panel (lo usan los objetos decorativos pegados a él)
        /// <summary>Id de receta KUID FX asignada a este Fence (vacío = sin Panel FX).</summary>
        public string FxRecipeId     { get; set; } = "";
        /// <summary>Configuración independiente de Panel FX; null identifica layouts anteriores.</summary>
        public FxEffectSettings? FxConfiguration { get; set; }
        /// <summary>Efecto de borde, independiente del tema animado; null = layouts anteriores (sin efecto de borde).</summary>
        public FxBorderSettings? BorderFx { get; set; }
        // ── Aspecto del panel ──
        public string FrameColor     { get; set; } = "";        // "" = color propio del estilo · "#RRGGBB" = color elegido por el usuario
        public string FrameStyle     { get; set; } = "";        // "" = el global · None · Hud · Neon · Red · Violet · Minimal · Glass
        public string IconAlign      { get; set; } = "Left";    // Left / Center / Right: alineación horizontal de los iconos
        public string IconVAlign     { get; set; } = "Top";     // Top / Center / Bottom: alineación vertical
        public string LabelMode      { get; set; } = "Always";  // Always / Hover / Hidden: nombres bajo los iconos
        public double BorderWidth    { get; set; } = 1.0;       // grosor del borde (0 – 6)
        public double CornerRadius   { get; set; } = 0.0;       // redondeo de las esquinas (0 – 28)
        public string TitleAlign     { get; set; } = "Left";    // Left / Center / Right
        public double TitleFontSize  { get; set; } = 11.5;      // 9 – 24
        public string TitleWeight    { get; set; } = "Medium";  // Normal / Medium / SemiBold / Bold
        public string TitleFont      { get; set; } = "";        // familia de letra del título ("" = predeterminada)
        public string LabelFont      { get; set; } = "";        // familia de letra de los nombres bajo los iconos ("" = predeterminada)
        public string TitleTextColor { get; set; } = "";        // "" = blanco automático
        public bool   ShowAccentBar  { get; set; } = true;      // barra vertical de acento junto al título
        public bool   ShowScrollBar  { get; set; } = false;     // barra de desplazamiento visible (oculta: se sigue desplazando con la rueda)
        // ── Skin de imagen (PNG con transparencia) ──
        public string SkinFile       { get; set; } = "";        // nombre de archivo dentro de la carpeta Skins ("" = sin skin)
        public string SkinMode       { get; set; } = "Stretch"; // Stretch / Slice (marco de 9 cortes) / Fit
        public double SkinSlice      { get; set; } = 24;        // grosor del marco en píxeles de la imagen (modo Slice)
        public double SkinOpacity    { get; set; } = 1.0;       // 0 – 1
        public bool   SkinInFront    { get; set; } = false;     // true = por delante de los iconos
        public double SkinZoom       { get; set; } = 1.0;       // 0.25 – 4 (1 = tamaño normal del modo elegido)
        public double SkinOffsetX    { get; set; } = 0;         // -400 – 400 px: desplaza la imagen dentro del panel
        public double SkinOffsetY    { get; set; } = 0;
        public double SkinInset      { get; set; } = 0;         // 0 – 120 px: margen interior (la imagen no llega al borde)
        public bool   SkinFlipH      { get; set; } = false;     // reflejar horizontalmente
        public double X              { get; set; } = 100;
        public double Y              { get; set; } = 100;
        public double Width          { get; set; } = 280;
        public double Height         { get; set; } = 320;
        public bool   IsCollapsed    { get; set; } = false;
        public double Opacity        { get; set; } = 0.92;
        public string BackgroundColor{ get; set; } = "#D20A0A18";
        public string BorderColor    { get; set; } = "#285B9CF6";
        public string TitleColor     { get; set; } = "#FF0C0C1E";
        public FenceMode Mode        { get; set; } = FenceMode.Static;
        public IconSize IconSize     { get; set; } = IconSize.Medium;
        public bool IsLocked         { get; set; } = false;
        public bool IsPinned         { get; set; } = false;
        public string AnimationTheme { get; set; } = "none";  // animation theme id
        public string AnimationColor   { get; set; } = "";    // "" = color propio del tema (temas fx-* y mods con «Type»)
        public double AnimationSpeed   { get; set; } = 1.0;   // multiplicador de velocidad (0.1 – 4)
        public double AnimationDensity { get; set; } = 1.0;   // multiplicador de cantidad de partículas (0 – 3)
        public double AnimationBrightness { get; set; } = 1.0; // brillo/opacidad de las partículas (0.2 – 2)
        public string AnimationLayerColors { get; set; } = "";  // colores de las capas de la aurora, "#RRGGBB,#RRGGBB,…" ("" = automático)
        public double AnimationSize    { get; set; } = 1.0;   // tamaño de las partículas (0.5 – 2.5)
        public double AnimationWind    { get; set; } = 0.0;   // viento lateral (-1 – 1)
        public bool IsFolderPortal   { get; set; } = false;   // true = espejo de carpeta física (Folder Portal)
        public string? FolderPortalPath { get; set; } = null; // ruta del directorio reflejado
        public List<ShortcutData> Shortcuts { get; set; } = new();
        public PlacementAnchor? Placement { get; set; } = null;   // ubicación relativa al monitor (opcional)
    }

    /// <summary>Regla para clasificar y organizar archivos automáticamente (Fences 6).</summary>
    public class OrganizingRule
    {
        public string Name { get; set; } = string.Empty;
        public bool Enabled { get; set; } = true;
        public string TargetFenceTitle { get; set; } = string.Empty;
        public string Extensions { get; set; } = string.Empty; // ej: ".png,.jpg,.jpeg"
    }

    /// <summary>Style of the tab bar in a TabGroup.</summary>
    public enum TabStyle { Flat, Segmented, Rounded }

    /// <summary>A group of fence panels stacked behind a shared tab bar.</summary>
    public class TabGroupData
    {
        public double   X              { get; set; } = 100;
        public double   Y              { get; set; } = 100;
        public double   Width          { get; set; } = 280;
        public double   Height         { get; set; } = 320;
        public double   Opacity        { get; set; } = 0.92;
        public bool     IsLocked       { get; set; } = false;
        public int      ActiveTabIndex { get; set; } = 0;
        public TabStyle TabStyle       { get; set; } = TabStyle.Rounded;
        public List<FenceData> Tabs    { get; set; } = new();
        public PlacementAnchor? Placement { get; set; } = null;   // ubicación relativa al monitor (opcional)
    }

    /// <summary>Global application settings.</summary>
    public class AppSettings
    {
        public bool     StartWithWindows     { get; set; } = false;
        public bool     SettingsSimpleView   { get; set; } = true;   // Configuración Global: true = solo lo esencial
        public bool     EnableSnapping       { get; set; } = true;
        public double   SnapTolerance        { get; set; } = 20;
        public bool     SnapToScreenEdges    { get; set; } = true;   // NEW: snap to screen edges
        public bool     ShowSnapGuides       { get; set; } = true;   // NEW: live cyan/violet guide lines
        /// <summary>Opcional: imanta bordes/centro del panel a las líneas de centro del monitor (vertical y horizontal).</summary>
        public bool     SnapToScreenCenter   { get; set; } = false;
        public bool     AutoSave             { get; set; } = true;
        public int      AutoSaveInterval     { get; set; } = 30;
        public string   DefaultBackground    { get; set; } = "#D20A0A18";
        public FenceMode DefaultMode         { get; set; } = FenceMode.Static;
        public IconSize  DefaultIconSize     { get; set; } = IconSize.Medium;

        // ── Aspecto por defecto de los paneles (los paneles nuevos lo usan; «Aplicar» lo extiende a los existentes) ──
        public string DefaultIconAlign      { get; set; } = "Left";
        public string DefaultIconVAlign     { get; set; } = "Top";
        public string DefaultLabelMode      { get; set; } = "Always";
        public double DefaultBorderWidth    { get; set; } = 1.0;
        public double DefaultCornerRadius   { get; set; } = 0.0;
        public string DefaultTitleAlign     { get; set; } = "Left";
        public double DefaultTitleFontSize  { get; set; } = 11.5;
        public string DefaultTitleWeight    { get; set; } = "Medium";
        public string DefaultTitleFont      { get; set; } = "";
        public string DefaultLabelFont      { get; set; } = "";
        public string DefaultTitleTextColor { get; set; } = "";
        public bool   DefaultShowAccentBar  { get; set; } = true;
        public bool   DefaultShowScrollBar  { get; set; } = false;
        public string DefaultSkinFile       { get; set; } = "";
        public string DefaultSkinMode       { get; set; } = "Stretch";
        public double DefaultSkinSlice      { get; set; } = 24;
        public double DefaultSkinOpacity    { get; set; } = 1.0;
        public bool   DefaultSkinInFront    { get; set; } = false;
        public double DefaultSkinZoom       { get; set; } = 1.0;
        public double DefaultSkinOffsetX    { get; set; } = 0;
        public double DefaultSkinOffsetY    { get; set; } = 0;
        public double DefaultSkinInset      { get; set; } = 0;
        public bool   DefaultSkinFlipH      { get; set; } = false;

        /// <summary>Peek™ activo (el atajo se elige en <see cref="PeekHotkey"/>). Se aplica al instante desde Configuración → Peek y Atajos.</summary>
        public bool      PeekEnabled         { get; set; } = true;

        /// <summary>Los paneles nuevos copian el estilo de los que ya existen (colores, tamaño, iconos...).</summary>
        public bool      InheritStyleForNewFences { get; set; } = true;

        // ── KUID FX: configuración global del destino escritorio (sin UI de personalización todavía) ──
        public bool DesktopFxEnabled { get; set; } = false;
        public string DesktopFxRecipeId { get; set; } = "constelacion";
        public double DesktopFxIntensity { get; set; } = 1.0;
        public double DesktopFxSpeed { get; set; } = 1.0;
        public List<string> DesktopFxColors { get; set; } = new();
        /// <summary>Configuración global canónica de Desktop FX; los campos planos anteriores se conservan para migración.</summary>
        public FxEffectSettings? DesktopFx { get; set; }

        // ── Grid layout ───────────────────────────────────────────────────────
        public bool GridSnapping  { get; set; } = false;  // off by default, user enables in settings
        public bool EnableGrid    { get; set; } = false;  // snap to virtual grid (separate from panel snap)
        public int  GridColumns   { get; set; } = 12;     // virtual grid columns
        public int  GridRows      { get; set; } = 8;      // virtual grid rows

        // ── Title bar button visibility ───────────────────────────────────────
        public bool ShowLockButton     { get; set; } = true;
        public bool ShowPinButton      { get; set; } = true;
        public bool ShowCollapseButton { get; set; } = true;
        public bool ShowSettingsButton { get; set; } = true;
        public bool ShowDeleteButton   { get; set; } = true;

        // ── Color settings for global apply ──────────────────────────────────
        public string GlobalBorderColor { get; set; } = "#FF5B9CF6";
        public string GlobalTitleColor  { get; set; } = "#FF1A1A30";

        // ── Live preview ─────────────────────────────────────────────────────
        public bool LiveColorPreview { get; set; } = true;

        // ── Acabados de color (opcionales; apagados, los colores se ven tal cual) ─────────
        /// <summary>Halo interior que sigue el color del borde (capas vectoriales, sin DropShadowEffect).</summary>
        public bool ColorNeonGlow { get; set; } = false;
        /// <summary>Reflejo nacarado muy sutil sobre el panel.</summary>
        public bool ColorPearlSheen { get; set; } = false;
        /// <summary>Intensidad de los acabados, 0–100.</summary>
        public int ColorFinishStrength { get; set; } = 60;
        /// <summary>Borde animado: off | breath | sweep | flicker. Anima el resplandor neón; reemplaza al antiguo «Efecto de borde».</summary>
        public string ColorAnimStyle { get; set; } = "off";
        /// <summary>Velocidad del borde animado (×), 0.25–3.</summary>
        public double ColorAnimSpeed { get; set; } = 1.0;
        /// <summary>Colores propios guardados con el botón «+» (máx. 10 por ranura).</summary>
        public List<string> CustomSwatchesBg { get; set; } = new();
        public List<string> CustomSwatchesBorder { get; set; } = new();
        public List<string> CustomSwatchesTitle { get; set; } = new();

        // ── Actualizaciones automáticas ───────────────────────────────────────
        public bool     AutoCheckUpdates   { get; set; } = true;
        public string   UpdateChannel      { get; set; } = "stable";
        public DateTime LastUpdateCheckUtc { get; set; } = DateTime.MinValue;

        // ── Rendimiento y Gaming (Fase 5) ─────────────────────────────────────
        /// <summary>Perfil elegido. Los datos antiguos no lo traen: arrancan en Balanced (comportamiento de siempre).</summary>
        public PerformanceProfile PerformanceProfile { get; set; } = PerformanceProfile.Balanced;

        /// <summary>Modo ahorro (opcional, desactivado por defecto: las animaciones se ven siempre): las partículas se desvanecen y se detienen tras unos segundos sin usar el panel (0 % de GPU en reposo) y vuelven al acercar el ratón. Los efectos rápidos (lluvia, meteoros) dibujan a 30 fps en reposo.</summary>
        public bool AnimationIdleSleep { get; set; } = false;

        /// <summary>Fluidez de las animaciones: 0 = automática (cada efecto a su ritmo ideal, como siempre) · 30 = tope de 30 fps para todas (menos GPU, nunca se apagan).</summary>
        public int AnimationFpsCap { get; set; } = 0;

        /// <summary>Los botones de la barra de título solo se ven mientras el ratón está sobre el panel.</summary>
        public bool AutoHideTitleButtons { get; set; } = false;

        /// <summary>Diseño de los iconos de la barra de título: Fluent (por defecto) · Line · Solid · Duotone · Neon · Emoji.</summary>
        public string TitleIconStyle { get; set; } = "Fluent";

        /// <summary>Al desenrollarse un panel (a mano o con Auto-Roll), empuja hacia abajo a los que taparía.</summary>
        public bool PushPanelsOnExpand { get; set; } = true;

        /// <summary>Marco decorativo dibujado por código alrededor del panel: None (por defecto) · Hud (Futurista HUD).</summary>
        public string PanelFrameStyle { get; set; } = "None";

        /// <summary>Color del marco de todos los paneles que no tengan uno propio ("" = el propio de cada estilo).</summary>
        public string PanelFrameColor { get; set; } = "";

        /// <summary>true = el marco (del estilo que sea) toma el «Color del borde» de Apariencia y lo sigue en vivo.</summary>
        public bool PanelFrameFollowBorder { get; set; } = false;

        /// <summary>Atajo de Peek en texto canónico («Ctrl+Alt+Space»). Win+Espacio era el cambio de idioma de Windows y chocaba con él.</summary>
        public string PeekHotkey { get; set; } = "Ctrl+Alt+Space";

        /// <summary>Peek en modo alternar: una pulsación muestra los paneles y otra los oculta. Desactivado = se ven mientras se mantiene el atajo.</summary>
        public bool PeekToggle { get; set; } = false;

        /// <summary>La guía de inicio ya se mostró (o se saltó) alguna vez: no vuelve a salir sola al arrancar.</summary>
        public bool OnboardingSeen { get; set; } = false;

        /// <summary>Mostrar la pantalla de carga animada (logo de KUID) mientras la aplicación arranca.</summary>
        public bool ShowSplash { get; set; } = true;

        /// <summary>Visibilidad en reposo: "Normal" (siempre visibles) · "Ghost" (el panel se atenúa) · "CleanTitle" (la barra de título solo aparece al pasar el ratón).</summary>
        public string RestMode { get; set; } = "Normal";

        /// <summary>Opacidad del panel en reposo en modo Ghost (0–0,80). 0 = invisible del todo (ideal para pantallas OLED).</summary>
        public double GhostRestOpacity { get; set; } = 0.20;

        /// <summary>Segundos con el ratón fuera antes de que el panel se atenúe/oculte en reposo (Fantasma y Barra limpia). 0 = al instante.</summary>
        public double GhostDelaySeconds { get; set; } = 1.2;

        /// <summary>Animación de los iconos al pasar el ratón: Zoom (por defecto) · Lift · Pop · Tilt · None.</summary>
        public string IconHoverAnim { get; set; } = "Zoom";

        /// <summary>Animación al abrir una aplicación desde un icono: Pulse (por defecto) · Bounce · Ripple · None.</summary>
        public string IconLaunchAnim { get; set; } = "Pulse";

        /// <summary>Globo al pasar el ratón por un icono: "Path" (ruta del archivo) · "Name" (solo el nombre) · "None" (sin globo). Vacío = sin elegir todavía (se deduce de <see cref="ShowPathTooltip"/>).</summary>
        public string IconTooltipMode { get; set; } = "";

        /// <summary>Ajuste anterior (casilla «mostrar ruta»). Solo se lee para migrar a <see cref="IconTooltipMode"/>; al elegir un modo en Configuración queda en null.</summary>
        public bool? ShowPathTooltip { get; set; }

        /// <summary>En Balanced, pasar solo a Gaming mientras haya un juego o app a pantalla completa delante.</summary>
        public bool AutoGamingMode { get; set; } = true;

        /// <summary>Detectar apps a pantalla completa sin barra de título (no depende de una lista de .exe).</summary>
        public bool GamingDetectFullscreen { get; set; } = true;

        /// <summary>Procesos que el usuario marca como juego (nombre sin «.exe»). Vacía por defecto.</summary>
        public List<string> GamingProcesses { get; set; } = new();

        /// <summary>Procesos que nunca cuentan como juego aunque estén a pantalla completa (p. ej. un reproductor de vídeo).</summary>
        public List<string> GamingIgnoredProcesses { get; set; } = new();

        // ── Organización automática del escritorio (Fences 6 Rules Engine) ───
        public bool EnableAutoOrganize { get; set; } = false;
        public List<OrganizingRule> OrganizingRules { get; set; } = new()
        {
            new OrganizingRule { Name = "Accesos directos", Enabled = true, TargetFenceTitle = "Programas", Extensions = ".lnk,.url" },
            new OrganizingRule { Name = "Imágenes", Enabled = true, TargetFenceTitle = "Imágenes", Extensions = ".png,.jpg,.jpeg,.gif,.bmp,.webp,.svg,.ico" },
            new OrganizingRule { Name = "Documentos", Enabled = true, TargetFenceTitle = "Documentos", Extensions = ".pdf,.docx,.doc,.xlsx,.xls,.pptx,.txt,.csv,.rtf" },
            new OrganizingRule { Name = "Instaladores", Enabled = true, TargetFenceTitle = "Instaladores", Extensions = ".exe,.msi,.iso" },
            new OrganizingRule { Name = "Comprimidos", Enabled = true, TargetFenceTitle = "Comprimidos", Extensions = ".zip,.rar,.7z,.tar,.gz" }
        };
    }
}
