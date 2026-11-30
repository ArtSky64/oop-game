using System;
using System.Collections.Generic;
using SubZeroProtocol.Core.Math;

namespace SubZeroProtocol.Core.World
{
    /// <summary>
    /// Fast A* grid pathfinder supporting closed/barricaded doors as high-cost traversable nodes
    /// so enemies know they can break doors down instead of getting stuck.
    /// </summary>
    public static class Pathfinder2D
    {
        private struct Node
        {
            public int X;
            public int Y;
            public float F;
        }

        public static List<Vec2> FindPath(FloorMap map, Vec2 startWorld, Vec2 goalWorld, bool canBreakDoors)
        {
            List<Vec2> result = new List<Vec2>();
            if (map == null) return result;

            int sx = Vec2.ClampInt((int)(startWorld.X / FloorMap.TileSize), 0, map.Width - 1);
            int sy = Vec2.ClampInt((int)(startWorld.Y / FloorMap.TileSize), 0, map.Height - 1);
            int gx = Vec2.ClampInt((int)(goalWorld.X / FloorMap.TileSize), 0, map.Width - 1);
            int gy = Vec2.ClampInt((int)(goalWorld.Y / FloorMap.TileSize), 0, map.Height - 1);

            if (map.IsSolidTile(gx, gy))
                return result;

            int w = map.Width;
            int h = map.Height;
            float[,] gScore = new float[w, h];
            bool[,] closed = new bool[w, h];
            int[,] parentX = new int[w, h];
            int[,] parentY = new int[w, h];

            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    gScore[x, y] = float.MaxValue;
                    parentX[x, y] = -1;
                    parentY[x, y] = -1;
                }

            List<Node> open = new List<Node>(64);
            gScore[sx, sy] = 0f;
            open.Add(new Node { X = sx, Y = sy, F = Heuristic(sx, sy, gx, gy) });

            int[] dx = { 1, -1, 0, 0 };
            int[] dy = { 0, 0, 1, -1 };
            int iterations = 0;
            const int maxIterations = 900;

            while (open.Count > 0 && iterations++ < maxIterations)
            {
                int bestIdx = 0;
                for (int i = 1; i < open.Count; i++)
                {
                    if (open[i].F < open[bestIdx].F)
                        bestIdx = i;
                }

                Node current = open[bestIdx];
                open.RemoveAt(bestIdx);

                if (current.X == gx && current.Y == gy)
                {
                    Reconstruct(parentX, parentY, sx, sy, gx, gy, result);
                    return result;
                }

                if (closed[current.X, current.Y]) continue;
                closed[current.X, current.Y] = true;

                for (int d = 0; d < 4; d++)
                {
                    int nx = current.X + dx[d];
                    int ny = current.Y + dy[d];
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    if (closed[nx, ny]) continue;
                    if (map.IsSolidTile(nx, ny)) continue;

                    float stepCost = 1.0f;
                    DoorInteractable door = map.GetBlockingDoorAtTile(nx, ny);
                    if (door != null)
                    {
                        if (!canBreakDoors) continue;
                        stepCost = door.IsBarricaded ? 8.0f : 4.0f;
                    }

                    if (map.GetTile(nx, ny) == TileType.Water)
                        stepCost += 0.4f;

                    float tentativeG = gScore[current.X, current.Y] + stepCost;
                    if (tentativeG < gScore[nx, ny])
                    {
                        parentX[nx, ny] = current.X;
                        parentY[nx, ny] = current.Y;
                        gScore[nx, ny] = tentativeG;
                        float f = tentativeG + Heuristic(nx, ny, gx, gy);
                        open.Add(new Node { X = nx, Y = ny, F = f });
                    }
                }
            }

            return result;
        }

        private static float Heuristic(int x1, int y1, int x2, int y2)
        {
            return System.Math.Abs(x1 - x2) + System.Math.Abs(y1 - y2);
        }

        private static void Reconstruct(int[,] px, int[,] py, int sx, int sy, int gx, int gy, List<Vec2> output)
        {
            int cx = gx;
            int cy = gy;
            while (!(cx == sx && cy == sy) && cx >= 0 && cy >= 0)
            {
                output.Add(new Vec2((cx + 0.5f) * FloorMap.TileSize, (cy + 0.5f) * FloorMap.TileSize));
                int tx = px[cx, cy];
                int ty = py[cx, cy];
                cx = tx;
                cy = ty;
            }
            output.Reverse();
        }
    }
}
