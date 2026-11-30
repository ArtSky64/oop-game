using SubZeroProtocol.Core.Math;

namespace SubZeroProtocol.Core.Interfaces
{
    /// <summary>
    /// Polymorphic contract for any destructible or living object: player, enemies, doors, barricades.
    /// </summary>
    public interface IDamageable
    {
        float CurrentHp { get; }
        float MaxHp { get; }
        bool IsDestroyed { get; }
        Vec2 Position { get; }
        void TakeDamage(DamageInfo damage);
    }

    public enum DamageKind
    {
        Bullet,
        Explosive,
        Acid,
        Melee,
        Spore,
        Collision
    }

    public struct DamageInfo
    {
        public float Amount;
        public DamageKind Kind;
        public Vec2 HitDirection;
        public object Source;

        public DamageInfo(float amount, DamageKind kind, Vec2 hitDirection, object source)
        {
            Amount = amount;
            Kind = kind;
            HitDirection = hitDirection;
            Source = source;
        }
    }
}
