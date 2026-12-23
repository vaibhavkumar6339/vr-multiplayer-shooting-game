using System;
using Unity.Netcode;

public struct TargetNetState : INetworkSerializable, IEquatable<TargetNetState>
{
    public float Health;
    public bool Alive;
    public double RespawnAt;

    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref Health);
        serializer.SerializeValue(ref Alive);
        serializer.SerializeValue(ref RespawnAt);
    }

    public bool Equals(TargetNetState other) => Health.Equals(other.Health) &&
        Alive == other.Alive && RespawnAt.Equals(other.RespawnAt);
}
