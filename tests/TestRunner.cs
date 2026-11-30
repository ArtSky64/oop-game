using System;
using System.Collections.Generic;
using SubZeroProtocol.Core.Entities;
using SubZeroProtocol.Core.Interfaces;
using SubZeroProtocol.Core.Items;
using SubZeroProtocol.Core.Math;
using SubZeroProtocol.Core.Patterns;
using SubZeroProtocol.Core.Simulation;
using SubZeroProtocol.Core.World;

namespace SubZeroProtocol.Tests
{
    public static class TestRunner
    {
        private static int _passed;
        private static int _failed;

        public static int Main()
        {
            Console.WriteLine("=== Object-17: Sub-Zero Protocol — OOP & Architecture Test Suite ===");

            Run("ObjectPool reuses instances without extra allocations", TestObjectPoolReuse);
            Run("Observer EventBus delivers sound & respects wall attenuation", TestObserverEventBusAndWallDampening);
            Run("Polymorphic IDamageable works uniformly on Enemy, Door, and Player", TestPolymorphicIDamageable);
            Run("StateMachine transitions Shambler Patrol -> Investigate -> Stunned", TestStateMachineTransitions);
            Run("ISP: AcidSpitter & Lurker implement ILightSensitive while SporeCyst & Shambler do not", TestInterfaceSegregationLight);
            Run("Amalgam is deaf to quiet steps & takes bonus back/explosive damage", TestAmalgamStealthAndWeakspot);
            Run("SporeCyst explodes on loud noise and drains player filter", TestSporeCystNoiseDetonation);
            Run("Abstract Factory produces floor-appropriate tiers for Floors 1-3", TestEnemyFactoryByFloor);
            Run("FloorGenerator builds 9 connected rooms reachable via A* from spawn", TestFloorConnectivityAndAStar);
            Run("DoorInteractable supports opening, barricading, and breaking", TestDoorBarricadeAndBreak);
            Run("CraftingService consumes ingredients and adds crafted items", TestInventoryAndCrafting);
            Run("CampaignState transfers artifacts to credits and preserves stash", TestCampaignExtractionAndFail);
            Run("GameWorld extraction holdout completes and sets Extracted outcome", TestGameWorldExtractionFlow);
            Run("Floor exploration & persistent blood decals update on movement and kills", TestExplorationAndBloodDecals);
            Run("Swept bullet collision prevents tunneling and registers point-blank & melee hits", TestSweptShootingAndMelee);
            Run("IWeapon strategy switching & Shotgun multi-pellet spread", TestWeaponStrategySwitching);
            Run("New monster types: Bloater blast, Mimic light reveal, and Overlord drop", TestNewMonsterMechanics);
            Run("Split weapon ammo types, Playboy valuables, and Timed item usage", TestSplitAmmoPlayboyAndTimedItems);
            Run("Non-linear floor pickups, Breaker vault unlock, and Playable Hub map", TestGroundPickupsBreakerAndHub);
            Run("Sparse ground loot, breakable wooden crates, planks barricade, and tactical pace", TestSparseFloorLootWoodenBoxesPlanksAndSlowPace);

            Console.WriteLine("----------------------------------------------------------------");
            Console.WriteLine(string.Format("TOTAL: {0} passed, {1} failed", _passed, _failed));
            return _failed == 0 ? 0 : 1;
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("[PASS] " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("[FAIL] " + name + " -> " + ex.Message);
            }
        }

        private static void Assert(bool cond, string msg)
        {
            if (!cond) throw new Exception(msg);
        }

