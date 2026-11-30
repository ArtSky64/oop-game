using System;
using System.Collections.Generic;
using SubZeroProtocol.Core.Items;
using SubZeroProtocol.Core.Math;

namespace SubZeroProtocol.Core.World
{
    /// <summary>
    /// Non-linear asymmetric bunker layout generator featuring distinct corridors,
    /// diverse themed rooms (offices, cafeterias, overgrown tech sectors, labs),
    /// primary container/cabinet loot, breakable plank crates, and sparse loose pickups.
    /// </summary>
    public class FloorGenerator
    {
        private readonly Random _rng;

        public FloorGenerator(int seed)
        {
            _rng = new Random(seed);
        }

        public FloorMap GenerateHubMap()
        {
            const int w = 18;
            const int h = 14;
            FloorMap map = new FloorMap(0, "Убежище на поверхности", w, h);
            map.IsHubMap = true;

            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    map.SetTile(x, y, (x <= 1 || y <= 1 || x >= w - 2 || y >= h - 2) ? TileType.Wall : TileType.Floor);

            // Cozy rug / steel elevator zone inside Hub
            for (int y = 8; y <= 10; y++)
                for (int x = 3; x <= 6; x++)
                    map.SetTile(x, y, TileType.CarpetFloor);

            RoomInfo hubRoom = new RoomInfo
            {
                GridX = 0, GridY = 0,
                TileX = 2, TileY = 2, TileW = w - 4, TileH = h - 4,
                Theme = RoomTheme.SurfaceHub,
                Hazard = HazardType.None,
                Discovered = true,
                DisplayName = "Убежище (Поверхность)"
            };
            map.Rooms.Add(hubRoom);

            map.SetTile(6, 2, TileType.Pillar);
            map.SetTile(6, 3, TileType.Furniture);
            map.SetTile(3, 5, TileType.Furniture);
            map.SetTile(9, 2, TileType.Furniture);
            map.SetTile(12, 8, TileType.Pillar);

            map.Props.Add(new RoomProp(new Vec2(12.5f * FloorMap.TileSize, 3.5f * FloorMap.TileSize), PropKind.PipeCluster));
            map.Props.Add(new RoomProp(new Vec2(5.0f * FloorMap.TileSize, 11.2f * FloorMap.TileSize), PropKind.FilingCabinet));

            for (int y = 5; y <= 7; y++)
                for (int x = 13; x <= 15; x++)
                    map.SetTile(x, y, TileType.ElevatorPad);

            float ts = FloorMap.TileSize;
            map.PlayerSpawn = new Vec2(7.5f * ts, 7.5f * ts);

            map.Interactables.Add(new HubStationInteractable(new Vec2(3.5f * ts, 3.5f * ts), HubStationKind.StashAndLoadout, "Сейф: Хранилище и Рюкзак"));
            map.Interactables.Add(new HubStationInteractable(new Vec2(9.5f * ts, 3.5f * ts), HubStationKind.Workbench, "Верстак (Крафт)"));
            map.Interactables.Add(new HubStationInteractable(new Vec2(4.0f * ts, 10.0f * ts), HubStationKind.ArmoryShop, "Оружейный шкаф и Рынок"));
            map.Interactables.Add(new HubStationInteractable(new Vec2(10.0f * ts, 10.0f * ts), HubStationKind.ArchiveAndGuide, "Терминал: Гайд и Архив Ильина"));
            map.Interactables.Add(new HubStationInteractable(new Vec2(14.5f * ts, 6.5f * ts), HubStationKind.ElevatorDescend, "ГРУЗОВОЙ ЛИФТ: Спуск в «Горизонт-4»"));

            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    map.MarkExplored(x, y);

            return map;
        }

