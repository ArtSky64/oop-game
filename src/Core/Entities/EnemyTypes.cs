using System;
using System.Collections.Generic;
using SubZeroProtocol.Core.Interfaces;
using SubZeroProtocol.Core.Math;
using SubZeroProtocol.Core.Patterns;

namespace SubZeroProtocol.Core.Entities
{
    /// <summary>
    /// Weak 1: Shambler (Ветошник) — blind fungal zombie; ignores flashlight, hunts sounds, 2 shots to kill.
    /// </summary>
    public class ShamblerEnemy : BaseEnemy, INoiseListener
    {
        public float HearingMultiplier { get { return 1.15f; } }

        public ShamblerEnemy(Vec2 pos)
            : base(pos, 13f, EnemyTier.Weak, EnemyKind.Shambler, "Ветошник", 50f)
        {
            MoveSpeed = 68f;
            AttackDamage = 18f;
            AttackRange = 30f;
            VisionRange = 55f; // nearly blind
            CanBreakDoors = true;
        }

        protected override IState<BaseEnemy> CreateInitialState() { return PatrolState.Instance; }
        public override IState<BaseEnemy> CreateChaseOrCombatState() { return ChaseState.Instance; }
        public override string DescribeImplementedInterfaces() { return "IDamageable | INoiseListener"; }

        public void OnNoiseHeard(Vec2 origin, float radius, float loudness, bool isQuietStep)
        {
            if (isQuietStep) return;
            LastHeardPoint = origin;
            HasHeardTarget = true;
            if (!(FSM.CurrentState is StunnedState))
                FSM.ChangeState(InvestigateSoundState.Instance);
        }
    }

    /// <summary>
    /// Weak 2: Crawler (Ползун) — leaps from darkness, latches onto player until shaken off with Space.
    /// </summary>
    public class CrawlerEnemy : BaseEnemy, INoiseListener
    {
        public float HearingMultiplier { get { return 1.0f; } }

        public CrawlerEnemy(Vec2 pos)
            : base(pos, 11f, EnemyTier.Weak, EnemyKind.Crawler, "Ползун", 35f)
        {
            MoveSpeed = 102f;
            AttackDamage = 12f;
            AttackRange = 28f;
            VisionRange = 165f;
            CanBreakDoors = false;
        }

        protected override IState<BaseEnemy> CreateInitialState() { return CrawlerAmbushState.Instance; }
        public override IState<BaseEnemy> CreateChaseOrCombatState() { return CrawlerLeapState.Instance; }
        public override string DescribeImplementedInterfaces() { return "IDamageable | INoiseListener"; }

        public void OnNoiseHeard(Vec2 origin, float radius, float loudness, bool isQuietStep)
        {
            if (loudness < 0.7f) return;
            LastHeardPoint = origin;
            if (FSM.CurrentState == CrawlerAmbushState.Instance)
                FSM.ChangeState(CrawlerLeapState.Instance);
        }
    }

    /// <summary>
    /// Weak 3: Spore Cyst (Споровик-Мина) — static wall growth (does not move or fear light).
    /// Bursts in toxic spore cloud on loud noise, draining gas filter.
    /// </summary>
    public class SporeCystEnemy : BaseEnemy, INoiseListener
    {
        public float HearingMultiplier { get { return 0.75f; } }

        public SporeCystEnemy(Vec2 pos)
            : base(pos, 14f, EnemyTier.Weak, EnemyKind.SporeCyst, "Споровик-Мина", 25f)
        {
            MoveSpeed = 0f;
            AttackDamage = 0f;
            AttackRange = 0f;
            VisionRange = 0f;
            CanBreakDoors = false;
            IsVisibleInDarkness = true; // faint glowing pustule
        }

        protected override IState<BaseEnemy> CreateInitialState() { return SporeDormantState.Instance; }
        public override IState<BaseEnemy> CreateChaseOrCombatState() { return SporeDormantState.Instance; }
        public override string DescribeImplementedInterfaces() { return "IDamageable | INoiseListener (Static)"; }

