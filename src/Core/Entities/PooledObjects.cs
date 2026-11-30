using SubZeroProtocol.Core.Interfaces;
using SubZeroProtocol.Core.Math;

namespace SubZeroProtocol.Core.Entities
{
    public class Projectile : IPoolable
    {
        public bool IsActive { get; private set; }
        public Vec2 Position { get; set; }
        public Vec2 PrevPosition { get; set; }
        public Vec2 Velocity { get; set; }
        public float Damage { get; set; }
        public float Lifetime { get; set; }
        public bool FromPlayer { get; set; }
        public bool IsAcid { get; set; }
        public float Radius { get; set; }

        public void OnSpawned()
        {
            IsActive = true;
            Lifetime = 1.5f;
            Radius = 6f;
        }

        public void OnDespawned()
        {
            IsActive = false;
        }
    }

    public class AcidPuddle : IPoolable
    {
        public bool IsActive { get; private set; }
        public Vec2 Position { get; set; }
        public float Radius { get; set; }
        public float RemainingTime { get; set; }

        public void OnSpawned()
        {
            IsActive = true;
            Radius = 38f;
            RemainingTime = 9.0f;
        }

        public void OnDespawned()
        {
            IsActive = false;
        }
    }

    public class FlareEntity : IPoolable
    {
        public bool IsActive { get; private set; }
        public Vec2 Position { get; set; }
        public Vec2 Velocity { get; set; }
        public float LightRadius { get; set; }
        public float RemainingTime { get; set; }

        public void OnSpawned()
        {
            IsActive = true;
            LightRadius = 185f;
            RemainingTime = 20.0f;
        }

        public void OnDespawned()
        {
            IsActive = false;
        }
    }

    public class GrenadeEntity : IPoolable
    {
        public bool IsActive { get; private set; }
        public Vec2 Position { get; set; }
        public Vec2 Velocity { get; set; }
        public float FuseTimer { get; set; }

        public void OnSpawned()
        {
            IsActive = true;
            FuseTimer = 1.15f;
        }

        public void OnDespawned()
        {
            IsActive = false;
        }
    }

    public class NoisePulse : IPoolable
    {
        public bool IsActive { get; private set; }
        public Vec2 Origin { get; set; }
        public float CurrentRadius { get; set; }
        public float MaxRadius { get; set; }
        public float Alpha { get; set; }
        public bool IsThreat { get; set; }

        public void OnSpawned()
        {
            IsActive = true;
            CurrentRadius = 4f;
            Alpha = 1.0f;
        }

        public void OnDespawned()
        {
            IsActive = false;
        }
    }

    public class ParticleEffect : IPoolable
    {
        public bool IsActive { get; private set; }
        public Vec2 Position { get; set; }
        public Vec2 Velocity { get; set; }
        public float Life { get; set; }
        public float MaxLife { get; set; }
        public float Size { get; set; }
        public int ColorArgb { get; set; }

        public void OnSpawned()
        {
            IsActive = true;
        }

        public void OnDespawned()
        {
            IsActive = false;
        }
    }

    public class FloatingText : IPoolable
    {
        public bool IsActive { get; private set; }
        public Vec2 Position { get; set; }
        public string Text { get; set; }
        public float Life { get; set; }
        public float MaxLife { get; set; }
        public int ColorArgb { get; set; }
        public bool IsCrit { get; set; }

        public void OnSpawned()
        {
            IsActive = true;
            MaxLife = 0.75f;
            Life = MaxLife;
        }

        public void OnDespawned()
        {
            IsActive = false;
        }
    }
}
