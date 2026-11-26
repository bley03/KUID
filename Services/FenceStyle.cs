using System;
using System.Collections.Generic;
using System.Linq;
using KUID.Models;

namespace KUID.Services
{
    /// <summary>
    /// Aspecto de un panel que un panel NUEVO debe heredar: colores, opacidad, tamaño del panel,
    /// tamaño de iconos, modo y barra de título. No incluye título, posición, accesos directos ni
    /// estado (bloqueado/anclado/colapsado), ni las animaciones (son efectos costosos que el
    /// usuario activa panel a panel).
    /// </summary>
    public sealed record FenceStyle(
        double Width, double Height, double Opacity,
        string BackgroundColor, string BorderColor, string TitleColor,
        FenceMode Mode, IconSize IconSize, bool ShowTitle)
    {
        /// <summary>
        /// Estilo cuando no hay paneles de los que copiar (o la herencia está desactivada):
        /// exactamente lo que se usaba antes (fondo, modo e iconos de los ajustes; el resto, de fábrica).
        /// </summary>
        public static FenceStyle FromSettings(AppSettings settings)
        {
            var factory = new FenceData();
            return new FenceStyle(
                factory.Width, factory.Height, factory.Opacity,
                settings.DefaultBackground, factory.BorderColor, factory.TitleColor,
                settings.DefaultMode, settings.DefaultIconSize, factory.ShowTitle);
        }
    }

    /// <summary>Qué botones de la barra de título deben verse (lógica pura).</summary>
    public readonly record struct TitleButtons(bool Lock, bool Pin, bool Collapse, bool Settings, bool Delete)
    {
        /// <summary>
        /// Combina las preferencias del usuario con el estado de la barra de título: con la barra
        /// oculta desaparecen candado, pin, minimizar y ajustes; «eliminar» depende solo de la preferencia.
        /// Antes, al mostrar el panel se forzaban visibles los cuatro primeros ignorando las preferencias.
        /// </summary>
        public static TitleButtons Resolve(bool showTitle, TitleButtons preferences) => new TitleButtons(
            showTitle && preferences.Lock,
            showTitle && preferences.Pin,
            showTitle && preferences.Collapse,
            showTitle && preferences.Settings,
            preferences.Delete);
    }

    /// <summary>
    /// Decide con qué estilo nace un panel nuevo copiando el de los que ya existen. LÓGICA PURA.
    ///
    /// Se elige el estilo MÁS COMÚN entre los paneles actuales (si hay empate, el del panel más
    /// reciente) y, dentro de él, el tamaño de panel más común. Los paneles colapsados no votan el
    /// tamaño (su altura es la de la barra, no la del panel).
    /// </summary>
    public static class FenceStyleInheritance
    {
        private readonly record struct VisualKey(
            double Opacity, string Background, string Border, string Title,
            FenceMode Mode, IconSize IconSize, bool ShowTitle);

        private static VisualKey KeyOf(FenceData f) => new VisualKey(
            Math.Round(f.Opacity, 2),
            (f.BackgroundColor ?? string.Empty).Trim().ToUpperInvariant(),
            (f.BorderColor ?? string.Empty).Trim().ToUpperInvariant(),
            (f.TitleColor ?? string.Empty).Trim().ToUpperInvariant(),
            f.Mode, f.IconSize, f.ShowTitle);

        /// <summary>Estilo dominante, o null si no hay paneles.</summary>
        public static FenceStyle? DominantStyle(IReadOnlyList<FenceData> fences)
        {
            if (fences == null || fences.Count == 0) return null;

            // Estilo visual más común; empate → el que tenga el panel más reciente (último de la lista).
            var winner = fences
                .Select((f, i) => (Data: f, Index: i, Key: KeyOf(f)))
                .GroupBy(x => x.Key)
                .OrderByDescending(g => g.Count())
                .ThenByDescending(g => g.Max(x => x.Index))
                .First();

            var factory = new FenceData();

            // Tamaño más común dentro de ese estilo (sin paneles colapsados); empate → el más reciente.
            var sizeWinner = winner
                .Where(x => !x.Data.IsCollapsed && IsUsableSize(x.Data))
                .GroupBy(x => (W: Math.Round(x.Data.Width), H: Math.Round(x.Data.Height)))
                .OrderByDescending(g => g.Count())
                .ThenByDescending(g => g.Max(x => x.Index))
                .Select(g => ((double W, double H)?)g.Key)
                .FirstOrDefault();

            var sample = winner.OrderByDescending(x => x.Index).First().Data;

            var style = new FenceStyle(
                sizeWinner?.W ?? factory.Width,
                sizeWinner?.H ?? factory.Height,
                sample.Opacity,
                (sample.BackgroundColor ?? string.Empty).Trim(),   // espacios sobrantes no deben invalidar el color
                (sample.BorderColor ?? string.Empty).Trim(),
                (sample.TitleColor ?? string.Empty).Trim(),
                sample.Mode, sample.IconSize, sample.ShowTitle);

            return Validated(style);
        }

        private static bool IsUsableSize(FenceData f)
            => !double.IsNaN(f.Width) && !double.IsInfinity(f.Width) && f.Width >= LayoutValidator.MinWidth
            && !double.IsNaN(f.Height) && !double.IsInfinity(f.Height) && f.Height >= LayoutValidator.MinHeight;

        /// <summary>Pasa el estilo por el validador de datos: jamás se hereda un valor que el panel no pueda mostrar.</summary>
        private static FenceStyle Validated(FenceStyle s)
        {
            var probe = new FenceData
            {
                Width = s.Width, Height = s.Height, Opacity = s.Opacity,
                BackgroundColor = s.BackgroundColor, BorderColor = s.BorderColor, TitleColor = s.TitleColor,
                Mode = s.Mode, IconSize = s.IconSize, ShowTitle = s.ShowTitle
            };
            LayoutValidator.SanitizeFence(probe);

            return new FenceStyle(probe.Width, probe.Height, probe.Opacity,
                probe.BackgroundColor, probe.BorderColor, probe.TitleColor,
                probe.Mode, probe.IconSize, probe.ShowTitle);
        }
    }
}
