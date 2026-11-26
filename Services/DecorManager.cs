using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using KUID.Views;

namespace KUID.Services
{
    /// <summary>Un objeto decorativo colocado en el escritorio (una imagen PNG suelta).</summary>
    public sealed class DecorItem
    {
        public string Id      { get; set; } = Guid.NewGuid().ToString("N");
        public string File    { get; set; } = "";
        public double X       { get; set; }
        public double Y       { get; set; }
        public double Width   { get; set; } = 160;
        public double Height  { get; set; } = 160;
        public double Opacity { get; set; } = 1.0;
        public bool   Locked  { get; set; }
        public bool   FlipH   { get; set; }

        // ── Geometría actual (desde la v16). X/Y/Width/Height de arriba son de versiones anteriores y se migran al cargar. ──
        public double Scale    { get; set; }       // 1 = tamaño natural de la imagen (100 %); 0 = objeto antiguo sin migrar
        public double CX       { get; set; }       // centro del DIBUJO visible, en pantalla (unidades independientes del DPI)
        public double CY       { get; set; }
        public double Rotation { get; set; }       // grados, sentido horario

        // ── Pegado a un panel: el objeto sigue al panel cuando se mueve o cambia de tamaño ──
        public string AnchorPanel { get; set; } = "";   // id del panel ("" = libre)
        public double AnchorFx    { get; set; }         // posición relativa en el panel: 0 = borde izquierdo … 1 = borde derecho
        public double AnchorFy    { get; set; }         // 0 = borde superior … 1 = borde inferior
        public double AnchorDx    { get; set; }         // desfase en píxeles desde ese punto (a la derecha +)
        public double AnchorDy    { get; set; }         // (hacia abajo +)

        // ── Personalización ──
        public bool   FlipV         { get; set; }
        public bool   ClickThrough  { get; set; }              // los clics atraviesan el objeto (se edita desde la galería)
        public string Anim          { get; set; } = "None";    // None / Float (flotar) / Sway (balanceo) / Pulse (latido)
        public double AnimSpeed     { get; set; } = 1.0;       // 0.25 – 3
        public double AnimAmount    { get; set; } = 1.0;       // 0.2 – 3
        public double GlowBlur      { get; set; } = 0;         // 0 – 24: resplandor alrededor del dibujo (0 = sin resplandor)
        public double GlowOpacity   { get; set; } = 0.9;       // 0 – 1
        public string GlowColor     { get; set; } = "#FFFFFF";
    }

    internal sealed class DecorFile
    {
        public List<DecorItem> Items { get; set; } = new();
    }

    /// <summary>
    /// Objetos decorativos del escritorio: se guardan en decor.json (con guardado diferido) y cada uno vive en su propia
    /// ventana transparente (<see cref="DecorWindow"/>).
    /// </summary>
    public sealed class DecorManager
    {
        public static DecorManager Instance { get; } = new();

        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vKey);
        private const int VK_CONTROL = 0x11;

        private bool _editMode;
        private bool _ctrlHeld;
        private DispatcherTimer? _ctrlTimer;

        private readonly HashSet<FencePanel> _hooked = new();
        private DispatcherTimer? _settleTimer;

        // ── Pegado a paneles ─────────────────────────────────────────────────
        private static FencePanel? FindPanel(string id) =>
            string.IsNullOrEmpty(id) ? null : FenceManager.Instance.Fences.FirstOrDefault(f => f.FenceId == id);

        /// <summary>Recoloca el objeto según el panel al que está pegado (o lo deja libre si el panel ya no existe).</summary>
        internal void Reanchor(DecorItem it)
        {
            FencePanel? p = FindPanel(it.AnchorPanel);
            if (p == null) { it.AnchorPanel = ""; return; }
            it.CX = p.Left + it.AnchorFx * p.ActualWidth + it.AnchorDx;
            it.CY = p.Top  + it.AnchorFy * p.ActualHeight + it.AnchorDy;
        }