        private static void TestObjectPoolReuse()
        {
            ObjectPool<Projectile> pool = new ObjectPool<Projectile>(() => new Projectile(), 2);
            Assert(pool.PooledCount == 2 && pool.ActiveCount == 0, "Initial prewarm mismatch");

            Projectile p1 = pool.Spawn();
            Projectile p2 = pool.Spawn();
            Assert(pool.TotalCreated == 2 && pool.ActiveCount == 2, "Should reuse prewarmed items");

            pool.Despawn(p1);
            Assert(pool.PooledCount == 1 && pool.ActiveCount == 1 && !p1.IsActive, "Despawn failed");

            Projectile p3 = pool.Spawn();
            Assert(object.ReferenceEquals(p1, p3) && pool.TotalCreated == 2, "Pool did not reuse despawned object");
        }

        private static void TestObserverEventBusAndWallDampening()
        {
            GameEventBus bus = new GameEventBus();
            ShamblerEnemy shambler = new ShamblerEnemy(new Vec2(100, 0));
            bus.RegisterNoiseListener(shambler);

            // Distance 100, radius 200, 0 walls -> should hear
            bus.EmitNoise(new NoiseEvent(Vec2.Zero, 200f, 1.0f, false, true, NoiseCategory.Gunshot), (a, b) => 0);
            Assert(shambler.HasHeardTarget, "Shambler should hear unobstructed noise");

            // Reset and put 4 walls between -> 0.72^4 = 0.268 -> effective radius < 100 -> should NOT hear
            ShamblerEnemy farShambler = new ShamblerEnemy(new Vec2(120, 0));
            bus.RegisterNoiseListener(farShambler);
            bus.EmitNoise(new NoiseEvent(Vec2.Zero, 200f, 1.0f, false, true, NoiseCategory.Footstep), (a, b) => 4);
            Assert(!farShambler.HasHeardTarget, "Wall attenuation should muffle distant footstep");
        }

        private static void TestPolymorphicIDamageable()
        {
            Inventory inv = new Inventory();
            List<IDamageable> targets = new List<IDamageable>();
            targets.Add(new Player(Vec2.Zero, inv));
            targets.Add(new ShamblerEnemy(new Vec2(10, 0)));
            targets.Add(new DoorInteractable(2, 2, true, 90f));

            DamageInfo dmg = new DamageInfo(20f, DamageKind.Bullet, new Vec2(1, 0), null);
            for (int i = 0; i < targets.Count; i++)
            {
                float before = targets[i].CurrentHp;
                targets[i].TakeDamage(dmg);
                Assert(targets[i].CurrentHp < before, "IDamageable target did not lose HP");
            }
        }

        private static void TestStateMachineTransitions()
        {
            GameWorld world = new GameWorld(new Inventory(), 123);
            ShamblerEnemy enemy = new ShamblerEnemy(new Vec2(200, 200));
            enemy.InitializeAI(world);
            Assert(enemy.FSM.CurrentState == PatrolState.Instance, "Should start in PatrolState");

            enemy.OnNoiseHeard(new Vec2(250, 200), 300f, 1.0f, false);
            Assert(enemy.FSM.CurrentState == InvestigateSoundState.Instance, "Should transition to InvestigateSoundState");

            enemy.StunDuration = 1.0f;
            enemy.FSM.ChangeState(StunnedState.Instance);
            Assert(enemy.FSM.CurrentState == StunnedState.Instance, "Should transition to StunnedState");
        }

        private static void TestInterfaceSegregationLight()
        {
            BaseEnemy spitter = new AcidSpitterEnemy(Vec2.Zero);
            BaseEnemy lurker = new LurkerEnemy(Vec2.Zero);
            BaseEnemy siren = new SirenEnemy(Vec2.Zero);
            BaseEnemy shambler = new ShamblerEnemy(Vec2.Zero);
            BaseEnemy cyst = new SporeCystEnemy(Vec2.Zero);

            Assert(spitter is ILightSensitive, "AcidSpitter must be ILightSensitive");
            Assert(lurker is ILightSensitive, "Lurker must be ILightSensitive");
            Assert(siren is ILightSensitive, "Siren must be ILightSensitive");
            Assert(!(shambler is ILightSensitive), "Blind Shambler must NOT be ILightSensitive");
            Assert(!(cyst is ILightSensitive), "SporeCyst must NOT be ILightSensitive");
        }