        public void OnNoiseHeard(Vec2 origin, float radius, float loudness, bool isQuietStep)
        {
            if (isQuietStep || loudness < 0.85f) return;
            if (Vec2.Distance(Position, origin) < 165f)
                TakeDamage(new DamageInfo(999f, DamageKind.Spore, Vec2.Zero, this));
        }

        protected override void OnDeath()
        {
            if (World != null)
            {
                World.SpawnSporeCloud(Position, 115f, 55f);
                World.PlaySfx("spore_burst", 0.85f);
            }
        }
    }

    /// <summary>
    /// Medium 1: Acid Spitter (Плевун) — keeps distance, spits slowing acid puddles,
    /// stunned for 1.5s when exposed to direct flashlight beam.
    /// </summary>
    public class AcidSpitterEnemy : BaseEnemy, INoiseListener, ILightSensitive
    {
        public float HearingMultiplier { get { return 1.0f; } }

        public AcidSpitterEnemy(Vec2 pos)
            : base(pos, 14f, EnemyTier.Medium, EnemyKind.AcidSpitter, "Плевун", 75f)
        {
            MoveSpeed = 80f;
            AttackDamage = 15f;
            AttackRange = 270f;
            VisionRange = 230f;
            CanBreakDoors = false;
        }

        protected override IState<BaseEnemy> CreateInitialState() { return PatrolState.Instance; }
        public override IState<BaseEnemy> CreateChaseOrCombatState() { return AcidSpitterCombatState.Instance; }
        public override string DescribeImplementedInterfaces() { return "IDamageable | INoiseListener | ILightSensitive"; }

        public void OnNoiseHeard(Vec2 origin, float radius, float loudness, bool isQuietStep)
        {
            if (isQuietStep) return;
            LastHeardPoint = origin;
            HasHeardTarget = true;
            if (FSM.CurrentState == PatrolState.Instance)
                FSM.ChangeState(InvestigateSoundState.Instance);
        }

        public void OnDirectLightExposure(float dt, float intensity, bool isFlareOrStrobe)
        {
            if (FSM.CurrentState is StunnedState) return;
            LightExposureAccum += dt * intensity;
            if (LightExposureAccum >= 0.45f || isFlareOrStrobe)
            {
                LightExposureAccum = 0f;
                StunDuration = 1.5f;
                FSM.ChangeState(StunnedState.Instance);
                if (World != null) World.SpawnHitParticles(Position, -256, 8);
            }
        }
    }

    /// <summary>
    /// Medium 2: Shadow Lurker (Теневой Ловец) — invisible outside direct light, flanks behind player's beam.
    /// Flees bright light/flares; triggers parry window before striking from behind.
    /// </summary>
    public class LurkerEnemy : BaseEnemy, INoiseListener, ILightSensitive
    {
        public float HearingMultiplier { get { return 1.25f; } }

        public LurkerEnemy(Vec2 pos)
            : base(pos, 12f, EnemyTier.Medium, EnemyKind.Lurker, "Теневой Ловец", 70f)
        {
            MoveSpeed = 100f;
            AttackDamage = 26f;
            AttackRange = 42f;
            VisionRange = 240f;
            CanBreakDoors = false;
        }

        protected override IState<BaseEnemy> CreateInitialState() { return PatrolState.Instance; }
        public override IState<BaseEnemy> CreateChaseOrCombatState() { return LurkerStalkState.Instance; }
        public override string DescribeImplementedInterfaces() { return "IDamageable | INoiseListener | ILightSensitive"; }

        public void OnNoiseHeard(Vec2 origin, float radius, float loudness, bool isQuietStep)
        {
            LastHeardPoint = origin;
            HasHeardTarget = true;
            if (FSM.CurrentState == PatrolState.Instance)
                FSM.ChangeState(LurkerStalkState.Instance);
        }