        public FloorMap GenerateFloor(int floorNumber)
        {
            const int mapW = 48;
            const int mapH = 40;

            string sectorName;
            if (floorNumber == 1) sectorName = "Этаж 1: Административно-бытовой сектор";
            else if (floorNumber == 2) sectorName = "Этаж 2: Лабораторный виварий";
            else sectorName = "Этаж 3: Главный реактор и Матерь-Грибница";

            FloorMap map = new FloorMap(floorNumber, sectorName, mapW, mapH);

            for (int y = 0; y < mapH; y++)
                for (int x = 0; x < mapW; x++)
                    map.SetTile(x, y, TileType.Wall);

            List<RoomInfo> rooms = BuildNonLinearRoomBlueprints(floorNumber);
            for (int i = 0; i < rooms.Count; i++)
            {
                map.Rooms.Add(rooms[i]);
                CarveAndDecorateRoom(map, rooms[i], floorNumber);
            }

            // Connect with distinct corridors, doors, shortcuts, and security vault
            ConnectCorridor(map, rooms[0], rooms[1], true, false);
            ConnectCorridor(map, rooms[1], rooms[2], true, false);
            ConnectCorridor(map, rooms[0], rooms[3], true, false);
            ConnectCorridor(map, rooms[3], rooms[4], true, false);
            ConnectCorridor(map, rooms[0], rooms[5], true, false);
            ConnectCorridor(map, rooms[5], rooms[6], true, false);
            ConnectCorridor(map, rooms[6], rooms[7], true, false);
            ConnectCorridor(map, rooms[7], rooms[0], true, false);
            ConnectCorridor(map, rooms[3], rooms[2], false, false); // Overgrown breach
            ConnectCorridor(map, rooms[7], rooms[8], true, true);   // Security Vault locked by Breaker OR Grenade
            ConnectCorridor(map, rooms[1], rooms[7], false, false); // Diagonal corridor bypass

            RoomInfo center = rooms[0];
            int cx = center.TileX + center.TileW / 2;
            int cy = center.TileY + center.TileH / 2;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                    map.SetTile(cx + dx, cy + dy, TileType.ElevatorPad);

            map.PlayerSpawn = new Vec2((cx + 0.5f) * FloorMap.TileSize, (cy + 1.8f) * FloorMap.TileSize);
            map.ElevatorConsole = new ElevatorConsoleInteractable(
                new Vec2((cx + 0.5f) * FloorMap.TileSize, (cy - 1.2f) * FloorMap.TileSize),
                floorNumber);
            map.Interactables.Add(map.ElevatorConsole);

            PopulateLootAndEnemies(map, rooms, floorNumber);
            return map;
        }

        private List<RoomInfo> BuildNonLinearRoomBlueprints(int floor)
        {
            int jx = _rng.Next(-1, 2);
            int jy = _rng.Next(-1, 2);

            List<RoomInfo> list = new List<RoomInfo>();
            list.Add(MakeRoom(1, 1, 18, 15, 11, 9, RoomTheme.ElevatorShaft, HazardType.None, true, "Грузовая шахта лифта"));

            list.Add(MakeRoom(1, 0, 17 + jx, 3, 13, 8,
                floor == 1 ? RoomTheme.Cafeteria : floor == 2 ? RoomTheme.VivariumLab : RoomTheme.OvergrownTech,
                HazardType.None, false,
                floor == 1 ? "Столовая персонала" : floor == 2 ? "Зал вивария" : "Заросший техузел"));

            list.Add(MakeRoom(2, 0, 34, 4 + jy, 10, 10,
                floor == 3 ? RoomTheme.MyceliumCore : (floor == 2 ? RoomTheme.OvergrownTech : RoomTheme.Archive),
                _rng.Next(2) == 0 ? HazardType.Strobe : HazardType.None,
                false, floor == 3 ? "Гнездо Матери-Грибницы" : floor == 2 ? "Заросший вентблок" : "Северный архив"));

            list.Add(MakeRoom(2, 1, 33, 17, 11, 9,
                floor == 1 ? RoomTheme.AdminOffice : RoomTheme.ContainmentBox,
                HazardType.GasLeak, false,
                floor == 1 ? "Офис администрации (Утечка)" : "Гермобокс биозащиты"));

            list.Add(MakeRoom(2, 2, 32 + jx, 29, 11, 8,
                RoomTheme.GeneratorRoom, HazardType.Strobe, false, "Щитовая и генераторная"));

            list.Add(MakeRoom(1, 2, 19, 28, 9, 8,
                floor == 1 ? RoomTheme.OvergrownTech : RoomTheme.MaintenanceTunnel,
                HazardType.Flooded, false,
                floor == 1 ? "Затопленный техблок с порослью" : "Затопленный коллектор"));

            list.Add(MakeRoom(0, 2, 4, 27 + jy, 11, 9,
                floor == 1 ? RoomTheme.Archive : RoomTheme.VivariumLab,
                HazardType.None, false, floor == 1 ? "Старый архив АСУ" : "Операционный блок"));

            list.Add(MakeRoom(0, 1, 3, 14, 11, 10,
                floor == 1 ? RoomTheme.AdminOffice : floor == 2 ? RoomTheme.ContainmentBox : RoomTheme.ReactorHall,
                HazardType.None, false,
                floor == 1 ? "Кабинеты учёта" : floor == 2 ? "Сектор карантина" : "Реакторный зал"));

            list.Add(MakeRoom(0, 0, 4, 3, 10, 8,
                RoomTheme.SecurityVault, HazardType.None, false, "Спецхран (Закрытый бункер)"));

            return list;
        }

