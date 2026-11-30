using System;
using System.Collections.Generic;
using SubZeroProtocol.Core.Interfaces;

namespace SubZeroProtocol.Core.Patterns
{
    /// <summary>
    /// Generic Object Pool eliminating per-frame GC allocations for bullets, acid puddles,
    /// flares, seismic radar waves, and particles.
    /// </summary>
    public class ObjectPool<T> where T : class, IPoolable
    {
        private readonly Func<T> _factoryMethod;
        private readonly Stack<T> _inactive = new Stack<T>();
        private readonly List<T> _active = new List<T>();

        public int ActiveCount { get { return _active.Count; } }
        public int PooledCount { get { return _inactive.Count; } }
        public int TotalCreated { get; private set; }
        public IList<T> ActiveItems { get { return _active; } }

        public ObjectPool(Func<T> factoryMethod, int initialPrewarm)
        {
            if (factoryMethod == null) throw new ArgumentNullException("factoryMethod");
            _factoryMethod = factoryMethod;

            for (int i = 0; i < initialPrewarm; i++)
            {
                T item = _factoryMethod();
                TotalCreated++;
                item.OnDespawned();
                _inactive.Push(item);
            }
        }

        public T Spawn()
        {
            T item;
            if (_inactive.Count > 0)
            {
                item = _inactive.Pop();
            }
            else
            {
                item = _factoryMethod();
                TotalCreated++;
            }

            item.OnSpawned();
            _active.Add(item);
            return item;
        }

        public void Despawn(T item)
        {
            if (item == null) return;
            if (_active.Remove(item))
            {
                item.OnDespawned();
                _inactive.Push(item);
            }
        }

        public void DespawnAt(int activeIndex)
        {
            if (activeIndex < 0 || activeIndex >= _active.Count) return;
            T item = _active[activeIndex];
            _active.RemoveAt(activeIndex);
            item.OnDespawned();
            _inactive.Push(item);
        }

        public void ClearActive()
        {
            for (int i = _active.Count - 1; i >= 0; i--)
            {
                T item = _active[i];
                item.OnDespawned();
                _inactive.Push(item);
            }
            _active.Clear();
        }
    }
}