        public void OnDirectLightExposure(float dt, float intensity, bool isFlareOrStrobe)
        {
            LightExposureAccum += dt * intensity;
            if (isFlareOrStrobe || LightExposureAccum >= 0.55f)
            {
                LightExposureAccum = 0f;
                FSM.ChangeState(FleeLightState.Instance);
            }
        }
    }

    /// <summary>
    /// Elite 1: The Amalgam (Штабель) — massive armored flesh mass. Deaf to quiet steps,
    /// charges through doors/barricades, stunned on wall impact exposing back spore weakspot (2.5x dmg) & weak to explosives.
    /// </summary>
    public class AmalgamEnemy : BaseEnemy, INoiseListener
    {
        public float HearingMultiplier { get { return 1.1f; } }

        public AmalgamEnemy(Vec2 pos)
            : base(pos, 20f, EnemyTier.Elite, EnemyKind.Amalgam, "Штабель", 240f)
        {
            MoveSpeed = 64f;
            AttackDamage = 32f;
            AttackRange = 40f;
            VisionRange = 195f;
            CanBreakDoors = true;
        }

        protected override IState<BaseEnemy> CreateInitialState() { return PatrolState.Instance; }
        public override IState<BaseEnemy> CreateChaseOrCombatState() { return AmalgamApproachState.Instance; }
        public override string DescribeImplementedInterfaces() { return "IDamageable | INoiseListener"; }

        public void OnNoiseHeard(Vec2 origin, float radius, float loudness, bool isQuietStep)
        {
            // Explicitly deaf to quiet steps!
            if (isQuietStep || loudness < 0.65f) return;
            LastHeardPoint = origin;
            HasHeardTarget = true;
            if (FSM.CurrentState == PatrolState.Instance)
                FSM.ChangeState(AmalgamApproachState.Instance);
        }

        protected override float ModifyIncomingDamage(DamageInfo damage)
        {
            if (damage.Kind == DamageKind.Explosive)
                return damage.Amount * 2.2f;

            // Check if hit from behind (dot > 0 means bullet travels same direction enemy faces -> hits back!)
            Vec2 enemyForward = Vec2.FromAngle(FacingAngle);
            float backDot = Vec2.Dot(damage.HitDirection.Normalized(), enemyForward);
            if (backDot > 0.35f || FSM.CurrentState == StunnedState.Instance)
                return damage.Amount * 2.4f;

            // Armored front plating halves normal bullet damage
            return damage.Amount * 0.45f;
        }
    }

    /// <summary>
    /// Elite 2: Mycelial Siren (Мицелиальный Страж) — guards shafts/reactor, emits EMP shriek
    /// disabling flashlight & radar while summoning waves; weak when lured into bright light/flares.
    /// </summary>
    public class SirenEnemy : BaseEnemy, INoiseListener, ILightSensitive
    {
        public float HearingMultiplier { get { return 1.3f; } }
        private bool _lightVulnerable;

        public SirenEnemy(Vec2 pos)
            : base(pos, 17f, EnemyTier.Elite, EnemyKind.Siren, "Мицелиальный Страж", 170f)
        {
            MoveSpeed = 66f;
            AttackDamage = 22f;
            AttackRange = 36f;
            VisionRange = 220f;
            CanBreakDoors = true;
            IsVisibleInDarkness = true;
        }

        protected override IState<BaseEnemy> CreateInitialState() { return PatrolState.Instance; }
        public override IState<BaseEnemy> CreateChaseOrCombatState() { return SirenCombatState.Instance; }
        public override string DescribeImplementedInterfaces() { return "IDamageable | INoiseListener | ILightSensitive"; }

