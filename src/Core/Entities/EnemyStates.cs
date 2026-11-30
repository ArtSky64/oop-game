using SubZeroProtocol.Core.Interfaces;
using SubZeroProtocol.Core.Math;
using SubZeroProtocol.Core.Patterns;
using SubZeroProtocol.Core.World;

namespace SubZeroProtocol.Core.Entities
{
    public class PatrolState : IState<BaseEnemy>
    {
        public static readonly PatrolState Instance = new PatrolState();
        public string Name { get { return "Patrol"; } }

        public void Enter(BaseEnemy ctx)
        {
            ctx.StateTimer = 0f;
            ctx.HasHeardTarget = false;
        }

        public void Update(BaseEnemy ctx, float dt)
        {
            ctx.StateTimer -= dt;
            if (ctx.StateTimer <= 0f)
            {
                ctx.StateTimer = 2.0f + (float)ctx.World.Rng.NextDouble() * 2.0f;
                float angle = (float)(ctx.World.Rng.NextDouble() * System.Math.PI * 2.0);
                ctx.LastHeardPoint = ctx.Position + Vec2.FromAngle(angle) * 140f;
            }

            if (Vec2.Distance(ctx.Position, ctx.LastHeardPoint) > 20f)
                ctx.MoveTowards(ctx.LastHeardPoint, ctx.MoveSpeed * 0.55f, dt);

            // Sight detection check
            Player p = ctx.World.Player;
            if (p != null && !p.IsDestroyed)
            {
                float d = Vec2.Distance(ctx.Position, p.Position);
                if (d <= ctx.VisionRange && ctx.World.Map.HasLineOfSight(ctx.Position, p.Position, true))
                {
                    ctx.FSM.ChangeState(ctx.CreateChaseOrCombatState());
                }
            }
        }

        public void Exit(BaseEnemy ctx) { }
    }

    public class InvestigateSoundState : IState<BaseEnemy>
    {
        public static readonly InvestigateSoundState Instance = new InvestigateSoundState();
        public string Name { get { return "InvestigateSound"; } }

        public void Enter(BaseEnemy ctx)
        {
            ctx.StateTimer = 4.5f;
        }

        public void Update(BaseEnemy ctx, float dt)
        {
            ctx.StateTimer -= dt;
            ctx.MoveTowards(ctx.LastHeardPoint, ctx.MoveSpeed * 0.85f, dt);

            Player p = ctx.World.Player;
            if (p != null && !p.IsDestroyed)
            {
                float d = Vec2.Distance(ctx.Position, p.Position);
                float sightRange = ctx.VisionRange > 0f ? ctx.VisionRange : 85f;
                if (d <= sightRange && ctx.World.Map.HasLineOfSight(ctx.Position, p.Position, true))
                {
                    ctx.FSM.ChangeState(ctx.CreateChaseOrCombatState());
                    return;
                }
            }

            if (Vec2.Distance(ctx.Position, ctx.LastHeardPoint) < 22f || ctx.StateTimer <= 0f)
                ctx.FSM.ChangeState(PatrolState.Instance);
        }

        public void Exit(BaseEnemy ctx) { }
    }

    public class ChaseState : IState<BaseEnemy>
    {
        public static readonly ChaseState Instance = new ChaseState();
        public string Name { get { return "Chase"; } }

        public void Enter(BaseEnemy ctx)
        {
            ctx.StateTimer = 6.0f;
        }

        public void Update(BaseEnemy ctx, float dt)
        {
            Player p = ctx.World.Player;
            if (p == null || p.IsDestroyed) { ctx.FSM.ChangeState(PatrolState.Instance); return; }

            float d = Vec2.Distance(ctx.Position, p.Position);
            bool los = ctx.World.Map.HasLineOfSight(ctx.Position, p.Position, true);

            if (los)
            {
                ctx.StateTimer = 5.0f;
                ctx.LastHeardPoint = p.Position;
            }
            else
            {
                ctx.StateTimer -= dt;
            }

            if (d <= ctx.AttackRange && los)
            {
                if (ctx.AttackCooldown <= 0f)
                {
                    ctx.AttackCooldown = 0.95f;
                    Vec2 dir = (p.Position - ctx.Position).Normalized();
                    p.TakeDamage(new DamageInfo(ctx.AttackDamage, DamageKind.Melee, dir, ctx));
                    ctx.World.PlaySfx("player_hit", 0.8f);
                }
                return;
            }

            ctx.MoveTowards(los ? p.Position : ctx.LastHeardPoint, ctx.MoveSpeed, dt);

            if (ctx.StateTimer <= 0f)
                ctx.FSM.ChangeState(PatrolState.Instance);
        }