        /// <summary>
        /// Eje a eje: cerca de un borde (≤ 90 px) mantiene la distancia a ese borde, así una esquina sigue en la esquina aunque el panel
        /// cambie de tamaño; cerca del centro se queda centrado; en otro caso conserva su posición proporcional.
        /// </summary>
        private static void AnchorAxis(double pos, double start, double size, out double fraction, out double delta)
        {
            const double Edge = 90;
            if (Math.Abs(pos - start) <= Edge)                     { fraction = 0;   delta = pos - start; }
            else if (Math.Abs(pos - (start + size)) <= Edge)       { fraction = 1;   delta = pos - (start + size); }
            else if (Math.Abs(pos - (start + size / 2)) <= Edge)   { fraction = 0.5; delta = pos - (start + size / 2); }
            else                                                   { fraction = size > 0 ? (pos - start) / size : 0.5; delta = 0; }
        }

        /// <summary>Pega el objeto al panel conservando su posición actual (no se mueve).</summary>
        public void AttachTo(DecorItem it, FencePanel panel)
        {
            AnchorAxis(it.CX, panel.Left, panel.ActualWidth, out double fx, out double dx);
            AnchorAxis(it.CY, panel.Top, panel.ActualHeight, out double fy, out double dy);
            it.AnchorPanel = panel.FenceId;
            it.AnchorFx = fx; it.AnchorFy = fy; it.AnchorDx = dx; it.AnchorDy = dy;
            HookPanel(panel);
            FenceManager.Instance.SaveLayout();   // para que el id del panel quede guardado
        }

        public void Detach(DecorItem it) => it.AnchorPanel = "";

        /// <summary>
        /// Al soltar un objeto: si su centro está sobre un panel o a menos de 60 px de él, se pega a ese panel; si no, queda libre.
        /// </summary>
        public void AutoAttach(DecorItem it)
        {
            const double Reach = 60;
            FencePanel? best = null;
            double bestDist = double.MaxValue;

            foreach (FencePanel p in FenceManager.Instance.Fences)
            {
                if (!p.IsVisible || p.ActualWidth < 4 || p.ActualHeight < 4) continue;
                double dx = Math.Max(Math.Max(p.Left - it.CX, 0), it.CX - (p.Left + p.ActualWidth));
                double dy = Math.Max(Math.Max(p.Top - it.CY, 0), it.CY - (p.Top + p.ActualHeight));
                double d = Math.Sqrt(dx * dx + dy * dy);          // 0 si el centro está dentro del panel
                if (d <= Reach && d < bestDist) { best = p; bestDist = d; }
            }

            if (best == null) Detach(it);
            else AttachTo(it, best);
        }

        private void HookPanel(FencePanel p)
        {
            if (!_hooked.Add(p)) return;
            p.LocationChanged += OnPanelMoved;
            p.SizeChanged += OnPanelResized;
            p.Closed += OnPanelClosed;
        }

        private void OnPanelMoved(object? sender, EventArgs e) => FollowPanel(sender as FencePanel);
        private void OnPanelResized(object sender, SizeChangedEventArgs e) => FollowPanel(sender as FencePanel);

        private void FollowPanel(FencePanel? p)
        {
            if (p == null) return;
            foreach (DecorItem it in _items.Where(i => i.AnchorPanel == p.FenceId).ToList())
            {
                Reanchor(it);
                if (_windows.TryGetValue(it.Id, out var w)) w.SyncPosition();
            }
            _settleTimer ??= new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
            _settleTimer.Tick -= OnSettle;
            _settleTimer.Tick += OnSettle;
            _settleTimer.Stop();
            _settleTimer.Start();
        }

        // Cuando el panel deja de moverse: los objetos se reordenan por encima de él (mientras se arrastra queda un instante encima) y se guarda.
        private void OnSettle(object? sender, EventArgs e)
        {
            _settleTimer?.Stop();
            RaiseAbovePanels();
            QueueSave();
        }

        private void OnPanelClosed(object? sender, EventArgs e)
        {
            if (sender is not FencePanel p) return;
            _hooked.Remove(p);
            foreach (DecorItem it in _items.Where(i => i.AnchorPanel == p.FenceId)) it.AnchorPanel = "";   // el panel ya no existe: quedan libres
            QueueSave();
        }

        /// <summary>Se produce cuando cambia el modo edición.</summary>
        public event Action? EditModeChanged;

        /// <summary>
        /// Modo edición: los objetos reciben el ratón (se pueden mover, girar, redimensionar…). Fuera de él los objetos son puramente
        /// decorativos y los clics los ATRAVIESAN, así que nunca estorban a los iconos o aplicaciones que tapan. La galería de decoración
        /// lo activa mientras está abierta; además, mantener Ctrl pulsado permite editar un objeto en cualquier momento.
        /// </summary>
        public bool EditMode
        {
            get => _editMode;
            set
            {
                if (_editMode == value) return;
                _editMode = value;
                UpdateCtrlTimer();
                ApplyInteractivity();
                EditModeChanged?.Invoke();
            }
        }

