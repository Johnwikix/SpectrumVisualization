using System;
using System.Collections.Generic;
using System.Threading;

namespace WinExSpectrumTest.Effects.Folia;

/// <summary>Shares bounded, immutable CPU plans across scene workers during rapid mode switches.</summary>
internal static class FoliaPlanCache
{
    private const int MaxEntries = 16, MaxBytes = 4 * 1024 * 1024;
    private static readonly Lock Gate = new();
    private static readonly List<Entry> Entries = new(MaxEntries);
    private static long _bytes;

    private abstract class Entry(FoliaTextAtlas atlas, long bytes)
    {
        internal readonly WeakReference<FoliaTextAtlas> Atlas = new(atlas);
        internal readonly long Bytes = bytes;
    }

    private sealed class Entry<TKey, TPlan>(FoliaTextAtlas atlas, TKey key, TPlan plan, long bytes) : Entry(atlas, bytes)
    {
        internal readonly TKey Key = key;
        internal readonly TPlan Plan = plan;
    }

    internal static TPlan Read<TKey, TPlan>(FoliaTextAtlas atlas, TKey key, CancellationToken token,
        Func<FoliaTextAtlas, TKey, CancellationToken, TPlan> build, Func<TPlan, long> retainedBytes)
        where TKey : struct, IEquatable<TKey> where TPlan : class
    {
        token.ThrowIfCancellationRequested();
        lock (Gate)
            if (Find<TKey, TPlan>(atlas, key) is { } hit) return hit;
        var result = build(atlas, key, token);
        long bytes = retainedBytes(result);
        token.ThrowIfCancellationRequested();
        if (bytes > MaxBytes) return result;
        lock (Gate)
        {
            if (Find<TKey, TPlan>(atlas, key) is { } hit) return hit;
            while (Entries.Count >= MaxEntries || _bytes + bytes > MaxBytes)
                Remove(0);
            Entries.Add(new Entry<TKey, TPlan>(atlas, key, result, bytes));
            _bytes += bytes;
        }
        return result;
    }

    private static TPlan? Find<TKey, TPlan>(FoliaTextAtlas atlas, TKey key)
        where TKey : struct, IEquatable<TKey> where TPlan : class
    {
        for (int i = Entries.Count - 1; i >= 0; i--)
        {
            var entry = Entries[i];
            if (!entry.Atlas.TryGetTarget(out var owner))
                Remove(i);
            else if (ReferenceEquals(owner, atlas) && entry is Entry<TKey, TPlan> typed && typed.Key.Equals(key))
            {
                Entries.RemoveAt(i);
                Entries.Add(entry);
                return typed.Plan;
            }
        }
        return null;
    }

    private static void Remove(int index)
    {
        _bytes -= Entries[index].Bytes;
        Entries.RemoveAt(index);
    }

    internal static void Clear()
    {
        lock (Gate)
        {
            Entries.Clear();
            _bytes = 0;
        }
    }
}
