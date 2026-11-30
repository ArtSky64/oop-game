using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Threading.Tasks;
using SubZeroProtocol.Core.Entities;
using SubZeroProtocol.Core.Interfaces;
using SubZeroProtocol.Core.Items;
using SubZeroProtocol.Core.Math;
using SubZeroProtocol.Core.Simulation;
using SubZeroProtocol.Core.World;

namespace SubZeroProtocol.Engine
{
    public class GameRenderer : IDisposable
    {
        private enum DrawKind
        {
            TileBlock,
            Door,
            GroundItem,
            Crate,
            WoodenBox,
            Prop,
            Valve,
            Breaker,
            HubStation,
            Elevator,
            Player,
            Enemy,
            Projectile,
            Flare,
            Grenade,
            Particle
        }

        private struct IsoRenderItem : IComparable<IsoRenderItem>
        {
            public float Depth;
            public DrawKind Kind;
            public int TileX;
            public int TileY;
            public TileType Tile;
            public object Ref;

            public int CompareTo(IsoRenderItem other)
            {
                return Depth.CompareTo(other.Depth);
            }
        }

        public UiSystem Ui { get; private set; }
        public bool ShowOopDebugOverlay { get; set; }
        public bool ShowMapAndBagOverlay { get; set; }

        // Pre-rendered floor bitmap cache + direct pixel blit buffer
        private FloorMap _cachedMap;
        private Bitmap _floorCache;
        private uint[] _floorPixels;
        private int _floorW;
        private int _floorH;
        private bool[,] _borderWall;
        private float _cacheMinIx;
        private float _cacheMinIy;

        // 1/4-res smooth lightmap
        private Bitmap _lightmapBmp;
        private Graphics _lightmapG;
        private int _lmW;
        private int _lmH;

        private sealed class SpanSprite
        {
            public int Width;
            public int Height;
            public int AnchorX;
            public int AnchorY;
            public ushort[] RowStartX;
            public ushort[] RowEndX;
            public uint[] Pixels;
            public bool HasPartialAlpha;
        }

        // Pre-baked isometric block & prop sprites for zero-GDI fast stamping
        private SpanSprite _sprWallFull;
        private SpanSprite _sprWallFade;
        private SpanSprite _sprPillarFull;
        private SpanSprite _sprPillarFade;
        private SpanSprite _sprFurniture;
        private SpanSprite _sprCrateNormal;
        private SpanSprite _sprCrateSafe;
        private SpanSprite _sprCrateLooted;
        private SpanSprite _sprWoodenBox;
        private readonly Dictionary<PropKind, SpanSprite> _sprProps = new Dictionary<PropKind, SpanSprite>();

        // Reusable zero-GC render buffers & cached GDI brushes/pens
        private readonly List<IsoRenderItem> _drawQueue = new List<IsoRenderItem>(512);
        private readonly HashSet<int> _propTiles = new HashSet<int>();
        private readonly Vec2[] _rayBuffer = new Vec2[66];
        private readonly PointF[] _coneLmPts = new PointF[66];
        private readonly PointF[] _quad = new PointF[4];
        private readonly PointF[] _faceQuad = new PointF[4];
        private readonly Dictionary<int, SolidBrush> _brushCache = new Dictionary<int, SolidBrush>();
        private readonly Dictionary<long, Pen> _penCache = new Dictionary<long, Pen>();

        private readonly Font _fontPrompt = new Font("Segoe UI", 8.5f, FontStyle.Bold);
        private readonly Font _fontDebug = new Font("Consolas", 8f, FontStyle.Bold);
        private readonly Font _fontDamage = new Font("Segoe UI", 9.5f, FontStyle.Bold);
        private readonly Font _fontCrit = new Font("Segoe UI", 11.5f, FontStyle.Bold);
        private readonly SolidBrush _strobeBrush = new SolidBrush(Color.FromArgb(40, 0, 0, 0));

        public GameRenderer()
        {
            Ui = new UiSystem();
        }

        private SolidBrush GetBrush(Color c)
        {
            int key = c.ToArgb();
            SolidBrush b;
            if (!_brushCache.TryGetValue(key, out b))
            {
                b = new SolidBrush(c);
                _brushCache[key] = b;
            }
            return b;
        }

        private Pen GetPen(Color c, float width)
        {
            long key = ((long)(uint)c.ToArgb() << 16) | (long)(uint)(int)(width * 10f);
            Pen p;
            if (!_penCache.TryGetValue(key, out p))
            {
                p = new Pen(c, width);
                _penCache[key] = p;
            }
            return p;
        }

        public void RenderRaidToBitmap(Bitmap targetBmp, Graphics g, GameWorld world, Vec2 camWorld, Point mousePos, int fps, float animClock)
        {
            RenderRaidToBuffer(targetBmp, IntPtr.Zero, g, world, camWorld, mousePos, fps, animClock, null);
        }

        public void RenderRaidToBuffer(Bitmap targetBmp, IntPtr directBitsPtr, Graphics g, GameWorld world, Vec2 camWorld, Point mousePos, int fps, float animClock, HubStationKind? activeHubStation)
        {
            int w = targetBmp.Width;
            int h = targetBmp.Height;

            EnsureFloorCache(world.Map);
            EnsureLightmap(w, h);

            g.SmoothingMode = SmoothingMode.HighSpeed;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.CompositingQuality = CompositingQuality.HighSpeed;
            g.PixelOffsetMode = PixelOffsetMode.HighSpeed;

            // 1. Blit pre-rendered textured isometric floor slice (direct memory copy when DIB pointer available)
            PointF camIso = IsoProjection.WorldToIso(camWorld);
            float srcX = camIso.X - w * 0.5f - _cacheMinIx;
            float srcY = camIso.Y - h * 0.5f - _cacheMinIy;

            if (directBitsPtr != IntPtr.Zero && _floorPixels != null)
            {
                BlitFloorPixelsDirect(directBitsPtr, w, h, (int)srcX, (int)srcY);
            }
            else if (_floorCache != null)
            {
                if (srcX < 0 || srcY < 0 || srcX + w > _floorCache.Width || srcY + h > _floorCache.Height)
                    g.Clear(Color.FromArgb(6, 9, 13));

                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(_floorCache,
                    new RectangleF(0, 0, w, h),
                    new RectangleF(srcX, srcY, w, h),
                    GraphicsUnit.Pixel);
                g.CompositingMode = CompositingMode.SourceOver;
            }
            else
            {
                g.Clear(Color.FromArgb(6, 9, 13));
            }

            // 2. Floor decals & acid puddles
            DrawDecalsAndPuddles(g, w, h, world, camWorld);

            // 3. Z-sorted 2.5D walls, furniture, ground pickups, doors, interactables, entities
            BuildAndSortQueue(w, h, world, camWorld);
            RenderSortedQueue(g, directBitsPtr, w, h, world, camWorld, animClock);

            // 4. Update 1/4-res dynamic lightmap + Fog-of-War
            UpdateLightmapBitmap(w, h, world, camWorld);
            g.Flush();
            ApplyLightmapParallel(targetBmp, directBitsPtr, _lightmapBmp, world.Map, camWorld);

            // 5. Additive glows, seismic pulses, tactical laser sight, floating dmg & world prompts above darkness
            g.SmoothingMode = SmoothingMode.AntiAlias;
            BaseEnemy aimedEnemy = world.IsHubMode ? null : world.GetEnemyUnderAimLine(520f);
            if (!world.IsHubMode)
                DrawAimLaserAndMuzzleFlash(g, w, h, world, camWorld, aimedEnemy);

            DrawFlareGlowsAndPulses(g, w, h, world, camWorld);
            DrawFloatingTextsAndChevrons(g, w, h, world, camWorld, animClock);
            if (!activeHubStation.HasValue)
                DrawInteractPrompt(g, w, h, world, camWorld);

            if (ShowOopDebugOverlay && !world.IsHubMode)
                DrawOopWorldTags(g, w, h, world, camWorld);

            DrawScreenHazards(g, w, h, world);
            if (!world.IsHubMode)
                Ui.DrawRaidHud(g, w, h, world, mousePos, fps, animClock, ShowMapAndBagOverlay, ShowOopDebugOverlay, aimedEnemy != null);
        }

        private unsafe void BlitFloorPixelsDirect(IntPtr directBitsPtr, int w, int h, int sx0, int sy0)
        {
            const uint voidPx = 0xFF06090Du;
            fixed (uint* srcBase = _floorPixels)
            {
                uint* dstBase = (uint*)directBitsPtr;
                int fw = _floorW;
                int fh = _floorH;
                for (int y = 0; y < h; y++)
                {
                    int sy = sy0 + y;
                    uint* dstRow = dstBase + y * w;
                    if ((uint)sy >= (uint)fh)
                    {
                        ulong fill = ((ulong)voidPx << 32) | voidPx;
                        ulong* dq = (ulong*)dstRow;
                        int q = w >> 1;
                        for (int k = 0; k < q; k++) dq[k] = fill;
                        if ((w & 1) != 0) dstRow[w - 1] = voidPx;
                        continue;
                    }

                    int leftPad = sx0 < 0 ? Math.Min(w, -sx0) : 0;
                    for (int x = 0; x < leftPad; x++) dstRow[x] = voidPx;

                    int srcStartX = sx0 < 0 ? 0 : sx0;
                    int copyCols = Math.Max(0, Math.Min(w - leftPad, fw - srcStartX));
                    if (copyCols > 0)
                    {
                        uint* srcRow = srcBase + sy * fw + srcStartX;
                        int dOff = leftPad;
                        if (((dOff | copyCols) & 1) == 0 && (srcStartX & 1) == 0)
                        {
                            ulong* sq = (ulong*)srcRow;
                            ulong* dq = (ulong*)(dstRow + dOff);
                            int q = copyCols >> 1;
                            for (int k = 0; k < q; k++) dq[k] = sq[k];
                        }
                        else
                        {
                            for (int x = 0; x < copyCols; x++) dstRow[dOff + x] = srcRow[x];
                        }
                    }

                    for (int x = leftPad + copyCols; x < w; x++) dstRow[x] = voidPx;
                }
            }
        }

        private unsafe void ApplyLightmapParallel(Bitmap dstBmp, IntPtr directBitsPtr, Bitmap lmBmp, FloorMap map, Vec2 camWorld)
        {
            int w = dstBmp.Width;
            int h = dstBmp.Height;
            int lw = lmBmp.Width;
            int lh = lmBmp.Height;
            bool[,] explored = map.ExploredGrid;
            int mapW = map.Width;
            int mapH = map.Height;

            float halfW = w * 0.5f;
            float halfH = h * 0.5f;
            float camIx = (camWorld.X - camWorld.Y) * IsoProjection.IsoX;
            float camIy = (camWorld.X + camWorld.Y) * IsoProjection.IsoY;
            float invIsoTileX = 1.0f / (IsoProjection.IsoX * FloorMap.TileSize);
            float invIsoTileY = 1.0f / (IsoProjection.IsoY * FloorMap.TileSize);

            BitmapData dstData = directBitsPtr == IntPtr.Zero
                ? dstBmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb)
                : null;
            BitmapData lmData = lmBmp.LockBits(new Rectangle(0, 0, lw, lh), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);

            try
            {
                byte* dstBase = dstData != null ? (byte*)dstData.Scan0 : (byte*)directBitsPtr;
                byte* lmBase = (byte*)lmData.Scan0;
                int dstStride = dstData != null ? dstData.Stride : w * 4;
                int lmStride = lmData.Stride;

                int stripH = 12;
                int stripCount = (lh + stripH - 1) / stripH;
                Parallel.For(0, stripCount, strip =>
                {
                    int lyMin = strip * stripH;
                    int lyMax = Math.Min(lh, lyMin + stripH);
                    for (int ly = lyMin; ly < lyMax; ly++)
                    {
                        int yStart = ly << 2;
                        int yEnd = yStart + 4;
                        if (yEnd > h) yEnd = h;
                        int ly1 = ly + 1 < lh ? ly + 1 : ly;

                        uint* lRow0 = (uint*)(lmBase + ly * lmStride);
                        uint* lRow1 = (uint*)(lmBase + ly1 * lmStride);
                        float iyBlock = (yStart + 2 - halfH) + camIy;
                        float bTile = iyBlock * invIsoTileY;

                        for (int lx = 0; lx < lw; lx++)
                        {
                            int xStart = lx << 2;
                            int xEnd = xStart + 4;
                            if (xEnd > w) xEnd = w;
                            int lx1 = lx + 1 < lw ? lx + 1 : lx;

                            uint a00 = (lRow0[lx] >> 24) & 0xFF;
                            uint a10 = (lRow0[lx1] >> 24) & 0xFF;
                            uint a01 = (lRow1[lx] >> 24) & 0xFF;
                            uint a11 = (lRow1[lx1] >> 24) & 0xFF;

                            if (a00 == a10 && a00 == a01 && a00 == a11)
                            {
                                if (a00 == 0) continue;
                                uint effAlpha = a00;
                                if (effAlpha >= 240)
                                {
                                    float ixBlock = (xStart + 2 - halfW) + camIx;
                                    float aTile = ixBlock * invIsoTileX;
                                    int tx = (int)((aTile + bTile) * 0.5f);
                                    int ty = (int)((bTile - aTile) * 0.5f);
                                    if (tx >= 0 && ty >= 0 && tx < mapW && ty < mapH && explored[tx, ty])
                                        effAlpha = 166u;
                                }
                                uint lit = 256u - effAlpha;
                                for (int y = yStart; y < yEnd; y++)
                                {
                                    uint* dRow = (uint*)(dstBase + y * dstStride);
                                    for (int x = xStart; x < xEnd; x++)
                                    {
                                        uint px = dRow[x];
                                        if (px == 0xFF06090Du && effAlpha >= 240) { dRow[x] = 0xFF000000u; continue; }
                                        uint rb = ((px & 0x00FF00FFu) * lit) >> 8;
                                        uint gp = ((px & 0x0000FF00u) * lit) >> 8;
                                        dRow[x] = 0xFF000000u | (rb & 0x00FF00FFu) | (gp & 0x0000FF00u);
                                    }
                                }
                                continue;
                            }

                            for (int y = yStart; y < yEnd; y++)
                            {
                                int fy = (y & 3) * 64;
                                int ify = 256 - fy;
                                uint topL = (uint)((a00 * ify + a01 * fy) >> 8);
                                uint topR = (uint)((a10 * ify + a11 * fy) >> 8);
                                uint* dRow = (uint*)(dstBase + y * dstStride);

                                for (int x = xStart; x < xEnd; x++)
                                {
                                    int fx = (x & 3) * 64;
                                    int ifx = 256 - fx;
                                    uint darkAlpha = (uint)((topL * ifx + topR * fx) >> 8);
                                    if (darkAlpha == 0) continue;

                                    uint lit = 256u - darkAlpha;
                                    uint px = dRow[x];
                                    uint rb = ((px & 0x00FF00FFu) * lit) >> 8;
                                    uint gp = ((px & 0x0000FF00u) * lit) >> 8;
                                    dRow[x] = 0xFF000000u | (rb & 0x00FF00FFu) | (gp & 0x0000FF00u);
                                }
                            }
                        }
                    }
                });
            }
            finally
            {
                lmBmp.UnlockBits(lmData);
                if (dstData != null) dstBmp.UnlockBits(dstData);
            }
        }