        private static void TestAmalgamStealthAndWeakspot()
        {
            AmalgamEnemy amalgam = new AmalgamEnemy(Vec2.Zero);
            amalgam.FacingAngle = 0f; // facing +X

            // Deaf to quiet step
            amalgam.OnNoiseHeard(new Vec2(50, 0), 200f, 0.2f, true);
            Assert(!amalgam.HasHeardTarget, "Amalgam must ignore quiet steps");

            // Front bullet reduced damage (0.45x)
            float hpBefore = amalgam.CurrentHp;
            amalgam.TakeDamage(new DamageInfo(20f, DamageKind.Bullet, new Vec2(-1, 0), null));
            float frontLost = hpBefore - amalgam.CurrentHp;

            // Back bullet bonus damage (2.4x)
            float hpMid = amalgam.CurrentHp;
            amalgam.TakeDamage(new DamageInfo(20f, DamageKind.Bullet, new Vec2(1, 0), null));
            float backLost = hpMid - amalgam.CurrentHp;

            Assert(backLost > frontLost * 3.0f, "Back weakspot damage must greatly exceed front armor");
        }

        private static void TestSporeCystNoiseDetonation()
        {
            Inventory inv = new Inventory();
            GameWorld world = new GameWorld(inv, 77);
            float filterBefore = world.Player.FilterRemaining;

            SporeCystEnemy cyst = new SporeCystEnemy(world.Player.Position + new Vec2(30, 0));
            cyst.InitializeAI(world);
            cyst.OnNoiseHeard(world.Player.Position, 300f, 1.5f, false);

            Assert(cyst.IsDestroyed, "SporeCyst must burst on loud nearby noise");
            Assert(world.Player.FilterRemaining < filterBefore, "Spore burst must drain player gas filter");
        }

        private static void TestEnemyFactoryByFloor()
        {
            Random rng = new Random(10);
            IFloorEnemyFactory f1 = EnemyFactoryProvider.ForFloor(1);
            IFloorEnemyFactory f3 = EnemyFactoryProvider.ForFloor(3);

            BaseEnemy e1 = f1.CreateEliteEnemy(Vec2.Zero, rng);
            BaseEnemy e3 = f3.CreateEliteEnemy(Vec2.Zero, rng);

            Assert(e1.Tier != EnemyTier.Elite, "Floor 1 should not spawn Tier Elite");
            Assert(e3.Tier == EnemyTier.Elite, "Floor 3 elite factory must spawn Elite enemy");
        }

        private static void TestFloorConnectivityAndAStar()
        {
            FloorGenerator gen = new FloorGenerator(999);
            for (int floor = 1; floor <= 3; floor++)
            {
                FloorMap map = gen.GenerateFloor(floor);
                Assert(map.Rooms.Count == 9, "Each floor must have 9 rooms");
                Assert(map.Valves.Count >= 1, "Floor must have a GasLeak room with Valve");

                for (int r = 0; r < map.Rooms.Count; r++)
                {
                    Vec2 center = map.Rooms[r].WorldCenter(FloorMap.TileSize);
                    // Ensure path exists from player spawn to every room center (allowing breaking doors)
                    if (Vec2.Distance(map.PlayerSpawn, center) > 60f)
                    {
                        // Nudge target if center happens to be a pillar
                        Vec2 target = center;
                        int tx = (int)(target.X / FloorMap.TileSize);
                        int ty = (int)(target.Y / FloorMap.TileSize);
                        if (map.IsSolidTile(tx, ty))
                            target = new Vec2((map.Rooms[r].TileX + 1.5f) * FloorMap.TileSize, (map.Rooms[r].TileY + 1.5f) * FloorMap.TileSize);

                        List<Vec2> path = Pathfinder2D.FindPath(map, map.PlayerSpawn, target, true);
                        Assert(path.Count > 0, string.Format("Room {0} on floor {1} is unreachable!", r, floor));
                    }
                }
            }
        }