        public void OnNoiseHeard(Vec2 origin, float radius, float loudness, bool isQuietStep)
        {
            if (isQuietStep) return;
            LastHeardPoint = origin;
            if (FSM.CurrentState == PatrolState.Instance)
                FSM.ChangeState(SirenCombatState.Instance);
        }

        public void OnDirectLightExposure(float dt, float intensity, bool isFlareOrStrobe)
        {
            _lightVulnerable = true;
            if (isFlareOrStrobe)
            {
                LightExposureAccum += dt;
                if (LightExposureAccum > 0.8f && !(FSM.CurrentState is StunnedState))
                {
                    LightExposureAccum = 0f;
                    StunDuration = 1.6f;
                    FSM.ChangeState(StunnedState.Instance);
                }
            }
        }

        protected override float ModifyIncomingDamage(DamageInfo damage)
        {
            bool litNow = _lightVulnerable || (World != null && (World.IsPointInFlareOrStrobe(Position) || World.IsPointLitByPlayer(Position)));
            _lightVulnerable = false;
            return litNow ? damage.Amount * 1.6f : damage.Amount * 0.55f;
        }
    }

    /// <summary>
    /// Weak/Med 8: Stalker Hound (Гончая-Мицелид) — agile flanking hunter, scared off by flares.
    /// </summary>
    public class StalkerHoundEnemy : BaseEnemy, INoiseListener, ILightSensitive
    {
        public float HearingMultiplier { get { return 1.35f; } }

        public StalkerHoundEnemy(Vec2 pos)
            : base(pos, 12f, EnemyTier.Weak, EnemyKind.StalkerHound, "Гончая-Мицелид", 48f)
        {
            MoveSpeed = 112f;
            AttackDamage = 14f;
            AttackRange = 30f;
            VisionRange = 205f;
            CanBreakDoors = false;
        }

        protected override IState<BaseEnemy> CreateInitialState() { return PatrolState.Instance; }
        public override IState<BaseEnemy> CreateChaseOrCombatState() { return HoundFlankState.Instance; }
        public override string DescribeImplementedInterfaces() { return "IDamageable | INoiseListener | ILightSensitive"; }

        public void OnNoiseHeard(Vec2 origin, float radius, float loudness, bool isQuietStep)
        {
            if (isQuietStep) return;
            LastHeardPoint = origin;
            if (FSM.CurrentState == PatrolState.Instance)
                FSM.ChangeState(InvestigateSoundState.Instance);
        }

        public void OnDirectLightExposure(float dt, float intensity, bool isFlareOrStrobe)
        {
            if (isFlareOrStrobe)
                FSM.ChangeState(FleeLightState.Instance);
        }
    }

    /// <summary>
    /// Medium 9: Bloater (Гнойник) — swollen acid/spore carrier that explodes violently on death.
    /// </summary>
    public class BloaterEnemy : BaseEnemy, INoiseListener
    {
        public float HearingMultiplier { get { return 1.0f; } }

        public BloaterEnemy(Vec2 pos)
            : base(pos, 17f, EnemyTier.Medium, EnemyKind.Bloater, "Гнойник", 110f)
        {
            MoveSpeed = 56f;
            AttackDamage = 20f;
            AttackRange = 36f;
            VisionRange = 175f;
            CanBreakDoors = true;
            IsVisibleInDarkness = true;
        }

        protected override IState<BaseEnemy> CreateInitialState() { return PatrolState.Instance; }
        public override IState<BaseEnemy> CreateChaseOrCombatState() { return ChaseState.Instance; }
        public override string DescribeImplementedInterfaces() { return "IDamageable | INoiseListener (Volatile)"; }

        public void OnNoiseHeard(Vec2 origin, float radius, float loudness, bool isQuietStep)
        {
            if (isQuietStep) return;
            LastHeardPoint = origin;
            if (FSM.CurrentState == PatrolState.Instance)
                FSM.ChangeState(InvestigateSoundState.Instance);
        }