        public void Exit(BaseEnemy ctx) { }
    }

    public class CrawlerAmbushState : IState<BaseEnemy>
    {
        public static readonly CrawlerAmbushState Instance = new CrawlerAmbushState();
        public string Name { get { return "AmbushCeiling"; } }

        public void Enter(BaseEnemy ctx) { }

        public void Update(BaseEnemy ctx, float dt)
        {
            Player p = ctx.World.Player;
            if (p == null || p.IsDestroyed) return;
            float d = Vec2.Distance(ctx.Position, p.Position);
            bool lit = ctx.World.IsPointLitByPlayer(ctx.Position);

            // Jumps from darkness when player gets near
            if (d < 155f && (!lit || d < 85f) && ctx.World.Map.HasLineOfSight(ctx.Position, p.Position, true))
            {
                ctx.FSM.ChangeState(CrawlerLeapState.Instance);
            }
        }

        public void Exit(BaseEnemy ctx) { }
    }

    public class CrawlerLeapState : IState<BaseEnemy>
    {
        public static readonly CrawlerLeapState Instance = new CrawlerLeapState();
        public string Name { get { return "CrawlerLeap"; } }

        public void Enter(BaseEnemy ctx) { ctx.StateTimer = 0f; }

        public void Update(BaseEnemy ctx, float dt)
        {
            Player p = ctx.World.Player;
            if (p == null || p.IsDestroyed) { ctx.FSM.ChangeState(PatrolState.Instance); return; }

            float d = Vec2.Distance(ctx.Position, p.Position);
            ctx.MoveTowards(p.Position, ctx.MoveSpeed * 1.25f, dt);

            if (d <= ctx.AttackRange && ctx.AttackCooldown <= 0f)
            {
                ctx.AttackCooldown = 2.6f;
                Vec2 dir = (p.Position - ctx.Position).Normalized();
                p.TakeDamage(new DamageInfo(ctx.AttackDamage, DamageKind.Melee, dir, ctx));
                if (!p.IsGrabbedByCrawler)
                {
                    p.IsGrabbedByCrawler = true;
                    p.CrawlerGrabTimer = 2.2f;
                    p.GrabbingEntity = ctx;
                    ctx.World.NotifyHud("ПОЛЗУН НА ВАС! Жмите [SPACE] чтобы стряхнуть!", true);
                    ctx.World.PlaySfx("crawler_leap", 0.9f);
                }
                // Bounce away slightly after latch
                ctx.StunDuration = 1.8f;
                ctx.FSM.ChangeState(StunnedState.Instance);
            }
        }

        public void Exit(BaseEnemy ctx) { }
    }

    public class SporeDormantState : IState<BaseEnemy>
    {
        public static readonly SporeDormantState Instance = new SporeDormantState();
        public string Name { get { return "SporeDormant"; } }

        public void Enter(BaseEnemy ctx) { ctx.StateTimer = 0f; }
        public void Update(BaseEnemy ctx, float dt)
        {
            // Trigger burst if player walks right up to it
            Player p = ctx.World.Player;
            if (p != null && Vec2.Distance(ctx.Position, p.Position) < 42f)
            {
                ctx.TakeDamage(new DamageInfo(999f, DamageKind.Spore, Vec2.Zero, ctx));
            }
        }
        public void Exit(BaseEnemy ctx) { }
    }

    public class AcidSpitterCombatState : IState<BaseEnemy>
    {
        public static readonly AcidSpitterCombatState Instance = new AcidSpitterCombatState();
        public string Name { get { return "KiteAndSpit"; } }

        public void Enter(BaseEnemy ctx) { ctx.StateTimer = 6f; }

