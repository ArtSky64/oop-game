using System;
using System.Collections.Generic;
using SubZeroProtocol.Core.Interfaces;
using SubZeroProtocol.Core.Math;
using SubZeroProtocol.Core.Patterns;
using SubZeroProtocol.Core.World;

namespace SubZeroProtocol.Core.Entities
{
    public enum EnemyTier
    {
        Weak,
        Medium,
        Elite
    }

    public enum EnemyKind
    {
        Shambler,
        Crawler,
        SporeCyst,
        AcidSpitter,
        Lurker,
        Amalgam,
        Siren,
        StalkerHound,
        Bloater,
        ParasiteSwarm,
        MimicCrate,
        Overlord
    }

    /// <summary>
    /// Dependency Inversion interface decoupling Enemy AI states from concrete GameWorld.
    /// </summary>
    public interface IEnemyWorldContext
    {
        FloorMap Map { get; }
        Player Player { get; }
        Random Rng { get; }
        bool IsPointInFlareOrStrobe(Vec2 pos);
        bool IsPointLitByPlayer(Vec2 pos);
        void SpawnAcidProjectile(Vec2 origin, Vec2 target);
        void SpawnSporeCloud(Vec2 origin, float radius, float filterDrain);
        void SpawnBloaterBlast(Vec2 origin);
        void SpawnOverlordAdds(Vec2 origin);
        void TriggerSirenEmpAndSummon(Vec2 origin);
        void EmitEnemyStepNoise(Vec2 origin, float radius, bool isThreat);
        void SpawnHitParticles(Vec2 pos, int colorArgb, int count);
        void NotifyHud(string text, bool isAlert);
        void PlaySfx(string name, float vol);
    }

    /// <summary>
    /// Compact abstract base class for all 7 bestiary types.
    /// Demonstrates Polymorphism and State pattern without forcing movement or light sensitivity
    /// onto incompatible subclasses (LSP / ISP).
    /// </summary>
    public abstract class BaseEnemy : Entity, IDamageable
    {
        public EnemyTier Tier { get; protected set; }
        public EnemyKind Kind { get; protected set; }
        public string DisplayName { get; protected set; }

        public float CurrentHp { get; protected set; }
        public float MaxHp { get; protected set; }
        public bool IsDestroyed { get { return CurrentHp <= 0f; } }

        public float MoveSpeed { get; protected set; }
        public float AttackDamage { get; protected set; }
        public float AttackRange { get; protected set; }
        public float VisionRange { get; protected set; }
        public bool CanBreakDoors { get; protected set; }

        public StateMachine<BaseEnemy> FSM { get; private set; }
        public IEnemyWorldContext World { get; set; }

        public Vec2 LastHeardPoint { get; set; }
        public bool HasHeardTarget { get; set; }
        public float StateTimer { get; set; }
        public float AttackCooldown { get; set; }
        public float StunDuration { get; set; }
        public float StepNoiseTimer { get; set; }
        public float LightExposureAccum { get; set; }
        public float HitFlashTimer { get; set; }
        public Vec2 ChargeDirection { get; set; }
        public bool IsVisibleInDarkness { get; protected set; }

        public List<Vec2> CurrentPath { get; private set; }
        public float RepathTimer { get; set; }

        public Action<BaseEnemy> OnKilled;

        protected BaseEnemy(Vec2 pos, float radius, EnemyTier tier, EnemyKind kind, string displayName, float maxHp)
            : base(pos, radius)
        {
            Tier = tier;
            Kind = kind;
            DisplayName = displayName;
            MaxHp = maxHp;
            CurrentHp = maxHp;
            FSM = new StateMachine<BaseEnemy>(this);
            CurrentPath = new List<Vec2>();
        }

        public virtual void InitializeAI(IEnemyWorldContext world)
        {
            World = world;
            FSM.ChangeState(CreateInitialState());
        }

        protected abstract IState<BaseEnemy> CreateInitialState();
        public abstract IState<BaseEnemy> CreateChaseOrCombatState();
        public abstract string DescribeImplementedInterfaces();

        public virtual void UpdateAI(float dt)
        {
            if (IsDestroyed || World == null) return;
            if (AttackCooldown > 0f) AttackCooldown -= dt;
            if (RepathTimer > 0f) RepathTimer -= dt;
            if (HitFlashTimer > 0f) HitFlashTimer -= dt;
            FSM.Update(dt);
        }

        public virtual void TakeDamage(DamageInfo damage)
        {
            if (IsDestroyed) return;
            float dmg = ModifyIncomingDamage(damage);
            CurrentHp -= dmg;
            HitFlashTimer = 0.09f;
            if (World != null)
                World.SpawnHitParticles(Position, -65536, 6);

            if (CurrentHp <= 0f)
            {
                CurrentHp = 0f;
                IsAlive = false;
                OnDeath();
                if (OnKilled != null) OnKilled(this);
            }
            else
            {
                OnHurt(damage);
            }
        }

        protected virtual float ModifyIncomingDamage(DamageInfo damage)
        {
            return damage.Amount;
        }

        protected virtual void OnHurt(DamageInfo damage)
        {
            // Aggro onto player when shot
            if (World != null && damage.Source is Player)
            {
                LastHeardPoint = World.Player.Position;
                HasHeardTarget = true;
                if (!(FSM.CurrentState is StunnedState))
                    FSM.ChangeState(CreateChaseOrCombatState());
            }
        }

        protected virtual void OnDeath() { }

        public void MoveTowards(Vec2 target, float speed, float dt)
        {
            if (World == null || World.Map == null) return;

            Vec2 moveGoal = target;
            if (RepathTimer <= 0f)
            {
                RepathTimer = 0.45f;
                List<Vec2> path = Pathfinder2D.FindPath(World.Map, Position, target, CanBreakDoors);
                CurrentPath.Clear();
                for (int i = 0; i < path.Count; i++) CurrentPath.Add(path[i]);
            }

            if (CurrentPath.Count > 0)
            {
                moveGoal = CurrentPath[0];
                if (Vec2.Distance(Position, moveGoal) < 16f)
                    CurrentPath.RemoveAt(0);
            }

            Vec2 dir = (moveGoal - Position).Normalized();
            if (dir.LengthSquared > 0.001f)
            {
                FacingAngle = dir.ToAngle();
                Vec2 next = World.Map.MoveWithCollision(Position, dir * speed * dt, Radius);

                // Attack closed door blocking path
                if (Vec2.Distance(next, Position) < speed * dt * 0.2f && CanBreakDoors)
                {
                    TryAttackBlockingDoor(dir);
                }
                Position = next;

                StepNoiseTimer -= dt;
                if (StepNoiseTimer <= 0f)
                {
                    StepNoiseTimer = 0.55f;
                    World.EmitEnemyStepNoise(Position, 210f, Tier == EnemyTier.Elite);
                }
            }
        }

        protected void TryAttackBlockingDoor(Vec2 dir)
        {
            if (AttackCooldown > 0f || World == null) return;
            Vec2 probe = Position + dir * (Radius + 18f);
            int tx = (int)(probe.X / FloorMap.TileSize);
            int ty = (int)(probe.Y / FloorMap.TileSize);
            DoorInteractable door = World.Map.GetBlockingDoorAtTile(tx, ty);
            if (door != null)
            {
                AttackCooldown = 0.85f;
                float doorDmg = Tier == EnemyTier.Elite ? 45f : 22f;
                door.TakeDamage(new DamageInfo(doorDmg, DamageKind.Melee, dir, this));
                World.PlaySfx("door_hit", 0.7f);
                World.EmitEnemyStepNoise(door.Position, 260f, true);
            }
        }
    }
}
