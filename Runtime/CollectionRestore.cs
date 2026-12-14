using System.Collections.Generic;
using UnityEngine;

namespace SerializedInterfaceField
{
    public static class CollectionRestore
    {
        public static T[] RestoreArray<T>(Object[] storage)
            where T : class
        {
            if (storage == null)
            {
                return null;
            }

            var result = new T[storage.Length];

            for (int i = 0; i < storage.Length; i++)
            {
                result[i] = storage[i] as T;
            }

            return result;
        }

        public static List<T> RestoreList<T>(List<Object> storage)
            where T : class
        {
            if (storage == null)
            {
                return null;
            }

            var result = new List<T>(storage.Count);
            foreach (var item in storage)
            {
                result.Add(item as T);
            }

            return result;
        }

        public static Dictionary<TKey, TValue> RestoreDictionary<TKey, TValue>(
            Dictionary<TKey, Object> storage)
            where TValue : class
        {
            if (storage == null)
            {
                return null;
            }

            var result = new Dictionary<TKey, TValue>(storage.Count, storage.Comparer);
            foreach (var entry in storage)
            {
                result.Add(entry.Key, entry.Value as TValue);
            }

            return result;
        }

        public static Dictionary<TKey, TValue> RestoreDictionaryWithInterfaceKeys<TKey, TValue, TStoredValue>(
            Dictionary<Object, TStoredValue> storage)
            where TKey : class
        {
            if (storage == null)
            {
                return null;
            }

            var result = new Dictionary<TKey, TValue>(storage.Count);
            foreach (var entry in storage)
            {
                if (entry.Key is TKey key)
                {
                    result.TryAdd(key, entry.Value is TValue value ? value : default);
                }
            }

            return result;
        }
    }
}