        protected override void OnDeath()
        {
            if (World != null)
            {
                World.SpawnBloaterBlast(Position);
                World.PlaySfx("spore_burst", 1.0f);
            }
        }
    }

    /// <summary>
    /// Weak 10: Parasite Swarm (Споровый Рой) — fast bio-cluster that drains flashlight battery & stamina.
    /// </summary>
    public class ParasiteSwarmEnemy : BaseEnemy, INoiseListener
    {
        public float HearingMultiplier { get { return 1.1f; } }

        public ParasiteSwarmEnemy(Vec2 pos)
            : base(pos, 11f, EnemyTier.Weak, EnemyKind.ParasiteSwarm, "Споровый Рой", 32f)
        {
            MoveSpeed = 108f;
            AttackDamage = 8f;
            AttackRange = 28f;
            VisionRange = 185f;
            CanBreakDoors = false;
        }

        protected override IState<BaseEnemy> CreateInitialState() { return PatrolState.Instance; }
        public override IState<BaseEnemy> CreateChaseOrCombatState() { return SwarmDrainState.Instance; }
        public override string DescribeImplementedInterfaces() { return "IDamageable | INoiseListener"; }

        public void OnNoiseHeard(Vec2 origin, float radius, float loudness, bool isQuietStep)
        {
            if (isQuietStep) return;
            LastHeardPoint = origin;
            if (FSM.CurrentState == PatrolState.Instance)
                FSM.ChangeState(SwarmDrainState.Instance);
        }
    }

    /// <summary>
    /// Medium 11: Mimic Crate (Мимик-Контейнер) — disguises as a supply box; exposed & stunned by flashlight!
    /// </summary>
    public class MimicCrateEnemy : BaseEnemy, ILightSensitive
    {
        public MimicCrateEnemy(Vec2 pos)
            : base(pos, 15f, EnemyTier.Medium, EnemyKind.MimicCrate, "Мимик-Контейнер", 85f)
        {
            MoveSpeed = 88f;
            AttackDamage = 22f;
            AttackRange = 34f;
            VisionRange = 105f;
            CanBreakDoors = false;
            IsVisibleInDarkness = true;
        }

        protected override IState<BaseEnemy> CreateInitialState() { return MimicDisguisedState.Instance; }
        public override IState<BaseEnemy> CreateChaseOrCombatState() { return ChaseState.Instance; }
        public override string DescribeImplementedInterfaces() { return "IDamageable | ILightSensitive (Ambush)"; }

        public void OnDirectLightExposure(float dt, float intensity, bool isFlareOrStrobe)
        {
            if (FSM.CurrentState == MimicDisguisedState.Instance)
            {
                LightExposureAccum += dt * intensity;
                if (LightExposureAccum >= 0.55f || isFlareOrStrobe)
                {
                    LightExposureAccum = 0f;
                    StunDuration = 1.4f;
                    FSM.ChangeState(StunnedState.Instance);
                    if (World != null) World.NotifyHud("Фонарь раскрыл Мимика!", false);
                }
            }
        }
    }

    /// <summary>
    /// Elite Boss 12: Mycelium Overlord (Архитектор Мицелия) — Floor 3 boss firing 3-way barrages & summoning swarms.
    /// </summary>
    public class OverlordEnemy : BaseEnemy, INoiseListener
    {
        public float HearingMultiplier { get { return 1.4f; } }

        public OverlordEnemy(Vec2 pos)
            : base(pos, 22f, EnemyTier.Elite, EnemyKind.Overlord, "Архитектор Мицелия", 340f)
        {
            MoveSpeed = 52f;
            AttackDamage = 28f;
            AttackRange = 380f;
            VisionRange = 270f;
            CanBreakDoors = true;
            IsVisibleInDarkness = true;
        }

        protected override IState<BaseEnemy> CreateInitialState() { return PatrolState.Instance; }
        public override IState<BaseEnemy> CreateChaseOrCombatState() { return OverlordBossState.Instance; }
        public override string DescribeImplementedInterfaces() { return "IDamageable | INoiseListener (Boss)"; }