        private void EnsureFloorCache(FloorMap map)
        {
            if (_cachedMap == map && _floorCache != null) return;
            _cachedMap = map;
            if (_floorCache != null) { _floorCache.Dispose(); _floorCache = null; }

            float ts = FloorMap.TileSize;
            float maxX = map.Width * ts;
            float maxY = map.Height * ts;

            _cacheMinIx = -(maxY * IsoProjection.IsoX) - 96f;
            float maxIx = (maxX * IsoProjection.IsoX) + 96f;
            _cacheMinIy = -96f;
            float maxIy = ((maxX + maxY) * IsoProjection.IsoY) + 120f;

            int cw = (int)Math.Ceiling(maxIx - _cacheMinIx);
            int ch = (int)Math.Ceiling(maxIy - _cacheMinIy);

            _floorCache = new Bitmap(cw, ch, PixelFormat.Format32bppPArgb);
            _borderWall = new bool[map.Width, map.Height];
            for (int y = 0; y < map.Height; y++)
            {
                for (int x = 0; x < map.Width; x++)
                {
                    if (map.GetTile(x, y) != TileType.Wall) continue;
                    bool touchesOpen = false;
                    for (int dy = -1; dy <= 1 && !touchesOpen; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                            if (map.GetTile(x + dx, y + dy) != TileType.Wall && map.GetTile(x + dx, y + dy) != TileType.Void)
                                touchesOpen = true;
                    _borderWall[x, y] = touchesOpen;
                }
            }
            using (Graphics fg = Graphics.FromImage(_floorCache))
            {
                fg.SmoothingMode = SmoothingMode.AntiAlias;
                fg.Clear(Color.FromArgb(6, 9, 13));
                PreRenderAllFloorTiles(fg, map);
            }
            BakeConcreteNoisePass(_floorCache, map.FloorNumber * 1337 + 91);
            ExtractFloorPixels(_floorCache);
            BakeStaticSprites(map);
        }

        private unsafe SpanSprite BakeSprite(Action<Graphics, int, int> drawAtZero)
        {
            const int bw = 88;
            const int bh = 168;
            using (Bitmap tmp = new Bitmap(bw, bh, PixelFormat.Format32bppPArgb))
            {
                using (Graphics bg = Graphics.FromImage(tmp))
                {
                    bg.Clear(Color.Transparent);
                    bg.SmoothingMode = SmoothingMode.AntiAlias;
                    drawAtZero(bg, bw, bh);
                }

                BitmapData bd = tmp.LockBits(new Rectangle(0, 0, bw, bh), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
                try
                {
                    byte* ptr = (byte*)bd.Scan0;
                    int stride = bd.Stride;
                    int minY = bh, maxY = -1;
                    for (int y = 0; y < bh; y++)
                    {
                        uint* row = (uint*)(ptr + y * stride);
                        for (int x = 0; x < bw; x++)
                        {
                            if ((row[x] >> 24) != 0) { if (y < minY) minY = y; maxY = y; break; }
                        }
                    }
                    if (maxY < minY) return null;

                    int trimmedH = maxY - minY + 1;
                    ushort[] sx = new ushort[trimmedH];
                    ushort[] ex = new ushort[trimmedH];
                    uint[] pix = new uint[bw * trimmedH];
                    bool hasAlpha = false;

                    for (int r = 0; r < trimmedH; r++)
                    {
                        uint* srcRow = (uint*)(ptr + (minY + r) * stride);
                        int rowOffset = r * bw;
                        int first = bw, last = -1;
                        for (int x = 0; x < bw; x++)
                        {
                            uint p = srcRow[x];
                            if ((p >> 24) != 0)
                            {
                                if (x < first) first = x;
                                last = x;
                            }
                            pix[rowOffset + x] = p;
                        }
                        if (last >= first)
                        {
                            sx[r] = (ushort)first;
                            ex[r] = (ushort)(last + 1);
                            for (int x = first; x <= last; x++)
                            {
                                if ((pix[rowOffset + x] >> 24) < 255) { hasAlpha = true; break; }
                            }
                        }
                    }

                    return new SpanSprite
                    {
                        Width = bw,
                        Height = trimmedH,
                        AnchorX = bw / 2,
                        AnchorY = (bh / 2) - minY,
                        RowStartX = sx,
                        RowEndX = ex,
                        Pixels = pix,
                        HasPartialAlpha = hasAlpha
                    };
                }
                finally
                {
                    tmp.UnlockBits(bd);
                }
            }
        }

        private unsafe void StampSpanSprite(SpanSprite s, IntPtr directBitsPtr, int viewW, int viewH, int scX, int scY)
        {
            int dstX0 = scX - s.AnchorX;
            int dstY0 = scY - s.AnchorY;
            if (dstX0 >= viewW || dstY0 >= viewH || dstX0 + s.Width <= 0 || dstY0 + s.Height <= 0) return;

            int rStart = dstY0 < 0 ? -dstY0 : 0;
            int rEnd = dstY0 + s.Height > viewH ? viewH - dstY0 : s.Height;
            int sw = s.Width;

            fixed (uint* sp = s.Pixels)
            {
                uint* db = (uint*)directBitsPtr;
                if (!s.HasPartialAlpha)
                {
                    for (int r = rStart; r < rEnd; r++)
                    {
                        int x0 = s.RowStartX[r];
                        int x1 = s.RowEndX[r];
                        if (x1 <= x0) continue;
                        int dx0 = dstX0 + x0;
                        if (dx0 < 0) { x0 -= dx0; dx0 = 0; }
                        int dx1 = dstX0 + x1;
                        if (dx1 > viewW) { x1 -= (dx1 - viewW); dx1 = viewW; }
                        int len = x1 - x0;
                        if (len <= 0) continue;

                        uint* dstRow = db + (dstY0 + r) * viewW + dx0;
                        uint* srcRow = sp + r * sw + x0;
                        for (int x = 0; x < len; x++) dstRow[x] = srcRow[x];
                    }
                }
                else
                {
                    for (int r = rStart; r < rEnd; r++)
                    {
                        int x0 = s.RowStartX[r];
                        int x1 = s.RowEndX[r];
                        if (x1 <= x0) continue;
                        int dx0 = dstX0 + x0;
                        if (dx0 < 0) { x0 -= dx0; dx0 = 0; }
                        int dx1 = dstX0 + x1;
                        if (dx1 > viewW) { x1 -= (dx1 - viewW); dx1 = viewW; }
                        int len = x1 - x0;
                        if (len <= 0) continue;

                        uint* dstRow = db + (dstY0 + r) * viewW + dx0;
                        uint* srcRow = sp + r * sw + x0;
                        for (int x = 0; x < len; x++)
                        {
                            uint p = srcRow[x];
                            uint sa = p >> 24;
                            if (sa == 0) continue;
                            if (sa == 255) { dstRow[x] = p; continue; }
                            uint invA = 256u - sa;
                            uint dp = dstRow[x];
                            uint rb = (p & 0x00FF00FFu) + (((dp & 0x00FF00FFu) * invA) >> 8);
                            uint gp = (p & 0x0000FF00u) + (((dp & 0x0000FF00u) * invA) >> 8);
                            dstRow[x] = 0xFF000000u | (rb & 0x00FF00FFu) | (gp & 0x0000FF00u);
                        }
                    }
                }
            }
        }

        private void BakeStaticSprites(FloorMap map)
        {
            float ts = FloorMap.TileSize;
            float half = ts * 0.5f;

            _sprWallFull = BakeSprite((bg, w, h) => DrawBlockColors(bg, map.FloorNumber, TileType.Wall, false, -half, -half, ts, w, h));
            _sprWallFade = BakeSprite((bg, w, h) => DrawBlockColors(bg, map.FloorNumber, TileType.Wall, true, -half, -half, ts, w, h));
            _sprPillarFull = BakeSprite((bg, w, h) => DrawBlockColors(bg, map.FloorNumber, TileType.Pillar, false, -half + 3f, -half + 3f, ts - 6f, w, h));
            _sprPillarFade = BakeSprite((bg, w, h) => DrawBlockColors(bg, map.FloorNumber, TileType.Pillar, true, -half + 3f, -half + 3f, ts - 6f, w, h));
            _sprFurniture = BakeSprite((bg, w, h) => DrawBlockColors(bg, map.FloorNumber, TileType.Furniture, false, -half + 4f, -half + 4f, ts - 8f, w, h));

            LootCrateInteractable cn = new LootCrateInteractable(Vec2.Zero, "", false, null);
            _sprCrateNormal = BakeSprite((bg, w, h) => DrawIsoCrateGdi(bg, cn, Vec2.Zero, w, h));
            LootCrateInteractable cs = new LootCrateInteractable(Vec2.Zero, "", true, null);
            _sprCrateSafe = BakeSprite((bg, w, h) => DrawIsoCrateGdi(bg, cs, Vec2.Zero, w, h));
            LootCrateInteractable cl = new LootCrateInteractable(Vec2.Zero, "", false, null);
            cl.Interact(null);
            _sprCrateLooted = BakeSprite((bg, w, h) => DrawIsoCrateGdi(bg, cl, Vec2.Zero, w, h));

            WoodenBoxInteractable wb = new WoodenBoxInteractable(Vec2.Zero, false, 0, null, 0);
            _sprWoodenBox = BakeSprite((bg, w, h) => DrawIsoWoodenBoxGdi(bg, wb, Vec2.Zero, w, h));

            _sprProps.Clear();
            PropKind[] staticProps = {
                PropKind.OfficeDesk, PropKind.FilingCabinet, PropKind.DiningTable,
                PropKind.KitchenFridge, PropKind.ArchiveRack, PropKind.OperatingTable,
                PropKind.GeneratorUnit, PropKind.PipeCluster
            };
            for (int i = 0; i < staticProps.Length; i++)
            {
                PropKind pk = staticProps[i];
                RoomProp zp = new RoomProp(Vec2.Zero, pk);
                _sprProps[pk] = BakeSprite((bg, w, h) => DrawIsoPropGdi(bg, zp, Vec2.Zero, w, h, 0f));
            }
        }

        private unsafe void ExtractFloorPixels(Bitmap bmp)
        {
            _floorW = bmp.Width;
            _floorH = bmp.Height;
            _floorPixels = new uint[_floorW * _floorH];
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, _floorW, _floorH), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                byte* ptr = (byte*)data.Scan0;
                int stride = data.Stride;
                fixed (uint* dst = _floorPixels)
                {
                    for (int y = 0; y < _floorH; y++)
                    {
                        uint* srcRow = (uint*)(ptr + y * stride);
                        uint* dstRow = dst + y * _floorW;
                        for (int x = 0; x < _floorW; x++)
                            dstRow[x] = srcRow[x];
                    }
                }
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }

        private unsafe void BakeConcreteNoisePass(Bitmap bmp, int seed)
        {
            int w = bmp.Width;
            int h = bmp.Height;
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
            try
            {
                byte* ptr = (byte*)data.Scan0;
                int stride = data.Stride;
                uint rng = (uint)seed;
                for (int y = 0; y < h; y++)
                {
                    uint* row = (uint*)(ptr + y * stride);
                    for (int x = 0; x < w; x++)
                    {
                        uint px = row[x];
                        uint b = px & 0xFF;
                        uint gr = (px >> 8) & 0xFF;
                        uint r = (px >> 16) & 0xFF;
                        if (r <= 10 && gr <= 12 && b <= 16) continue;

                        rng ^= rng << 13;
                        rng ^= rng >> 17;
                        rng ^= rng << 5;
                        int n = (int)(rng % 13) - 6; // Gritty tactile grain
                        int nr = Vec2.ClampInt((int)r + n, 0, 255);
                        int ng = Vec2.ClampInt((int)gr + n, 0, 255);
                        int nb = Vec2.ClampInt((int)b + n, 0, 255);
                        row[x] = 0xFF000000u | ((uint)nr << 16) | ((uint)ng << 8) | (uint)nb;
                    }
                }
            }
            finally
            {
                bmp.UnlockBits(data);
            }
        }

        private void PreRenderAllFloorTiles(Graphics fg, FloorMap map)
        {
            float ts = FloorMap.TileSize;
            Random texRng = new Random(map.FloorNumber * 7919);

            Pen seamPen = GetPen(Color.FromArgb(38, 0, 0, 0), 1f);
            Pen highlightPen = GetPen(Color.FromArgb(18, 255, 255, 255), 1f);
            Pen bioVeinPen = GetPen(Color.FromArgb(90, 45, 210, 145), 1.6f);
            SolidBrush bioCoreBr = GetBrush(Color.FromArgb(135, 65, 240, 170));
            Pen gratePen = GetPen(Color.FromArgb(120, 18, 22, 26), 1f);
            Pen corrTrimPen = GetPen(Color.FromArgb(80, 215, 165, 55), 1.2f);
            SolidBrush mossBr = GetBrush(Color.FromArgb(85, 42, 118, 56));
            SolidBrush sporeDotBr = GetBrush(Color.FromArgb(115, 105, 215, 115));

            for (int ty = 0; ty < map.Height; ty++)
            {
                for (int tx = 0; tx < map.Width; tx++)
                {
                    TileType t = map.GetTile(tx, ty);
                    if (t == TileType.Void) continue;

                    RoomInfo room = map.GetRoomAt(new Vec2((tx + 0.5f) * ts, (ty + 0.5f) * ts));
                    FillTileDiamondPts(tx, ty, ts, 0f, _quad);

                    Color baseCol = PickFloorTileColor(map.FloorNumber, t, room, texRng);
                    fg.FillPolygon(GetBrush(baseCol), _quad);

                    if (t == TileType.CorridorFloor)
                    {
                        float mx = (_quad[0].X + _quad[2].X) * 0.5f;
                        float my = (_quad[0].Y + _quad[2].Y) * 0.5f;
                        fg.DrawLine(corrTrimPen, (_quad[0].X + _quad[3].X) * 0.5f, (_quad[0].Y + _quad[3].Y) * 0.5f, mx, my);
                    }
                    else if (t == TileType.SteelGrate)
                    {
                        fg.DrawLine(gratePen, (_quad[0].X + _quad[3].X) * 0.5f, (_quad[0].Y + _quad[3].Y) * 0.5f, (_quad[1].X + _quad[2].X) * 0.5f, (_quad[1].Y + _quad[2].Y) * 0.5f);
                        fg.DrawLine(gratePen, (_quad[0].X + _quad[1].X) * 0.5f, (_quad[0].Y + _quad[1].Y) * 0.5f, (_quad[3].X + _quad[2].X) * 0.5f, (_quad[3].Y + _quad[2].Y) * 0.5f);
                    }
                    else if (t == TileType.OvergrownFloor)
                    {
                        float cx = (_quad[0].X + _quad[2].X) * 0.5f;
                        float cy = (_quad[0].Y + _quad[2].Y) * 0.5f;
                        if (texRng.NextDouble() < 0.72)
                            fg.FillEllipse(mossBr, cx - 10 + (float)(texRng.NextDouble() * 8 - 4), cy - 5 + (float)(texRng.NextDouble() * 4 - 2), 18, 10);
                        if (texRng.NextDouble() < 0.45)
                            fg.FillEllipse(sporeDotBr, cx + (float)(texRng.NextDouble() * 10 - 5), cy + (float)(texRng.NextDouble() * 6 - 3), 4, 3);
                    }
                    else if (room != null && room.Theme == RoomTheme.Cafeteria && t == TileType.Floor && ((tx + ty) & 1) == 0)
                        fg.FillPolygon(GetBrush(Color.FromArgb(42, 224, 222, 212)), _quad);
                    else if (t == TileType.CarpetFloor || (room != null && room.Theme == RoomTheme.AdminOffice && t == TileType.Floor))
                    {
                        fg.DrawLine(seamPen,
                            (_quad[0].X + _quad[3].X) * 0.5f, (_quad[0].Y + _quad[3].Y) * 0.5f,
                            (_quad[1].X + _quad[2].X) * 0.5f, (_quad[1].Y + _quad[2].Y) * 0.5f);
                    }
                    else if (t == TileType.ElevatorPad)
                        fg.DrawPolygon(GetPen(Color.FromArgb(145, 220, 175, 45), 2f), _quad);
                    else if (t == TileType.Water)
                        fg.DrawArc(GetPen(Color.FromArgb(65, 110, 200, 235), 1.2f), _quad[0].X - 10, _quad[0].Y + 9, 20, 10, 0, 180);
                    else if (t == TileType.BiolumFloor)
                    {
                        float cx = (_quad[0].X + _quad[2].X) * 0.5f;
                        float cy = (_quad[0].Y + _quad[2].Y) * 0.5f;
                        fg.DrawLine(bioVeinPen, _quad[3].X + 8, _quad[3].Y, cx, cy);
                        fg.DrawLine(bioVeinPen, cx, cy, _quad[1].X - 8, _quad[1].Y);
                        fg.FillEllipse(bioCoreBr, cx - 5, cy - 3, 10, 6);
                    }

                    if (texRng.NextDouble() < 0.22 && t != TileType.Wall)
                    {
                        float cx = (_quad[0].X + _quad[2].X) * 0.5f + (float)(texRng.NextDouble() * 14 - 7);
                        float cy = (_quad[0].Y + _quad[2].Y) * 0.5f + (float)(texRng.NextDouble() * 8 - 4);
                        fg.FillEllipse(GetBrush(Color.FromArgb(26, 0, 0, 0)), cx - 6, cy - 3, 12, 6);
                    }

                    fg.DrawPolygon(seamPen, _quad);
                    fg.DrawLine(highlightPen, _quad[3], _quad[0]);
                }
            }
        }

        private Color PickFloorTileColor(int floor, TileType t, RoomInfo room, Random rng)
        {
            int jitter = rng.Next(-4, 5);
            if (t == TileType.Wall) return Color.FromArgb(18, 21, 26);
            if (t == TileType.Water) return Color.FromArgb(24, 62 + jitter, 82 + jitter);
            if (t == TileType.ElevatorPad) return Color.FromArgb(54 + jitter, 58 + jitter, 46);
            if (t == TileType.BiolumFloor) return Color.FromArgb(28, 60 + jitter, 52);
            if (t == TileType.CarpetFloor) return Color.FromArgb(72 + jitter, 54 + jitter, 46 + jitter);
            if (t == TileType.SteelGrate) return Color.FromArgb(36 + jitter, 42 + jitter, 48 + jitter);
            if (t == TileType.OvergrownFloor) return Color.FromArgb(28 + jitter, 54 + jitter, 36 + jitter);
            if (t == TileType.CorridorFloor)
            {
                if (floor == 1) return Color.FromArgb(40 + jitter, 45 + jitter, 52 + jitter);
                if (floor == 2) return Color.FromArgb(32 + jitter, 46 + jitter, 52 + jitter);
                return Color.FromArgb(36 + jitter, 32 + jitter, 42 + jitter);
            }

            if (floor == 1)
            {
                if (room != null && room.Theme == RoomTheme.AdminOffice)
                    return Color.FromArgb(62 + jitter, 52 + jitter, 42);
                if (room != null && room.Theme == RoomTheme.Cafeteria)
                    return Color.FromArgb(72 + jitter, 70 + jitter, 64 + jitter);
                return Color.FromArgb(52 + jitter, 56 + jitter, 62 + jitter);
            }
            if (floor == 2) return Color.FromArgb(40 + jitter, 56 + jitter, 60 + jitter);
            return Color.FromArgb(42 + jitter, 38 + jitter, 46 + jitter);
        }

        private void FillTileDiamondPts(int tx, int ty, float ts, float zOffset, PointF[] pts)
        {
            float x0 = tx * ts;
            float y0 = ty * ts;
            float x1 = x0 + ts;
            float y1 = y0 + ts;

            SetCachePt(x0, y0, zOffset, out pts[0]);
            SetCachePt(x1, y0, zOffset, out pts[1]);
            SetCachePt(x1, y1, zOffset, out pts[2]);
            SetCachePt(x0, y1, zOffset, out pts[3]);
        }

        private void SetCachePt(float wx, float wy, float z, out PointF pt)
        {
            float ix = (wx - wy) * IsoProjection.IsoX - _cacheMinIx;
            float iy = (wx + wy) * IsoProjection.IsoY - _cacheMinIy - z;
            pt = new PointF(ix, iy);
        }

        private void DrawDecalsAndPuddles(Graphics g, int w, int h, GameWorld world, Vec2 camWorld)
        {
            for (int i = 0; i < world.Decals.Count; i++)
            {
                FloorDecal d = world.Decals[i];
                PointF sc = IsoProjection.WorldToScreen(d.Position, camWorld, w, h);
                if (sc.X < -60 || sc.X > w + 60 || sc.Y < -60 || sc.Y > h + 60) continue;
                float rx = d.Radius * 1.15f;
                float ry = d.Radius * 0.58f;
                g.FillEllipse(GetBrush(Color.FromArgb(d.ColorArgb)), sc.X - rx, sc.Y - ry, rx * 2f, ry * 2f);
            }

            IList<AcidPuddle> puddles = world.AcidPuddlePool.ActiveItems;
            if (puddles.Count > 0)
            {
                Brush b = GetBrush(Color.FromArgb(140, 90, 235, 45));
                Pen p = GetPen(Color.FromArgb(190, 180, 255, 85), 1.5f);
                for (int i = 0; i < puddles.Count; i++)
                {
                    AcidPuddle ap = puddles[i];
                    PointF sc = IsoProjection.WorldToScreen(ap.Position, camWorld, w, h);
                    float rx = ap.Radius * 1.1f;
                    float ry = ap.Radius * 0.56f;
                    g.FillEllipse(b, sc.X - rx, sc.Y - ry, rx * 2f, ry * 2f);
                    g.DrawEllipse(p, sc.X - rx, sc.Y - ry, rx * 2f, ry * 2f);
                }
            }
        }

        private void BuildAndSortQueue(int w, int h, GameWorld world, Vec2 camWorld)
        {
            _drawQueue.Clear();
            FloorMap map = world.Map;
            float ts = FloorMap.TileSize;

            Vec2 c0 = IsoProjection.ScreenToWorld(0, 0, camWorld, w, h);
            Vec2 c1 = IsoProjection.ScreenToWorld(w, 0, camWorld, w, h);
            Vec2 c2 = IsoProjection.ScreenToWorld(0, h, camWorld, w, h);
            Vec2 c3 = IsoProjection.ScreenToWorld(w, h, camWorld, w, h);

            int minTx = Vec2.ClampInt((int)(Math.Min(Math.Min(c0.X, c1.X), Math.Min(c2.X, c3.X)) / ts) - 2, 0, map.Width - 1);
            int maxTx = Vec2.ClampInt((int)(Math.Max(Math.Max(c0.X, c1.X), Math.Max(c2.X, c3.X)) / ts) + 2, 0, map.Width - 1);
            int minTy = Vec2.ClampInt((int)(Math.Min(Math.Min(c0.Y, c1.Y), Math.Min(c2.Y, c3.Y)) / ts) - 2, 0, map.Height - 1);
            int maxTy = Vec2.ClampInt((int)(Math.Max(Math.Max(c0.Y, c1.Y), Math.Max(c2.Y, c3.Y)) / ts) + 3, 0, map.Height - 1);

            _propTiles.Clear();
            for (int i = 0; i < map.Props.Count; i++)
            {
                RoomProp prop = map.Props[i];
                int ptx = (int)(prop.Position.X / ts);
                int pty = (int)(prop.Position.Y / ts);
                if (prop.Kind != PropKind.FungalTendril && prop.Kind != PropKind.PipeCluster)
                    _propTiles.Add(ptx + pty * map.Width);

                if (ptx < minTx || ptx > maxTx || pty < minTy || pty > maxTy) continue;
                float depthBias = (prop.Kind == PropKind.FungalTendril || prop.Kind == PropKind.PipeCluster) ? -0.35f : 0f;
                _drawQueue.Add(new IsoRenderItem { Depth = (prop.Position.X + prop.Position.Y) / ts + depthBias, Kind = DrawKind.Prop, Ref = prop });
            }

            for (int ty = minTy; ty <= maxTy; ty++)
            {
                for (int tx = minTx; tx <= maxTx; tx++)
                {
                    TileType t = map.GetTile(tx, ty);
                    if (t == TileType.Wall || t == TileType.Pillar || t == TileType.Furniture)
                    {
                        if (t == TileType.Wall && _borderWall != null && !_borderWall[tx, ty]) continue;
                        if (t == TileType.Furniture && _propTiles.Contains(tx + ty * map.Width)) continue;

                        Vec2 tileCenter = new Vec2((tx + 0.5f) * ts, (ty + 0.5f) * ts);
                        if (!world.IsHubMode && t == TileType.Wall && !IsWallPotentiallyVisible(map, world, tx, ty, tileCenter))
                            continue;

                        PointF sc = IsoProjection.WorldToScreen(tileCenter, camWorld, w, h);
                        if (sc.X < -64f || sc.X > w + 64f || sc.Y < -48f || sc.Y > h + 96f) continue;

                        _drawQueue.Add(new IsoRenderItem
                        {
                            Depth = tx + ty + 0.5f,
                            Kind = DrawKind.TileBlock,
                            TileX = tx,
                            TileY = ty,
                            Tile = t
                        });
                    }
                }
            }

            for (int i = 0; i < map.WoodenBoxes.Count; i++)
            {
                WoodenBoxInteractable wb = map.WoodenBoxes[i];
                if (wb.IsDestroyed) continue;
                int tx = (int)(wb.Position.X / ts);
                int ty = (int)(wb.Position.Y / ts);
                if (tx < minTx || tx > maxTx || ty < minTy || ty > maxTy) continue;
                _drawQueue.Add(new IsoRenderItem { Depth = (wb.Position.X + wb.Position.Y) / ts, Kind = DrawKind.WoodenBox, Ref = wb });
            }

            for (int i = 0; i < map.Doors.Count; i++)
            {
                DoorInteractable d = map.Doors[i];
                if (d.IsDestroyed) continue;
                if (d.TileX < minTx || d.TileX > maxTx || d.TileY < minTy || d.TileY > maxTy) continue;
                _drawQueue.Add(new IsoRenderItem { Depth = (d.Position.X + d.Position.Y) / ts, Kind = DrawKind.Door, Ref = d });
            }

            for (int i = 0; i < map.Interactables.Count; i++)
            {
                IInteractable item = map.Interactables[i];
                if (item is DoorInteractable || item is WoodenBoxInteractable) continue;
                GroundItemInteractable gi = item as GroundItemInteractable;
                if (gi != null && gi.IsPickedUp) continue;

                int tx = (int)(item.Position.X / ts);
                int ty = (int)(item.Position.Y / ts);
                if (tx < minTx || tx > maxTx || ty < minTy || ty > maxTy) continue;

                DrawKind dk;
                if (gi != null) dk = DrawKind.GroundItem;
                else if (item is LootCrateInteractable) dk = DrawKind.Crate;
                else if (item is GasValveInteractable) dk = DrawKind.Valve;
                else if (item is BreakerSwitchInteractable) dk = DrawKind.Breaker;
                else if (item is HubStationInteractable) dk = DrawKind.HubStation;
                else if (item is ElevatorConsoleInteractable) dk = DrawKind.Elevator;
                else continue;
                _drawQueue.Add(new IsoRenderItem { Depth = (item.Position.X + item.Position.Y) / ts, Kind = dk, Ref = item });
            }

            _drawQueue.Add(new IsoRenderItem
            {
                Depth = (world.Player.Position.X + world.Player.Position.Y) / ts,
                Kind = DrawKind.Player,
                Ref = world.Player
            });

            for (int i = 0; i < world.Enemies.Count; i++)
            {
                BaseEnemy e = world.Enemies[i];
                if (e.IsDestroyed) continue;
                bool lit = e.IsVisibleInDarkness || world.IsPointLitByPlayer(e.Position) || world.IsPointInFlareOrStrobe(e.Position) || Vec2.Distance(e.Position, world.Player.Position) < 52f;
                if (!lit && !ShowOopDebugOverlay) continue;
                _drawQueue.Add(new IsoRenderItem { Depth = (e.Position.X + e.Position.Y) / ts, Kind = DrawKind.Enemy, Ref = e });
            }

            IList<Projectile> projs = world.ProjectilePool.ActiveItems;
            for (int i = 0; i < projs.Count; i++)
                _drawQueue.Add(new IsoRenderItem { Depth = (projs[i].Position.X + projs[i].Position.Y) / ts, Kind = DrawKind.Projectile, Ref = projs[i] });

            IList<FlareEntity> flares = world.FlarePool.ActiveItems;
            for (int i = 0; i < flares.Count; i++)
                _drawQueue.Add(new IsoRenderItem { Depth = (flares[i].Position.X + flares[i].Position.Y) / ts, Kind = DrawKind.Flare, Ref = flares[i] });

            IList<GrenadeEntity> grens = world.GrenadePool.ActiveItems;
            for (int i = 0; i < grens.Count; i++)
                _drawQueue.Add(new IsoRenderItem { Depth = (grens[i].Position.X + grens[i].Position.Y) / ts, Kind = DrawKind.Grenade, Ref = grens[i] });

            IList<ParticleEffect> parts = world.ParticlePool.ActiveItems;
            for (int i = 0; i < parts.Count; i++)
                _drawQueue.Add(new IsoRenderItem { Depth = (parts[i].Position.X + parts[i].Position.Y) / ts, Kind = DrawKind.Particle, Ref = parts[i] });

            _drawQueue.Sort();
        }

        private void RenderSortedQueue(Graphics g, IntPtr directBitsPtr, int w, int h, GameWorld world, Vec2 camWorld, float clock)
        {
            float ts = FloorMap.TileSize;
            Player p = world.Player;
            int ptx = (int)(p.Position.X / ts);
            int pty = (int)(p.Position.Y / ts);
            bool hasDirect = directBitsPtr != IntPtr.Zero;
            bool gDirty = true;

            for (int i = 0; i < _drawQueue.Count; i++)
            {
                IsoRenderItem item = _drawQueue[i];
                switch (item.Kind)
                {
                    case DrawKind.TileBlock:
                        if (hasDirect)
                        {
                            bool fade = (item.Tile == TileType.Wall || item.Tile == TileType.Pillar) &&
                                        (item.TileX + item.TileY > ptx + pty) &&
                                        Math.Abs(item.TileX - ptx) <= 3 && Math.Abs(item.TileY - pty) <= 3;
                            SpanSprite bspr = item.Tile == TileType.Wall ? (fade ? _sprWallFade : _sprWallFull) :
                                              item.Tile == TileType.Pillar ? (fade ? _sprPillarFade : _sprPillarFull) : _sprFurniture;
                            if (bspr != null)
                            {
                                if (gDirty) { g.Flush(); gDirty = false; }
                                PointF bsc = IsoProjection.WorldToScreen(new Vec2((item.TileX + 0.5f) * ts, (item.TileY + 0.5f) * ts), camWorld, w, h);
                                StampSpanSprite(bspr, directBitsPtr, w, h, (int)Math.Round(bsc.X), (int)Math.Round(bsc.Y));
                                break;
                            }
                        }
                        DrawIsoBlock(g, world.Map, item.TileX, item.TileY, item.Tile, camWorld, w, h, ptx, pty);
                        gDirty = true;
                        break;
                    case DrawKind.Door:
                        DrawIsoDoor(g, (DoorInteractable)item.Ref, camWorld, w, h);
                        gDirty = true;
                        break;
                    case DrawKind.GroundItem:
                        DrawIsoGroundItem(g, (GroundItemInteractable)item.Ref, world, camWorld, w, h, clock);
                        gDirty = true;
                        break;
                    case DrawKind.Crate:
                        LootCrateInteractable lc = (LootCrateInteractable)item.Ref;
                        if (hasDirect)
                        {
                            SpanSprite cspr = lc.IsLooted ? _sprCrateLooted : lc.RequiresUnlock ? _sprCrateSafe : _sprCrateNormal;
                            if (cspr != null)
                            {
                                if (gDirty) { g.Flush(); gDirty = false; }
                                PointF csc = IsoProjection.WorldToScreen(lc.Position, camWorld, w, h);
                                StampSpanSprite(cspr, directBitsPtr, w, h, (int)Math.Round(csc.X), (int)Math.Round(csc.Y));
                                break;
                            }
                        }
                        DrawIsoCrateGdi(g, lc, camWorld, w, h);
                        gDirty = true;
                        break;
                    case DrawKind.WoodenBox:
                        WoodenBoxInteractable wb = (WoodenBoxInteractable)item.Ref;
                        if (hasDirect && wb.CurrentHp >= wb.MaxHp && _sprWoodenBox != null)
                        {
                            if (gDirty) { g.Flush(); gDirty = false; }
                            PointF wsc = IsoProjection.WorldToScreen(wb.Position, camWorld, w, h);
                            StampSpanSprite(_sprWoodenBox, directBitsPtr, w, h, (int)Math.Round(wsc.X), (int)Math.Round(wsc.Y));
                            break;
                        }
                        DrawIsoWoodenBoxGdi(g, wb, camWorld, w, h);
                        gDirty = true;
                        break;
                    case DrawKind.Prop:
                        RoomProp prop = (RoomProp)item.Ref;
                        SpanSprite pspr;
                        if (hasDirect && _sprProps.TryGetValue(prop.Kind, out pspr) && pspr != null)
                        {
                            if (gDirty) { g.Flush(); gDirty = false; }
                            PointF ppsc = IsoProjection.WorldToScreen(prop.Position, camWorld, w, h);
                            StampSpanSprite(pspr, directBitsPtr, w, h, (int)Math.Round(ppsc.X), (int)Math.Round(ppsc.Y));
                            break;
                        }
                        DrawIsoPropGdi(g, prop, camWorld, w, h, clock);
                        gDirty = true;
                        break;
                    case DrawKind.Valve:
                        DrawIsoValve(g, (GasValveInteractable)item.Ref, camWorld, w, h);
                        gDirty = true;
                        break;
                    case DrawKind.Breaker:
                        DrawIsoBreaker(g, (BreakerSwitchInteractable)item.Ref, camWorld, w, h);
                        gDirty = true;
                        break;
                    case DrawKind.HubStation:
                        DrawIsoHubStation(g, (HubStationInteractable)item.Ref, camWorld, w, h, clock);
                        gDirty = true;
                        break;
                    case DrawKind.Elevator:
                        DrawIsoElevatorConsole(g, (ElevatorConsoleInteractable)item.Ref, camWorld, w, h, clock);
                        gDirty = true;
                        break;
                    case DrawKind.Player:
                        DrawZomboidPlayer(g, world, camWorld, w, h, clock);
                        gDirty = true;
                        break;
                    case DrawKind.Enemy:
                        DrawZomboidEnemy(g, (BaseEnemy)item.Ref, world, camWorld, w, h, clock);
                        gDirty = true;
                        break;
                    case DrawKind.Projectile:
                        Projectile pr = (Projectile)item.Ref;
                        PointF psc = IsoProjection.WorldToScreen(pr.Position, camWorld, w, h);
                        if (pr.IsAcid)
                        {
                            g.FillEllipse(Brushes.Lime, psc.X - 5, psc.Y - 18, 10, 10);
                        }
                        else
                        {
                            PointF prevSc = IsoProjection.WorldToScreen(pr.PrevPosition, camWorld, w, h);
                            g.DrawLine(GetPen(Color.FromArgb(225, 255, 235, 130), 2.5f), prevSc.X, prevSc.Y - 20f, psc.X, psc.Y - 20f);
                            g.FillEllipse(Brushes.White, psc.X - 3, psc.Y - 23f, 6, 6);
                        }
                        gDirty = true;
                        break;
                    case DrawKind.Flare:
                        FlareEntity fl = (FlareEntity)item.Ref;
                        PointF fsc = IsoProjection.WorldToScreen(fl.Position, camWorld, w, h);
                        g.FillEllipse(Brushes.OrangeRed, fsc.X - 6, fsc.Y - 4, 12, 7);
                        g.FillEllipse(Brushes.Gold, fsc.X - 3, fsc.Y - 6, 6, 6);
                        gDirty = true;
                        break;
                    case DrawKind.Grenade:
                        GrenadeEntity gr = (GrenadeEntity)item.Ref;
                        PointF gsc = IsoProjection.WorldToScreen(gr.Position, camWorld, w, h);
                        g.FillEllipse(Brushes.DarkOliveGreen, gsc.X - 5, gsc.Y - 6, 10, 10);
                        g.DrawEllipse(Pens.Red, gsc.X - 5, gsc.Y - 6, 10, 10);
                        gDirty = true;
                        break;
                    case DrawKind.Particle:
                        ParticleEffect pt = (ParticleEffect)item.Ref;
                        PointF ptsc = IsoProjection.WorldToScreen(pt.Position, camWorld, w, h);
                        int pa = Vec2.ClampInt((int)((pt.Life / pt.MaxLife) * 240f), 15, 240);
                        Color pc = Color.FromArgb(pt.ColorArgb);
                        g.FillEllipse(GetBrush(Color.FromArgb(pa, pc.R, pc.G, pc.B)), ptsc.X - pt.Size * 0.5f, ptsc.Y - 12f - pt.Size * 0.5f, pt.Size, pt.Size);
                        gDirty = true;
                        break;
                }
            }
            if (gDirty) g.Flush();
        }

        private bool IsWallPotentiallyVisible(FloorMap map, GameWorld world, int tx, int ty, Vec2 tileCenter)
        {
            float dx = tileCenter.X - world.Player.Position.X;
            float dy = tileCenter.Y - world.Player.Position.Y;
            if (dx * dx + dy * dy <= 185000f) return true; // Within flashlight / close proximity radius (~430px)

            bool[,] explored = map.ExploredGrid;
            int w = map.Width;
            int h = map.Height;
            for (int oy = -1; oy <= 1; oy++)
            {
                int ny = ty + oy;
                if ((uint)ny >= (uint)h) continue;
                for (int ox = -1; ox <= 1; ox++)
                {
                    int nx = tx + ox;
                    if ((uint)nx < (uint)w && explored[nx, ny]) return true;
                }
            }

            IList<FlareEntity> flares = world.FlarePool.ActiveItems;
            for (int i = 0; i < flares.Count; i++)
            {
                if (Vec2.DistanceSquared(tileCenter, flares[i].Position) <= 50000f) return true;
            }
            return false;
        }

        private void DrawIsoBlock(Graphics g, FloorMap map, int tx, int ty, TileType t, Vec2 cam, int w, int h, int ptx, int pty)
        {
            float ts = FloorMap.TileSize;
            bool fade = (t == TileType.Wall || t == TileType.Pillar) && (tx + ty > ptx + pty) && Math.Abs(tx - ptx) <= 3 && Math.Abs(ty - pty) <= 3;
            float pad = t == TileType.Furniture ? 4f : t == TileType.Pillar ? 3f : 0f;
            DrawBlockColors(g, map.FloorNumber, t, fade, tx * ts + pad, ty * ts + pad, ts - pad * 2f, w, h, cam);
        }

        private void DrawBlockColors(Graphics g, int floorNumber, TileType t, bool fade, float wx, float wy, float size, int w, int h)
        {
            DrawBlockColors(g, floorNumber, t, fade, wx, wy, size, w, h, Vec2.Zero);
        }

        private void DrawBlockColors(Graphics g, int floorNumber, TileType t, bool fade, float wx, float wy, float size, int w, int h, Vec2 cam)
        {
            float blockH = t == TileType.Furniture ? 20f : t == TileType.Pillar ? 40f : 48f;
            int alpha = 255;
            if (fade)
            {
                blockH = 12f;
                alpha = 145;
            }

            Color topCol, leftCol, rightCol;
            if (t == TileType.Furniture)
            {
                topCol = Color.FromArgb(alpha, 128, 90, 56);
                leftCol = Color.FromArgb(alpha, 96, 66, 40);
                rightCol = Color.FromArgb(alpha, 74, 50, 30);
            }
            else if (t == TileType.Pillar)
            {
                topCol = Color.FromArgb(alpha, 82, 92, 104);
                leftCol = Color.FromArgb(alpha, 60, 68, 78);
                rightCol = Color.FromArgb(alpha, 44, 50, 58);
            }
            else if (floorNumber == 1)
            {
                topCol = Color.FromArgb(alpha, 56, 62, 70);
                leftCol = Color.FromArgb(alpha, 76, 84, 94);
                rightCol = Color.FromArgb(alpha, 48, 54, 62);
            }
            else if (floorNumber == 2)
            {
                topCol = Color.FromArgb(alpha, 44, 64, 68);
                leftCol = Color.FromArgb(alpha, 60, 86, 92);
                rightCol = Color.FromArgb(alpha, 38, 56, 60);
            }
            else
            {
                topCol = Color.FromArgb(alpha, 52, 42, 58);
                leftCol = Color.FromArgb(alpha, 68, 54, 74);
                rightCol = Color.FromArgb(alpha, 42, 34, 48);
            }

            DrawExtrudedIsoBox(g, wx, wy, size, size, blockH, cam, w, h, topCol, leftCol, rightCol);
        }

        private void DrawExtrudedIsoBox(Graphics g, float wx, float wy, float ww, float wh, float heightPx, Vec2 cam, int w, int h, Color topC, Color leftC, Color rightC)
        {
            PointF b0 = IsoProjection.WorldToScreen(new Vec2(wx, wy), cam, w, h);
            PointF b1 = IsoProjection.WorldToScreen(new Vec2(wx + ww, wy), cam, w, h);
            PointF b2 = IsoProjection.WorldToScreen(new Vec2(wx + ww, wy + wh), cam, w, h);
            PointF b3 = IsoProjection.WorldToScreen(new Vec2(wx, wy + wh), cam, w, h);

            PointF t0 = new PointF(b0.X, b0.Y - heightPx);
            PointF t1 = new PointF(b1.X, b1.Y - heightPx);
            PointF t2 = new PointF(b2.X, b2.Y - heightPx);
            PointF t3 = new PointF(b3.X, b3.Y - heightPx);

            _faceQuad[0] = t3; _faceQuad[1] = t2; _faceQuad[2] = b2; _faceQuad[3] = b3;
            g.FillPolygon(GetBrush(leftC), _faceQuad);

            _faceQuad[0] = t2; _faceQuad[1] = t1; _faceQuad[2] = b1; _faceQuad[3] = b2;
            g.FillPolygon(GetBrush(rightC), _faceQuad);

            _faceQuad[0] = t0; _faceQuad[1] = t1; _faceQuad[2] = t2; _faceQuad[3] = t3;
            g.FillPolygon(GetBrush(topC), _faceQuad);
            g.DrawLine(GetPen(Color.FromArgb(Math.Min(255, (int)topC.A), 22, 26, 32), 1f), t3, t0);
        }

        private void DrawIsoDoor(Graphics g, DoorInteractable d, Vec2 cam, int w, int h)
        {
            float ts = FloorMap.TileSize;
            float wx = d.TileX * ts;
            float wy = d.TileY * ts;

            if (d.IsOpen)
            {
                DrawExtrudedIsoBox(g, wx + 2, wy + 2, 8f, 8f, 36f, cam, w, h,
                    Color.FromArgb(140, 100, 62), Color.FromArgb(115, 80, 48), Color.FromArgb(90, 60, 36));
                return;
            }

            Color cTop = d.IsSecurityLocked ? Color.FromArgb(145, 75, 78) : d.IsBarricaded ? Color.FromArgb(185, 130, 68) : Color.FromArgb(148, 102, 58);
            Color cLeft = d.IsSecurityLocked ? Color.FromArgb(115, 52, 56) : d.IsBarricaded ? Color.FromArgb(150, 100, 48) : Color.FromArgb(118, 78, 42);
            Color cRight = d.IsSecurityLocked ? Color.FromArgb(90, 40, 44) : d.IsBarricaded ? Color.FromArgb(120, 78, 36) : Color.FromArgb(92, 60, 32);

            if (d.IsHorizontal)
                DrawExtrudedIsoBox(g, wx + 1, wy + ts * 0.34f, ts - 2, ts * 0.32f, 40f, cam, w, h, cTop, cLeft, cRight);
            else
                DrawExtrudedIsoBox(g, wx + ts * 0.34f, wy + 1, ts * 0.32f, ts - 2, 40f, cam, w, h, cTop, cLeft, cRight);

            if (d.IsSecurityLocked)
            {
                PointF center = IsoProjection.WorldToScreen(d.Position, cam, w, h);
                g.FillEllipse(Brushes.Crimson, center.X - 4, center.Y - 26, 8, 8);
            }

            if (d.IsBarricaded)
            {
                PointF center = IsoProjection.WorldToScreen(d.Position, cam, w, h);
                Pen plank = GetPen(Color.BurlyWood, 3f);
                g.DrawLine(plank, center.X - 16, center.Y - 26, center.X + 16, center.Y - 10);
                g.DrawLine(plank, center.X - 16, center.Y - 12, center.X + 16, center.Y - 28);
            }
        }

        private void DrawIsoGroundItem(Graphics g, GroundItemInteractable gi, GameWorld world, Vec2 cam, int w, int h, float clock)
        {
            if (gi.IsPickedUp) return;
            PointF sc = IsoProjection.WorldToScreen(gi.Position, cam, w, h);
            float glint = 0.5f + 0.5f * (float)Math.Sin(clock * 4.5f + gi.Position.X);

            // Subtle floor contact shadow
            g.FillEllipse(GetBrush(Color.FromArgb(115, 0, 0, 0)), sc.X - 9, sc.Y - 4, 18, 9);

            if (gi.WeaponGrant.HasValue)
            {
                // Weapon silhouette lying on the floor
                g.DrawLine(GetPen(Color.FromArgb(90, 62, 36), 4.5f), sc.X - 11, sc.Y - 1, sc.X + 3, sc.Y - 5);
                g.DrawLine(GetPen(Color.DarkSlateGray, 3f), sc.X + 2, sc.Y - 5, sc.X + 13, sc.Y - 8);
                g.FillEllipse(GetBrush(Color.FromArgb((int)(95 + 90 * glint), 255, 215, 70)), sc.X - 4, sc.Y - 8, 8, 5);
                return;
            }

            if (gi.Item == ItemId.PlayboyMagazine)
            {
                // Glossy 1992 Playboy magazine on the floor!
                PointF[] mag = {
                    new PointF(sc.X - 7, sc.Y - 4),
                    new PointF(sc.X + 2, sc.Y - 8),
                    new PointF(sc.X + 9, sc.Y - 3),
                    new PointF(sc.X, sc.Y + 1)
                };
                g.FillPolygon(GetBrush(Color.FromArgb(225, 205, 50, 125)), mag);
                g.DrawPolygon(GetPen(Color.WhiteSmoke, 1f), mag);
                g.FillEllipse(Brushes.White, sc.X - 1, sc.Y - 5, 4, 4);
                g.DrawEllipse(GetPen(Color.FromArgb((int)(80 + 120 * glint), 255, 215, 110), 1.2f), sc.X - 11, sc.Y - 9, 22, 12);
                return;
            }

            if (gi.Item == ItemId.FuelCanister)
            {
                DrawExtrudedIsoBox(g, gi.Position.X - 6, gi.Position.Y - 4, 12, 8, 12f, cam, w, h,
                    Color.FromArgb(205, 55, 48), Color.FromArgb(165, 40, 35), Color.FromArgb(125, 30, 26));
                return;
            }

            UiSystem.DrawItemVectorIcon(g, gi.Item, sc.X, sc.Y - 5f, 8.5f, true);
            if (ItemRegistry.Get(gi.Item).Category == ItemCategory.QuestArtifact)
                g.DrawEllipse(GetPen(Color.FromArgb((int)(85 + 115 * glint), 90, 255, 210), 1.4f), sc.X - 11, sc.Y - 10, 22, 12);
        }

        private void DrawIsoBreaker(Graphics g, BreakerSwitchInteractable br, Vec2 cam, int w, int h)
        {
            DrawExtrudedIsoBox(g, br.Position.X - 9, br.Position.Y - 8, 18, 16, 30f, cam, w, h,
                Color.FromArgb(72, 78, 84), Color.FromArgb(52, 58, 64), Color.FromArgb(38, 42, 48));
            PointF sc = IsoProjection.WorldToScreen(br.Position, cam, w, h);
            g.FillEllipse(br.IsActivated ? Brushes.LimeGreen : Brushes.Red, sc.X - 4, sc.Y - 36, 8, 6);
        }

        private void DrawIsoHubStation(Graphics g, HubStationInteractable st, Vec2 cam, int w, int h, float clock)
        {
            PointF sc = IsoProjection.WorldToScreen(st.Position, cam, w, h);
            if (st.StationKind == HubStationKind.StashAndLoadout)
            {
                DrawExtrudedIsoBox(g, st.Position.X - 14, st.Position.Y - 12, 28, 24, 34f, cam, w, h,
                    Color.FromArgb(78, 92, 98), Color.FromArgb(56, 68, 74), Color.FromArgb(42, 52, 56));
                g.DrawEllipse(GetPen(Color.Silver, 2f), sc.X - 4, sc.Y - 22, 8, 8);
            }
            else if (st.StationKind == HubStationKind.Workbench)
            {
                DrawExtrudedIsoBox(g, st.Position.X - 16, st.Position.Y - 10, 32, 20, 22f, cam, w, h,
                    Color.FromArgb(135, 96, 56), Color.FromArgb(105, 72, 40), Color.FromArgb(78, 52, 28));
                g.FillEllipse(Brushes.Gold, sc.X + 4, sc.Y - 26, 6, 6);
            }
            else if (st.StationKind == HubStationKind.ArmoryShop)
            {
                DrawExtrudedIsoBox(g, st.Position.X - 14, st.Position.Y - 10, 28, 20, 32f, cam, w, h,
                    Color.FromArgb(95, 72, 62), Color.FromArgb(72, 54, 46), Color.FromArgb(54, 40, 34));
                g.DrawLine(GetPen(Color.LightSteelBlue, 3f), sc.X - 8, sc.Y - 26, sc.X + 8, sc.Y - 14);
            }
            else if (st.StationKind == HubStationKind.ArchiveAndGuide)
            {
                DrawExtrudedIsoBox(g, st.Position.X - 12, st.Position.Y - 10, 24, 20, 24f, cam, w, h,
                    Color.FromArgb(62, 68, 76), Color.FromArgb(46, 52, 58), Color.FromArgb(34, 38, 44));
                g.FillRectangle(Brushes.MediumSpringGreen, sc.X - 7, sc.Y - 30, 14, 9);
            }
            else
            {
                DrawExtrudedIsoBox(g, st.Position.X - 12, st.Position.Y - 10, 24, 20, 34f, cam, w, h,
                    Color.FromArgb(88, 94, 80), Color.FromArgb(64, 68, 58), Color.FromArgb(46, 50, 42));
                int a = (float)Math.Sin(clock * 4f) > 0 ? 255 : 130;
                g.FillEllipse(GetBrush(Color.FromArgb(a, 255, 195, 45)), sc.X - 5, sc.Y - 41, 10, 8);
            }
        }

        private void DrawIsoCrateGdi(Graphics g, LootCrateInteractable crate, Vec2 cam, int w, int h)
        {
            Color top = crate.IsLooted ? Color.FromArgb(72, 76, 82) : crate.RequiresUnlock ? Color.FromArgb(205, 160, 52) : Color.FromArgb(80, 148, 132);
            Color left = crate.IsLooted ? Color.FromArgb(52, 55, 60) : crate.RequiresUnlock ? Color.FromArgb(158, 118, 36) : Color.FromArgb(58, 112, 98);
            Color right = crate.IsLooted ? Color.FromArgb(38, 40, 44) : crate.RequiresUnlock ? Color.FromArgb(120, 88, 25) : Color.FromArgb(42, 84, 74);
            DrawExtrudedIsoBox(g, crate.Position.X - 13, crate.Position.Y - 11, 26, 22, 18f, cam, w, h, top, left, right);
        }

        private void DrawIsoWoodenBoxGdi(Graphics g, WoodenBoxInteractable wb, Vec2 cam, int w, int h)
        {
            DrawExtrudedIsoBox(g, wb.Position.X - 13, wb.Position.Y - 11, 26, 22, 19f, cam, w, h,
                Color.FromArgb(164, 116, 64), Color.FromArgb(128, 86, 44), Color.FromArgb(96, 64, 32));
            PointF sc = IsoProjection.WorldToScreen(wb.Position, cam, w, h);
            Pen plankPen = GetPen(Color.FromArgb(165, 62, 38, 18), 1.4f);
            Pen trimPen = GetPen(Color.FromArgb(145, 205, 155, 92), 1.1f);
            g.DrawLine(plankPen, sc.X - 11, sc.Y - 19, sc.X + 11, sc.Y - 8);
            g.DrawLine(plankPen, sc.X - 11, sc.Y - 9, sc.X + 11, sc.Y - 20);
            g.DrawLine(trimPen, sc.X - 10, sc.Y - 24, sc.X + 10, sc.Y - 24);
            if (wb.CurrentHp < wb.MaxHp)
            {
                float pct = System.Math.Max(0f, wb.CurrentHp / wb.MaxHp);
                g.FillRectangle(Brushes.Black, sc.X - 13, sc.Y - 34, 26, 4);
                g.FillRectangle(Brushes.SandyBrown, sc.X - 12, sc.Y - 33, 24 * pct, 2);
            }
        }

        private void DrawIsoPropGdi(Graphics g, RoomProp prop, Vec2 cam, int w, int h, float clock)
        {
            float cx = prop.Position.X;
            float cy = prop.Position.Y;
            PointF sc = IsoProjection.WorldToScreen(prop.Position, cam, w, h);

            switch (prop.Kind)
            {
                case PropKind.OfficeDesk:
                    DrawExtrudedIsoBox(g, cx - 15, cy - 11, 30, 22, 15f, cam, w, h,
                        Color.FromArgb(132, 92, 58), Color.FromArgb(98, 68, 42), Color.FromArgb(74, 50, 30));
                    g.FillRectangle(GetBrush(Color.FromArgb(230, 52, 58, 66)), sc.X - 9, sc.Y - 29, 13, 10);
                    g.FillRectangle(GetBrush(Color.FromArgb(215, 78, 225, 198)), sc.X - 7, sc.Y - 27, 9, 6);
                    g.FillRectangle(GetBrush(Color.FromArgb(210, 228, 226, 215)), sc.X + 4, sc.Y - 19, 8, 5);
                    break;
                case PropKind.FilingCabinet:
                    DrawExtrudedIsoBox(g, cx - 10, cy - 9, 20, 18, 28f, cam, w, h,
                        Color.FromArgb(88, 96, 86), Color.FromArgb(64, 72, 62), Color.FromArgb(46, 52, 44));
                    Pen drawerPen = GetPen(Color.FromArgb(160, 32, 36, 32), 1.1f);
                    g.DrawLine(drawerPen, sc.X - 8, sc.Y - 14, sc.X, sc.Y - 10);
                    g.DrawLine(drawerPen, sc.X - 8, sc.Y - 21, sc.X, sc.Y - 17);
                    break;
                case PropKind.DiningTable:
                    DrawExtrudedIsoBox(g, cx - 16, cy - 12, 32, 24, 14f, cam, w, h,
                        Color.FromArgb(182, 178, 168), Color.FromArgb(135, 132, 124), Color.FromArgb(105, 102, 96));
                    g.FillRectangle(GetBrush(Color.FromArgb(200, 58, 108, 128)), sc.X - 9, sc.Y - 18, 7, 4);
                    g.FillRectangle(GetBrush(Color.FromArgb(200, 168, 140, 62)), sc.X + 2, sc.Y - 16, 6, 4);
                    break;
                case PropKind.KitchenFridge:
                    DrawExtrudedIsoBox(g, cx - 11, cy - 10, 22, 20, 35f, cam, w, h,
                        Color.FromArgb(205, 212, 214), Color.FromArgb(160, 168, 172), Color.FromArgb(128, 134, 138));
                    g.DrawLine(GetPen(Color.Silver, 2f), sc.X - 3, sc.Y - 26, sc.X - 3, sc.Y - 10);
                    break;
                case PropKind.ArchiveRack:
                    DrawExtrudedIsoBox(g, cx - 14, cy - 9, 28, 18, 34f, cam, w, h,
                        Color.FromArgb(84, 88, 96), Color.FromArgb(62, 66, 72), Color.FromArgb(44, 48, 54));
                    Pen shelfPen = GetPen(Color.FromArgb(180, 140, 120, 75), 2.2f);
                    g.DrawLine(shelfPen, sc.X - 10, sc.Y - 14, sc.X + 8, sc.Y - 6);
                    g.DrawLine(shelfPen, sc.X - 10, sc.Y - 23, sc.X + 8, sc.Y - 15);
                    break;
                case PropKind.BioPod:
                    DrawExtrudedIsoBox(g, cx - 13, cy - 13, 26, 26, 7f, cam, w, h,
                        Color.FromArgb(68, 74, 82), Color.FromArgb(48, 54, 60), Color.FromArgb(34, 38, 44));
                    int glow = (int)(175 + 45 * System.Math.Sin(clock * 2.5f + cx));
                    DrawExtrudedIsoBox(g, cx - 8, cy - 8, 16, 16, 32f, cam, w, h,
                        Color.FromArgb(glow, 65, 220, 198), Color.FromArgb(190, 38, 168, 156), Color.FromArgb(170, 28, 125, 118));
                    g.FillEllipse(GetBrush(Color.FromArgb(230, 72, 80, 90)), sc.X - 11, sc.Y - 38, 22, 10);
                    g.DrawEllipse(GetPen(Color.FromArgb(220, 120, 235, 215), 1.2f), sc.X - 11, sc.Y - 38, 22, 10);
                    break;
                case PropKind.OperatingTable:
                    DrawExtrudedIsoBox(g, cx - 16, cy - 9, 32, 18, 14f, cam, w, h,
                        Color.FromArgb(168, 182, 188), Color.FromArgb(124, 136, 142), Color.FromArgb(92, 102, 108));
                    g.FillEllipse(GetBrush(Color.FromArgb(155, 138, 32, 36)), sc.X - 6, sc.Y - 18, 11, 5);
                    break;
                case PropKind.GeneratorUnit:
                    DrawExtrudedIsoBox(g, cx - 15, cy - 11, 30, 22, 26f, cam, w, h,
                        Color.FromArgb(152, 118, 42), Color.FromArgb(112, 86, 30), Color.FromArgb(80, 62, 22));
                    g.DrawLine(GetPen(Color.FromArgb(200, 185, 95, 45), 2f), sc.X - 8, sc.Y - 20, sc.X + 8, sc.Y - 12);
                    g.FillEllipse(GetBrush(Color.FromArgb(220, 255, 165, 40)), sc.X - 2, sc.Y - 30, 5, 4);
                    break;
                case PropKind.PipeCluster:
                    Pen pipePen = GetPen(Color.FromArgb(185, 88, 96, 104), 4f);
                    Pen bandPen = GetPen(Color.FromArgb(195, 195, 125, 42), 2.5f);
                    g.DrawLine(pipePen, sc.X - 15, sc.Y - 4, sc.X + 14, sc.Y + 8);
                    g.DrawLine(pipePen, sc.X - 12, sc.Y + 6, sc.X + 12, sc.Y - 6);
                    g.DrawLine(bandPen, sc.X - 4, sc.Y - 1, sc.X - 1, sc.Y + 1);
                    break;
                case PropKind.FungalTendril:
                    float pulse = 0.5f + 0.5f * (float)System.Math.Sin(clock * 2.8f + cx);
                    Pen rootPen = GetPen(Color.FromArgb(190, 44, 132, 68), 2.6f);
                    Pen thinPen = GetPen(Color.FromArgb(155, 62, 165, 92), 1.5f);
                    g.DrawLine(rootPen, sc.X, sc.Y, sc.X - 14, sc.Y - 7);
                    g.DrawLine(rootPen, sc.X, sc.Y, sc.X + 15, sc.Y - 5);
                    g.DrawLine(thinPen, sc.X, sc.Y, sc.X - 8, sc.Y + 7);
                    g.DrawLine(thinPen, sc.X, sc.Y, sc.X + 10, sc.Y + 6);
                    g.FillEllipse(GetBrush(Color.FromArgb((int)(145 + 85 * pulse), 95, 235, 125)), sc.X - 4, sc.Y - 5, 8, 6);
                    g.FillEllipse(GetBrush(Color.FromArgb(170, 145, 95, 220)), sc.X + 9, sc.Y - 6, 4, 3);
                    break;
            }
        }

        private void DrawIsoValve(Graphics g, GasValveInteractable valve, Vec2 cam, int w, int h)
        {
            PointF sc = IsoProjection.WorldToScreen(valve.Position, cam, w, h);
            DrawExtrudedIsoBox(g, valve.Position.X - 8, valve.Position.Y - 8, 16, 16, 24f, cam, w, h,
                Color.SlateGray, Color.DimGray, Color.FromArgb(45, 48, 52));
            Pen vp = GetPen(valve.IsClosed ? Color.Teal : Color.LimeGreen, 3f);
            g.DrawEllipse(vp, sc.X - 10, sc.Y - 34, 20, 14);
            g.DrawLine(vp, sc.X - 10, sc.Y - 27, sc.X + 10, sc.Y - 27);
        }

        private void DrawIsoElevatorConsole(Graphics g, ElevatorConsoleInteractable elev, Vec2 cam, int w, int h, float clock)
        {
            Color status = elev.ExtractionReady ? Color.Lime : elev.ExtractionActive ? Color.OrangeRed : Color.Gold;
            DrawExtrudedIsoBox(g, elev.Position.X - 12, elev.Position.Y - 10, 24, 20, 32f, cam, w, h,
                Color.FromArgb(80, 90, 98), Color.FromArgb(58, 66, 72), Color.FromArgb(42, 48, 54));
            PointF sc = IsoProjection.WorldToScreen(elev.Position, cam, w, h);
            int alpha = (float)Math.Sin(clock * 6f) > 0f ? 255 : 110;
            g.FillEllipse(GetBrush(Color.FromArgb(alpha, status)), sc.X - 5, sc.Y - 40, 10, 8);
        }

        private void DrawZomboidPlayer(Graphics g, GameWorld world, Vec2 cam, int w, int h, float clock)
        {
            Player p = world.Player;
            PointF sc = IsoProjection.WorldToScreen(p.Position, cam, w, h);

            Vec2 aimWorld = Vec2.FromAngle(p.FacingAngle);
            Vec2 aimIso = new Vec2((aimWorld.X - aimWorld.Y) * IsoProjection.IsoX, (aimWorld.X + aimWorld.Y) * IsoProjection.IsoY).Normalized();

            float breath = (float)Math.Sin(clock * 2.6f) * 1.1f;
            float crouchDrop = p.Posture == MovementPosture.Sneak ? 6f : p.IsUsingItem ? 4f : 0f;
            float sprintLean = (world.PlayerMoving && p.Posture == MovementPosture.Sprint) ? 3.5f : 0f;
            float walkBob = world.PlayerMoving ? (float)Math.Abs(Math.Sin(world.MoveAnimTime)) * 3.8f : breath;
            float stride = world.PlayerMoving ? (float)Math.Sin(world.MoveAnimTime) * 6.5f : 0f;
            float recoilKick = p.RecoilAnimTimer > 0f ? (p.RecoilAnimTimer / 0.14f) * 4.5f : 0f;
            float flinchX = p.HurtFlinchTimer > 0f ? (float)Math.Sin(clock * 55f) * 3.5f : 0f;

            // Shadow
            g.FillEllipse(GetBrush(Color.FromArgb(135, 0, 0, 0)), sc.X - 14, sc.Y - 6, 28, 13);

            // Animated walking/running legs
            Pen leg = GetPen(Color.FromArgb(40, 48, 58), 4.5f);
            g.DrawLine(leg, sc.X - 4, sc.Y - 10, sc.X - 5 - stride * 0.65f, sc.Y - 1);
            g.DrawLine(leg, sc.X + 4, sc.Y - 10, sc.X + 5 + stride * 0.65f, sc.Y - 1);

            float bodyX = sc.X + flinchX + aimIso.X * (sprintLean - recoilKick * 0.4f);
            float bodyY = sc.Y - 30 + crouchDrop - walkBob;

            // Backpack / Filter tank
            g.FillRectangle(GetBrush(Color.FromArgb(62, 74, 58)), bodyX - 8, bodyY + 2, 16, 14);

            // Hazmat Torso (flashes crimson when hurt)
            Color suitCol = p.HurtFlinchTimer > 0f ? Color.FromArgb(185, 65, 65) : Color.FromArgb(64, 118, 148);
            g.FillEllipse(GetBrush(suitCol), bodyX - 10, bodyY, 20, 19);
            g.DrawEllipse(Pens.Black, bodyX - 10, bodyY, 20, 19);

            // Gas Mask Head + Lenses
            float headY = bodyY - 10f;
            g.FillEllipse(GetBrush(Color.FromArgb(50, 56, 62)), bodyX - 7, headY, 14, 14);
            g.DrawEllipse(Pens.DimGray, bodyX - 7, headY, 14, 14);
            g.FillEllipse(Brushes.MediumTurquoise, bodyX + aimIso.X * 4f - 2f, headY + 5f + aimIso.Y * 3f, 4, 4);

            // Hands + Weapon / Reload / UseItem / Melee Swing animation!
            float handStartX = bodyX + aimIso.X * (6f - recoilKick);
            float handStartY = bodyY + 7f + aimIso.Y * (4f - recoilKick * 0.5f);

            if (p.IsUsingItem)
            {
                // Working hands animation + Zomboid green progress bar above head!
                float workBob = (float)Math.Sin(clock * 12f) * 2.5f;
                g.DrawLine(GetPen(Color.FromArgb(165, 180, 190), 3.5f), bodyX - 5, bodyY + 10, bodyX + workBob, bodyY + 15);
                g.DrawLine(GetPen(Color.FromArgb(165, 180, 190), 3.5f), bodyX + 5, bodyY + 10, bodyX - workBob, bodyY + 15);

                float pct = Vec2.Clamp(1.0f - (p.TimedActionRemaining / Math.Max(0.1f, p.TimedActionTotal)), 0f, 1f);
                g.FillRectangle(Brushes.Black, bodyX - 28, headY - 18, 56, 7);
                g.FillRectangle(Brushes.LimeGreen, bodyX - 27, headY - 17, 54 * pct, 5);
                g.DrawString(p.TimedActionLabel ?? "...", _fontDebug, Brushes.PaleGreen, bodyX - 36, headY - 34);
            }
            else if (p.MeleeAnimTimer > 0f)
            {
                float t = 1f - (p.MeleeAnimTimer / 0.22f);
                float sweepAngle = p.FacingAngle - 0.9f + t * 1.8f;
                Vec2 mDir = Vec2.FromAngle(sweepAngle);
                Vec2 mIso = new Vec2((mDir.X - mDir.Y) * IsoProjection.IsoX, (mDir.X + mDir.Y) * IsoProjection.IsoY).Normalized();
                g.DrawLine(GetPen(Color.LightGray, 4f), bodyX, bodyY + 8, bodyX + mIso.X * 22f, bodyY + 8 + mIso.Y * 14f);
                g.DrawArc(GetPen(Color.FromArgb(200, 220, 245, 255), 3f), bodyX - 22, bodyY - 8, 44, 28, (float)(p.FacingAngle * 180 / Math.PI) - 50, 100);
            }
            else if (p.IsReloading)
            {
                // Gun tilted downward during reload
                g.DrawLine(GetPen(Color.FromArgb(130, 145, 155), 3.5f), bodyX + 3, bodyY + 8, bodyX + 6, bodyY + 16);
            }
            else if (!world.IsHubMode)
            {
                float barrelLen = p.ActiveWeapon.Id == WeaponId.Pistol ? 13f : 19f;
                Color gunCol = p.ActiveWeapon.Id == WeaponId.Shotgun ? Color.SaddleBrown :
                               p.ActiveWeapon.Id == WeaponId.Rifle ? Color.DarkSlateGray : Color.FromArgb(170, 185, 195);
                g.DrawLine(GetPen(gunCol, p.ActiveWeapon.Id == WeaponId.Pistol ? 3.5f : 4.2f),
                    handStartX, handStartY, handStartX + aimIso.X * barrelLen, handStartY + aimIso.Y * (barrelLen * 0.78f));
            }
        }

        private void DrawZomboidEnemy(Graphics g, BaseEnemy e, GameWorld world, Vec2 cam, int w, int h, float clock)
        {
            PointF sc = IsoProjection.WorldToScreen(e.Position, cam, w, h);
            float pulse = 0.5f + 0.5f * (float)Math.Sin(clock * 6f + e.Id);
            bool stunned = e.FSM.CurrentState is StunnedState;
            bool hitFlash = e.HitFlashTimer > 0f;

            float sr = e.Radius * 1.15f;
            g.FillEllipse(GetBrush(Color.FromArgb(130, 0, 0, 0)), sc.X - sr, sc.Y - sr * 0.45f, sr * 2f, sr * 0.9f);

            if (e.Kind == EnemyKind.SporeCyst)
            {
                g.FillEllipse(GetBrush(Color.FromArgb(155, 195, 55)), sc.X - 13, sc.Y - 16, 26, 18);
                Brush glow = GetBrush(Color.FromArgb(120 + (int)(80 * pulse), 195, 255, 85));
                g.FillEllipse(glow, sc.X - 8, sc.Y - 21 - pulse * 2f, 11, 10);
                g.FillEllipse(glow, sc.X + 1, sc.Y - 14, 9, 8);
            }
            else if (e.Kind == EnemyKind.Amalgam)
            {
                Brush body = GetBrush(stunned ? Color.Khaki : Color.FromArgb(145, 48, 52));
                g.FillEllipse(body, sc.X - 18, sc.Y - 48, 36, 44);
                g.FillEllipse(body, sc.X - 22, sc.Y - 34, 16, 22);
                g.FillEllipse(body, sc.X + 6, sc.Y - 34, 16, 22);
                g.DrawEllipse(Pens.Black, sc.X - 18, sc.Y - 48, 36, 44);

                Vec2 backDir = Vec2.FromAngle(e.FacingAngle + (float)Math.PI);
                Vec2 backIso = new Vec2((backDir.X - backDir.Y) * IsoProjection.IsoX, (backDir.X + backDir.Y) * IsoProjection.IsoY).Normalized();
                g.FillEllipse(GetBrush(Color.FromArgb(225, 130, 255, 70)), sc.X + backIso.X * 12f - 6, sc.Y - 28 + backIso.Y * 8f - 6, 12, 12);
            }
            else if (e.Kind == EnemyKind.Crawler)
            {
                Color bodyC = stunned ? Color.Khaki : Color.FromArgb(145, 72, 74);
                Pen leg = GetPen(Color.FromArgb(95, 45, 45), 2.5f);
                g.DrawLine(leg, sc.X - 6, sc.Y - 10, sc.X - 15, sc.Y - 2);
                g.DrawLine(leg, sc.X + 6, sc.Y - 10, sc.X + 15, sc.Y - 2);
                g.DrawLine(leg, sc.X - 5, sc.Y - 12, sc.X - 14, sc.Y - 14);
                g.DrawLine(leg, sc.X + 5, sc.Y - 12, sc.X + 14, sc.Y - 14);
                g.FillEllipse(GetBrush(bodyC), sc.X - 9, sc.Y - 17, 18, 13);
                g.FillEllipse(Brushes.Red, sc.X - 3, sc.Y - 13, 3, 3);
                g.FillEllipse(Brushes.Red, sc.X + 1, sc.Y - 13, 3, 3);
            }
            else if (e.Kind == EnemyKind.Siren)
            {
                float hover = (float)Math.Sin(clock * 4f) * 4f;
                Color bodyC = stunned ? Color.Khaki : Color.FromArgb(52, 165, 185);
                g.DrawEllipse(GetPen(Color.FromArgb(150, 80, 240, 255), 1.8f), sc.X - 18, sc.Y - 46 + hover, 36, 16);
                g.FillEllipse(GetBrush(bodyC), sc.X - 11, sc.Y - 44 + hover, 22, 34);
                g.FillEllipse(Brushes.Cyan, sc.X - 4, sc.Y - 38 + hover, 8, 6);
            }
            else if (e.Kind == EnemyKind.StalkerHound)
            {
                Color bodyC = stunned ? Color.Khaki : Color.FromArgb(165, 118, 68);
                g.FillEllipse(GetBrush(bodyC), sc.X - 13, sc.Y - 18, 26, 14);
                g.FillEllipse(GetBrush(Color.FromArgb(135, 90, 48)), sc.X + 4, sc.Y - 24, 11, 10);
                g.FillEllipse(Brushes.Gold, sc.X + 10, sc.Y - 21, 3, 3);
            }
            else if (e.Kind == EnemyKind.Bloater)
            {
                Color bodyC = stunned ? Color.Khaki : Color.FromArgb(148, 155, 58);
                g.FillEllipse(GetBrush(bodyC), sc.X - 17, sc.Y - 38, 34, 34);
                g.FillEllipse(GetBrush(Color.FromArgb(200, 240, 220, 60)), sc.X - 9, sc.Y - 30 - pulse * 2f, 10, 10);
                g.FillEllipse(GetBrush(Color.FromArgb(200, 240, 220, 60)), sc.X + 3, sc.Y - 24, 8, 8);
            }
            else if (e.Kind == EnemyKind.ParasiteSwarm)
            {
                for (int k = 0; k < 5; k++)
                {
                    float ang = clock * 7f + k * 1.25f;
                    float ox = (float)Math.Cos(ang) * 9f;
                    float oy = (float)Math.Sin(ang) * 5f - 14f;
                    g.FillEllipse(GetBrush(Color.FromArgb(220, 110, 235, 95)), sc.X + ox - 3, sc.Y + oy - 3, 6, 6);
                }
            }
            else if (e.Kind == EnemyKind.MimicCrate)
            {
                if (e.FSM.CurrentState == MimicDisguisedState.Instance)
                {
                    DrawExtrudedIsoBox(g, e.Position.X - 13, e.Position.Y - 11, 26, 22, 18f, cam, w, h,
                        Color.FromArgb(145, 110, 58), Color.FromArgb(115, 82, 42), Color.FromArgb(88, 62, 32));
                }
                else
                {
                    DrawExtrudedIsoBox(g, e.Position.X - 13, e.Position.Y - 11, 26, 22, 20f, cam, w, h,
                        Color.FromArgb(165, 55, 62), Color.FromArgb(125, 40, 46), Color.FromArgb(90, 28, 34));
                    g.FillEllipse(Brushes.Yellow, sc.X - 5, sc.Y - 26, 4, 4);
                    g.FillEllipse(Brushes.Yellow, sc.X + 2, sc.Y - 26, 4, 4);
                }
            }
            else if (e.Kind == EnemyKind.Overlord)
            {
                g.DrawEllipse(GetPen(Color.FromArgb(180, 235, 65, 130), 2.4f), sc.X - 28, sc.Y - 58, 56, 26);
                g.FillEllipse(GetBrush(Color.FromArgb(175, 42, 86)), sc.X - 20, sc.Y - 56, 40, 52);
                g.FillEllipse(GetBrush(Color.FromArgb(230, 255, 110, 165)), sc.X - 9, sc.Y - 46 - pulse * 3f, 18, 16);
            }
            else
            {
                int alpha = (e.Kind == EnemyKind.Lurker && Vec2.Distance(e.Position, world.Player.Position) > 165f) ? 115 : 255;
                Color bodyC = stunned ? Color.FromArgb(alpha, 245, 225, 110) :
                              e.Kind == EnemyKind.AcidSpitter ? Color.FromArgb(alpha, 85, 175, 78) :
                              e.Kind == EnemyKind.Lurker ? Color.FromArgb(alpha, 108, 74, 168) :
                              Color.FromArgb(alpha, 128, 145, 110);

                Pen leg = GetPen(Color.FromArgb(alpha, 55, 62, 52), 4f);
                g.DrawLine(leg, sc.X - 4, sc.Y - 10, sc.X - 5, sc.Y - 1);
                g.DrawLine(leg, sc.X + 4, sc.Y - 10, sc.X + 5, sc.Y - 1);

                Brush b = GetBrush(bodyC);
                g.FillEllipse(b, sc.X - 10, sc.Y - 31, 20, 22);
                g.FillEllipse(b, sc.X - 6, sc.Y - 40, 12, 12);
                if (e.Kind == EnemyKind.AcidSpitter)
                    g.FillEllipse(GetBrush(Color.FromArgb(200, 130, 255, 60)), sc.X - 6, sc.Y - 28, 12, 12);
                g.FillEllipse(Brushes.Red, sc.X - 2, sc.Y - 36, 4, 4);
            }

            if (e.CurrentHp < e.MaxHp)
            {
                float pct = e.CurrentHp / e.MaxHp;
                g.FillRectangle(Brushes.Black, sc.X - 16, sc.Y - 52, 32, 5);
                g.FillRectangle(Brushes.IndianRed, sc.X - 15, sc.Y - 51, 30 * pct, 3);
            }

            if (hitFlash)
            {
                g.FillEllipse(GetBrush(Color.FromArgb(165, 255, 255, 255)), sc.X - e.Radius, sc.Y - 34f, e.Radius * 2f, 28f);
            }
        }

        private void DrawAimLaserAndMuzzleFlash(Graphics g, int w, int h, GameWorld world, Vec2 camWorld, BaseEnemy aimedEnemy)
        {
            Player p = world.Player;
            Vec2 dir = Vec2.FromAngle(p.FacingAngle);
            float wallDist = world.Map.Raycast(p.Position, p.FacingAngle, 480f, true);
            Vec2 endWorld = aimedEnemy != null ? aimedEnemy.Position : (p.Position + dir * wallDist);

            PointF startSc = IsoProjection.WorldToScreen(p.Position + dir * 14f, camWorld, w, h);
            PointF endSc = IsoProjection.WorldToScreen(endWorld, camWorld, w, h);

            Color laserCol = aimedEnemy != null ? Color.FromArgb(155, 255, 70, 70) : Color.FromArgb(55, 110, 235, 210);
            g.DrawLine(GetPen(laserCol, aimedEnemy != null ? 1.8f : 1.1f), startSc.X, startSc.Y - 20f, endSc.X, endSc.Y - 20f);

            if (aimedEnemy != null)
            {
                float rx = (aimedEnemy.Radius + 7f) * 1.1f;
                float ry = (aimedEnemy.Radius + 7f) * 0.56f;
                g.DrawEllipse(GetPen(Color.FromArgb(200, 255, 75, 75), 1.8f), endSc.X - rx, endSc.Y - ry, rx * 2f, ry * 2f);
            }

            if (p.MuzzleFlashTimer > 0f)
            {
                g.FillEllipse(GetBrush(Color.FromArgb(225, 255, 230, 120)), startSc.X - 11, startSc.Y - 31f, 22, 22);
                g.FillEllipse(Brushes.White, startSc.X - 5, startSc.Y - 25f, 10, 10);
            }
        }

        private void EnsureLightmap(int w, int h)
        {
            int targetW = Math.Max(64, w / 4);
            int targetH = Math.Max(64, h / 4);
            if (_lightmapBmp != null && _lmW == targetW && _lmH == targetH) return;

            if (_lightmapG != null) { _lightmapG.Dispose(); _lightmapG = null; }
            if (_lightmapBmp != null) { _lightmapBmp.Dispose(); _lightmapBmp = null; }

            _lmW = targetW;
            _lmH = targetH;
            _lightmapBmp = new Bitmap(_lmW, _lmH, PixelFormat.Format32bppPArgb);
            _lightmapG = Graphics.FromImage(_lightmapBmp);
            _lightmapG.SmoothingMode = SmoothingMode.HighSpeed;
        }

        private void UpdateLightmapBitmap(int w, int h, GameWorld world, Vec2 camWorld)
        {
            Player p = world.Player;
            FloorMap map = world.Map;
            float ts = FloorMap.TileSize;

            _lightmapG.CompositingMode = CompositingMode.SourceCopy;
            if (world.IsHubMode)
            {
                // Cozy warm twilight ambient lighting in Surface Hub room
                _lightmapG.Clear(Color.FromArgb(105, 12, 10, 8));
                PointF hubCenter = IsoProjection.WorldToScreen(new Vec2(8.5f * ts, 6.5f * ts), camWorld, w, h);
                DrawRadialLightCutout(hubCenter.X * 0.25f, hubCenter.Y * 0.25f, 115f, 75f, 0, 95);
                PointF elevSpot = IsoProjection.WorldToScreen(new Vec2(14.5f * ts, 6.5f * ts), camWorld, w, h);
                DrawRadialLightCutout(elevSpot.X * 0.25f, elevSpot.Y * 0.25f, 46f, 30f, 15, 110);
                return;
            }
            _lightmapG.Clear(Color.FromArgb(242, 4, 6, 10));

            // Extraction beacon glow on Floor 1 elevator console when active/ready
            if (world.CurrentFloorNumber == 1 && (world.ExtractionInProgress || world.ExtractionLiftReady) && map.ElevatorConsole != null)
            {
                PointF esc = IsoProjection.WorldToScreen(map.ElevatorConsole.Position, camWorld, w, h);
                DrawRadialLightCutout(esc.X * 0.25f, esc.Y * 0.25f, 44f, 26f, 25, 178);
            }

            IList<FlareEntity> flares = world.FlarePool.ActiveItems;
            for (int i = 0; i < flares.Count; i++)
            {
                FlareEntity fl = flares[i];
                PointF sc = IsoProjection.WorldToScreen(fl.Position, camWorld, w, h);
                float rx = fl.LightRadius * IsoProjection.IsoX * 0.28f;
                float ry = fl.LightRadius * IsoProjection.IsoY * 0.34f;
                DrawRadialLightCutout(sc.X * 0.25f, sc.Y * 0.25f, rx, ry, 0, 175);
            }

            for (int i = 0; i < map.Rooms.Count; i++)
            {
                RoomInfo r = map.Rooms[i];
                if (r.Hazard == HazardType.Strobe && r.StrobeLightOn)
                {
                    PointF r0 = IsoProjection.WorldToScreen(new Vec2(r.TileX * ts, r.TileY * ts), camWorld, w, h);
                    PointF r1 = IsoProjection.WorldToScreen(new Vec2((r.TileX + r.TileW) * ts, r.TileY * ts), camWorld, w, h);
                    PointF r2 = IsoProjection.WorldToScreen(new Vec2((r.TileX + r.TileW) * ts, (r.TileY + r.TileH) * ts), camWorld, w, h);
                    PointF r3 = IsoProjection.WorldToScreen(new Vec2(r.TileX * ts, (r.TileY + r.TileH) * ts), camWorld, w, h);
                    _quad[0] = new PointF(r0.X * 0.25f, r0.Y * 0.25f);
                    _quad[1] = new PointF(r1.X * 0.25f, r1.Y * 0.25f);
                    _quad[2] = new PointF(r2.X * 0.25f, r2.Y * 0.25f);
                    _quad[3] = new PointF(r3.X * 0.25f, r3.Y * 0.25f);
                    _lightmapG.FillPolygon(_strobeBrush, _quad);
                }
            }

            PointF pSc = IsoProjection.WorldToScreen(p.Position, camWorld, w, h);
            float lmPx = pSc.X * 0.25f;
            float lmPy = (pSc.Y - 10f) * 0.25f;

            if (p.IsLightActive)
            {
                Raycaster2D.BuildFlashlightConeWorld(map, p.Position, p.FacingAngle, GameWorld.FlashlightHalfAngleRad, GameWorld.FlashlightMaxDist, _rayBuffer);
                for (int i = 0; i < _rayBuffer.Length; i++)
                {
                    PointF sp = IsoProjection.WorldToScreen(_rayBuffer[i], camWorld, w, h);
                    _coneLmPts[i] = new PointF(sp.X * 0.25f, sp.Y * 0.25f);
                }
                using (GraphicsPath conePath = new GraphicsPath())
                {
                    conePath.AddPolygon(_coneLmPts);
                    using (PathGradientBrush pgb = new PathGradientBrush(conePath))
                    {
                        pgb.CenterPoint = new PointF(lmPx, lmPy);
                        pgb.FocusScales = new PointF(0.32f, 0.32f);
                        pgb.CenterColor = Color.FromArgb(0, 0, 0, 0);
                        pgb.SurroundColors = new Color[] { Color.FromArgb(165, 8, 12, 18) };
                        _lightmapG.FillPath(pgb, conePath);
                    }
                }
                DrawRadialLightCutout(lmPx, lmPy, 22f, 15f, 0, 145);
            }
            else
            {
                DrawRadialLightCutout(lmPx, lmPy, 18f, 12f, 25, 178);
            }
        }

        private void DrawRadialLightCutout(float cx, float cy, float rx, float ry, int centerAlpha, int edgeAlpha)
        {
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddEllipse(cx - rx, cy - ry, rx * 2f, ry * 2f);
                using (PathGradientBrush pgb = new PathGradientBrush(path))
                {
                    pgb.CenterPoint = new PointF(cx, cy);
                    pgb.FocusScales = new PointF(0.25f, 0.25f);
                    pgb.CenterColor = Color.FromArgb(centerAlpha, 0, 0, 0);
                    pgb.SurroundColors = new Color[] { Color.FromArgb(edgeAlpha, 8, 12, 18) };
                    _lightmapG.FillPath(pgb, path);
                }
            }
        }