        private static void TestDoorBarricadeAndBreak()
        {
            DoorInteractable door = new DoorInteractable(5, 5, true, 90f);
            Assert(!door.IsOpen && !door.IsBarricaded, "Initial door state invalid");

            door.Interact(null);
            Assert(door.IsOpen, "Door should open");

            door.TryBarricade(true);
            Assert(!door.IsOpen && door.IsBarricaded && door.MaxHp > 150f, "Barricading must close and reinforce door");

            door.TakeDamage(new DamageInfo(500f, DamageKind.Explosive, Vec2.Zero, null));
            Assert(door.IsDestroyed && door.IsOpen, "Destroyed door must clear passage");
        }

        private static void TestInventoryAndCrafting()
        {
            Inventory inv = new Inventory();
            inv.Add(ItemId.Scrap, 2);
            inv.Add(ItemId.Reagent, 1);

            CraftingRecipe medkitRecipe = ItemRegistry.Recipes[0]; // Medkit = 1 Reagent + 1 Scrap
            Assert(CraftingService.TryCraft(inv, medkitRecipe), "Should craft Medkit");
            Assert(inv.GetCount(ItemId.Medkit) == 1 && inv.GetCount(ItemId.Scrap) == 1 && inv.GetCount(ItemId.Reagent) == 0,
                "Crafting counts mismatch");
        }

        private static void TestCampaignExtractionAndFail()
        {
            CampaignState camp = new CampaignState();
            int startCredits = camp.Credits;

            Inventory loot = new Inventory();
            loot.Add(ItemId.IlyinDisk, 1); // 260 credits
            loot.Add(ItemId.PistolAmmo, 10);

            camp.OnRaidExtracted(loot, new List<WeaponId> { WeaponId.Shotgun }, new Dictionary<EnemyKind, int> { { EnemyKind.Shambler, 3 } });
            Assert(camp.Credits == startCredits + 260, "Artifact value not credited");
            Assert(camp.UnlockedLore.Count == 1, "Lore should unlock on IlyinDisk extraction");
            Assert(camp.RaidsCompleted == 1, "Raid counter mismatch");
            Assert(camp.UnlockedWeapons.Contains(WeaponId.Shotgun), "Extracted weapon should unlock");
            Assert(camp.BestiaryKills[EnemyKind.Shambler] == 3, "Bestiary kills must persist");
        }

        private static void TestGameWorldExtractionFlow()
        {
            Inventory gear = new Inventory();
            gear.Add(ItemId.PistolAmmo, 16);
            GameWorld world = new GameWorld(gear, 55);

            // Move near elevator console and trigger extraction
            world.Player.Position = world.Map.ElevatorConsole.Position;
            world.TryInteractNearest();
            Assert(world.ExtractionInProgress, "Extraction should start on Floor 1");

            // Simulate 14.5 seconds of surviving (keep player alive for test)
            for (int i = 0; i < 300; i++)
            {
                world.Player.InvulnTimer = 1.0f;
                world.Update(0.05f, Vec2.Zero, world.Player.Position + new Vec2(100, 0), false, false);
            }

            Assert(world.ExtractionLiftReady, "Extraction lift should be ready after holdout");
            // Step onto Elevator Pad -> auto extraction must succeed!
            world.Player.Position = world.Map.PlayerSpawn; // PlayerSpawn is inside ElevatorPad!
            world.Update(0.016f, Vec2.Zero, world.Player.Position + new Vec2(100, 0), false, false);
            Assert(world.Outcome == RaidOutcome.Extracted, "Stepping onto ready ElevatorPad must auto-extract");
        }

