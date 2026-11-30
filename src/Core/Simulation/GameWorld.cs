using System;
using System.Collections.Generic;
using SubZeroProtocol.Core.Entities;
using SubZeroProtocol.Core.Interfaces;
using SubZeroProtocol.Core.Items;
using SubZeroProtocol.Core.Math;
using SubZeroProtocol.Core.Patterns;
using SubZeroProtocol.Core.World;

namespace SubZeroProtocol.Core.Simulation
{
    public enum RaidOutcome
    {
        Active,
        Extracted,
        DeadHp,
        DeadAsphyxiation
    }

    public struct RadarBlip
    {
        public Vec2 Direction;
        public float Distance;
        public float Intensity;
        public float Remaining;
        public bool IsElite;
    }

    public struct FloorDecal
    {
        public Vec2 Position;
        public float Radius;
        public int ColorArgb;
        public float Angle;
    }

    public class FloorRuntimeData
    {
        public FloorMap Map;
        public List<BaseEnemy> Enemies = new List<BaseEnemy>();
        public List<FloorDecal> Decals = new List<FloorDecal>();
    }

    /// <summary>
    /// Core simulation engine decoupled from UI/Rendering.
    /// Coordinates ObjectPools, Observer EventBus, Floor persistence, Darkwood light checks,
    /// hazard rooms, door barricading, vertical elevator travel, and 15s extraction holdout.
    /// </summary>
    public class GameWorld : IEnemyWorldContext
    {
        public const float FlashlightMaxDist = 340f;
        public const float FlashlightHalfAngleRad = 0.66f; // ~38 deg half-angle

        private readonly Dictionary<int, FloorRuntimeData> _floors = new Dictionary<int, FloorRuntimeData>();
        private readonly FloorGenerator _generator;

        public GameEventBus EventBus { get; private set; }
        public Random Rng { get; private set; }
        public Player Player { get; private set; }
        public int CurrentFloorNumber { get; private set; }
        public FloorMap Map { get { return _floors[CurrentFloorNumber].Map; } }
        public List<BaseEnemy> Enemies { get { return _floors[CurrentFloorNumber].Enemies; } }
        public List<FloorDecal> Decals { get { return _floors[CurrentFloorNumber].Decals; } }
        public float MoveAnimTime { get; private set; }
        public bool PlayerMoving { get; private set; }

        // Object Pools (Zero GC churn during intense combat!)
        public ObjectPool<Projectile> ProjectilePool { get; private set; }
        public ObjectPool<AcidPuddle> AcidPuddlePool { get; private set; }
        public ObjectPool<FlareEntity> FlarePool { get; private set; }
        public ObjectPool<GrenadeEntity> GrenadePool { get; private set; }
        public ObjectPool<NoisePulse> NoisePulsePool { get; private set; }
        public ObjectPool<ParticleEffect> ParticlePool { get; private set; }
        public ObjectPool<FloatingText> FloatingTextPool { get; private set; }

        public List<RadarBlip> RadarBlips { get; private set; }
        public Dictionary<EnemyKind, int> RaidKillsByKind { get; private set; }
        public string ActiveHudMessage { get; private set; }
        public float ActiveHudMessageTimer { get; private set; }
        public bool ActiveHudMessageIsAlert { get; private set; }

        // Extraction holdout state
        public bool ExtractionInProgress { get; private set; }
        public float ExtractionTimer { get; private set; }
        public bool ExtractionLiftReady { get; private set; }
        private float _extractionWaveCooldown;
        private int _extractionWavesSpawned;

        public RaidOutcome Outcome { get; private set; }
        public float RaidElapsedTime { get; private set; }
        public int KillsCount { get; private set; }
        public int MaxFloorReached { get; private set; }
        public bool HardcoreMode { get; private set; }
        public bool IsHubMode { get; private set; }
        public Action<HubStationKind> OnHubStationTriggered;

        public GameWorld(Inventory raidStartLoadout, int seed)
            : this(raidStartLoadout, seed, null, false, false) { }

        public GameWorld(Inventory raidStartLoadout, int seed, IList<WeaponId> unlockedWeapons, bool hardcore)
            : this(raidStartLoadout, seed, unlockedWeapons, hardcore, false) { }

        public GameWorld(Inventory raidStartLoadout, int seed, IList<WeaponId> unlockedWeapons, bool hardcore, bool hubMode)
        {
            Rng = new Random(seed);
            HardcoreMode = hardcore;
            IsHubMode = hubMode;
            _generator = new FloorGenerator(seed);
            EventBus = new GameEventBus();

            ProjectilePool = new ObjectPool<Projectile>(() => new Projectile(), 40);
            AcidPuddlePool = new ObjectPool<AcidPuddle>(() => new AcidPuddle(), 16);
            FlarePool = new ObjectPool<FlareEntity>(() => new FlareEntity(), 8);
            GrenadePool = new ObjectPool<GrenadeEntity>(() => new GrenadeEntity(), 6);
            NoisePulsePool = new ObjectPool<NoisePulse>(() => new NoisePulse(), 24);
            ParticlePool = new ObjectPool<ParticleEffect>(() => new ParticleEffect(), 96);
            FloatingTextPool = new ObjectPool<FloatingText>(() => new FloatingText(), 24);

            RadarBlips = new List<RadarBlip>();
            RaidKillsByKind = new Dictionary<EnemyKind, int>();

            EventBus.Subscribe<HudMessageEvent>(e =>
            {
                ActiveHudMessage = e.Text;
                ActiveHudMessageTimer = e.Duration;
                ActiveHudMessageIsAlert = e.IsAlert;
            });

            EventBus.Subscribe<NoiseEvent>(OnNoisePublished);

            if (IsHubMode)
            {
                FloorMap hubMap = _generator.GenerateHubMap();
                for (int i = 0; i < hubMap.Interactables.Count; i++)
                {
                    HubStationInteractable st = hubMap.Interactables[i] as HubStationInteractable;
                    if (st != null)
                        st.OnUsed += kind => { if (OnHubStationTriggered != null) OnHubStationTriggered(kind); };
                }
                _floors[0] = new FloorRuntimeData { Map = hubMap };
                CurrentFloorNumber = 0;
                Player = new Player(hubMap.PlayerSpawn, raidStartLoadout, unlockedWeapons);
                Player.FlashlightOn = false;
                NotifyHud("УБЕЖИЩЕ: подойдите к терминалам/шкафам и нажмите [E].", false);
                return;
            }

            for (int f = 1; f <= 3; f++)
            {
                BuildFloorRuntime(f);
            }

            CurrentFloorNumber = 1;
            MaxFloorReached = 1;
            Player = new Player(_floors[1].Map.PlayerSpawn, raidStartLoadout, unlockedWeapons);
            Player.OnDied += () => { Outcome = RaidOutcome.DeadHp; };
            Player.OnTimedActionCompleted += msg =>
            {
                PlaySfx("loot", 0.8f);
                NotifyHud(msg, false);
            };
            RegisterFloorNoiseListeners(1);

            NotifyHud("ВЫСАДКА: Горизонт-4 (Этаж 1). Обыщите шкафы, ломайте ящики [V] ради досок.", false);
        }

