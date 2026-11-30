using System;
using System.Collections.Generic;
using SubZeroProtocol.Core.Interfaces;
using SubZeroProtocol.Core.Math;

namespace SubZeroProtocol.Core.World
{
    public class RoomInfo
    {
        public int GridX { get; set; }
        public int GridY { get; set; }
        public int TileX { get; set; }
        public int TileY { get; set; }
        public int TileW { get; set; }
        public int TileH { get; set; }
        public RoomTheme Theme { get; set; }
        public HazardType Hazard { get; set; }
        public bool HazardCleared { get; set; }
        public bool Discovered { get; set; }
        public string DisplayName { get; set; }

        public float StrobeTimer { get; set; }
        public bool StrobeLightOn { get; set; }

        public Vec2 WorldCenter(float tileSize)
        {
            return new Vec2((TileX + TileW * 0.5f) * tileSize, (TileY + TileH * 0.5f) * tileSize);
        }

        public bool ContainsWorldPoint(Vec2 pos, float tileSize)
        {
            int tx = (int)(pos.X / tileSize);
            int ty = (int)(pos.Y / tileSize);
            return tx >= TileX && tx < TileX + TileW && ty >= TileY && ty < TileY + TileH;
        }
    }

    public class RoomProp
    {
        public Vec2 Position;
        public PropKind Kind;
        public RoomProp(Vec2 pos, PropKind kind)
        {
            Position = pos;
            Kind = kind;
        }
    }

    public class FloorMap
    {
        public const float TileSize = 40.0f;

        public int FloorNumber { get; private set; }
        public string SectorName { get; private set; }
        public int Width { get; private set; }
        public int Height { get; private set; }

        private readonly TileType[,] _tiles;
        private readonly bool[,] _exploredTiles;
        public List<RoomInfo> Rooms { get; private set; }
        public List<IInteractable> Interactables { get; private set; }
        public List<DoorInteractable> Doors { get; private set; }
        public List<GasValveInteractable> Valves { get; private set; }
        public List<GroundItemInteractable> GroundItems { get; private set; }
        public List<WoodenBoxInteractable> WoodenBoxes { get; private set; }
        public List<RoomProp> Props { get; private set; }
        public ElevatorConsoleInteractable ElevatorConsole { get; set; }
        public bool IsHubMap { get; set; }
        public bool BreakerActivated { get; set; }
        public Vec2 PlayerSpawn { get; set; }
        public List<Vec2> EnemySpawns { get; private set; }
        public List<Vec2> SporeCystSpawns { get; private set; }

        public FloorMap(int floorNumber, string sectorName, int width, int height)
        {
            FloorNumber = floorNumber;
            SectorName = sectorName;
            Width = width;
            Height = height;
            _tiles = new TileType[width, height];
            _exploredTiles = new bool[width, height];
            Rooms = new List<RoomInfo>();
            Interactables = new List<IInteractable>();
            Doors = new List<DoorInteractable>();
            Valves = new List<GasValveInteractable>();
            GroundItems = new List<GroundItemInteractable>();
            WoodenBoxes = new List<WoodenBoxInteractable>();
            Props = new List<RoomProp>();
            EnemySpawns = new List<Vec2>();
            SporeCystSpawns = new List<Vec2>();
        }

        public TileType GetTile(int x, int y)
        {
            if (x < 0 || y < 0 || x >= Width || y >= Height)
                return TileType.Wall;
            return _tiles[x, y];
        }

        public void SetTile(int x, int y, TileType type)
        {
            if (x < 0 || y < 0 || x >= Width || y >= Height) return;
            _tiles[x, y] = type;
        }

        public bool IsTileExplored(int x, int y)
        {
            if (x < 0 || y < 0 || x >= Width || y >= Height) return false;
            return _exploredTiles[x, y];
        }

        public bool[,] ExploredGrid { get { return _exploredTiles; } }

        public void MarkExplored(int x, int y)
        {
            if (x < 0 || y < 0 || x >= Width || y >= Height) return;
            _exploredTiles[x, y] = true;
        }

        public bool IsOpaqueTile(int x, int y)
        {
            TileType t = GetTile(x, y);
            return t == TileType.Wall || t == TileType.Pillar || t == TileType.Void;
        }

        public bool IsSolidTile(int x, int y)
        {
            TileType t = GetTile(x, y);
            return t == TileType.Wall || t == TileType.Pillar || t == TileType.Furniture || t == TileType.Void;
        }

        public DoorInteractable GetBlockingDoorAtTile(int tx, int ty)
        {
            for (int i = 0; i < Doors.Count; i++)
            {
                DoorInteractable d = Doors[i];
                if (!d.IsDestroyed && !d.IsOpen && d.OccupiesTile(tx, ty))
                    return d;
            }
            return null;
        }