        public void Update(BaseEnemy ctx, float dt)
        {
            Player p = ctx.World.Player;
            if (p == null || p.IsDestroyed) { ctx.FSM.ChangeState(PatrolState.Instance); return; }

            float d = Vec2.Distance(ctx.Position, p.Position);
            bool los = ctx.World.Map.HasLineOfSight(ctx.Position, p.Position, true);

            if (los) ctx.StateTimer = 5f;
            else ctx.StateTimer -= dt;

            if (los)
            {
                Vec2 dir = (p.Position - ctx.Position).Normalized();
                ctx.FacingAngle = dir.ToAngle();

                if (d < 130f)
                {
                    // Maintain distance (kiting)
                    Vec2 back = ctx.Position - dir * 80f;
                    ctx.MoveTowards(back, ctx.MoveSpeed * 0.9f, dt);
                }
                else if (d > 260f)
                {
                    ctx.MoveTowards(p.Position, ctx.MoveSpeed, dt);
                }

                if (d <= 300f && ctx.AttackCooldown <= 0f)
                {
                    ctx.AttackCooldown = 2.1f;
                    ctx.World.SpawnAcidProjectile(ctx.Position, p.Position);
                    ctx.World.PlaySfx("spit", 0.7f);
                }
            }
            else
            {
                ctx.MoveTowards(ctx.LastHeardPoint, ctx.MoveSpeed, dt);
            }

            if (ctx.StateTimer <= 0f)
                ctx.FSM.ChangeState(PatrolState.Instance);
        }

        public void Exit(BaseEnemy ctx) { }
    }

    public class LurkerStalkState : IState<BaseEnemy>
    {
        public static readonly LurkerStalkState Instance = new LurkerStalkState();
        public string Name { get { return "ShadowStalk"; } }

        public void Enter(BaseEnemy ctx) { ctx.StateTimer = 7f; }

        public void Update(BaseEnemy ctx, float dt)
        {
            Player p = ctx.World.Player;
            if (p == null || p.IsDestroyed) { ctx.FSM.ChangeState(PatrolState.Instance); return; }

            // Aim for blind spot behind player's flashlight
            Vec2 behindPlayer = p.Position - Vec2.FromAngle(p.FacingAngle) * 44f;
            float distToPlayer = Vec2.Distance(ctx.Position, p.Position);

            ctx.MoveTowards(behindPlayer, ctx.MoveSpeed * 1.05f, dt);

            if (distToPlayer < 48f && ctx.AttackCooldown <= 0f)
            {
                // Initiate ambush parry window!
                if (p.LurkerParryWindow <= 0f)
                {
                    p.LurkerParryWindow = 1.10f;
                    p.GrabbingEntity = ctx;
                    ctx.World.NotifyHud("ТЕНЬ СЗАДИ! Жмите [SPACE] или [ЛКМ] для парирования!", true);
                    ctx.World.PlaySfx("lurker_hiss", 0.9f);
                }
                ctx.AttackCooldown = 2.8f;
                ctx.StateTimer = 1.00f;
                ctx.FSM.ChangeState(LurkerStrikePendingState.Instance);
            }
        }

        public void Exit(BaseEnemy ctx) { }
    }

    public class LurkerStrikePendingState : IState<BaseEnemy>
    {
        public static readonly LurkerStrikePendingState Instance = new LurkerStrikePendingState();
        public string Name { get { return "AmbushWindow"; } }

        public void Enter(BaseEnemy ctx) { }

        public void Update(BaseEnemy ctx, float dt)
        {
            ctx.StateTimer -= dt;
            if (ctx.StateTimer <= 0f)
            {
                Player p = ctx.World.Player;
                if (p != null && !p.IsDestroyed && Vec2.Distance(ctx.Position, p.Position) < 75f)
                {
                    p.TakeDamage(new DamageInfo(ctx.AttackDamage, DamageKind.Melee, (p.Position - ctx.Position).Normalized(), ctx));
                    ctx.World.PlaySfx("player_hit", 0.9f);
                }
                ctx.FSM.ChangeState(LurkerStalkState.Instance);
            }
        }