        private void DrawFlareGlowsAndPulses(Graphics g, int w, int h, GameWorld world, Vec2 camWorld)
        {
            IList<FlareEntity> flares = world.FlarePool.ActiveItems;
            for (int i = 0; i < flares.Count; i++)
            {
                FlareEntity fl = flares[i];
                PointF sc = IsoProjection.WorldToScreen(fl.Position, camWorld, w, h);
                float rx = fl.LightRadius * IsoProjection.IsoX * 0.72f;
                float ry = fl.LightRadius * IsoProjection.IsoY * 0.72f;
                g.FillEllipse(GetBrush(Color.FromArgb(36, 255, 85, 35)), sc.X - rx, sc.Y - ry, rx * 2f, ry * 2f);
            }

            IList<NoisePulse> pulses = world.NoisePulsePool.ActiveItems;
            for (int i = 0; i < pulses.Count; i++)
            {
                NoisePulse np = pulses[i];
                PointF sc = IsoProjection.WorldToScreen(np.Origin, camWorld, w, h);
                int alpha = Vec2.ClampInt((int)(np.Alpha * 165f), 0, 175);
                Color c = np.IsThreat ? Color.FromArgb(alpha, 255, 65, 65) : Color.FromArgb(alpha, 85, 220, 255);
                float rx = np.CurrentRadius * IsoProjection.IsoX;
                float ry = np.CurrentRadius * IsoProjection.IsoY;
                g.DrawEllipse(GetPen(c, 1.8f), sc.X - rx, sc.Y - ry, rx * 2f, ry * 2f);
            }
        }

