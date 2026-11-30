namespace SubZeroProtocol.Core.Interfaces
{
    public interface IPoolable
    {
        bool IsActive { get; }
        void OnSpawned();
        void OnDespawned();
    }
}