        public void Exit(BaseEnemy ctx) { }
    }

    public class AmalgamChargeState : IState<BaseEnemy>
    {
        public static readonly AmalgamChargeState Instance = new AmalgamChargeState();
        public string Name { get { return "RamCharge"; } }

        public void Enter(BaseEnemy ctx)
        {
            Player p = ctx.World.Player;
            Vec2 dir = p != null ? (p.Position - ctx.Position).Normalized() : Vec2.FromAngle(ctx.FacingAngle);
            ctx.ChargeDirection = dir;
            ctx.FacingAngle = dir.ToAngle();
            ctx.StateTimer = 1.15f; // max charge run duration
            ctx.World.PlaySfx("amalgam_roar", 0.9f);
        }

        public void Update(BaseEnemy ctx, float dt)
        {
            ctx.StateTimer -= dt;
            float speed = ctx.MoveSpeed * 1.95f;
            Vec2 step = ctx.ChargeDirection * speed * dt;
            Vec2 next = ctx.World.Map.MoveWithCollision(ctx.Position, step, ctx.Radius);

            // Hit closed/barricaded door while charging -> heavy slam!
            Vec2 probe = ctx.Position + ctx.ChargeDirection * (ctx.Radius + 18f);
            DoorInteractable door = ctx.World.Map.GetBlockingDoorAtTile((int)(probe.X / FloorMap.TileSize), (int)(probe.Y / FloorMap.TileSize));
            if (door != null)
            {
                door.TakeDamage(new DamageInfo(110f, DamageKind.Collision, ctx.ChargeDirection, ctx));
                ctx.World.PlaySfx(door.IsDestroyed ? "door_break" : "door_hit", 1.0f);
                ctx.StunDuration = 2.1f;
                ctx.FSM.ChangeState(StunnedState.Instance);
                return;
            }

            Player p = ctx.World.Player;
            if (p != null && Vec2.Distance(next, p.Position) <= ctx.Radius + p.Radius + 8f)
            {
                p.TakeDamage(new DamageInfo(ctx.AttackDamage, DamageKind.Collision, ctx.ChargeDirection, ctx));
                ctx.World.PlaySfx("player_hit", 1.0f);
                ctx.StunDuration = 1.4f;
                ctx.FSM.ChangeState(StunnedState.Instance);
                return;
            }

            // Crashed into a wall! Stunned -> exposes back weakspot!
            if (Vec2.Distance(next, ctx.Position) < speed * dt * 0.25f)
            {
                ctx.World.EmitEnemyStepNoise(ctx.Position, 300f, true);
                ctx.World.NotifyHud("ШТАБЕЛЬ врезался в стену — спина открыта!", false);
                ctx.StunDuration = 2.4f;
                ctx.FSM.ChangeState(StunnedState.Instance);
                return;
            }

            ctx.Position = next;
            if (ctx.StateTimer <= 0f)
                ctx.FSM.ChangeState(ChaseState.Instance);
        }

        public void Exit(BaseEnemy ctx) { }
    }

    public class AmalgamApproachState : IState<BaseEnemy>
    {
        public static readonly AmalgamApproachState Instance = new AmalgamApproachState();
        public string Name { get { return "HeavyApproach"; } }

        public void Enter(BaseEnemy ctx) { ctx.StateTimer = 5f; }

        public void Update(BaseEnemy ctx, float dt)
        {
            Player p = ctx.World.Player;
            if (p == null || p.IsDestroyed) { ctx.FSM.ChangeState(PatrolState.Instance); return; }

            float d = Vec2.Distance(ctx.Position, p.Position);
            bool los = ctx.World.Map.HasLineOfSight(ctx.Position, p.Position, false);

            if (los && d > 85f && d < 250f && ctx.AttackCooldown <= 0f)
            {
                ctx.AttackCooldown = 3.2f;
                ctx.FSM.ChangeState(AmalgamChargeState.Instance);
                return;
            }

            if (d <= ctx.AttackRange && ctx.AttackCooldown <= 0f)
            {
                ctx.AttackCooldown = 1.3f;
                p.TakeDamage(new DamageInfo(ctx.AttackDamage, DamageKind.Melee, (p.Position - ctx.Position).Normalized(), ctx));
                ctx.World.PlaySfx("player_hit", 0.9f);
                return;
            }

            ctx.MoveTowards(p.Position, ctx.MoveSpeed, dt);
        }