        private void BuildFloorRuntime(int floorNum)
        {
            FloorMap map = _generator.GenerateFloor(floorNum);
            FloorRuntimeData data = new FloorRuntimeData { Map = map };

            // Bind interactable callbacks
            for (int i = 0; i < map.Interactables.Count; i++)
            {
                GroundItemInteractable gi = map.Interactables[i] as GroundItemInteractable;
                if (gi != null)
                {
                    gi.OnPickedUp += OnGroundItemPickedUp;
                }
                BreakerSwitchInteractable br = map.Interactables[i] as BreakerSwitchInteractable;
                if (br != null)
                {
                    br.OnActivated += b =>
                    {
                        PlaySfx("elevator", 0.9f);
                        EmitPlayerNoise(b.Position, 420f, 1.4f, false, NoiseCategory.ElevatorMotor);
                        NotifyHud("РУБИЛЬНИК ВКЛЮЧЕН! Гудение трансформатора привлекает тварей!", true);
                    };
                }
                WoodenBoxInteractable wb = map.Interactables[i] as WoodenBoxInteractable;
                if (wb != null)
                {
                    wb.OnBroken += box =>
                    {
                        PlaySfx("door_break", 0.8f);
                        SpawnHitParticles(box.Position, unchecked((int)0xFF8B5A2B), 14);
                        EmitPlayerNoise(box.Position, 230f, 0.9f, false, NoiseCategory.DoorBreak);
                        if (box.DropsPlanks)
                            DropPhysicalItemOnFloor(data, box.Position, ItemId.Planks, box.PlankCount, null);
                        if (box.SingleDropItem.HasValue)
                            DropPhysicalItemOnFloor(data, box.Position + new Vec2(10, 6), box.SingleDropItem.Value, box.SingleDropAmount, null);
                    };
                }
                LootCrateInteractable crate = map.Interactables[i] as LootCrateInteractable;
                if (crate != null)
                {
                    crate.OnLooted += OnCrateLooted;
                    crate.OnCrackingNoise += c =>
                    {
                        PlaySfx("door_hit", 0.7f);
                        EmitPlayerNoise(c.Position, 340f, 1.2f, false, NoiseCategory.DoorBreak);
                        NotifyHud("Шум взлома сейфа привлекает тварей — забаррикадируйте двери!", true);
                    };
                }
                DoorInteractable door = map.Interactables[i] as DoorInteractable;
                if (door != null)
                {
                    door.OnOpenedOrClosed += d =>
                    {
                        PlaySfx("door_creak", 0.7f);
                        EmitPlayerNoise(d.Position, 160f, 0.7f, false, NoiseCategory.Footstep);
                    };
                    door.OnBarricaded += d =>
                    {
                        PlaySfx("barricade", 0.8f);
                        NotifyHud("Дверь забаррикадирована!", false);
                    };
                    door.OnBroken += d =>
                    {
                        PlaySfx("door_break", 1.0f);
                        SpawnHitParticles(d.Position, -7650016, 12);
                    };
                }
                GasValveInteractable valve = map.Interactables[i] as GasValveInteractable;
                if (valve != null)
                {
                    valve.OnGasCleared += v =>
                    {
                        PlaySfx("valve_hiss", 0.85f);
                        NotifyHud("Утечка хлора перекрыта! Зона очищена.", false);
                    };
                }
            }

            if (map.ElevatorConsole != null)
            {
                map.ElevatorConsole.OnElevatorAction += HandleElevatorAction;
            }

            // Spawn enemies via Abstract Factory
            IFloorEnemyFactory factory = EnemyFactoryProvider.ForFloor(floorNum);
            for (int i = 0; i < map.EnemySpawns.Count; i++)
            {
                BaseEnemy enemy = (i == map.EnemySpawns.Count - 1 && floorNum >= 2)
                    ? factory.CreateEliteEnemy(map.EnemySpawns[i], Rng)
                    : factory.CreateRoamingEnemy(map.EnemySpawns[i], Rng);

                // Ensure Floor 3 always has Boss Overlord + Siren + Amalgam
                if (floorNum == 3 && i == 0) enemy = new SirenEnemy(map.EnemySpawns[i]);
                if (floorNum == 3 && i == 1) enemy = new AmalgamEnemy(map.EnemySpawns[i]);
                if (floorNum == 3 && i == map.EnemySpawns.Count - 1) enemy = new OverlordEnemy(map.EnemySpawns[i]);

                AttachEnemy(data, enemy);
            }

            for (int i = 0; i < map.SporeCystSpawns.Count; i++)
            {
                BaseEnemy cyst = factory.CreateSporeCyst(map.SporeCystSpawns[i]);
                AttachEnemy(data, cyst);
            }

            _floors[floorNum] = data;
        }

        private void AttachEnemy(FloorRuntimeData data, BaseEnemy enemy)
        {
            enemy.InitializeAI(this);
            enemy.OnKilled += e =>
            {
                KillsCount++;
                int prev;
                RaidKillsByKind.TryGetValue(e.Kind, out prev);
                RaidKillsByKind[e.Kind] = prev + 1;

                if (e.Kind == EnemyKind.MimicCrate)
                {
                    DropPhysicalItemOnFloor(data, e.Position, ItemId.PistolAmmo, 6, null);
                    DropPhysicalItemOnFloor(data, e.Position + new Vec2(12, 6), ItemId.Reagent, 1, null);
                }
                else if (e.Kind == EnemyKind.Shambler && Rng.NextDouble() < 0.45)
                {
                    ItemId dropId = Rng.NextDouble() < 0.65 ? ItemId.PistolAmmo : ItemId.Scrap;
                    DropPhysicalItemOnFloor(data, e.Position, dropId, dropId == ItemId.PistolAmmo ? 3 : 1, null);
                }

                INoiseListener nl = e as INoiseListener;
                if (nl != null) EventBus.UnregisterNoiseListener(nl);
                SpawnHitParticles(e.Position, -10092544, 14);
                AddFloorDecal(data, e.Position, e.Radius * 1.45f, e.Kind == EnemyKind.AcidSpitter || e.Kind == EnemyKind.SporeCyst || e.Kind == EnemyKind.Bloater ? unchecked((int)0xAA3A8C2E) : unchecked((int)0xAA7A1414));
            };
            data.Enemies.Add(enemy);
        }

        private void AddFloorDecal(FloorRuntimeData data, Vec2 pos, float radius, int colorArgb)
        {
            if (data.Decals.Count > 140) data.Decals.RemoveAt(0);
            data.Decals.Add(new FloorDecal
            {
                Position = pos,
                Radius = radius,
                ColorArgb = colorArgb,
                Angle = (float)(Rng.NextDouble() * System.Math.PI * 2.0)
            });
        }

        private void RegisterFloorNoiseListeners(int floorNum)
        {
            EventBus.ClearNoiseListeners();
            List<BaseEnemy> list = _floors[floorNum].Enemies;
            for (int i = 0; i < list.Count; i++)
            {
                if (!list[i].IsDestroyed)
                {
                    INoiseListener nl = list[i] as INoiseListener;
                    if (nl != null) EventBus.RegisterNoiseListener(nl);
                }
            }
        }

        private void DropPhysicalItemOnFloor(FloorRuntimeData data, Vec2 pos, ItemId id, int amount, WeaponId? w)
        {
            GroundItemInteractable item = new GroundItemInteractable(pos, id, amount, w);
            item.OnPickedUp += OnGroundItemPickedUp;
            data.Map.GroundItems.Add(item);
            data.Map.Interactables.Add(item);
        }

