using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using KUID.Services.Fx;

namespace KUID.Services.Fx.Runtime
{
    public readonly record struct FxInstanceId(Guid Value)
    {
        public static FxInstanceId New() => new(Guid.NewGuid());
        public override string ToString() => Value.ToString("N");
    }

    public enum FxInstanceState
    {
        Created,
        Running,
        Paused,
        Faulted,
        Disposed
    }

    [Flags]
    public enum FxPauseReason
    {
        None = 0,
        Manual = 1 << 0,
        OwnerHidden = 1 << 1,
        PerformancePolicy = 1 << 2,
        Inactivity = 1 << 3,
        HostUnavailable = 1 << 4
    }

    public sealed record FxInstanceSnapshot(
        FxInstanceId Id,
        string RecipeId,
        FxInstanceState State,
        FxPauseReason PauseReasons,
        string? ErrorMessage);

    /// <summary>
    /// Central, renderer-independent owner of FX instance lifetimes.
    /// Calls belong to the creating thread; hosts must marshal external operations there.
    /// This first version owns no clock or scheduler.
    /// </summary>
    public sealed class FxRuntime : IDisposable
    {
        public const double MaxDeltaSeconds = 0.1;

        private readonly object _gate = new();
        private readonly Dictionary<FxInstanceId, InstanceEntry> _instances = new();
        private readonly Func<FxRecipe, int?, FxSimulation> _simulationFactory;
        private readonly Action<FxSimulation, double> _simulationStep;
        private readonly int _ownerThreadId;
        private bool _disposed;
        private bool _advanceInProgress;

        public FxRuntime() : this(
            static (recipe, seed) => new FxSimulation(recipe, seed),
            static (simulation, dt) => simulation.Step(dt))
        {
        }

        internal FxRuntime(Func<FxRecipe, int?, FxSimulation> simulationFactory)
            : this(simulationFactory, static (simulation, dt) => simulation.Step(dt))
        {
        }

        internal FxRuntime(Func<FxRecipe, int?, FxSimulation> simulationFactory,
            Action<FxSimulation, double> simulationStep)
        {
            _simulationFactory = simulationFactory ?? throw new ArgumentNullException(nameof(simulationFactory));
            _simulationStep = simulationStep ?? throw new ArgumentNullException(nameof(simulationStep));
            _ownerThreadId = Environment.CurrentManagedThreadId;
        }

        /// <summary>
        /// Registers an instance using a sanitized recipe copy. A simulation-construction failure is
        /// recorded on that instance and does not prevent other instances from being created.
        /// </summary>
        public FxInstanceId CreateInstance(FxRecipe recipe, int? seed = null)
        {
            VerifyOwnerThread();
            if (recipe == null) throw new ArgumentNullException(nameof(recipe));

            string json;
            FxRecipe sanitized;
            try
            {
                json = recipe.ToJson();
                if (!FxRecipe.TryParse(json, out sanitized, out string error))
                    throw new ArgumentException($"La receta FX no es válida: {error}", nameof(recipe));
            }
            catch (ArgumentException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new ArgumentException("No se pudo copiar la receta FX.", nameof(recipe), ex);
            }

            InstanceEntry entry;
            lock (_gate)
            {
                ThrowIfDisposed();
                FxInstanceId id = FxInstanceId.New();
                entry = new InstanceEntry(id, sanitized.Id);

                try
                {
                    entry.Simulation = _simulationFactory(sanitized, seed)
                        ?? throw new InvalidOperationException("El factory devolvió una simulación nula.");
                }
                catch (Exception ex)
                {
                    entry.MarkFaulted(ex);
                }

                _instances.Add(id, entry);
            }

            if (entry.State == FxInstanceState.Faulted)
                Notify(entry, entry.Snapshot());

            return entry.Id;
        }

        public bool Start(FxInstanceId id)
        {
            VerifyOwnerThread();
            FxInstanceSnapshot? changed = null;
            InstanceEntry? changedEntry = null;
            lock (_gate)
            {
                if (!TryGetMutable(id, out InstanceEntry? entry) || entry.State is FxInstanceState.Faulted or FxInstanceState.Disposed)
                    return false;
                if (entry.Started) return false;

                entry.Started = true;
                entry.UpdateState();
                changed = entry.Snapshot();
                changedEntry = entry;
            }
            Notify(changedEntry!, changed!);
            return true;
        }