        public void Exit(BaseEnemy ctx) { }
    }

    public class SirenCombatState : IState<BaseEnemy>
    {
        public static readonly SirenCombatState Instance = new SirenCombatState();
        public string Name { get { return "SirenPsychic"; } }

        public void Enter(BaseEnemy ctx) { ctx.StateTimer = 4.5f; }

        public void Update(BaseEnemy ctx, float dt)
        {
            Player p = ctx.World.Player;
            if (p == null || p.IsDestroyed) { ctx.FSM.ChangeState(PatrolState.Instance); return; }

            float d = Vec2.Distance(ctx.Position, p.Position);
            if (d > 140f)
                ctx.MoveTowards(p.Position, ctx.MoveSpeed, dt);

            ctx.StateTimer -= dt;
            if (ctx.StateTimer <= 0f && d < 360f)
            {
                ctx.StateTimer = 7.5f;
                ctx.World.TriggerSirenEmpAndSummon(ctx.Position);
            }

            if (d <= ctx.AttackRange && ctx.AttackCooldown <= 0f)
            {
                ctx.AttackCooldown = 1.2f;
                p.TakeDamage(new DamageInfo(ctx.AttackDamage, DamageKind.Melee, (p.Position - ctx.Position).Normalized(), ctx));
            }
        }

        public void Exit(BaseEnemy ctx) { }
    }

    public class HoundFlankState : IState<BaseEnemy>
    {
        public static readonly HoundFlankState Instance = new HoundFlankState();
        public string Name { get { return "HoundRush"; } }

        public void Enter(BaseEnemy ctx) { ctx.StateTimer = 6f; }

        public void Update(BaseEnemy ctx, float dt)
        {
            Player p = ctx.World.Player;
            if (p == null || p.IsDestroyed) { ctx.FSM.ChangeState(PatrolState.Instance); return; }

            float d = Vec2.Distance(ctx.Position, p.Position);
            // Circle slightly around target when approaching
            Vec2 toP = (p.Position - ctx.Position).Normalized();
            Vec2 tangent = new Vec2(-toP.Y, toP.X);
            Vec2 goal = d > 95f ? (p.Position + tangent * 45f) : p.Position;
            ctx.MoveTowards(goal, ctx.MoveSpeed, dt);

            if (d <= ctx.AttackRange && ctx.AttackCooldown <= 0f)
            {
                ctx.AttackCooldown = 0.78f;
                p.TakeDamage(new DamageInfo(ctx.AttackDamage, DamageKind.Melee, toP, ctx));
                ctx.World.PlaySfx("player_hit", 0.75f);
            }
        }

        public void Exit(BaseEnemy ctx) { }
    }

    public class SwarmDrainState : IState<BaseEnemy>
    {
        public static readonly SwarmDrainState Instance = new SwarmDrainState();
        public string Name { get { return "SwarmFeed"; } }

        public void Enter(BaseEnemy ctx) { ctx.StateTimer = 5f; }

        public void Update(BaseEnemy ctx, float dt)
        {
            Player p = ctx.World.Player;
            if (p == null || p.IsDestroyed) { ctx.FSM.ChangeState(PatrolState.Instance); return; }

            ctx.MoveTowards(p.Position, ctx.MoveSpeed, dt);
            float d = Vec2.Distance(ctx.Position, p.Position);
            if (d <= ctx.AttackRange && ctx.AttackCooldown <= 0f)
            {
                ctx.AttackCooldown = 0.65f;
                p.BatteryRemaining = System.Math.Max(0f, p.BatteryRemaining - 18f);
                p.Stamina = System.Math.Max(0f, p.Stamina - 20f);
                p.TakeDamage(new DamageInfo(ctx.AttackDamage, DamageKind.Melee, (p.Position - ctx.Position).Normalized(), ctx));
                ctx.World.NotifyHud("СПОРОВЫЙ РОЙ высасывает батарею фонаря!", true);
            }
        }