        private RoomInfo MakeRoom(int gx, int gy, int tx, int ty, int tw, int th, RoomTheme theme, HazardType haz, bool disc, string name)
        {
            return new RoomInfo
            {
                GridX = gx, GridY = gy,
                TileX = tx, TileY = ty, TileW = tw, TileH = th,
                Theme = theme, Hazard = haz, Discovered = disc, DisplayName = name
            };
        }

        private void CarveAndDecorateRoom(FloorMap map, RoomInfo room, int floor)
        {
            TileType baseFloor = TileType.Floor;
            if (room.Hazard == HazardType.Flooded) baseFloor = TileType.Water;
            else if (room.Theme == RoomTheme.OvergrownTech) baseFloor = TileType.OvergrownFloor;
            else if (room.Theme == RoomTheme.MyceliumCore) baseFloor = TileType.BiolumFloor;
            else if (room.Theme == RoomTheme.GeneratorRoom || room.Theme == RoomTheme.ReactorHall) baseFloor = TileType.SteelGrate;
            else if (room.Theme == RoomTheme.AdminOffice) baseFloor = TileType.CarpetFloor;

            for (int y = room.TileY; y < room.TileY + room.TileH; y++)
            {
                for (int x = room.TileX; x < room.TileX + room.TileW; x++)
                {
                    TileType t = baseFloor;
                    if (room.Theme == RoomTheme.AdminOffice && (x == room.TileX || x == room.TileX + room.TileW - 1 || y == room.TileY || y == room.TileY + room.TileH - 1))
                        t = TileType.Floor; // wood border around office carpet
                    else if (room.Theme == RoomTheme.OvergrownTech && baseFloor != TileType.Water && _rng.NextDouble() < 0.35)
                        t = TileType.Floor;
                    else if (floor == 3 && baseFloor != TileType.Water && _rng.NextDouble() < 0.22)
                        t = TileType.BiolumFloor;
                    map.SetTile(x, y, t);
                }
            }

            if (room.Theme == RoomTheme.ElevatorShaft)
            {
                map.Props.Add(new RoomProp(new Vec2((room.TileX + 1.5f) * FloorMap.TileSize, (room.TileY + 1.5f) * FloorMap.TileSize), PropKind.PipeCluster));
                return;
            }

            int rx = room.TileX;
            int ry = room.TileY;
            float ts = FloorMap.TileSize;

            if (room.Theme == RoomTheme.AdminOffice)
            {
                PlaceSolidProp(map, rx + 3, ry + 3, PropKind.OfficeDesk);
                PlaceSolidProp(map, rx + room.TileW - 4, ry + 3, PropKind.OfficeDesk);
                PlaceSolidProp(map, rx + 2, ry + room.TileH - 3, PropKind.FilingCabinet);
                map.SetTile(rx + room.TileW / 2, ry + room.TileH / 2, TileType.Pillar);
            }
            else if (room.Theme == RoomTheme.Cafeteria)
            {
                PlaceSolidProp(map, rx + 3, ry + 3, PropKind.DiningTable);
                PlaceSolidProp(map, rx + 7, ry + 3, PropKind.DiningTable);
                PlaceSolidProp(map, rx + 3, ry + 5, PropKind.DiningTable);
                PlaceSolidProp(map, rx + room.TileW - 3, ry + 2, PropKind.KitchenFridge);
            }
            else if (room.Theme == RoomTheme.Archive)
            {
                PlaceSolidProp(map, rx + 3, ry + 2, PropKind.ArchiveRack);
                PlaceSolidProp(map, rx + 3, ry + 5, PropKind.ArchiveRack);
                PlaceSolidProp(map, rx + room.TileW - 4, ry + 4, PropKind.ArchiveRack);
            }
            else if (room.Theme == RoomTheme.VivariumLab || room.Theme == RoomTheme.ContainmentBox)
            {
                PlaceSolidProp(map, rx + 3, ry + 3, PropKind.BioPod);
                PlaceSolidProp(map, rx + room.TileW - 4, ry + 3, PropKind.BioPod);
                PlaceSolidProp(map, rx + room.TileW / 2, ry + room.TileH - 3, PropKind.OperatingTable);
            }
            else if (room.Theme == RoomTheme.GeneratorRoom || room.Theme == RoomTheme.ReactorHall)
            {
                PlaceSolidProp(map, rx + 3, ry + 2, PropKind.GeneratorUnit);
                PlaceSolidProp(map, rx + room.TileW - 4, ry + 2, PropKind.GeneratorUnit);
                map.SetTile(rx + 3, ry + room.TileH - 3, TileType.Pillar);
                map.SetTile(rx + room.TileW - 4, ry + room.TileH - 3, TileType.Pillar);
                map.Props.Add(new RoomProp(new Vec2((rx + 2.5f) * ts, (ry + 5.5f) * ts), PropKind.PipeCluster));
            }
            else if (room.Theme == RoomTheme.OvergrownTech || room.Theme == RoomTheme.MyceliumCore)
            {
                PlaceSolidProp(map, rx + 3, ry + 3, PropKind.GeneratorUnit);
                map.Props.Add(new RoomProp(new Vec2((rx + 2.5f) * ts, (ry + 2.5f) * ts), PropKind.FungalTendril));
                map.Props.Add(new RoomProp(new Vec2((rx + room.TileW - 2.5f) * ts, (ry + room.TileH - 2.5f) * ts), PropKind.FungalTendril));
                map.Props.Add(new RoomProp(new Vec2((rx + room.TileW / 2) * ts, (ry + 3.5f) * ts), PropKind.FungalTendril));
                map.Props.Add(new RoomProp(new Vec2((rx + 5.5f) * ts, (ry + 5.5f) * ts), PropKind.PipeCluster));
            }
            else if (room.Theme == RoomTheme.SecurityVault)
            {
                PlaceSolidProp(map, rx + 2, ry + 2, PropKind.FilingCabinet);
                PlaceSolidProp(map, rx + room.TileW - 3, ry + 2, PropKind.ArchiveRack);
            }
            else
            {
                map.Props.Add(new RoomProp(new Vec2((rx + 2.5f) * ts, (ry + 2.5f) * ts), PropKind.PipeCluster));
            }
        }