        public bool IsWorldPointBlocked(Vec2 pos, float radius, bool ignoreDoors)
        {
            int minX = (int)System.Math.Floor((pos.X - radius) / TileSize);
            int maxX = (int)System.Math.Floor((pos.X + radius) / TileSize);
            int minY = (int)System.Math.Floor((pos.Y - radius) / TileSize);
            int maxY = (int)System.Math.Floor((pos.Y + radius) / TileSize);

            for (int ty = minY; ty <= maxY; ty++)
            {
                for (int tx = minX; tx <= maxX; tx++)
                {
                    bool solid = IsSolidTile(tx, ty);
                    bool doorBlock = !ignoreDoors && GetBlockingDoorAtTile(tx, ty) != null;
                    if (solid || doorBlock)
                    {
                        float rx = tx * TileSize;
                        float ry = ty * TileSize;
                        float cx = Vec2.Clamp(pos.X, rx, rx + TileSize);
                        float cy = Vec2.Clamp(pos.Y, ry, ry + TileSize);
                        float dx = pos.X - cx;
                        float dy = pos.Y - cy;
                        if (dx * dx + dy * dy < radius * radius)
                            return true;
                    }
                }
            }
            return false;
        }

        public Vec2 MoveWithCollision(Vec2 currentPos, Vec2 delta, float radius)
        {
            Vec2 next = currentPos;
            Vec2 tryX = new Vec2(next.X + delta.X, next.Y);
            if (!IsWorldPointBlocked(tryX, radius, false))
                next.X = tryX.X;

            Vec2 tryY = new Vec2(next.X, next.Y + delta.Y);
            if (!IsWorldPointBlocked(tryY, radius, false))
                next.Y = tryY.Y;

            return next;
        }

        public RoomInfo GetRoomAt(Vec2 worldPos)
        {
            for (int i = 0; i < Rooms.Count; i++)
            {
                if (Rooms[i].ContainsWorldPoint(worldPos, TileSize))
                    return Rooms[i];
            }
            return null;
        }

        public bool HasLineOfSight(Vec2 a, Vec2 b, bool closedDoorsBlock)
        {
            float dist = Vec2.Distance(a, b);
            if (dist < 1f) return true;
            int steps = (int)(dist / 10f) + 1;
            Vec2 step = (b - a) / steps;
            Vec2 p = a;
            for (int i = 1; i < steps; i++)
            {
                p = p + step;
                int tx = (int)(p.X / TileSize);
                int ty = (int)(p.Y / TileSize);
                if (IsOpaqueTile(tx, ty)) return false;
                if (closedDoorsBlock && GetBlockingDoorAtTile(tx, ty) != null) return false;
            }
            return true;
        }

        public int CountWallsBetween(Vec2 a, Vec2 b)
        {
            float dist = Vec2.Distance(a, b);
            if (dist < 1f) return 0;
            int steps = (int)(dist / (TileSize * 0.5f)) + 1;
            Vec2 step = (b - a) / steps;
            Vec2 p = a;
            int wallCount = 0;
            int lastTx = -999;
            int lastTy = -999;
            for (int i = 1; i < steps; i++)
            {
                p = p + step;
                int tx = (int)(p.X / TileSize);
                int ty = (int)(p.Y / TileSize);
                if (tx == lastTx && ty == lastTy) continue;
                lastTx = tx;
                lastTy = ty;
                if (IsOpaqueTile(tx, ty))
                    wallCount++;
            }
            return wallCount;
        }

        public float Raycast(Vec2 origin, float angleRadians, float maxDist, bool closedDoorsBlock)
        {
            Vec2 dir = Vec2.FromAngle(angleRadians);
            float stepSize = 6.0f;
            float d = 0f;
            while (d < maxDist)
            {
                d += stepSize;
                Vec2 p = origin + dir * d;
                int tx = (int)(p.X / TileSize);
                int ty = (int)(p.Y / TileSize);
                if (IsOpaqueTile(tx, ty) || (closedDoorsBlock && GetBlockingDoorAtTile(tx, ty) != null))
                {
                    // Refine hit point
                    float lo = d - stepSize;
                    float hi = d;
                    for (int k = 0; k < 4; k++)
                    {
                        float mid = (lo + hi) * 0.5f;
                        Vec2 mp = origin + dir * mid;
                        int mtx = (int)(mp.X / TileSize);
                        int mty = (int)(mp.Y / TileSize);
                        if (IsOpaqueTile(mtx, mty) || (closedDoorsBlock && GetBlockingDoorAtTile(mtx, mty) != null))
                            hi = mid;
                        else
                            lo = mid;
                    }
                    return lo;
                }
            }
            return maxDist;
        }
    }
}