        private static void TestExplorationAndBloodDecals()
        {
            Inventory gear = new Inventory();
            gear.Add(ItemId.PistolAmmo, 16);
            GameWorld world = new GameWorld(gear, 88);

            world.Update(0.016f, Vec2.Zero, world.Player.Position + new Vec2(120, 0), false, false);
            int ptx = (int)(world.Player.Position.X / FloorMap.TileSize);
            int pty = (int)(world.Player.Position.Y / FloorMap.TileSize);
            Assert(world.Map.IsTileExplored(ptx, pty), "Player tile should be marked explored");

            ShamblerEnemy target = new ShamblerEnemy(world.Player.Position + new Vec2(60, 0));
            target.InitializeAI(world);
            target.OnKilled += e => { };
            world.Enemies.Add(target);

            // Kill enemy via GameWorld bullet or direct damage -> wait, OnKilled decal is bound in AttachEnemy, so test existing enemy!
            BaseEnemy existing = world.Enemies[0];
            int decalsBefore = world.Decals.Count;
            existing.TakeDamage(new DamageInfo(999f, DamageKind.Explosive, new Vec2(1, 0), world.Player));
            Assert(world.Decals.Count > decalsBefore, "Killing an enemy must leave a persistent floor decal");
        }

        private static void TestSweptShootingAndMelee()
        {
            Inventory gear = new Inventory();
            gear.Add(ItemId.PistolAmmo, 16);
            GameWorld world = new GameWorld(gear, 91);

            // Spawn fast small Crawler right in front of player in clear elevator pad
            Vec2 targetPos = world.Player.Position + new Vec2(28f, 0f);
            CrawlerEnemy crawler = new CrawlerEnemy(targetPos);
            crawler.InitializeAI(world);
            world.Enemies.Add(crawler);

            float hpBefore = crawler.CurrentHp;
            world.Update(0.016f, Vec2.Zero, targetPos, false, false);
            Assert(world.TryFireWeapon(), "Weapon must fire");

            // Simulate large single dt (0.045s => ~37px jump, larger than Crawler 11px radius!)
            world.Update(0.045f, Vec2.Zero, targetPos, false, false);
            Assert(crawler.CurrentHp < hpBefore, "Swept bullet collision must hit small enemy without tunneling");
            Assert(world.Player.HitMarkerTimer > 0f, "Hit marker feedback should activate on hit");

            // Test close-range melee attack
            float hpMid = crawler.CurrentHp;
            Assert(world.TryMeleeAttack(), "Melee bash should connect at close range");
            Assert(crawler.CurrentHp < hpMid, "Melee bash must damage enemy");
        }

        private static void TestWeaponStrategySwitching()
        {
            Inventory gear = new Inventory();
            gear.Add(ItemId.PistolAmmo, 30);
            GameWorld world = new GameWorld(gear, 101, new List<WeaponId> { WeaponId.Pistol, WeaponId.Shotgun, WeaponId.Rifle }, false);

            Assert(world.Player.ActiveWeapon.Id == WeaponId.Pistol, "Must start with Pistol");
            world.Player.CycleWeapon(1);
            Assert(world.Player.ActiveWeapon.Id == WeaponId.Shotgun, "Must cycle to Shotgun");
            Assert(world.TryFireWeapon(), "Shotgun must fire");
            Assert(world.ProjectilePool.ActiveCount == 5, "Shotgun must spawn 5 pellets per shot");

            world.Player.CycleWeapon(1);
            Assert(world.Player.ActiveWeapon.Id == WeaponId.Rifle, "Must cycle to Rifle");
        }