        private void OnGroundItemPickedUp(GroundItemInteractable item, object actor)
        {
            PlaySfx("loot", 0.75f);
            Player.RaidInventory.Add(item.Item, item.Amount);
            if (item.WeaponGrant.HasValue && Player.AddWeapon(item.WeaponGrant.Value))
            {
                NotifyHud("Подобрано оружие: " + WeaponRegistry.Create(item.WeaponGrant.Value).Name, true);
                return;
            }
            NotifyHud(string.Format("Подобрано: {0} x{1}", ItemRegistry.Get(item.Item).Name, item.Amount), false);
        }

        private void OnCrateLooted(LootCrateInteractable crate, object actor)
        {
            PlaySfx("loot", 0.8f);
            List<string> got = new List<string>();
            foreach (KeyValuePair<ItemId, int> kv in crate.Contents)
            {
                Player.RaidInventory.Add(kv.Key, kv.Value);
                got.Add(ItemRegistry.Get(kv.Key).ShortCode + " x" + kv.Value);
            }

            if (CurrentFloorNumber == 2 && crate.RequiresUnlock && Player.AddWeapon(WeaponId.Shotgun))
                got.Add("ТОЗ-194 ДРОБОВИК!");
            else if (CurrentFloorNumber == 3 && crate.RequiresUnlock && Player.AddWeapon(WeaponId.Rifle))
                got.Add("АКС-74У АВТОМАТ!");

            NotifyHud("Найдено: " + string.Join(", ", got.ToArray()), false);
            EmitPlayerNoise(crate.Position, 170f, 0.7f, false, NoiseCategory.Footstep);
        }

        private void HandleElevatorAction(int floorDelta, bool isExtractionCall)
        {
            if (isExtractionCall)
            {
                if (ExtractionLiftReady)
                {
                    Outcome = RaidOutcome.Extracted;
                    PlaySfx("loot", 1.0f);
                    return;
                }
                if (!ExtractionInProgress)
                {
                    ExtractionInProgress = true;
                    ExtractionTimer = HardcoreMode ? 18.0f : 14.0f;
                    _extractionWaveCooldown = 3.5f;
                    _extractionWavesSpawned = 0;
                    Map.ElevatorConsole.ExtractionActive = true;
                    PlaySfx("elevator", 1.0f);
                    NotifyHud(string.Format("ПОДЪЁМНИК ВЫЗВАН! Удерживайте периметр {0} сек!", (int)ExtractionTimer), true);
                    EmitPlayerNoise(Map.ElevatorConsole.Position, 440f, 1.5f, false, NoiseCategory.ElevatorMotor);
                }
                return;
            }

            int nextFloor = CurrentFloorNumber + floorDelta;
            if (nextFloor < 1 || nextFloor > 3) return;

            bool usedFuel = Player.RaidInventory.Remove(ItemId.FuelCanister, 1);
            SwitchToFloor(nextFloor, !usedFuel);
        }

        public void TryElevatorDescend()
        {
            if (Map.ElevatorConsole == null) return;
            if (Vec2.Distance(Player.Position, Map.ElevatorConsole.Position) <= Map.ElevatorConsole.InteractionRadius)
            {
                Map.ElevatorConsole.Descend();
            }
        }

        private void SwitchToFloor(int targetFloor, bool emergencyHandCrank)
        {
            ClearTransientPools();
            CurrentFloorNumber = targetFloor;
            if (targetFloor > MaxFloorReached) MaxFloorReached = targetFloor;
            Player.Position = Map.PlayerSpawn;
            RegisterFloorNoiseListeners(targetFloor);
            PlaySfx("elevator", 0.9f);

            if (emergencyHandCrank)
            {
                NotifyHud(string.Format("{0} (АВАРИЙНАЯ ЛЕБЁДКА БЕЗ БЕНЗИНА — ГРОМКИЙ ШУМ!)", Map.SectorName), true);
                EmitPlayerNoise(Player.Position, 520f, 1.6f, false, NoiseCategory.ElevatorMotor);
            }
            else
            {
                NotifyHud(Map.SectorName + " (-1 Канистра бензина)", false);
            }
        }

        private void ClearTransientPools()
        {
            ProjectilePool.ClearActive();
            AcidPuddlePool.ClearActive();
            FlarePool.ClearActive();
            GrenadePool.ClearActive();
            NoisePulsePool.ClearActive();
            ParticlePool.ClearActive();
            FloatingTextPool.ClearActive();
            RadarBlips.Clear();
        }

        public void Update(float dt, Vec2 moveInput, Vec2 aimWorldPos, bool isSprinting, bool isSneaking)
        {
            if (Outcome != RaidOutcome.Active) return;

            RaidElapsedTime += dt;
            if (ActiveHudMessageTimer > 0f) ActiveHudMessageTimer -= dt;

            UpdatePlayer(dt, moveInput, aimWorldPos, isSprinting, isSneaking);
            UpdateRoomHazards(dt);
            UpdateExtraction(dt);
            UpdateFlaresAndLightExposure(dt);
            UpdateProjectiles(dt);
            UpdateGrenades(dt);
            UpdateAcidPuddles(dt);
            UpdateEnemies(dt);
            UpdateParticlesAndPulses(dt);
        }

