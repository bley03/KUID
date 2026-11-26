using System;
using System.Threading;

namespace KUID.Services
{
    /// <summary>
    /// Escritor en segundo plano de "el último valor gana".
    ///
    /// El hilo de interfaz entrega una copia inmutable (<see cref="Submit"/>, instantáneo) y un único
    /// hilo dedicado hace el trabajo lento (disco, fsync, verificación). Si llegan varias entregas
    /// mientras se está escribiendo, solo se conserva la más reciente: el estado final siempre es
    /// el correcto y jamás se acumula una cola de escrituras obsoletas.
    ///
    /// <see cref="Flush"/> espera a que no quede nada pendiente (para salir de la aplicación o antes
    /// de exportar/importar). Una excepción del escritor se registra y no mata el hilo.
    /// </summary>
    public sealed class LatestWinsWriter<T> : IDisposable where T : class
    {
        private readonly object _gate = new object();
        private readonly string _name;
        private readonly Func<T, bool> _write;
        private readonly Action<T, bool>? _onCompleted;
        private readonly Thread _thread;

        private T? _pending;
        private bool _writing;
        private bool _stopping;
        private long _superseded;

        /// <param name="write">Hace la escritura; devuelve true si tuvo éxito. Corre en el hilo del escritor.</param>
        /// <param name="onCompleted">Se invoca tras cada escritura con su resultado (también en el hilo del escritor).</param>
        public LatestWinsWriter(string name, Func<T, bool> write, Action<T, bool>? onCompleted = null)
        {
            _name        = name;
            _write       = write ?? throw new ArgumentNullException(nameof(write));
            _onCompleted = onCompleted;

            _thread = new Thread(Loop)
            {
                IsBackground = true,                  // jamás impide cerrar el proceso
                Name         = "KUID-" + name,
                Priority     = ThreadPriority.BelowNormal
            };
            _thread.Start();
        }

        /// <summary>Entregas descartadas por haber llegado otra más reciente antes de escribirlas.</summary>
        public long SupersededCount { get { lock (_gate) return _superseded; } }

        /// <summary>Entrega un valor. Devuelve false si el escritor ya se está cerrando.</summary>
        public bool Submit(T item)
        {
            lock (_gate)
            {
                if (_stopping) return false;
                if (_pending != null) _superseded++;
                _pending = item;
                Monitor.PulseAll(_gate);
                return true;
            }
        }

        /// <summary>Espera a que no haya nada pendiente ni en curso. Devuelve false si venció el plazo.</summary>
        public bool Flush(TimeSpan timeout)
        {
            DateTime deadline = DateTime.UtcNow + timeout;
            lock (_gate)
            {
                while (_pending != null || _writing)
                {
                    TimeSpan left = deadline - DateTime.UtcNow;
                    if (left <= TimeSpan.Zero) return false;
                    Monitor.Wait(_gate, left);
                }
                return true;
            }
        }

        private void Loop()
        {
            while (true)
            {
                T item;
                lock (_gate)
                {
                    while (_pending == null && !_stopping)
                        Monitor.Wait(_gate);

                    if (_pending == null) return;   // cerrando y sin nada pendiente

                    item = _pending;
                    _pending = null;
                    _writing = true;
                }

                bool ok = false;
                try { ok = _write(item); }
                catch (Exception ex) { Logger.Error($"Fallo inesperado en el escritor '{_name}'.", ex); }

                try { _onCompleted?.Invoke(item, ok); }
                catch (Exception ex) { Logger.Error($"Fallo en la notificación del escritor '{_name}'.", ex); }

                lock (_gate)
                {
                    _writing = false;
                    Monitor.PulseAll(_gate);
                }
            }
        }

        /// <summary>Termina lo pendiente (hasta 5 s) y detiene el hilo.</summary>
        public void Dispose()
        {
            Flush(TimeSpan.FromSeconds(5));

            lock (_gate)
            {
                _stopping = true;
                Monitor.PulseAll(_gate);
            }

            _thread.Join(TimeSpan.FromSeconds(2));
        }
    }
}