        /// <summary>
        /// Advances each currently running instance once. The host controls cadence by choosing when
        /// to call this method; invalid or non-positive deltas are ignored and long deltas are capped.
        /// A reentrant call is ignored so it cannot advance an instance twice in the same pass.
        /// </summary>
        public bool Advance(double dtSeconds)
        {
            VerifyOwnerThread();
            if (double.IsNaN(dtSeconds) || double.IsInfinity(dtSeconds) || dtSeconds <= 0)
                return false;

            double dt = Math.Min(dtSeconds, MaxDeltaSeconds);
            InstanceEntry[] candidates;
            lock (_gate)
            {
                ThrowIfDisposed();
                if (_advanceInProgress) return false;
                _advanceInProgress = true;
                candidates = _instances.Values
                    .Where(entry => entry.State == FxInstanceState.Running && entry.Simulation != null)
                    .ToArray();
            }

            try
            {
                foreach (InstanceEntry entry in candidates)
                {
                    FxSimulation? simulation;
                    lock (_gate)
                    {
                        if (!_instances.TryGetValue(entry.Id, out InstanceEntry? current) ||
                            !ReferenceEquals(current, entry) || entry.State != FxInstanceState.Running)
                            continue;

                        simulation = entry.Simulation;
                    }

                    if (simulation == null) continue;

                    try
                    {
                        _simulationStep(simulation, dt);
                    }
                    catch (Exception ex)
                    {
                        FxInstanceSnapshot? faultSnapshot = null;
                        lock (_gate)
                        {
                            if (_instances.TryGetValue(entry.Id, out InstanceEntry? current) &&
                                ReferenceEquals(current, entry) &&
                                ReferenceEquals(entry.Simulation, simulation) &&
                                entry.State == FxInstanceState.Running)
                            {
                                entry.MarkFaulted(ex);
                                faultSnapshot = entry.Snapshot();
                            }
                        }

                        if (faultSnapshot != null) Notify(entry, faultSnapshot);
                    }
                }
            }
            finally
            {
                lock (_gate) _advanceInProgress = false;
            }

            return true;
        }

        public bool Pause(FxInstanceId id, FxPauseReason reason)
        {
            VerifyOwnerThread();
            ValidateReason(reason);
            FxInstanceSnapshot? changed = null;
            InstanceEntry? changedEntry = null;
            lock (_gate)
            {
                if (!TryGetMutable(id, out InstanceEntry? entry) || entry.State is FxInstanceState.Faulted or FxInstanceState.Disposed)
                    return false;

                FxPauseReason next = entry.PauseReasons | reason;
                if (next == entry.PauseReasons) return false;
                entry.PauseReasons = next;
                entry.UpdateState();
                changed = entry.Snapshot();
                changedEntry = entry;
            }
            Notify(changedEntry!, changed!);
            return true;
        }

        public bool Resume(FxInstanceId id, FxPauseReason reason)
        {
            VerifyOwnerThread();
            ValidateReason(reason);
            FxInstanceSnapshot? changed = null;
            InstanceEntry? changedEntry = null;
            lock (_gate)
            {
                if (!TryGetMutable(id, out InstanceEntry? entry) || entry.State is FxInstanceState.Faulted or FxInstanceState.Disposed)
                    return false;

                FxPauseReason next = entry.PauseReasons & ~reason;
                if (next == entry.PauseReasons) return false;
                entry.PauseReasons = next;
                entry.UpdateState();
                changed = entry.Snapshot();
                changedEntry = entry;
            }
            Notify(changedEntry!, changed!);
            return true;
        }

        public IDisposable Subscribe(FxInstanceId id, Action<FxInstanceSnapshot> observer)
        {
            VerifyOwnerThread();
            if (observer == null) throw new ArgumentNullException(nameof(observer));
            lock (_gate)
            {
                ThrowIfDisposed();
                if (!_instances.TryGetValue(id, out InstanceEntry? entry) || entry.State == FxInstanceState.Disposed)
                    throw new KeyNotFoundException($"No existe la instancia FX {id}.");

                var subscription = new FxSubscription(observer, item => RemoveSubscription(entry, item));
                entry.Subscriptions.Add(subscription);
                return subscription;
            }
        }

