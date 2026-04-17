// ObjectPool.cs - OPTIMIZATION
// Generic object pooling to eliminate GC allocations

using System;
using System.Collections.Generic;

/// <summary>
/// Generic object pool for reducing garbage collection.
/// </summary>
public class ObjectPool<T> where T : class, new()
{
    private Stack<T> pool;
    private int maxSize;
    private Action<T> resetAction;

    public int PooledCount => pool.Count;
    public int TotalCreated { get; private set; }
    public int TotalReused { get; private set; }

    public ObjectPool(int initialSize = 16, int maxSize = 256, Action<T> resetAction = null)
    {
        this.maxSize = maxSize;
        this.resetAction = resetAction;
        pool = new Stack<T>(initialSize);

        // Pre-warm pool
        for (int i = 0; i < initialSize; i++)
        {
            pool.Push(new T());
            TotalCreated++;
        }
    }

    /// <summary>
    /// Get an object from the pool (or create new if empty)
    /// </summary>
    public T Get()
    {
        if (pool.Count > 0)
        {
            TotalReused++;
            return pool.Pop();
        }

        TotalCreated++;
        return new T();
    }

    /// <summary>
    /// Return an object to the pool
    /// </summary>
    public void Return(T item)
    {
        if (item == null) return;
        if (pool.Count >= maxSize) return; // Don't exceed max size

        resetAction?.Invoke(item);
        pool.Push(item);
    }

    /// <summary>
    /// Clear the pool
    /// </summary>
    public void Clear()
    {
        pool.Clear();
    }
}

/// <summary>
/// Pool specifically for List<Vector2Int> (common in pathfinding)
/// </summary>
public static class PathListPool
{
    private static ObjectPool<List<UnityEngine.Vector2Int>> pool;

    static PathListPool()
    {
        pool = new ObjectPool<List<UnityEngine.Vector2Int>>(
            initialSize: 32,
            maxSize: 128,
            resetAction: list => list.Clear()
        );
    }

    public static List<UnityEngine.Vector2Int> Get() => pool.Get();

    public static void Return(List<UnityEngine.Vector2Int> list) => pool.Return(list);
}

/// <summary>
/// Pool specifically for List<Vector3> (common for world paths)
/// </summary>
public static class WorldPathPool
{
    private static ObjectPool<List<UnityEngine.Vector3>> pool;

    static WorldPathPool()
    {
        pool = new ObjectPool<List<UnityEngine.Vector3>>(
            initialSize: 32,
            maxSize: 128,
            resetAction: list => list.Clear()
        );
    }

    public static List<UnityEngine.Vector3> Get() => pool.Get();

    public static void Return(List<UnityEngine.Vector3> list) => pool.Return(list);
}

/// <summary>
/// Pool for float arrays (features)
/// </summary>
public static class FeatureArrayPool
{
    private const int FeatureSize = 4;
    private static Stack<float[]> pool = new Stack<float[]>(32);

    public static float[] Get()
    {
        if (pool.Count > 0)
        {
            return pool.Pop();
        }
        return new float[FeatureSize];
    }

    public static void Return(float[] array)
    {
        if (array == null || array.Length != FeatureSize) return;
        if (pool.Count >= 64) return;

        // Clear array
        for (int i = 0; i < FeatureSize; i++)
        {
            array[i] = 0f;
        }

        pool.Push(array);
    }
}