        private void PlaceSolidProp(FloorMap map, int tx, int ty, PropKind kind)
        {
            if (tx <= 1 || ty <= 1 || tx >= map.Width - 2 || ty >= map.Height - 2) return;
            map.SetTile(tx, ty, TileType.Furniture);
            map.Props.Add(new RoomProp(new Vec2((tx + 0.5f) * FloorMap.TileSize, (ty + 0.5f) * FloorMap.TileSize), kind));
        }

        private void ConnectCorridor(FloorMap map, RoomInfo a, RoomInfo b, bool withDoor, bool securityLocked)
        {
            int ax = a.TileX + a.TileW / 2;
            int ay = a.TileY + a.TileH / 2;
            int bx = b.TileX + b.TileW / 2;
            int by = b.TileY + b.TileH / 2;

            int xStep = ax < bx ? 1 : -1;
            int cx = ax;
            int cy = ay;
            int doorPlaced = 0;

            while (cx != bx)
            {
                CarveCorridorCell(map, cx, cy);
                CarveCorridorCell(map, cx, cy - 1);
                if (withDoor && doorPlaced == 0 && !a.ContainsWorldPoint(new Vec2((cx + 0.5f) * FloorMap.TileSize, (cy + 0.5f) * FloorMap.TileSize), FloorMap.TileSize) &&
                    !b.ContainsWorldPoint(new Vec2((cx + 0.5f) * FloorMap.TileSize, (cy + 0.5f) * FloorMap.TileSize), FloorMap.TileSize))
                {
                    PlaceDoorPair(map, cx, cy - 1, cx, cy, false, securityLocked);
                    doorPlaced = 1;
                }
                cx += xStep;
            }

            int yStep = ay < by ? 1 : -1;
            while (cy != by)
            {
                CarveCorridorCell(map, cx, cy);
                CarveCorridorCell(map, cx - 1, cy);
                if (withDoor && doorPlaced == 0 && !a.ContainsWorldPoint(new Vec2((cx + 0.5f) * FloorMap.TileSize, (cy + 0.5f) * FloorMap.TileSize), FloorMap.TileSize) &&
                    !b.ContainsWorldPoint(new Vec2((cx + 0.5f) * FloorMap.TileSize, (cy + 0.5f) * FloorMap.TileSize), FloorMap.TileSize))
                {
                    PlaceDoorPair(map, cx - 1, cy, cx, cy, true, securityLocked);
                    doorPlaced = 1;
                }
                cy += yStep;
            }
        }

