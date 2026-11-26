using System.Collections.Generic;

namespace KUID.Services
{
    /// <summary>
    /// Pila acotada de elementos eliminados recientemente (el más reciente sale primero). Si se
    /// supera la capacidad se descarta el más antiguo. Segura entre hilos. Sirve de red de seguridad
    /// para «Restaurar panel eliminado».
    /// </summary>
    public sealed class RecentlyClosedStack<T> where T : class
    {
        private readonly object _gate = new object();
        private readonly List<T> _items = new List<T>();
        private readonly int _capacity;

        public RecentlyClosedStack(int capacity)
        {
            _capacity = capacity < 1 ? 1 : capacity;
        }

        public int Count { get { lock (_gate) return _items.Count; } }

        public void Push(T item)
        {
            lock (_gate)
            {
                _items.Add(item);
                while (_items.Count > _capacity) _items.RemoveAt(0);
            }
        }

        public T? Pop()
        {
            lock (_gate)
            {
                if (_items.Count == 0) return null;
                T last = _items[_items.Count - 1];
                _items.RemoveAt(_items.Count - 1);
                return last;
            }
        }

        public T? Peek()
        {
            lock (_gate) return _items.Count == 0 ? null : _items[_items.Count - 1];
        }

        public void Clear()
        {
            lock (_gate) _items.Clear();
        }
    }
}
