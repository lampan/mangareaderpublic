using System.Collections;
using System.Collections.Concurrent;

namespace MangaReaderAPI.Utils
{
    public class ConcurrentHashSet<T> : ConcurrentDictionary<T, byte>, IEnumerable<T> where T : notnull
    {
        public bool Add(T item) => TryAdd(item, 0);
        public bool Remove(T item) => TryRemove(item, out _);
        public bool Contains(T item) => ContainsKey(item);
        public new bool IsEmpty => Count == 0;

        public new IEnumerator<T> GetEnumerator()
        {
            return Keys.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }
    }
}