        public bool TryGetSnapshot(FxInstanceId id, out FxInstanceSnapshot? snapshot)
        {
            VerifyOwnerThread();
            lock (_gate)
            {
                if (_instances.TryGetValue(id, out InstanceEntry? entry))
                {
                    snapshot = entry.Snapshot();
                    return true;
                }
            }

            snapshot = null;
            return false;
        }

        /// <summary>
        /// Applies surface-local dimensions to an instance. Invalid dimensions clear the simulation
        /// bounds, so a missing or invalid surface cannot continue emitting off-screen particles.
        /// </summary>
        public bool ResizeInstance(FxInstanceId id, FxSurfaceSize size)
        {
            VerifyOwnerThread();
            lock (_gate)
            {
                ThrowIfDisposed();
                if (!_instances.TryGetValue(id, out InstanceEntry? entry) || entry.Simulation == null)
                    return false;

                if (size.IsValid)
                    entry.Simulation.Resize(size.Width, size.Height);
                else
                    entry.Simulation.Resize(0, 0);
                return true;
            }
        }

        /// <summary>Escala la cantidad de partículas de una instancia (perfil de rendimiento); al bajar, las sobrantes se retiran.</summary>
        public bool SetDensity(FxInstanceId id, double density)
        {
            VerifyOwnerThread();
            if (!double.IsFinite(density)) return false;
            lock (_gate)
            {
                ThrowIfDisposed();
                if (!_instances.TryGetValue(id, out InstanceEntry? entry) || entry.Simulation == null ||
                    entry.State is FxInstanceState.Faulted or FxInstanceState.Disposed)
                    return false;

                entry.Simulation.Density = density;
                return true;
            }
        }

        /// <summary>Forwards surface-local pointer input to one simulation without exposing that simulation.</summary>
        public bool SetPointer(FxInstanceId id, double x, double y, bool inside, bool pressed = false)
        {
            VerifyOwnerThread();
            if (inside && (!double.IsFinite(x) || !double.IsFinite(y))) return false;
            lock (_gate)
            {
                ThrowIfDisposed();
                if (!_instances.TryGetValue(id, out InstanceEntry? entry) || entry.Simulation == null ||
                    entry.State is FxInstanceState.Faulted or FxInstanceState.Disposed)
                    return false;

                if (inside) entry.Simulation.SetPointer(x, y, inside: true, pressed);
                else entry.Simulation.PointerLeft();
                return true;
            }
        }

        /// <summary>Copies one instance's current simulation into renderer-neutral immutable data.</summary>
        public bool TryGetRenderFrame(FxInstanceId id, out FxRenderFrame? frame)
        {
            VerifyOwnerThread();
            lock (_gate)
            {
                ThrowIfDisposed();
                if (_instances.TryGetValue(id, out InstanceEntry? entry) && entry.Simulation is { } simulation)
                {
                    frame = new FxRenderFrame(entry.Id, entry.RecipeId, simulation);
                    return true;
                }
            }

            frame = null;
            return false;
        }

        public bool DestroyInstance(FxInstanceId id)
        {
            VerifyOwnerThread();
            InstanceEntry? entry;
            FxInstanceSnapshot snapshot;
            lock (_gate)
            {
                if (!_instances.Remove(id, out entry)) return false;
                snapshot = entry.MarkDisposed();
            }

            Notify(entry, snapshot);
            DetachSubscriptions(entry);
            return true;
        }

        public void Dispose()
        {
            VerifyOwnerThread();
            InstanceEntry[] entries;
            FxInstanceSnapshot[] snapshots;
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
                entries = _instances.Values.ToArray();
                snapshots = entries.Select(entry => entry.MarkDisposed()).ToArray();
                _instances.Clear();
            }

            for (int i = 0; i < entries.Length; i++)
            {
                Notify(entries[i], snapshots[i]);
                DetachSubscriptions(entries[i]);
            }
        }

        private void Notify(InstanceEntry entry, FxInstanceSnapshot snapshot)
        {
            FxSubscription[] subscriptions;
            lock (_gate)
                subscriptions = entry.GetSubscriptions();
            foreach (FxSubscription subscription in subscriptions)
                subscription.Publish(snapshot);
        }

