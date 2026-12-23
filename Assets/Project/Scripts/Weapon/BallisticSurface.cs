using UnityEngine;

[DisallowMultipleComponent]
public sealed class BallisticSurface : MonoBehaviour
{
    [SerializeField] private BallisticSurfaceData surfaceData;

    public BallisticSurfaceData Data => surfaceData;
}