        private void DrawInteractPrompt(Graphics g, int w, int h, GameWorld world, Vec2 camWorld)
        {
            IInteractable nearest = world.FindNearestInteractable();
            if (nearest == null || string.IsNullOrEmpty(nearest.PromptText)) return;

            PointF sc = IsoProjection.WorldToScreen(nearest.Position, camWorld, w, h);
            SizeF sz = g.MeasureString(nearest.PromptText, _fontPrompt);
            RectangleF r = new RectangleF(sc.X - sz.Width * 0.5f - 8f, sc.Y - 62f, sz.Width + 16f, sz.Height + 8f);
            using (GraphicsPath path = IsoProjection.CreateRoundedRect(r, 5f))
            {
                g.FillPath(GetBrush(Color.FromArgb(225, 14, 18, 24)), path);
                g.DrawPath(GetPen(Color.Gold, 1.3f), path);
            }
            g.DrawString(nearest.PromptText, _fontPrompt, Brushes.Gold, r.X + 8f, r.Y + 4f);
        }

        private void DrawOopWorldTags(Graphics g, int w, int h, GameWorld world, Vec2 camWorld)
        {
            for (int i = 0; i < world.Enemies.Count; i++)
            {
                BaseEnemy e = world.Enemies[i];
                if (e.IsDestroyed) continue;
                PointF sc = IsoProjection.WorldToScreen(e.Position, camWorld, w, h);
                if (sc.X < -80 || sc.X > w + 80 || sc.Y < -80 || sc.Y > h + 80) continue;
                string tag = string.Format("{0} [{1}]\n{2}", e.GetType().Name, e.FSM.CurrentStateName, e.DescribeImplementedInterfaces());
                g.DrawString(tag, _fontDebug, Brushes.Cyan, sc.X + 16, sc.Y - 44);
            }
        }