        /// <summary>¿Deben los objetos recibir el ratón ahora mismo? (modo edición o Ctrl pulsado)</summary>
        public bool Interactive => _editMode || _ctrlHeld;

        // Con el modo edición apagado se vigila la tecla Ctrl (cada 80 ms, coste despreciable) mientras haya objetos.
        private void UpdateCtrlTimer()
        {
            bool need = !_editMode && _items.Count > 0;
            if (need && _ctrlTimer == null)
            {
                _ctrlTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(80) };
                _ctrlTimer.Tick += (_, _) => PollCtrl();
                _ctrlTimer.Start();
            }
            else if (!need && _ctrlTimer != null)
            {
                _ctrlTimer.Stop();
                _ctrlTimer = null;
                if (_ctrlHeld) { _ctrlHeld = false; ApplyInteractivity(); }
            }
        }

        private void PollCtrl()
        {
            bool held = (GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0;
            if (held == _ctrlHeld) return;
            _ctrlHeld = held;
            ApplyInteractivity();
        }

        private void ApplyInteractivity()
        {
            foreach (var w in _windows.Values) w.UpdateInteractivity();
        }

        private const double MinSide = 24, MaxSide = 2000;

        private readonly List<DecorItem> _items = new();
        private readonly Dictionary<string, DecorWindow> _windows = new();
        private DispatcherTimer? _saveTimer;

        public IReadOnlyList<DecorItem> Items => _items;

        /// <summary>Se produce cuando cambia la lista de objetos o alguno de ellos (la galería la usa para mantenerse al día).</summary>
        public event Action? ItemsChanged;
        private static string FilePath => Path.Combine(StorageService.RootFolder, "decor.json");

        /// <summary>Crea las ventanas de los objetos guardados. Los que apuntan a una imagen que ya no existe se descartan.</summary>
        public void Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                var data = JsonSerializer.Deserialize<DecorFile>(File.ReadAllText(FilePath));
                if (data == null) return;

                foreach (DecorItem it in data.Items)
                {
                    it.File = SkinStore.SafeName(it.File);
                    var img = SkinStore.Load(it.File, SkinStore.DecorKind);
                    if (img == null) { Logger.Warn($"Objeto decorativo descartado: falta la imagen «{it.File}»."); continue; }

                    Sanitize(it, img, SkinStore.GetContentBounds(SkinStore.DecorKind, it.File).Dip);

                    if (!string.IsNullOrEmpty(it.AnchorPanel))
                    {
                        FencePanel? panel = FindPanel(it.AnchorPanel);
                        if (panel == null) it.AnchorPanel = "";
                        else { HookPanel(panel); Reanchor(it); }
                    }
                    _items.Add(it);
                    CreateWindow(it);
                }
                RaiseAbovePanels();
            }
            catch (Exception ex)
            {
                Logger.Warn("No se pudieron cargar los objetos decorativos.", ex);
            }
        }

        public DecorItem? Add(string fileName)
        {
            var img = SkinStore.Load(fileName, SkinStore.DecorKind);
            if (img == null) return null;

            Rect art = SkinStore.GetContentBounds(SkinStore.DecorKind, fileName).Dip;
            double side = Math.Max(1, Math.Max(art.Width, art.Height));
            double scale = Math.Min(1.0, 220 / side);                       // los dibujos grandes entran en ~220 px

            Rect wa = SystemParameters.WorkArea;
            double offset = (_items.Count % 8) * 26;                       // no apilar los nuevos exactamente encima
            var it = new DecorItem
            {
                File = SkinStore.SafeName(fileName),
                Scale = scale,
                CX = wa.Left + wa.Width / 2 + offset,
                CY = wa.Top + wa.Height / 2 + offset
            };

            _items.Add(it);
            CreateWindow(it);
            RaiseAbovePanels();
            QueueSave();
            ItemsChanged?.Invoke();
            return it;
        }

        public DecorItem? Duplicate(DecorItem source)
        {
            var copy = new DecorItem
            {
                File = source.File, Scale = source.Scale, Rotation = source.Rotation,
                CX = source.CX + 28, CY = source.CY + 28,
                Opacity = source.Opacity, Locked = false, FlipH = source.FlipH, FlipV = source.FlipV,
                AnchorPanel = source.AnchorPanel, AnchorFx = source.AnchorFx, AnchorFy = source.AnchorFy,
                AnchorDx = source.AnchorDx + 28, AnchorDy = source.AnchorDy + 28,
                Anim = source.Anim, AnimSpeed = source.AnimSpeed, AnimAmount = source.AnimAmount,
                GlowBlur = source.GlowBlur, GlowOpacity = source.GlowOpacity, GlowColor = source.GlowColor
            };
            _items.Add(copy);
            CreateWindow(copy);
            RaiseAbovePanels();
            QueueSave();
            ItemsChanged?.Invoke();
            return copy;
        }

        public void Remove(DecorItem it)
        {
            if (_windows.TryGetValue(it.Id, out var w))
            {
                _windows.Remove(it.Id);
                w.Close();
            }
            _items.Remove(it);
            UpdateCtrlTimer();
            QueueSave();
            ItemsChanged?.Invoke();
        }

        public int CountWithFile(string fileName) => _items.Count(i => string.Equals(i.File, fileName, StringComparison.OrdinalIgnoreCase));

        public void RemoveAllWithFile(string fileName)
        {
            foreach (var it in _items.Where(i => string.Equals(i.File, fileName, StringComparison.OrdinalIgnoreCase)).ToList())
                Remove(it);
        }

        public void RemoveAll()
        {
            foreach (var it in _items.ToList()) Remove(it);
        }

        /// <summary>
        /// Deja los objetos decorativos POR ENCIMA de los paneles (y por debajo de las ventanas normales): todos viven en la capa del
        /// escritorio, y esa capa se ordena hundiendo los paneles al fondo; lo que se hunde después queda debajo.
        /// </summary>
        public void RaiseAbovePanels()
        {
            try
            {
                foreach (var f in FenceManager.Instance.Fences) f.SendToDesktopBottom();
                foreach (var g in FenceManager.Instance.TabGroups) g.SendToDesktopBottom();
            }
            catch (Exception ex)
            {
                Logger.Debug("No se pudo reordenar la capa del escritorio.", ex);
            }
        }

        /// <summary>Lo llaman las ventanas cuando el usuario mueve, redimensiona o cambia un objeto.</summary>
        public void Changed()
        {
            QueueSave();
            ItemsChanged?.Invoke();
        }

        /// <summary>Vuelve a aplicar a la ventana del objeto lo que cambió en el modelo (tamaño, rotación, animación, resplandor…).</summary>
        public void Refresh(DecorItem it)
        {
            if (!string.IsNullOrEmpty(it.AnchorPanel)) Reanchor(it);
            if (_windows.TryGetValue(it.Id, out var w)) w.Refresh();
            QueueSave();
            ItemsChanged?.Invoke();
        }

        public void Flush()
        {
            _saveTimer?.Stop();
            Save();
        }

        private void CreateWindow(DecorItem it)
        {
            try
            {
                var w = new DecorWindow(it, this);
                _windows[it.Id] = w;
                w.ShowActivated = false;
                w.Show();
                UpdateCtrlTimer();
            }
            catch (Exception ex)
            {
                Logger.Warn("No se pudo crear la ventana de un objeto decorativo.", ex);
            }
        }

        private static void Sanitize(DecorItem it, System.Windows.Media.Imaging.BitmapSource img, Rect art)
        {
            if (art.IsEmpty || art.Width <= 0 || art.Height <= 0) art = new Rect(0, 0, Math.Max(1, img.Width), Math.Max(1, img.Height));

            // Migración desde la v14/v15: X/Y/Width eran del rectángulo de la imagen COMPLETA; ahora se guarda el centro del dibujo.
            if (it.Scale <= 0 || double.IsNaN(it.Scale) || double.IsInfinity(it.Scale))
            {
                double s = it.Width > 0 ? it.Width / Math.Max(1, img.Width) : 1.0;
                it.Scale = s;
                it.CX = it.X + (art.X + art.Width / 2) * s;
                it.CY = it.Y + (art.Y + art.Height / 2) * s;
            }

            it.AnchorFx = double.IsNaN(it.AnchorFx) ? 0 : Math.Clamp(it.AnchorFx, -0.5, 1.5);
            it.AnchorFy = double.IsNaN(it.AnchorFy) ? 0 : Math.Clamp(it.AnchorFy, -0.5, 1.5);
            it.AnchorDx = double.IsNaN(it.AnchorDx) ? 0 : Math.Clamp(it.AnchorDx, -3000, 3000);
            it.AnchorDy = double.IsNaN(it.AnchorDy) ? 0 : Math.Clamp(it.AnchorDy, -3000, 3000);
            it.Scale = Math.Clamp(it.Scale, 0.05, 8.0);
            it.Anim = it.Anim is "Float" or "Sway" or "Pulse" ? it.Anim : "None";
            it.AnimSpeed  = double.IsNaN(it.AnimSpeed)  ? 1.0 : Math.Clamp(it.AnimSpeed, 0.25, 3.0);
            it.AnimAmount = double.IsNaN(it.AnimAmount) ? 1.0 : Math.Clamp(it.AnimAmount, 0.2, 3.0);
            it.GlowBlur   = double.IsNaN(it.GlowBlur)   ? 0.0 : Math.Clamp(it.GlowBlur, 0, 24);
            it.GlowOpacity = double.IsNaN(it.GlowOpacity) ? 0.9 : Math.Clamp(it.GlowOpacity, 0, 1);
            string gc = AnimationThemes.NormalizeColor(it.GlowColor);
            it.GlowColor = gc.Length > 0 ? gc : "#FFFFFF";
            it.Scale = Math.Clamp(it.Scale, 0.05, 8.0);
            it.Opacity = double.IsNaN(it.Opacity) ? 1.0 : Math.Clamp(it.Opacity, 0.05, 1.0);
            double rot = double.IsNaN(it.Rotation) || double.IsInfinity(it.Rotation) ? 0 : it.Rotation % 360;
            it.Rotation = rot > 180 ? rot - 360 : rot <= -180 ? rot + 360 : rot;

            // Si el dibujo quedó fuera de todos los monitores (p. ej. se desconectó uno), se recoloca en el área de trabajo.
            double vx = SystemParameters.VirtualScreenLeft, vy = SystemParameters.VirtualScreenTop;
            double vw = SystemParameters.VirtualScreenWidth, vh = SystemParameters.VirtualScreenHeight;
            bool bad = double.IsNaN(it.CX) || double.IsNaN(it.CY) || double.IsInfinity(it.CX) || double.IsInfinity(it.CY)
                       || it.CX < vx + 10 || it.CX > vx + vw - 10 || it.CY < vy + 10 || it.CY > vy + vh - 10;
            if (bad)
            {
                Rect wa = SystemParameters.WorkArea;
                it.CX = wa.Left + wa.Width / 2;
                it.CY = wa.Top + wa.Height / 2;
            }
        }

        /// <summary>Rectángulos a los que un objeto puede «pegarse» al moverlo: los demás objetos y los paneles visibles.</summary>
        internal List<Rect> GetSnapRects(DecorWindow except)
        {
            var list = new List<Rect>();
            foreach (var w in _windows.Values)
                if (!ReferenceEquals(w, except)) list.Add(w.ArtRect);

            foreach (var f in FenceManager.Instance.Fences)
                if (f.IsVisible && f.ActualWidth > 0 && f.ActualHeight > 0)
                    list.Add(new Rect(f.Left, f.Top, f.ActualWidth, f.ActualHeight));
            return list;
        }

        private void QueueSave()
        {
            _saveTimer ??= new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(600) };
            _saveTimer.Tick -= OnSaveTick;
            _saveTimer.Tick += OnSaveTick;
            _saveTimer.Stop();
            _saveTimer.Start();
        }

        private void OnSaveTick(object? sender, EventArgs e)
        {
            _saveTimer?.Stop();
            Save();
        }

        private void Save()
        {
            try
            {
                Directory.CreateDirectory(StorageService.RootFolder);
                string json = JsonSerializer.Serialize(new DecorFile { Items = _items.ToList() },
                                                        new JsonSerializerOptions { WriteIndented = true });
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, json);
                File.Move(tmp, FilePath, overwrite: true);   // escritura atómica: un corte a mitad no corrompe el archivo
            }
            catch (Exception ex)
            {
                Logger.Warn("No se pudieron guardar los objetos decorativos.", ex);
            }
        }
    }
}