        private static void TestNewMonsterMechanics()
        {
            Inventory gear = new Inventory();
            gear.Add(ItemId.PistolAmmo, 20);
            GameWorld world = new GameWorld(gear, 102);

            MimicCrateEnemy mimic = new MimicCrateEnemy(world.Player.Position + new Vec2(50, 0));
            mimic.InitializeAI(world);
            Assert(mimic.FSM.CurrentState == MimicDisguisedState.Instance, "Mimic starts disguised");
            mimic.OnDirectLightExposure(0.8f, 1.0f, false);
            Assert(mimic.FSM.CurrentState == StunnedState.Instance, "Direct flashlight exposes and stuns Mimic");

            BloaterEnemy bloater = new BloaterEnemy(world.Player.Position + new Vec2(200, 0));
            bloater.InitializeAI(world);
            int puddlesBefore = world.AcidPuddlePool.ActiveCount;
            bloater.TakeDamage(new DamageInfo(500f, DamageKind.Explosive, Vec2.Zero, world.Player));
            Assert(world.AcidPuddlePool.ActiveCount > puddlesBefore, "Bloater explosion must leave acid puddle");

            OverlordEnemy boss = new OverlordEnemy(world.Player.Position + new Vec2(250, 0));
            boss.InitializeAI(world);
            boss.TakeDamage(new DamageInfo(999f, DamageKind.Explosive, Vec2.Zero, world.Player));
            Assert(world.Player.RaidInventory.Has(ItemId.IlyinDisk, 1), "Overlord boss must drop IlyinDisk");
        }

        private static void TestSplitAmmoPlayboyAndTimedItems()
        {
            Inventory gear = new Inventory();
            gear.Add(ItemId.PistolAmmo, 8);
            gear.Add(ItemId.Medkit, 1);
            gear.Add(ItemId.PlayboyMagazine, 1);
            GameWorld world = new GameWorld(gear, 111, new List<WeaponId> { WeaponId.Pistol, WeaponId.Shotgun }, false);

            // Shotgun cannot reload from PistolAmmo!
            world.Player.CycleWeapon(1);
            world.Player.MagAmmo = 0;
            Assert(!world.Player.StartReload(), "Shotgun must not reload with PistolAmmo");
            gear.Add(ItemId.ShotgunShells, 6);
            Assert(world.Player.StartReload(), "Shotgun must reload with ShotgunShells");

            // Playboy magazine is a high-value QuestArtifact
            Assert(ItemRegistry.Get(ItemId.PlayboyMagazine).CreditValue == 190, "Playboy value mismatch");
            Assert(gear.CountQuestArtifacts() == 1, "Playboy should count as valuable artifact");

            // Timed Medkit usage takes 2.2s and heals +45 HP
            world.Player.TakeDamage(new DamageInfo(50f, DamageKind.Melee, Vec2.Zero, null));
            float damagedHp = world.Player.CurrentHp;
            Assert(world.Player.StartUseMedkit(), "Should start timed bandaging");
            Assert(world.Player.CurrentHp == damagedHp, "Timed heal must NOT apply instantly");
            for (int i = 0; i < 46; i++)
                world.Player.UpdateTimedAction(0.05f);
            Assert(!world.Player.IsUsingItem && world.Player.CurrentHp > damagedHp + 40f, "Medkit must finish after 2.2s");
        }

        private static void TestGroundPickupsBreakerAndHub()
        {
            FloorGenerator gen = new FloorGenerator(321);
            FloorMap hub = gen.GenerateHubMap();
            Assert(hub.IsHubMap && hub.Interactables.Count == 5, "Hub room must have 5 interactive stations");

            GameWorld world = new GameWorld(new Inventory(), 322);
            int crateCount = 0;
            for (int i = 0; i < world.Map.Interactables.Count; i++)
                if (world.Map.Interactables[i] is LootCrateInteractable) crateCount++;
            Assert(world.Map.GroundItems.Count >= 1 && world.Map.GroundItems.Count < crateCount,
                "Ground items must be sparse and rarer than containers (crates: " + crateCount + ", floor: " + world.Map.GroundItems.Count + ")");
            Assert(world.Map.Props.Count >= 8, "Rooms must be decorated with distinct 2.5D props");

            // Find security locked door & breaker switch
            BreakerSwitchInteractable breaker = null;
            DoorInteractable lockedDoor = null;
            for (int i = 0; i < world.Map.Interactables.Count; i++)
            {
                if (world.Map.Interactables[i] is BreakerSwitchInteractable)
                    breaker = (BreakerSwitchInteractable)world.Map.Interactables[i];
            }
            for (int d = 0; d < world.Map.Doors.Count; d++)
            {
                if (world.Map.Doors[d].IsSecurityLocked) lockedDoor = world.Map.Doors[d];
            }
            Assert(breaker != null && lockedDoor != null, "Floor must have Breaker switch and Security-locked Vault door");
            breaker.Interact(world.Player);
            Assert(!lockedDoor.IsSecurityLocked, "Flipping breaker must unlock security vault doors");

            // Pick up a physical floor item
            GroundItemInteractable gi = world.Map.GroundItems[0];
            world.Player.Position = gi.Position;
            world.TryInteractNearest();
            Assert(gi.IsPickedUp, "Ground item must be picked up on interact");
        }