        private void CarveCorridorCell(FloorMap map, int tx, int ty)
        {
            if (tx <= 1 || ty <= 1 || tx >= map.Width - 2 || ty >= map.Height - 2) return;
            TileType cur = map.GetTile(tx, ty);
            if (cur == TileType.Wall || cur == TileType.Void)
                map.SetTile(tx, ty, TileType.CorridorFloor);
        }

        private void PlaceDoorPair(FloorMap map, int x1, int y1, int x2, int y2, bool horiz, bool securityLocked)
        {
            DoorInteractable d1 = new DoorInteractable(x1, y1, horiz, securityLocked ? 140f : 90f);
            DoorInteractable d2 = new DoorInteractable(x2, y2, horiz, securityLocked ? 140f : 90f);
            d1.IsSecurityLocked = securityLocked;
            d2.IsSecurityLocked = securityLocked;
            d1.PartnerDoor = d2;
            d2.PartnerDoor = d1;
            map.Doors.Add(d1);
            map.Doors.Add(d2);
            map.Interactables.Add(d1);
            map.Interactables.Add(d2);
        }

        private void PopulateLootAndEnemies(FloorMap map, List<RoomInfo> rooms, int floor)
        {
            // Generator Room Breaker Switch unlocks Security Vault doors
            RoomInfo genRoom = rooms[4];
            BreakerSwitchInteractable breaker = new BreakerSwitchInteractable(FindClearSpot(map, genRoom));
            breaker.OnActivated += b =>
            {
                map.BreakerActivated = true;
                for (int d = 0; d < map.Doors.Count; d++)
                    if (map.Doors[d].IsSecurityLocked)
                        map.Doors[d].UnlockSecurityDoor();
            };
            map.Interactables.Add(breaker);

            // Place 1 breakable wooden crate right inside Elevator Shaft corner so player can get Planks for barricading!
            SpawnBreakableWoodenBox(map, rooms[0], true, ItemId.PistolAmmo, 3);

            for (int i = 1; i < rooms.Count; i++)
            {
                RoomInfo r = rooms[i];

                if (r.Hazard == HazardType.GasLeak)
                {
                    GasValveInteractable valve = new GasValveInteractable(FindClearSpot(map, r), r);
                    map.Valves.Add(valve);
                    map.Interactables.Add(valve);
                }

                // PRIMARY LOOT SOURCE: Lockers / Containers / Safes (6-8 per floor!)
                Dictionary<ItemId, int> containerLoot = new Dictionary<ItemId, int>();
                bool isHeavySafe = (i == 2 || i == 8 || (floor >= 2 && i == 6));
                string boxLabel = r.Theme == RoomTheme.AdminOffice ? "Картотечный шкаф" :
                                  r.Theme == RoomTheme.Cafeteria ? "Холодильник столовой" :
                                  r.Theme == RoomTheme.VivariumLab ? "Медбокс вивария" :
                                  isHeavySafe ? "Сейф лаборатории" : "Шкаф снабжения";

                if (r.Theme == RoomTheme.SecurityVault)
                {
                    containerLoot[floor == 3 ? ItemId.IlyinDisk : floor == 2 ? ItemId.SporeCapsule : ItemId.PunchCard] = 1;
                    containerLoot[ItemId.ShotgunShells] = 6;
                    containerLoot[ItemId.RifleAmmo] = 15;
                    containerLoot[ItemId.Medkit] = 1;
                }
                else if (isHeavySafe)
                {
                    containerLoot[floor == 3 ? ItemId.IlyinDisk : ItemId.SporeCapsule] = 1;
                    containerLoot[ItemId.Grenade] = 1;
                    containerLoot[ItemId.GasFilter] = 1;
                }
                else
                {
                    if (_rng.NextDouble() < 0.70) containerLoot[ItemId.PistolAmmo] = _rng.Next(4, 9);
                    if (_rng.NextDouble() < 0.45) containerLoot[ItemId.ShotgunShells] = _rng.Next(2, 5);
                    if (floor >= 2 && _rng.NextDouble() < 0.45) containerLoot[ItemId.RifleAmmo] = _rng.Next(8, 16);
                    if (_rng.NextDouble() < 0.55) containerLoot[ItemId.Scrap] = _rng.Next(1, 3);
                    if (_rng.NextDouble() < 0.48) containerLoot[ItemId.Reagent] = _rng.Next(1, 3);
                    if (_rng.NextDouble() < 0.40) containerLoot[ItemId.Battery] = 1;
                    if (_rng.NextDouble() < 0.35) containerLoot[ItemId.Medkit] = 1;
                    if (_rng.NextDouble() < 0.30) containerLoot[ItemId.Flare] = 1;
                    if (containerLoot.Count == 0) containerLoot[ItemId.PistolAmmo] = 5;
                }
                map.Interactables.Add(new LootCrateInteractable(FindClearSpot(map, r), boxLabel, isHeavySafe, containerLoot));

                // BREAKABLE WOODEN CRATES (chance for Planks + 1 small single-type item!)
                if (i == 1 || i == 3 || i == 5 || i == 7)
                {
                    bool dropPlanks = _rng.NextDouble() < 0.68;
                    ItemId? singleItem = PickSingleBoxDrop();
                    int singleAmt = singleItem == ItemId.PistolAmmo ? 3 : singleItem == ItemId.ShotgunShells ? 2 : 1;
                    SpawnBreakableWoodenBox(map, r, dropPlanks, singleItem, singleAmt);
                }

                // SPARSE PHYSICAL GROUND PICKUPS (only 2-3 rare special items on the floor — LESS frequent than boxes!)
                if (r.Theme == RoomTheme.MaintenanceTunnel || i == 5)
                {
                    SpawnGroundItem(map, r, ItemId.FuelCanister, 1, null);
                }
                else if (r.Theme == RoomTheme.SecurityVault)
                {
                    WeaponId? weaponDrop = floor == 2 ? (WeaponId?)WeaponId.Shotgun : floor == 3 ? (WeaponId?)WeaponId.Rifle : null;
                    SpawnGroundItem(map, r, ItemId.PlayboyMagazine, 1, weaponDrop);
                }
                else if (i == 3 && _rng.NextDouble() < 0.50)
                {
                    SpawnGroundItem(map, r, ItemId.PlayboyMagazine, 1, null);
                }

                int enemyCount = floor == 1 ? (_rng.NextDouble() < 0.70 ? 1 : 2) :
                                 floor == 2 ? _rng.Next(1, 3) : 2;
                for (int e = 0; e < enemyCount; e++)
                    map.EnemySpawns.Add(FindClearSpot(map, r));

                if (_rng.NextDouble() < (0.35 + floor * 0.14))
                    map.SporeCystSpawns.Add(FindEdgeClearSpot(map, r));
            }
        }