        public void OnNoiseHeard(Vec2 origin, float radius, float loudness, bool isQuietStep)
        {
            LastHeardPoint = origin;
            if (FSM.CurrentState == PatrolState.Instance)
                FSM.ChangeState(OverlordBossState.Instance);
        }

        protected override void OnDeath()
        {
            if (World != null)
            {
                World.SpawnSporeCloud(Position, 120f, 35f);
                World.Player.RaidInventory.Add(Items.ItemId.IlyinDisk, 1);
                World.Player.RaidInventory.Add(Items.ItemId.SporeCapsule, 1);
                World.NotifyHud("АРХИТЕКТОР ПОВЕРЖЕН! Получен Диск Ильина и Споровая капсула!", true);
            }
        }
    }

    public class BestiaryEntry
    {
        public EnemyKind Kind;
        public string Name;
        public string Tier;
        public string Behavior;
        public string Counter;
        public BestiaryEntry(EnemyKind kind, string name, string tier, string behavior, string counter)
        {
            Kind = kind; Name = name; Tier = tier; Behavior = behavior; Counter = counter;
        }
    }

    public static class BestiaryCatalog
    {
        public static readonly BestiaryEntry[] Entries = new BestiaryEntry[]
        {
            new BestiaryEntry(EnemyKind.Shambler, "Ветошник", "Weak", "Слепой зомби-мицелий, идёт на громкий шум.", "Тихий шаг [Ctrl] или 2 выстрела."),
            new BestiaryEntry(EnemyKind.Crawler, "Ползун", "Weak", "Прыгает из тьмы и цепляется за костюм.", "Сбросить [Space], светить вперёд."),
            new BestiaryEntry(EnemyKind.SporeCyst, "Споровик-Мина", "Weak", "Нарост на стене, взрывается от шума, жжёт фильтр.", "Уничтожить издалека."),
            new BestiaryEntry(EnemyKind.StalkerHound, "Гончая-Мицелид", "Weak", "Быстрый фланговый охотник на звук.", "Отпугивается фальшфейером [Q]."),
            new BestiaryEntry(EnemyKind.ParasiteSwarm, "Споровый Рой", "Weak", "Сбивает заряд фонаря и выносливость.", "Дробовик или граната."),
            new BestiaryEntry(EnemyKind.AcidSpitter, "Плевун", "Medium", "Держит дистанцию, заливает пол замедляющей кислотой.", "Ослепить прямым лучом фонаря."),
            new BestiaryEntry(EnemyKind.Lurker, "Теневой Ловец", "Medium", "Невидим во тьме, заходит за спину.", "Отбить [Space/ЛКМ] или подсветить."),
            new BestiaryEntry(EnemyKind.Bloater, "Гнойник", "Medium", "Взрывается кислотным облаком при смерти.", "Убивать с дистанции; цепляет других мобов."),
            new BestiaryEntry(EnemyKind.MimicCrate, "Мимик-Контейнер", "Medium", "Притворяется ящиком снабжения до сближения.", "Проверить лучом фонаря — оглушается."),
            new BestiaryEntry(EnemyKind.Amalgam, "Штабель", "Elite", "Глух к тихим шагам. Таранит и ломает двери.", "Заставить врезаться в стену -> бить в спину или гранатой."),
            new BestiaryEntry(EnemyKind.Siren, "Мицелиальный Страж", "Elite", "ЭМИ-криком гасит фонарь и PDC-радар.", "Выманить на фальшфейер — урон x1.6."),
            new BestiaryEntry(EnemyKind.Overlord, "Архитектор Мицелия", "Boss", "Босс 3 этажа: залпы спор и призыв роя.", "Дробовик/Автомат + гранаты. Дропает Диск Ильина.")
        };
    }
}