        private void UpdatePlayer(float dt, Vec2 moveInput, Vec2 aimWorldPos, bool isSprinting, bool isSneaking)
        {
            if (Player.InvulnTimer > 0f) Player.InvulnTimer -= dt;
            if (Player.FireCooldown > 0f) Player.FireCooldown -= dt;
            if (Player.AcidSlowTimer > 0f) Player.AcidSlowTimer -= dt;
            if (Player.EmpDisabledTimer > 0f) Player.EmpDisabledTimer -= dt;
            if (Player.MuzzleFlashTimer > 0f) Player.MuzzleFlashTimer -= dt;
            if (Player.RecoilAnimTimer > 0f) Player.RecoilAnimTimer -= dt;
            if (Player.MeleeAnimTimer > 0f) Player.MeleeAnimTimer -= dt;
            if (Player.HurtFlinchTimer > 0f) Player.HurtFlinchTimer -= dt;
            if (Player.HitMarkerTimer > 0f) Player.HitMarkerTimer -= dt;
            if (Player.MeleeCooldown > 0f) Player.MeleeCooldown -= dt;

            if (!IsHubMode)
                Player.UpdateTimedAction(dt);

            if (Player.IsReloading)
            {
                Player.ReloadTimer -= dt;
                if (Player.ReloadTimer <= 0f)
                {
                    Player.ReloadTimer = 0f;
                    Player.CompleteReload();
                }
            }

            // Crawler QTE timer
            if (Player.IsGrabbedByCrawler)
            {
                Player.CrawlerGrabTimer -= dt;
                if (Player.CrawlerGrabTimer <= 0f)
                {
                    Player.IsGrabbedByCrawler = false;
                    Player.TakeDamage(new DamageInfo(10f, DamageKind.Melee, Vec2.Zero, Player.GrabbingEntity));
                }
            }

            if (Player.LurkerParryWindow > 0f)
                Player.LurkerParryWindow -= dt;

            // Aim
            Vec2 toAim = aimWorldPos - Player.Position;
            if (toAim.LengthSquared > 1f)
                Player.FacingAngle = toAim.ToAngle();

            if (isSprinting && Player.IsUsingItem)
            {
                Player.CancelTimedAction();
                NotifyHud("Действие прервано бегом!", false);
            }

            // Posture & stamina
            if (isSneaking) Player.Posture = MovementPosture.Sneak;
            else if (isSprinting && moveInput.LengthSquared > 0.01f && Player.Stamina > 2f) Player.Posture = MovementPosture.Sprint;
            else Player.Posture = MovementPosture.Walk;

            if (Player.Posture == MovementPosture.Sprint)
                Player.Stamina = System.Math.Max(0f, Player.Stamina - 22f * dt);
            else
                Player.Stamina = System.Math.Min(Player.MaxStamina, Player.Stamina + 14f * dt);

            // Room status check
            RoomInfo room = Map.GetRoomAt(Player.Position);
            if (room != null)
            {
                room.Discovered = true;
                int tx = (int)(Player.Position.X / FloorMap.TileSize);
                int ty = (int)(Player.Position.Y / FloorMap.TileSize);
                Player.InWater = Map.GetTile(tx, ty) == TileType.Water;
                Player.InGasLeak = room.Hazard == HazardType.GasLeak && !room.HazardCleared;
            }
            else
            {
                Player.InWater = false;
                Player.InGasLeak = false;
            }

            // Movement
            PlayerMoving = moveInput.LengthSquared > 0.001f;
            if (PlayerMoving)
            {
                float animSpeed = Player.Posture == MovementPosture.Sprint ? 14f : Player.Posture == MovementPosture.Sneak ? 6f : 10f;
                MoveAnimTime += dt * animSpeed;
                Vec2 norm = moveInput.Normalized();
                float spd = Player.GetEffectiveSpeed();
                Player.Position = Map.MoveWithCollision(Player.Position, norm * spd * dt, Player.Radius);

                Player.StepNoiseTimer -= dt;
                if (Player.StepNoiseTimer <= 0f)
                {
                    if (Player.InWater)
                    {
                        Player.StepNoiseTimer = 0.34f;
                        PlaySfx("splash", 0.55f);
                        EmitPlayerNoise(Player.Position, 330f, 1.1f, false, NoiseCategory.Splash);
                    }
                    else if (Player.Posture == MovementPosture.Sprint)
                    {
                        Player.StepNoiseTimer = 0.28f;
                        PlaySfx("step", 0.45f);
                        EmitPlayerNoise(Player.Position, 290f, 1.0f, false, NoiseCategory.Footstep);
                    }
                    else if (Player.Posture == MovementPosture.Walk)
                    {
                        Player.StepNoiseTimer = 0.46f;
                        PlaySfx("step", 0.25f);
                        EmitPlayerNoise(Player.Position, 130f, 0.55f, false, NoiseCategory.Footstep);
                    }
                    else
                    {
                        Player.StepNoiseTimer = 0.65f;
                        EmitPlayerNoise(Player.Position, 45f, 0.15f, true, NoiseCategory.Footstep);
                    }
                }
            }

            // Battery & Filter drain (disabled in Surface Hub room!)
            if (IsHubMode) return;

            if (Player.IsLightActive)
                Player.BatteryRemaining = System.Math.Max(0f, Player.BatteryRemaining - 1.0f * dt);

            float filterRate = 0.7f;
            if (CurrentFloorNumber == 3) filterRate *= 1.45f;
            if (Player.InGasLeak) filterRate *= 3.2f;
            Player.FilterRemaining -= filterRate * dt;
            if (Player.FilterRemaining <= 0f)
            {
                Player.FilterRemaining = 0f;
                Outcome = RaidOutcome.DeadAsphyxiation;
            }

            // Mark close-range tiles and flashlight sweep tiles as explored (Zomboid Fog-of-War memory)
            int ptx = (int)(Player.Position.X / FloorMap.TileSize);
            int pty = (int)(Player.Position.Y / FloorMap.TileSize);
            for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                    Map.MarkExplored(ptx + dx, pty + dy);

            if (Player.IsLightActive)
            {
                for (int r = -4; r <= 4; r++)
                {
                    float a = Player.FacingAngle + (r / 4f) * FlashlightHalfAngleRad;
                    float hitD = Map.Raycast(Player.Position, a, FlashlightMaxDist, true);
                    Vec2 dir = Vec2.FromAngle(a);
                    for (float d = 24f; d <= hitD + 20f; d += 28f)
                    {
                        Vec2 pt = Player.Position + dir * System.Math.Min(d, hitD + 16f);
                        Map.MarkExplored((int)(pt.X / FloorMap.TileSize), (int)(pt.Y / FloorMap.TileSize));
                    }
                }
            }
        }

        private void UpdateRoomHazards(float dt)
        {
            for (int i = 0; i < Map.Rooms.Count; i++)
            {
                RoomInfo r = Map.Rooms[i];
                if (r.Hazard == HazardType.Strobe && !r.HazardCleared)
                {
                    r.StrobeTimer -= dt;
                    if (r.StrobeTimer <= 0f)
                    {
                        r.StrobeLightOn = !r.StrobeLightOn;
                        r.StrobeTimer = r.StrobeLightOn ? 0.16f : 0.42f;
                    }
                }
            }
        }

        private void UpdateExtraction(float dt)
        {
            // Auto-extract if lift has arrived on Floor 1 and player steps onto the Elevator Pad!
            if (CurrentFloorNumber == 1 && ExtractionLiftReady)
            {
                int ptx = (int)(Player.Position.X / FloorMap.TileSize);
                int pty = (int)(Player.Position.Y / FloorMap.TileSize);
                if (Map.GetTile(ptx, pty) == TileType.ElevatorPad)
                {
                    Outcome = RaidOutcome.Extracted;
                    PlaySfx("loot", 1.0f);
                    return;
                }
            }

            if (!ExtractionInProgress || ExtractionLiftReady) return;
            ExtractionTimer -= dt;
            _extractionWaveCooldown -= dt;

            if (_extractionWaveCooldown <= 0f && _extractionWavesSpawned < (HardcoreMode ? 4 : 3))
            {
                _extractionWaveCooldown = 4.0f;
                _extractionWavesSpawned++;
                SpawnExtractionWaveEnemy();
            }

            if (ExtractionTimer <= 0f)
            {
                ExtractionTimer = 0f;
                ExtractionInProgress = false;
                ExtractionLiftReady = true;
                if (Map.ElevatorConsole != null)
                {
                    Map.ElevatorConsole.ExtractionActive = false;
                    Map.ElevatorConsole.ExtractionReady = true;
                }
                PlaySfx("loot", 1.0f);
                NotifyHud("ШЛЮЗ ОТКРЫТ! Встаньте на платформу лифта или нажмите [E]!", true);
            }
        }

        private void SpawnExtractionWaveEnemy()
        {
            if (Map.EnemySpawns.Count == 0) return;
            Vec2 spawn = Map.EnemySpawns[Rng.Next(Map.EnemySpawns.Count)];
            if (Vec2.Distance(spawn, Player.Position) < 220f)
                spawn = Map.EnemySpawns[(Rng.Next(Map.EnemySpawns.Count) + 1) % Map.EnemySpawns.Count];

            // Spawn visible/fair chase mobs during extraction (avoid silent ambush crawlers from behind!)
            BaseEnemy waveMob = Rng.NextDouble() < 0.65 ? (BaseEnemy)new ShamblerEnemy(spawn) : new StalkerHoundEnemy(spawn);
            AttachEnemy(_floors[CurrentFloorNumber], waveMob);
            INoiseListener nl = waveMob as INoiseListener;
            if (nl != null) EventBus.RegisterNoiseListener(nl);

            waveMob.LastHeardPoint = Map.ElevatorConsole != null ? Map.ElevatorConsole.Position : Player.Position;
            waveMob.HasHeardTarget = true;
            waveMob.FSM.ChangeState(waveMob.CreateChaseOrCombatState());
        }

