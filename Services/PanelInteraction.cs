using System;
using System.Collections.Generic;
using System.Linq;

namespace KUID.Services
{
    /// <summary>Operaciones que un panel puede tener en curso.</summary>
    [Flags]
    public enum InteractionKind
    {
        None          = 0,
        Moving        = 1,   // arrastrando el panel por la barra de título
        Resizing      = 2,   // redimensionando por un borde
        DraggingItems = 4,   // arrastrando iconos/archivos sobre el panel
        ContextMenu   = 8    // menú contextual abierto
    }

    /// <summary>
    /// Estado de interacción de UN panel. LÓGICA PURA.
    ///
    /// Sustituye a los booleanos sueltos (_isMoving, _isDragging, _isContextMenuOpen…) por un único
    /// modelo con tres garantías:
    ///  • Mover, redimensionar y arrastrar iconos son EXCLUYENTES: no pueden empezar a la vez.
    ///  • Begin/End son idempotentes: un evento repetido o perdido no corrompe el estado.
    ///  • Vigilante: una operación que no termina (se perdió su evento de fin) caduca sola, así
    ///    que un panel jamás queda bloqueado para siempre («paneles que no responden»).
    /// </summary>
    public sealed class PanelInteraction
    {
        private static readonly InteractionKind Exclusive =
            InteractionKind.Moving | InteractionKind.Resizing | InteractionKind.DraggingItems;

        private readonly Func<DateTime> _now;
        private readonly Dictionary<InteractionKind, DateTime> _since = new Dictionary<InteractionKind, DateTime>();

        /// <param name="clock">Reloj inyectable (para pruebas); por defecto la hora UTC.</param>
        public PanelInteraction(Func<DateTime>? clock = null)
        {
            _now = clock ?? (() => DateTime.UtcNow);
        }

        /// <summary>Tiempo máximo que una operación puede constar como activa antes de darla por perdida.</summary>
        public static TimeSpan MaxAgeOf(InteractionKind kind) => kind switch
        {
            InteractionKind.ContextMenu => TimeSpan.FromMinutes(15),
            _                           => TimeSpan.FromMinutes(5)
        };

        private void ExpireStale()
        {
            if (_since.Count == 0) return;

            DateTime now = _now();
            foreach (var kind in _since.Where(e => now - e.Value > MaxAgeOf(e.Key)).Select(e => e.Key).ToList())
                _since.Remove(kind);
        }

        public bool Has(InteractionKind kind)
        {
            ExpireStale();
            return _since.ContainsKey(kind);
        }

        /// <summary>true si hay alguna operación en curso (el auto-colapso y similares deben esperar).</summary>
        public bool IsBusy
        {
            get { ExpireStale(); return _since.Count > 0; }
        }

        public InteractionKind Active
        {
            get
            {
                ExpireStale();
                InteractionKind flags = InteractionKind.None;
                foreach (var k in _since.Keys) flags |= k;
                return flags;
            }
        }

        /// <summary>
        /// Inicia una operación (un único valor de <see cref="InteractionKind"/>). Devuelve false si choca
        /// con otra operación excluyente en curso; true si empieza o ya estaba activa.
        /// </summary>
        public bool Begin(InteractionKind kind)
        {
            if (kind == InteractionKind.None) return false;

            ExpireStale();
            if (_since.ContainsKey(kind)) return true;

            bool exclusive = (Exclusive & kind) != 0;
            if (exclusive && _since.Keys.Any(k => (Exclusive & k) != 0)) return false;

            _since[kind] = _now();
            return true;
        }

        /// <summary>Termina una operación. Idempotente: terminar algo que no está en curso no hace nada.</summary>
        public void End(InteractionKind kind) => _since.Remove(kind);

        /// <summary>Atajo para los antiguos booleanos: true = Begin, false = End.</summary>
        public bool Set(InteractionKind kind, bool active)
        {
            if (active) return Begin(kind);
            End(kind);
            return true;
        }

        public void Reset() => _since.Clear();
    }
}