        public void Exit(BaseEnemy ctx) { }
    }

    public class MimicDisguisedState : IState<BaseEnemy>
    {
        public static readonly MimicDisguisedState Instance = new MimicDisguisedState();
        public string Name { get { return "CrateMimicry"; } }

        public void Enter(BaseEnemy ctx) { }

        public void Update(BaseEnemy ctx, float dt)
        {
            Player p = ctx.World.Player;
            if (p == null || p.IsDestroyed) return;
            float d = Vec2.Distance(ctx.Position, p.Position);
            if (d < 82f && ctx.World.Map.HasLineOfSight(ctx.Position, p.Position, true))
            {
                ctx.World.NotifyHud("ЗАСАДА! Ящик оказался Мимиком!", true);
                ctx.World.PlaySfx("lurker_hiss", 0.9f);
                ctx.FSM.ChangeState(ChaseState.Instance);
            }
        }

        public void Exit(BaseEnemy ctx) { }
    }

    public class OverlordBossState : IState<BaseEnemy>
    {
        public static readonly OverlordBossState Instance = new OverlordBossState();
        public string Name { get { return "OverlordSiege"; } }

        public void Enter(BaseEnemy ctx) { ctx.StateTimer = 3.0f; }

        public void Update(BaseEnemy ctx, float dt)
        {
            Player p = ctx.World.Player;
            if (p == null || p.IsDestroyed) { ctx.FSM.ChangeState(PatrolState.Instance); return; }

            float d = Vec2.Distance(ctx.Position, p.Position);
            bool los = ctx.World.Map.HasLineOfSight(ctx.Position, p.Position, false);

            if (d > 140f)
                ctx.MoveTowards(p.Position, ctx.MoveSpeed, dt);

            if (los && d < 380f && ctx.AttackCooldown <= 0f)
            {
                ctx.AttackCooldown = 2.1f;
                Vec2 baseDir = (p.Position - ctx.Position).Normalized();
                float baseAng = baseDir.ToAngle();
                for (int s = -1; s <= 1; s++)
                {
                    Vec2 spreadTarget = ctx.Position + Vec2.FromAngle(baseAng + s * 0.22f) * 200f;
                    ctx.World.SpawnAcidProjectile(ctx.Position, spreadTarget);
                }
                ctx.World.PlaySfx("spit", 0.9f);
            }

            ctx.StateTimer -= dt;
            if (ctx.StateTimer <= 0f && d < 420f)
            {
                ctx.StateTimer = 8.0f;
                ctx.World.SpawnOverlordAdds(ctx.Position);
            }
        }

        public void Exit(BaseEnemy ctx) { }
    }

    public class StunnedState : IState<BaseEnemy>
    {
        public static readonly StunnedState Instance = new StunnedState();
        public string Name { get { return "Stunned"; } }

        public void Enter(BaseEnemy ctx)
        {
            ctx.StateTimer = ctx.StunDuration > 0f ? ctx.StunDuration : 1.5f;
        }

        public void Update(BaseEnemy ctx, float dt)
        {
            ctx.StateTimer -= dt;
            if (ctx.StateTimer <= 0f)
            {
                ctx.StunDuration = 0f;
                ctx.FSM.ChangeState(ctx.CreateChaseOrCombatState());
            }
        }

        public void Exit(BaseEnemy ctx) { }
    }

    public class FleeLightState : IState<BaseEnemy>
    {
        public static readonly FleeLightState Instance = new FleeLightState();
        public string Name { get { return "FleeLight"; } }

        public void Enter(BaseEnemy ctx) { ctx.StateTimer = 1.8f; }

        public void Update(BaseEnemy ctx, float dt)
        {
            ctx.StateTimer -= dt;
            Player p = ctx.World.Player;
            if (p != null)
            {
                Vec2 away = (ctx.Position - p.Position).Normalized();
                ctx.MoveTowards(ctx.Position + away * 160f, ctx.MoveSpeed * 1.25f, dt);
            }
            if (ctx.StateTimer <= 0f)
                ctx.FSM.ChangeState(PatrolState.Instance);
        }

        public void Exit(BaseEnemy ctx) { }
    }
}