        private void UpdateFlaresAndLightExposure(float dt)
        {
            IList<FlareEntity> flares = FlarePool.ActiveItems;
            for (int i = flares.Count - 1; i >= 0; i--)
            {
                FlareEntity f = flares[i];
                if (f.Velocity.LengthSquared > 10f)
                {
                    f.Position = Map.MoveWithCollision(f.Position, f.Velocity * dt, 6f);
                    f.Velocity = f.Velocity * (1f - System.Math.Min(1f, 5f * dt));
                }
                f.RemainingTime -= dt;
                if (f.RemainingTime <= 0f) FlarePool.DespawnAt(i);
            }

            // Apply light sensitivity (ISP)
            for (int i = 0; i < Enemies.Count; i++)
            {
                BaseEnemy e = Enemies[i];
                if (e.IsDestroyed) continue;
                ILightSensitive sensitive = e as ILightSensitive;
                if (sensitive == null) continue;

                if (IsPointInFlareOrStrobe(e.Position))
                {
                    sensitive.OnDirectLightExposure(dt, 2.0f, true);
                }
                else if (IsPointLitByPlayer(e.Position))
                {
                    sensitive.OnDirectLightExposure(dt, 1.3f, false);
                }
            }
        }

        public bool IsPointLitByPlayer(Vec2 pos)
        {
            if (Player == null || !Player.IsLightActive) return false;
            float dist = Vec2.Distance(Player.Position, pos);
            if (dist > FlashlightMaxDist) return false;
            if (dist < 48f) return true;
            float angleToPos = (pos - Player.Position).ToAngle();
            if (System.Math.Abs(Vec2.AngleDifference(angleToPos, Player.FacingAngle)) > FlashlightHalfAngleRad)
                return false;
            return Map.HasLineOfSight(Player.Position, pos, true);
        }

        public bool IsPointInFlareOrStrobe(Vec2 pos)
        {
            IList<FlareEntity> flares = FlarePool.ActiveItems;
            for (int i = 0; i < flares.Count; i++)
            {
                if (Vec2.Distance(pos, flares[i].Position) <= flares[i].LightRadius)
                    return true;
            }
            RoomInfo r = Map.GetRoomAt(pos);
            if (r != null && r.Hazard == HazardType.Strobe && r.StrobeLightOn)
                return true;
            return false;
        }

        private void UpdateProjectiles(float dt)
        {
            IList<Projectile> list = ProjectilePool.ActiveItems;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                Projectile pr = list[i];
                pr.Lifetime -= dt;
                if (pr.Lifetime <= 0f) { ProjectilePool.DespawnAt(i); continue; }

                Vec2 prev = pr.Position;
                pr.PrevPosition = prev;
                Vec2 next = prev + pr.Velocity * dt;
                Vec2 seg = next - prev;
                float segLen = seg.Length;

                // 1. Find earliest wall or closed door intersection t in [0..1] along swept segment
                float wallT = 2.0f;
                DoorInteractable hitDoor = null;
                Vec2 hitWallPos = next;

                int subSteps = System.Math.Max(1, (int)(segLen / 5f) + 1);
                for (int s = 1; s <= subSteps; s++)
                {
                    float t = (float)s / subSteps;
                    Vec2 sample = prev + seg * t;
                    int tx = (int)(sample.X / FloorMap.TileSize);
                    int ty = (int)(sample.Y / FloorMap.TileSize);

                    DoorInteractable door = Map.GetBlockingDoorAtTile(tx, ty);
                    if (door != null)
                    {
                        wallT = t;
                        hitDoor = door;
                        hitWallPos = sample;
                        break;
                    }
                    if (Map.IsOpaqueTile(tx, ty))
                    {
                        wallT = t;
                        hitWallPos = sample;
                        break;
                    }
                }

                // 2. Check swept segment against entity hitboxes BEFORE wall impact
                if (pr.FromPlayer)
                {
                    BaseEnemy bestEnemy = null;
                    float bestT = wallT;

                    for (int e = 0; e < Enemies.Count; e++)
                    {
                        BaseEnemy enemy = Enemies[e];
                        if (enemy.IsDestroyed) continue;
                        float hitT;
                        if (Vec2.SegmentIntersectsCircle(prev, next, enemy.Position, enemy.Radius + pr.Radius + 2.5f, out hitT))
                        {
                            if (hitT <= bestT)
                            {
                                bestT = hitT;
                                bestEnemy = enemy;
                            }
                        }
                    }

                    if (bestEnemy != null)
                    {
                        float hpBefore = bestEnemy.CurrentHp;
                        bestEnemy.TakeDamage(new DamageInfo(pr.Damage, DamageKind.Bullet, pr.Velocity.Normalized(), Player));
                        float dealt = hpBefore - bestEnemy.CurrentHp;
                        bool isCrit = dealt > pr.Damage * 1.4f;
                        SpawnFloatingText(bestEnemy.Position + new Vec2(0, -10),
                            isCrit ? string.Format("КРИТ -{0}!", (int)dealt) : string.Format("-{0}", (int)dealt),
                            isCrit ? unchecked((int)0xFFFFD700) : unchecked((int)0xFFFFFFFF), isCrit);

                        Player.HitMarkerTimer = 0.16f;
                        AddFloorDecal(_floors[CurrentFloorNumber], bestEnemy.Position + pr.Velocity.Normalized() * 8f, 9f + (float)Rng.NextDouble() * 6f, unchecked((int)0x88801010));
                        PlaySfx("enemy_hit", 0.7f);
                        ProjectilePool.DespawnAt(i);
                        continue;
                    }

                    // Also check breakable wooden boxes along swept bullet segment
                    bool hitBox = false;
                    for (int b = 0; b < Map.WoodenBoxes.Count; b++)
                    {
                        WoodenBoxInteractable wb = Map.WoodenBoxes[b];
                        if (wb.IsDestroyed) continue;
                        float boxT;
                        if (Vec2.SegmentIntersectsCircle(prev, next, wb.Position, 18f, out boxT) && boxT <= wallT)
                        {
                            wb.TakeDamage(new DamageInfo(pr.Damage, DamageKind.Bullet, pr.Velocity.Normalized(), Player));
                            SpawnHitParticles(wb.Position, unchecked((int)0xFF8B5A2B), 6);
                            PlaySfx("door_hit", 0.55f);
                            ProjectilePool.DespawnAt(i);
                            hitBox = true;
                            break;
                        }
                    }
                    if (hitBox) continue;
                }
                else
                {
                    float hitT;
                    if (Vec2.SegmentIntersectsCircle(prev, next, Player.Position, Player.Radius + pr.Radius, out hitT) && hitT <= wallT)
                    {
                        Player.TakeDamage(new DamageInfo(pr.Damage, DamageKind.Acid, pr.Velocity.Normalized(), null));
                        Player.AcidSlowTimer = 2.2f;
                        SpawnAcidPuddle(Player.Position);
                        PlaySfx("player_hit", 0.8f);
                        ProjectilePool.DespawnAt(i);
                        continue;
                    }
                }

                // 3. Apply wall / door impact if reached
                if (wallT <= 1.0f)
                {
                    if (hitDoor != null && pr.FromPlayer)
                        hitDoor.TakeDamage(new DamageInfo(pr.Damage * 0.5f, DamageKind.Bullet, pr.Velocity.Normalized(), Player));
                    if (pr.IsAcid) SpawnAcidPuddle(hitWallPos);
                    SpawnHitParticles(hitWallPos, pr.IsAcid ? -16711936 : -26368, 5);
                    ProjectilePool.DespawnAt(i);
                    continue;
                }

                pr.Position = next;
            }
        }

