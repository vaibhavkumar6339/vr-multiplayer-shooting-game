using UnityEngine;

/// <summary>Stable pooled-target identifier and link back to its manager.</summary>
public sealed class TargetSlot : MonoBehaviour
{
    public int Index;
    [System.NonSerialized] public TargetPoolManager Manager;
}