        private static void TestSparseFloorLootWoodenBoxesPlanksAndSlowPace()
        {
            GameWorld world = new GameWorld(new Inventory(), 404);
            world.Player.Posture = MovementPosture.Walk;
            float walkSpd = world.Player.GetEffectiveSpeed();
            Assert(walkSpd > 80f && walkSpd < 120f, "Slower tactical walk speed expected (got " + walkSpd + ")");
            Assert(new ShamblerEnemy(Vec2.Zero).MoveSpeed < 80f, "Enemies should move slower for reaction time");

            Assert(world.Map.WoodenBoxes.Count >= 3, "Floor must contain breakable wooden crates");
            WoodenBoxInteractable wb = world.Map.WoodenBoxes[0];
            wb.DropsPlanks = true;
            wb.PlankCount = 2;
            wb.SingleDropItem = ItemId.Scrap;
            wb.SingleDropAmount = 1;

            world.Player.Position = wb.Position - new Vec2(32f, 0f);
            world.Player.FacingAngle = 0f;
            for (int hit = 0; hit < 4 && !wb.IsDestroyed; hit++)
            {
                world.Player.MeleeCooldown = 0f;
                world.TryMeleeAttack();
            }
            Assert(wb.IsDestroyed, "Melee bash should smash wooden crate");
            world.Player.Position = wb.Position;
            world.TryInteractNearest();
            world.TryInteractNearest();
            Assert(world.Player.RaidInventory.GetCount(ItemId.Planks) >= 2, "Breaking wooden crate must yield Planks pickup");
            Assert(world.Player.RaidInventory.GetCount(ItemId.Scrap) >= 1, "Breaking wooden crate should yield single-type item drop");

            DoorInteractable targetDoor = null;
            for (int i = 0; i < world.Map.Doors.Count; i++)
            {
                DoorInteractable cand = world.Map.Doors[i];
                if (!cand.IsDestroyed && !cand.IsSecurityLocked && !cand.IsBarricaded)
                {
                    targetDoor = cand;
                    break;
                }
            }
            Assert(targetDoor != null, "Floor must have an accessible unlocked door");
            if (targetDoor.IsOpen) targetDoor.Interact(world.Player);
            world.Player.Position = targetDoor.Position + new Vec2(28f, 0f);

            int planks = world.Player.RaidInventory.GetCount(ItemId.Planks);
            if (planks > 0) world.Player.RaidInventory.Remove(ItemId.Planks, planks);
            world.TryBarricadeNearestDoor();
            Assert(!targetDoor.IsBarricaded, "Barricading must fail when player has 0 planks");

            world.Player.RaidInventory.Add(ItemId.Planks, 1);
            world.TryBarricadeNearestDoor();
            Assert(targetDoor.IsBarricaded, "Door should now be barricaded");
            Assert(world.Player.RaidInventory.GetCount(ItemId.Planks) == 0, "Barricading must consume 1 plank");
        }
    }
}