        private ItemId? PickSingleBoxDrop()
        {
            double r = _rng.NextDouble();
            if (r < 0.25) return ItemId.PistolAmmo;
            if (r < 0.42) return ItemId.ShotgunShells;
            if (r < 0.56) return ItemId.Scrap;
            if (r < 0.70) return ItemId.Medkit;
            if (r < 0.82) return ItemId.Flare;
            if (r < 0.92) return ItemId.Battery;
            return null; // Some crates only yield planks or splinter empty
        }

        private void SpawnBreakableWoodenBox(FloorMap map, RoomInfo r, bool dropsPlanks, ItemId? singleItem, int singleAmount)
        {
            WoodenBoxInteractable wb = new WoodenBoxInteractable(FindClearSpot(map, r), dropsPlanks, _rng.Next(1, 3), singleItem, singleAmount);
            map.WoodenBoxes.Add(wb);
            map.Interactables.Add(wb);
        }

        private void SpawnGroundItem(FloorMap map, RoomInfo r, ItemId id, int amount, WeaponId? weaponGrant)
        {
            GroundItemInteractable item = new GroundItemInteractable(FindClearSpot(map, r), id, amount, weaponGrant);
            map.GroundItems.Add(item);
            map.Interactables.Add(item);
        }

        private Vec2 FindClearSpot(FloorMap map, RoomInfo r)
        {
            for (int attempt = 0; attempt < 25; attempt++)
            {
                int tx = r.TileX + _rng.Next(1, r.TileW - 1);
                int ty = r.TileY + _rng.Next(1, r.TileH - 1);
                if (!map.IsSolidTile(tx, ty) && map.GetTile(tx, ty) != TileType.ElevatorPad)
                    return new Vec2((tx + 0.5f) * FloorMap.TileSize, (ty + 0.5f) * FloorMap.TileSize);
            }
            return r.WorldCenter(FloorMap.TileSize);
        }

        private Vec2 FindEdgeClearSpot(FloorMap map, RoomInfo r)
        {
            for (int attempt = 0; attempt < 20; attempt++)
            {
                bool vertical = _rng.Next(2) == 0;
                int tx = vertical ? (r.TileX + (_rng.Next(2) == 0 ? 1 : r.TileW - 2)) : r.TileX + _rng.Next(2, r.TileW - 2);
                int ty = !vertical ? (r.TileY + (_rng.Next(2) == 0 ? 1 : r.TileH - 2)) : r.TileY + _rng.Next(2, r.TileH - 2);
                if (!map.IsSolidTile(tx, ty))
                    return new Vec2((tx + 0.5f) * FloorMap.TileSize, (ty + 0.5f) * FloorMap.TileSize);
            }
            return FindClearSpot(map, r);
        }
    }
}