        private void DrawScreenHazards(Graphics g, int w, int h, GameWorld world)
        {
            if (world.Player.InGasLeak)
                g.FillRectangle(GetBrush(Color.FromArgb(46, 85, 225, 65)), 0, 0, w, h);
            if (world.Player.IsGrabbedByCrawler)
                g.DrawRectangle(GetPen(Color.FromArgb(165, 165, 25, 25), 14f), 7, 7, w - 14, h - 14);
        }

        private void DrawFloatingTextsAndChevrons(Graphics g, int w, int h, GameWorld world, Vec2 camWorld, float clock)
        {
            IList<FloatingText> texts = world.FloatingTextPool.ActiveItems;
            for (int i = 0; i < texts.Count; i++)
            {
                FloatingText ft = texts[i];
                PointF sc = IsoProjection.WorldToScreen(ft.Position, camWorld, w, h);
                int a = Vec2.ClampInt((int)((ft.Life / ft.MaxLife) * 255f), 20, 255);
                Color c = Color.FromArgb(ft.ColorArgb);
                g.DrawString(ft.Text, ft.IsCrit ? _fontCrit : _fontDamage, GetBrush(Color.FromArgb(a, c.R, c.G, c.B)), sc.X - 12f, sc.Y - 46f);
            }

            // Close-range danger indicator chevrons around player for hidden enemies stalking close behind
            PointF psc = IsoProjection.WorldToScreen(world.Player.Position, camWorld, w, h);
            for (int i = 0; i < world.Enemies.Count; i++)
            {
                BaseEnemy e = world.Enemies[i];
                if (e.IsDestroyed || e.Kind == EnemyKind.SporeCyst) continue;
                float dist = Vec2.Distance(e.Position, world.Player.Position);
                if (dist > 155f || world.IsPointLitByPlayer(e.Position)) continue;

                Vec2 wDir = (e.Position - world.Player.Position).Normalized();
                Vec2 iDir = new Vec2((wDir.X - wDir.Y) * IsoProjection.IsoX, (wDir.X + wDir.Y) * IsoProjection.IsoY).Normalized();
                float cx = psc.X + iDir.X * 42f;
                float cy = psc.Y - 12f + iDir.Y * 26f;
                int a = Vec2.ClampInt((int)((1f - dist / 155f) * 230f), 40, 230);
                g.FillEllipse(GetBrush(Color.FromArgb(a, 255, 45, 55)), cx - 5, cy - 5, 10, 10);
            }

            // Waypoint compass arrow pointing to Elevator when extraction is active/ready
            if (world.CurrentFloorNumber == 1 && (world.ExtractionInProgress || world.ExtractionLiftReady) && world.Map.ElevatorConsole != null)
            {
                float dElev = Vec2.Distance(world.Player.Position, world.Map.ElevatorConsole.Position);
                if (dElev > 120f)
                {
                    Vec2 wDir = (world.Map.ElevatorConsole.Position - world.Player.Position).Normalized();
                    Vec2 iDir = new Vec2((wDir.X - wDir.Y) * IsoProjection.IsoX, (wDir.X + wDir.Y) * IsoProjection.IsoY).Normalized();
                    float ax = psc.X + iDir.X * 56f;
                    float ay = psc.Y - 14f + iDir.Y * 36f;
                    g.FillEllipse(world.ExtractionLiftReady ? Brushes.Lime : Brushes.Gold, ax - 7, ay - 7, 14, 14);
                    g.DrawString("ЛИФТ", _fontDebug, Brushes.White, ax - 14, ay - 22);
                }
            }
        }

        public void Dispose()
        {
            if (_floorCache != null) { _floorCache.Dispose(); _floorCache = null; }
            if (_lightmapG != null) { _lightmapG.Dispose(); _lightmapG = null; }
            if (_lightmapBmp != null) { _lightmapBmp.Dispose(); _lightmapBmp = null; }
            foreach (SolidBrush b in _brushCache.Values) b.Dispose();
            _brushCache.Clear();
            foreach (Pen p in _penCache.Values) p.Dispose();
            _penCache.Clear();
            _strobeBrush.Dispose();
            Ui.Dispose();
        }
    }
}