        private void RemoveSubscription(InstanceEntry entry, FxSubscription subscription)
        {
            lock (_gate)
                entry.Subscriptions.Remove(subscription);
        }

        private void DetachSubscriptions(InstanceEntry entry)
        {
            lock (_gate)
                entry.ClearSubscriptions();
        }

        private bool TryGetMutable(FxInstanceId id, [NotNullWhen(true)] out InstanceEntry? entry)
        {
            ThrowIfDisposed();
            return _instances.TryGetValue(id, out entry);
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(FxRuntime));
        }

        private void VerifyOwnerThread()
        {
            if (Environment.CurrentManagedThreadId != _ownerThreadId)
                throw new InvalidOperationException("Las operaciones del Runtime deben ejecutarse en su hilo propietario.");
        }

        private static void ValidateReason(FxPauseReason reason)
        {
            int value = (int)reason;
            if (value == 0 || (value & (value - 1)) != 0 || (reason & ~KnownPauseReasons) != 0)
                throw new ArgumentOutOfRangeException(nameof(reason), "Indica exactamente un motivo de pausa conocido.");
        }

        private const FxPauseReason KnownPauseReasons =
            FxPauseReason.Manual | FxPauseReason.OwnerHidden | FxPauseReason.PerformancePolicy |
            FxPauseReason.Inactivity | FxPauseReason.HostUnavailable;

        private sealed class InstanceEntry
        {
            public FxInstanceId Id { get; }
            public string RecipeId { get; }
            public FxSimulation? Simulation { get; set; }
            public HashSet<FxSubscription> Subscriptions { get; } = new();
            public FxInstanceState State { get; private set; } = FxInstanceState.Created;
            public FxPauseReason PauseReasons { get; set; }
            public string? ErrorMessage { get; private set; }
            public bool Started { get; set; }

            public InstanceEntry(FxInstanceId id, string recipeId)
            {
                Id = id;
                RecipeId = recipeId;
            }

            public void UpdateState()
            {
                if (State is FxInstanceState.Faulted or FxInstanceState.Disposed) return;
                State = !Started ? FxInstanceState.Created
                    : PauseReasons == FxPauseReason.None ? FxInstanceState.Running
                    : FxInstanceState.Paused;
            }

            public void MarkFaulted(Exception error)
            {
                State = FxInstanceState.Faulted;
                ErrorMessage = error.Message;
                Simulation = null;
                PauseReasons = FxPauseReason.None;
            }

            public FxInstanceSnapshot MarkDisposed()
            {
                State = FxInstanceState.Disposed;
                PauseReasons = FxPauseReason.None;
                Simulation = null;
                return Snapshot();
            }

            public FxInstanceSnapshot Snapshot() => new(Id, RecipeId, State, PauseReasons, ErrorMessage);

            public FxSubscription[] GetSubscriptions() => Subscriptions.ToArray();

            public void ClearSubscriptions()
            {
                foreach (FxSubscription subscription in Subscriptions.ToArray())
                    subscription.Detach();
                Subscriptions.Clear();
            }
        }
    }

    public sealed class FxSubscription : IDisposable
    {
        private Action<FxInstanceSnapshot>? _observer;
        private Action<FxSubscription>? _unsubscribe;

        internal FxSubscription(Action<FxInstanceSnapshot> observer, Action<FxSubscription> unsubscribe)
        {
            _observer = observer;
            _unsubscribe = unsubscribe;
        }

        public bool IsDisposed => Volatile.Read(ref _observer) == null;

        public void Dispose()
        {
            Action<FxSubscription>? unsubscribe = Interlocked.Exchange(ref _unsubscribe, null);
            unsubscribe?.Invoke(this);
            Interlocked.Exchange(ref _observer, null);
        }

        internal void Publish(FxInstanceSnapshot snapshot)
        {
            Action<FxInstanceSnapshot>? observer = Volatile.Read(ref _observer);
            if (observer == null) return;
            try { observer(snapshot); }
            catch { /* A consumer callback must not interrupt this or another instance's lifecycle. */ }
        }

        internal void Detach()
        {
            Interlocked.Exchange(ref _observer, null);
            Interlocked.Exchange(ref _unsubscribe, null);
        }
    }
}