        private void UpdateGrenades(float dt)
        {
            IList<GrenadeEntity> list = GrenadePool.ActiveItems;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                GrenadeEntity g = list[i];
                if (g.Velocity.LengthSquared > 10f)
                {
                    g.Position = Map.MoveWithCollision(g.Position, g.Velocity * dt, 6f);
                    g.Velocity = g.Velocity * (1f - System.Math.Min(1f, 4.5f * dt));
                }
                g.FuseTimer -= dt;
                if (g.FuseTimer <= 0f)
                {
                    ExplodeGrenade(g.Position);
                    GrenadePool.DespawnAt(i);
                }
            }
        }

        private void ExplodeGrenade(Vec2 origin)
        {
            const float blastRadius = 155f;
            PlaySfx("explosion", 1.0f);
            SpawnHitParticles(origin, -32768, 28);
            EmitPlayerNoise(origin, 650f, 2.0f, false, NoiseCategory.Explosion);

            for (int i = 0; i < Enemies.Count; i++)
            {
                BaseEnemy e = Enemies[i];
                if (e.IsDestroyed) continue;
                float d = Vec2.Distance(origin, e.Position);
                if (d <= blastRadius)
                {
                    float falloff = 1.0f - (d / blastRadius) * 0.5f;
                    float hpBefore = e.CurrentHp;
                    e.TakeDamage(new DamageInfo(125f * falloff, DamageKind.Explosive, (e.Position - origin).Normalized(), Player));
                    float dealt = hpBefore - e.CurrentHp;
                    SpawnFloatingText(e.Position + new Vec2(0, -12), string.Format("ВЗРЫВ -{0}!", (int)dealt), unchecked((int)0xFFFF8C00), true);
                }
            }

            for (int i = 0; i < Map.Doors.Count; i++)
            {
                DoorInteractable door = Map.Doors[i];
                if (!door.IsDestroyed && Vec2.Distance(origin, door.Position) <= blastRadius)
                    door.TakeDamage(new DamageInfo(140f, DamageKind.Explosive, (door.Position - origin).Normalized(), Player));
            }

            for (int i = 0; i < Map.WoodenBoxes.Count; i++)
            {
                WoodenBoxInteractable wb = Map.WoodenBoxes[i];
                if (!wb.IsDestroyed && Vec2.Distance(origin, wb.Position) <= blastRadius)
                    wb.TakeDamage(new DamageInfo(120f, DamageKind.Explosive, (wb.Position - origin).Normalized(), Player));
            }
        }

        private void UpdateAcidPuddles(float dt)
        {
            IList<AcidPuddle> list = AcidPuddlePool.ActiveItems;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                AcidPuddle p = list[i];
                p.RemainingTime -= dt;
                if (Vec2.Distance(Player.Position, p.Position) <= p.Radius)
                {
                    Player.AcidSlowTimer = 0.6f;
                    if (Player.InvulnTimer <= 0f)
                        Player.TakeDamage(new DamageInfo(6f, DamageKind.Acid, Vec2.Zero, p));
                }
                if (p.RemainingTime <= 0f) AcidPuddlePool.DespawnAt(i);
            }
        }

        private void UpdateEnemies(float dt)
        {
            for (int i = 0; i < Enemies.Count; i++)
            {
                if (!Enemies[i].IsDestroyed)
                    Enemies[i].UpdateAI(dt);
            }
        }

        private void UpdateParticlesAndPulses(float dt)
        {
            IList<ParticleEffect> parts = ParticlePool.ActiveItems;
            for (int i = parts.Count - 1; i >= 0; i--)
            {
                ParticleEffect pt = parts[i];
                pt.Position = pt.Position + pt.Velocity * dt;
                pt.Velocity = pt.Velocity * (1f - System.Math.Min(1f, 3f * dt));
                pt.Life -= dt;
                if (pt.Life <= 0f) ParticlePool.DespawnAt(i);
            }

            IList<NoisePulse> pulses = NoisePulsePool.ActiveItems;
            for (int i = pulses.Count - 1; i >= 0; i--)
            {
                NoisePulse np = pulses[i];
                np.CurrentRadius += (np.MaxRadius * 2.1f) * dt;
                np.Alpha = 1.0f - (np.CurrentRadius / np.MaxRadius);
                if (np.CurrentRadius >= np.MaxRadius) NoisePulsePool.DespawnAt(i);
            }

            for (int i = RadarBlips.Count - 1; i >= 0; i--)
            {
                RadarBlip b = RadarBlips[i];
                b.Remaining -= dt;
                if (b.Remaining <= 0f) RadarBlips.RemoveAt(i);
                else RadarBlips[i] = b;
            }

            IList<FloatingText> texts = FloatingTextPool.ActiveItems;
            for (int i = texts.Count - 1; i >= 0; i--)
            {
                FloatingText ft = texts[i];
                ft.Life -= dt;
                ft.Position = ft.Position + new Vec2(0f, -22f * dt);
                if (ft.Life <= 0f) FloatingTextPool.DespawnAt(i);
            }
        }

        // --- Player Actions ---
        public bool TryFireWeapon()
        {
            if (Outcome != RaidOutcome.Active || IsHubMode) return false;

            if (Player.LurkerParryWindow > 0f)
            {
                TrySpaceBarReflex();
                return true;
            }

            if (Player.FireCooldown > 0f || Player.IsReloading) return false;
            if (Player.MagAmmo <= 0)
            {
                if (!Player.StartReload())
                    TryMeleeAttack();
                return false;
            }

            IWeapon w = Player.ActiveWeapon;
            Player.CancelTimedAction();
            Player.MagAmmo--;
            Player.FireCooldown = w.FireCooldown;
            Player.MuzzleFlashTimer = 0.06f;
            Player.RecoilAnimTimer = 0.14f;

            for (int p = 0; p < w.Pellets; p++)
            {
                float jitter = ((float)Rng.NextDouble() - 0.5f) * 2f * w.SpreadRad;
                Vec2 dir = Vec2.FromAngle(Player.FacingAngle + jitter);
                Projectile pr = ProjectilePool.Spawn();
                pr.PrevPosition = Player.Position;
                pr.Position = Player.Position + dir * 4f;
                pr.Velocity = dir * w.ProjectileSpeed;
                pr.Damage = w.DamagePerPellet;
                pr.Radius = 7f;
                pr.FromPlayer = true;
                pr.IsAcid = false;
                pr.Lifetime = w.Id == WeaponId.Shotgun ? 0.52f : 0.85f;
            }

            Vec2 centerDir = Vec2.FromAngle(Player.FacingAngle);
            PlaySfx(w.Id == WeaponId.Shotgun ? "explosion" : "gunshot", 0.9f);
            SpawnHitParticles(Player.Position + centerDir * 16f, -256, 4);
            EmitPlayerNoise(Player.Position, w.NoiseRadius, 1.5f, false, NoiseCategory.Gunshot);

            if (Player.MagAmmo == 0 && Player.RaidInventory.GetCount(w.AmmoType) > 0)
                Player.StartReload();

            return true;
        }

        public void SpawnBloaterBlast(Vec2 origin)
        {
            const float radius = 125f;
            SpawnHitParticles(origin, unchecked((int)0xFF99FF44), 26);
            NoisePulse np = NoisePulsePool.Spawn();
            np.Origin = origin;
            np.MaxRadius = radius;
            np.IsThreat = true;
            SpawnAcidPuddle(origin);

            if (Vec2.Distance(Player.Position, origin) <= radius)
            {
                Player.FilterRemaining = System.Math.Max(0f, Player.FilterRemaining - 35f);
                Player.TakeDamage(new DamageInfo(26f, DamageKind.Explosive, (Player.Position - origin).Normalized(), null));
                NotifyHud("ВЗРЫВ ГНОЙНИКА! Кислотный выброс!", true);
            }

            for (int i = 0; i < Enemies.Count; i++)
            {
                BaseEnemy e = Enemies[i];
                if (!e.IsDestroyed && Vec2.Distance(e.Position, origin) <= radius)
                    e.TakeDamage(new DamageInfo(55f, DamageKind.Explosive, (e.Position - origin).Normalized(), Player));
            }
        }

        public void SpawnOverlordAdds(Vec2 origin)
        {
            if (Enemies.Count >= 22) return;
            Vec2 spawnPos = origin + Vec2.FromAngle((float)(Rng.NextDouble() * System.Math.PI * 2.0)) * 45f;
            if (Map.IsWorldPointBlocked(spawnPos, 12f, false)) spawnPos = origin;
            ParasiteSwarmEnemy swarm = new ParasiteSwarmEnemy(spawnPos);
            AttachEnemy(_floors[CurrentFloorNumber], swarm);
            swarm.FSM.ChangeState(SwarmDrainState.Instance);
            NotifyHud("Архитектор выпускает Споровый Рой!", true);
        }

        public void SpawnFloatingText(Vec2 pos, string text, int colorArgb, bool isCrit)
        {
            FloatingText ft = FloatingTextPool.Spawn();
            ft.Position = pos;
            ft.Text = text;
            ft.ColorArgb = colorArgb;
            ft.IsCrit = isCrit;
        }

        public bool TryMeleeAttack()
        {
            if (Outcome != RaidOutcome.Active || IsHubMode || Player.MeleeCooldown > 0f) return false;
            Player.CancelTimedAction();
            Player.MeleeCooldown = 0.45f;
            Player.MeleeAnimTimer = 0.22f;
            Vec2 dir = Vec2.FromAngle(Player.FacingAngle);
            bool hitAny = false;

            for (int i = 0; i < Enemies.Count; i++)
            {
                BaseEnemy e = Enemies[i];
                if (e.IsDestroyed) continue;
                Vec2 toE = e.Position - Player.Position;
                float dist = toE.Length;
                if (dist <= 56f + e.Radius && (dist < 18f || Vec2.Dot(toE.Normalized(), dir) > 0.25f))
                {
                    e.TakeDamage(new DamageInfo(22f, DamageKind.Melee, dir, Player));
                    e.StunDuration = 0.65f;
                    if (!(e is SporeCystEnemy)) e.FSM.ChangeState(StunnedState.Instance);
                    Player.HitMarkerTimer = 0.16f;
                    hitAny = true;
                }
            }

            for (int i = 0; i < Map.WoodenBoxes.Count; i++)
            {
                WoodenBoxInteractable wb = Map.WoodenBoxes[i];
                if (wb.IsDestroyed) continue;
                Vec2 toB = wb.Position - Player.Position;
                float dist = toB.Length;
                if (dist <= 62f && (dist < 18f || Vec2.Dot(toB.Normalized(), dir) > 0.15f))
                {
                    wb.TakeDamage(new DamageInfo(22f, DamageKind.Melee, dir, Player));
                    SpawnHitParticles(wb.Position, unchecked((int)0xFF8B5A2B), 6);
                    hitAny = true;
                }
            }

            PlaySfx(hitAny ? "enemy_hit" : "step", 0.8f);
            EmitPlayerNoise(Player.Position, 110f, 0.5f, false, NoiseCategory.Footstep);
            return hitAny;
        }

        public BaseEnemy GetEnemyUnderAimLine(float maxRange)
        {
            Vec2 dir = Vec2.FromAngle(Player.FacingAngle);
            float wallDist = Map.Raycast(Player.Position, Player.FacingAngle, maxRange, true);
            Vec2 start = Player.Position;
            Vec2 end = start + dir * wallDist;
            BaseEnemy best = null;
            float bestT = 1.1f;

            for (int i = 0; i < Enemies.Count; i++)
            {
                BaseEnemy e = Enemies[i];
                if (e.IsDestroyed) continue;
                bool visible = e.IsVisibleInDarkness || IsPointLitByPlayer(e.Position) || IsPointInFlareOrStrobe(e.Position) || Vec2.Distance(e.Position, Player.Position) < 52f;
                if (!visible) continue;

                float hitT;
                if (Vec2.SegmentIntersectsCircle(start, end, e.Position, e.Radius + 9f, out hitT) && hitT < bestT)
                {
                    bestT = hitT;
                    best = e;
                }
            }
            return best;
        }

        public bool TryThrowFlare(Vec2 aimWorldPos)
        {
            if (!Player.RaidInventory.Remove(ItemId.Flare, 1))
            {
                NotifyHud("Нет фальшфейеров!", false);
                return false;
            }
            Vec2 dir = (aimWorldPos - Player.Position).Normalized();
            if (dir.LengthSquared < 0.01f) dir = Vec2.FromAngle(Player.FacingAngle);
            FlareEntity flare = FlarePool.Spawn();
            flare.Position = Player.Position + dir * 18f;
            flare.Velocity = dir * 320f;
            PlaySfx("flare", 0.8f);
            NotifyHud("Фальшфейер зажжён (20 сек света)!", false);
            return true;
        }

        public bool TryThrowGrenade(Vec2 aimWorldPos)
        {
            if (!Player.RaidInventory.Remove(ItemId.Grenade, 1))
            {
                NotifyHud("Нет взрывпакетов!", false);
                return false;
            }
            Vec2 dir = (aimWorldPos - Player.Position).Normalized();
            if (dir.LengthSquared < 0.01f) dir = Vec2.FromAngle(Player.FacingAngle);
            GrenadeEntity g = GrenadePool.Spawn();
            g.Position = Player.Position + dir * 18f;
            g.Velocity = dir * 340f;
            PlaySfx("flare", 0.6f);
            return true;
        }

        public void TryInteractNearest()
        {
            IInteractable best = FindNearestInteractable();
            if (best != null)
                best.Interact(Player);
        }

        public void TryBarricadeNearestDoor()
        {
            DoorInteractable best = null;
            float bestDist = 66f;
            for (int i = 0; i < Map.Doors.Count; i++)
            {
                DoorInteractable d = Map.Doors[i];
                if (d.IsDestroyed || d.IsSecurityLocked) continue;
                float dist = Vec2.Distance(Player.Position, d.Position);
                if (dist < bestDist)
                {
                    bestDist = dist;
                    best = d;
                }
            }
            if (best == null) return;

            if (!Player.RaidInventory.Remove(ItemId.Planks, 1))
            {
                NotifyHud("Нужны доски! Разбейте деревянный ящик [V / ЛКМ].", true);
                return;
            }
            best.TryBarricade(true);
            EmitPlayerNoise(best.Position, 200f, 0.8f, false, NoiseCategory.Footstep);
        }

        public void TrySpaceBarReflex()
        {
            if (Player.IsGrabbedByCrawler)
            {
                Player.IsGrabbedByCrawler = false;
                Player.CrawlerGrabTimer = 0f;
                BaseEnemy e = Player.GrabbingEntity as BaseEnemy;
                if (e != null)
                {
                    e.StunDuration = 2.0f;
                    e.FSM.ChangeState(StunnedState.Instance);
                }
                PlaySfx("enemy_hit", 0.8f);
                NotifyHud("Ползун сброшен!", false);
                return;
            }

            if (Player.LurkerParryWindow > 0f)
            {
                Player.LurkerParryWindow = 0f;
                BaseEnemy e = Player.GrabbingEntity as BaseEnemy;
                if (e != null)
                {
                    e.TakeDamage(new DamageInfo(35f, DamageKind.Melee, Vec2.FromAngle(Player.FacingAngle), Player));
                    e.StunDuration = 2.2f;
                    e.FSM.ChangeState(StunnedState.Instance);
                }
                PlaySfx("enemy_hit", 0.9f);
                NotifyHud("ПАРИРОВАНИЕ! Ловец оглушён!", false);
            }
        }

        public IInteractable FindNearestInteractable()
        {
            IInteractable best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < Map.Interactables.Count; i++)
            {
                IInteractable item = Map.Interactables[i];
                if (!item.CanInteract(Player)) continue;
                float d = Vec2.Distance(Player.Position, item.Position);
                if (d <= item.InteractionRadius && d < bestDist)
                {
                    bestDist = d;
                    best = item;
                }
            }
            return best;
        }

        // --- IEnemyWorldContext & Observer Hooks ---
        public void SpawnAcidProjectile(Vec2 origin, Vec2 target)
        {
            Vec2 dir = (target - origin).Normalized();
            Projectile pr = ProjectilePool.Spawn();
            pr.Position = origin + dir * 16f;
            pr.Velocity = dir * 320f;
            pr.Damage = 14f;
            pr.FromPlayer = false;
            pr.IsAcid = true;
            pr.Radius = 6f;
            pr.Lifetime = 1.25f;
        }

        private void SpawnAcidPuddle(Vec2 pos)
        {
            AcidPuddle puddle = AcidPuddlePool.Spawn();
            puddle.Position = pos;
        }

        public void SpawnSporeCloud(Vec2 origin, float radius, float filterDrain)
        {
            SpawnHitParticles(origin, -8355840, 22);
            NoisePulse np = NoisePulsePool.Spawn();
            np.Origin = origin;
            np.MaxRadius = radius;
            np.IsThreat = true;

            if (Vec2.Distance(Player.Position, origin) <= radius)
            {
                Player.FilterRemaining = System.Math.Max(0f, Player.FilterRemaining - filterDrain);
                Player.TakeDamage(new DamageInfo(14f, DamageKind.Spore, (Player.Position - origin).Normalized(), null));
                NotifyHud("ОБЛАКО СПОР! Фильтр противогаза резко просел!", true);
            }
        }

        public void TriggerSirenEmpAndSummon(Vec2 origin)
        {
            PlaySfx("siren_emp", 1.0f);
            EmitEnemyStepNoise(origin, 420f, true);
            if (Vec2.Distance(Player.Position, origin) <= 360f)
            {
                Player.EmpDisabledTimer = 3.5f;
                NotifyHud("КРИК СТРАЖА! Электроника фонаря и PDC-радар подавлены!", true);
            }

            // Summon 1 shambler if floor enemy cap isn't high
            if (Enemies.Count < 20 && Map.EnemySpawns.Count > 0)
            {
                Vec2 spawn = Map.EnemySpawns[Rng.Next(Map.EnemySpawns.Count)];
                ShamblerEnemy add = new ShamblerEnemy(spawn);
                AttachEnemy(_floors[CurrentFloorNumber], add);
                EventBus.RegisterNoiseListener(add);
                add.LastHeardPoint = Player.Position;
                add.FSM.ChangeState(ChaseState.Instance);
            }
        }

        public void EmitPlayerNoise(Vec2 origin, float radius, float loudness, bool isQuietStep, NoiseCategory cat)
        {
            EventBus.EmitNoise(
                new NoiseEvent(origin, radius, loudness, isQuietStep, true, cat),
                (a, b) => Map.CountWallsBetween(a, b));
        }

        public void EmitEnemyStepNoise(Vec2 origin, float radius, bool isThreat)
        {
            EventBus.EmitNoise(
                new NoiseEvent(origin, radius, isThreat ? 1.2f : 0.7f, false, false, NoiseCategory.EnemyStep),
                null);
        }

        private void OnNoisePublished(NoiseEvent evt)
        {
            // Spawn pooled visual wave if close to camera
            if (Vec2.Distance(evt.Origin, Player.Position) < 550f && !evt.IsQuietStep)
            {
                NoisePulse np = NoisePulsePool.Spawn();
                np.Origin = evt.Origin;
                np.MaxRadius = System.Math.Min(evt.Radius * 0.55f, 180f);
                np.IsThreat = !evt.FromPlayer;
            }

            // PDC vibration radar records enemy vibrations through walls
            if (!evt.FromPlayer && Player.IsRadarActive)
            {
                float d = Vec2.Distance(Player.Position, evt.Origin);
                if (d <= 460f && d > 1f)
                {
                    RadarBlips.Add(new RadarBlip
                    {
                        Direction = (evt.Origin - Player.Position).Normalized(),
                        Distance = d,
                        Intensity = Vec2.Clamp(1.0f - (d / 460f), 0.2f, 1.0f),
                        Remaining = 0.85f,
                        IsElite = evt.Loudness >= 1.1f
                    });
                }
            }
        }

        public void SpawnHitParticles(Vec2 pos, int colorArgb, int count)
        {
            for (int i = 0; i < count; i++)
            {
                ParticleEffect p = ParticlePool.Spawn();
                p.Position = pos;
                float a = (float)(Rng.NextDouble() * System.Math.PI * 2.0);
                float spd = 40f + (float)Rng.NextDouble() * 140f;
                p.Velocity = Vec2.FromAngle(a) * spd;
                p.MaxLife = 0.25f + (float)Rng.NextDouble() * 0.3f;
                p.Life = p.MaxLife;
                p.Size = 2.5f + (float)Rng.NextDouble() * 2.5f;
                p.ColorArgb = colorArgb;
            }
        }

        public void NotifyHud(string text, bool isAlert)
        {
            EventBus.Publish(new HudMessageEvent(text, 3.2f, isAlert));
        }

        public void PlaySfx(string name, float vol)
        {
            EventBus.Publish(new SoundEffectEvent(name, vol));
        }
    }
}
