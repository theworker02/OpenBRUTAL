using System;
using System.Collections.Generic;
namespace Brutal.Collections;

/// <summary>Allocates reusable integer indices and tracks whether each index is free.</summary>
public interface IFreeListIndexPool { int Capacity { get; set; } int Add(); bool IsEmpty(int index); void Remove(int index); void Clear(); }
/// <summary>LIFO index pool. All free slots report empty, duplicate removal is rejected, and raw writes to free links are blocked.</summary>
public class FreeListIndexPool : IFreeListIndexPool
{
    /* A LIFO index pool. Free state is tracked separately because the raw tail link is -1. */

    private const int Occupied = -1;
    private readonly List<int> _links;
    private readonly List<bool> _free;
    private int _firstFree = Occupied;
    public readonly bool AllowResize;
    public FreeListIndexPool() : this(0, true) { }
    public FreeListIndexPool(int capacity, bool allowResize) { _links = new List<int>(capacity); _free = new List<bool>(capacity); AllowResize = allowResize; }
    public int Capacity { get => _links.Capacity; set { _links.Capacity = value; _free.Capacity = value; } }
    /* Raw legacy storage: live entries are writable, but free links are protected from corruption. */

    public int this[int index]
    {
        get => _links[index];
        set { if (_free[index]) throw new InvalidOperationException("Cannot overwrite a free link."); _links[index] = value; }

    }
    public bool IsEmpty(int index) => _free[index];
    public bool TryAdd(out int index)
    {
        if (_firstFree != Occupied)
        {
            index = _firstFree;
            _firstFree = _links[index];
            _links[index] = Occupied;
            _free[index] = false;
            return true;

        }
        if (!AllowResize && _links.Count == _links.Capacity) { index = -1; return false; }
        index = _links.Count;
        _free.EnsureCapacity(index + 1);

        _links.Add(Occupied);
        _free.Add(false);
        return true;

    }
    public int Add() { if (!TryAdd(out int index)) throw new InvalidOperationException("Free list is full and cannot grow."); return index; }
    public void Remove(int index)
    {
        if (_free[index]) throw new InvalidOperationException("Index is already free.");
        _links[index] = _firstFree;
        _firstFree = index;
        _free[index] = true;

    }
    public void Clear() { _links.Clear(); _free.Clear(); _firstFree = Occupied; }

}