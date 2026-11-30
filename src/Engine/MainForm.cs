using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using SubZeroProtocol.Core.Items;
using SubZeroProtocol.Core.Math;
using SubZeroProtocol.Core.Patterns;
using SubZeroProtocol.Core.Simulation;
using SubZeroProtocol.Core.World;

namespace SubZeroProtocol.Engine
{
    public enum AppScreenMode
    {
        MainMenu,
        Guide,
        Bestiary,
        Settings,
        SurfaceHub,
        InRaid,
        Paused,
        RaidSummary
    }

    public class MainForm : Form
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct NativeMessage
        {
            public IntPtr Handle;
            public uint Msg;
            public IntPtr WParam;
            public IntPtr LParam;
            public uint Time;
            public Point P;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BITMAPINFOHEADER
        {
            public int biSize;
            public int biWidth;
            public int biHeight;
            public short biPlanes;
            public short biBitCount;
            public int biCompression;
            public int biSizeImage;
            public int biXPelsPerMeter;
            public int biYPelsPerMeter;
            public int biClrUsed;
            public int biClrImportant;
        }

        [DllImport("user32.dll")]
        private static extern bool PeekMessage(out NativeMessage msg, IntPtr hWnd, uint msgFilterMin, uint msgFilterMax, uint flags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER pbmi, uint iUsage, out IntPtr ppvBits, IntPtr hSection, uint dwOffset);

        [DllImport("gdi32.dll")]
        private static extern bool BitBlt(IntPtr hdcDest, int xDest, int yDest, int w, int h, IntPtr hdcSrc, int xSrc, int ySrc, int rop);

        [DllImport("winmm.dll")]
        private static extern uint timeBeginPeriod(uint uPeriod);

        [DllImport("winmm.dll")]
        private static extern uint timeEndPeriod(uint uPeriod);

        private const int SRCCOPY = 0x00CC0020;
        private const string SaveFileName = "save_object17.txt";
        private const float ChestAimBiasY = 20f;

        private readonly HashSet<Keys> _keysDown = new HashSet<Keys>();
        private readonly GameRenderer _renderer = new GameRenderer();
        private readonly SoundSynth _synth = new SoundSynth();
        private readonly Stopwatch _clock = new Stopwatch();
        private bool _mouseLeftDown;

        private IntPtr _memDc;
        private IntPtr _hDib;
        private IntPtr _oldObj;
        private IntPtr _dibBits;
        private Bitmap _backBuffer;
        private Graphics _backG;
        private int _bbW;
        private int _bbH;

        private CampaignState _campaign;
        private GameWorld _world;
        private GameWorld _hubWorld;
        private HubStationKind? _activeHubStation;
        private AppScreenMode _mode = AppScreenMode.MainMenu;

        private Point _mousePos = new Point(640, 380);
        private Vec2 _cameraPos;
        private double _lastFrameTime;
        private float _animClock;
        private int _fpsCounter;
        private int _currentFps;
        private double _fpsTimer;
        private bool _outcomeCommitted;
        private bool _isClosing;

        public MainForm()
        {
            Text = "Объект-17: Затмение (Sub-Zero Protocol) — 2.5D Survival Horror";
            ClientSize = new Size(1280, 740);
            StartPosition = FormStartPosition.CenterScreen;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.Opaque, true);
            BackColor = Color.Black;
            KeyPreview = true;

            try { timeBeginPeriod(1); } catch { }

            _campaign = CampaignState.LoadOrCreate(SaveFileName);
            _synth.Muted = _campaign.Settings.SoundMuted;
            _clock.Start();
            _lastFrameTime = _clock.Elapsed.TotalSeconds;

            Application.Idle += OnApplicationIdle;
        }

        private void EnterPlayableHub()
        {
            _hubWorld = new GameWorld(new Inventory(), 17, _campaign.UnlockedWeapons, false, true);
            _hubWorld.OnHubStationTriggered += kind =>
            {
                _synth.Play("loot");
                if (kind == HubStationKind.ElevatorDescend)
                    StartNewRaid(false);
                else
                {
                    _activeHubStation = kind;
                    _keysDown.Clear();
                }
            };
            _activeHubStation = null;
            _cameraPos = _hubWorld.Player.Position;
            _keysDown.Clear();
            _mouseLeftDown = false;
            _mode = AppScreenMode.SurfaceHub;
        }

        private void EnsureBackBuffer()
        {
            int w = Math.Max(64, ClientSize.Width);
            int h = Math.Max(64, ClientSize.Height);
            if (_backBuffer != null && _bbW == w && _bbH == h) return;

            DisposeBackBuffer();

            _bbW = w;
            _bbH = h;

            IntPtr screenDc = GetDC(IntPtr.Zero);
            _memDc = CreateCompatibleDC(screenDc);
            BITMAPINFOHEADER bmi = new BITMAPINFOHEADER();
            bmi.biSize = Marshal.SizeOf(typeof(BITMAPINFOHEADER));
            bmi.biWidth = w;
            bmi.biHeight = -h;
            bmi.biPlanes = 1;
            bmi.biBitCount = 32;
            bmi.biCompression = 0;

            _hDib = CreateDIBSection(screenDc, ref bmi, 0, out _dibBits, IntPtr.Zero, 0);
            _oldObj = SelectObject(_memDc, _hDib);
            ReleaseDC(IntPtr.Zero, screenDc);

            _backBuffer = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, _dibBits);
            _backG = Graphics.FromImage(_backBuffer);
        }

        private void DisposeBackBuffer()
        {
            if (_backG != null) { _backG.Dispose(); _backG = null; }
            if (_backBuffer != null) { _backBuffer.Dispose(); _backBuffer = null; }
            if (_memDc != IntPtr.Zero)
            {
                if (_oldObj != IntPtr.Zero) { SelectObject(_memDc, _oldObj); _oldObj = IntPtr.Zero; }
                if (_hDib != IntPtr.Zero) { DeleteObject(_hDib); _hDib = IntPtr.Zero; }
                DeleteDC(_memDc);
                _memDc = IntPtr.Zero;
            }
            _dibBits = IntPtr.Zero;
        }

        private bool IsAppIdle()
        {
            NativeMessage msg;
            return !PeekMessage(out msg, IntPtr.Zero, 0, 0, 0);
        }

        private void OnApplicationIdle(object sender, EventArgs e)
        {
            while (!_isClosing && IsAppIdle())
            {
                int cap = _campaign.Settings.FpsCap;
                double minFrameSec = cap > 0 ? (1.0 / cap) : 0.0;

                double now = _clock.Elapsed.TotalSeconds;
                double elapsed = now - _lastFrameTime;
                if (minFrameSec > 0.0 && elapsed < minFrameSec)
                {
                    if (minFrameSec - elapsed > 0.0025)
                        System.Threading.Thread.Sleep(1);
                    continue;
                }

                _lastFrameTime = now;
                float dt = (float)elapsed;
                if (dt > 0.05f) dt = 0.05f;

                _animClock += dt;
                _fpsCounter++;
                _fpsTimer += elapsed;
                if (_fpsTimer >= 0.4)
                {
                    _currentFps = (int)(_fpsCounter / _fpsTimer);
                    _fpsCounter = 0;
                    _fpsTimer = 0.0;
                }

                StepSimulation(dt);
                RenderAndPresent();
            }
        }

        private void StepSimulation(float dt)
        {
            GameWorld activeWorld = _mode == AppScreenMode.InRaid ? _world :
                                    (_mode == AppScreenMode.SurfaceHub && !_activeHubStation.HasValue) ? _hubWorld : null;
            if (activeWorld == null) return;

            float inX = 0f;
            float inY = 0f;
            if (_keysDown.Contains(Keys.W) || _keysDown.Contains(Keys.Up)) inY -= 1f;
            if (_keysDown.Contains(Keys.S) || _keysDown.Contains(Keys.Down)) inY += 1f;
            if (_keysDown.Contains(Keys.A) || _keysDown.Contains(Keys.Left)) inX -= 1f;
            if (_keysDown.Contains(Keys.D) || _keysDown.Contains(Keys.Right)) inX += 1f;

            Vec2 isoMove = (inX != 0f || inY != 0f) ? new Vec2(inX + inY, inY - inX) : Vec2.Zero;

            bool sprint = _keysDown.Contains(Keys.ShiftKey) || (ModifierKeys & Keys.Shift) != 0;
            bool sneak = _keysDown.Contains(Keys.ControlKey) || (ModifierKeys & Keys.Control) != 0 || _keysDown.Contains(Keys.C);

            Vec2 aimWorld = IsoProjection.ScreenToWorld(_mousePos.X, _mousePos.Y + ChestAimBiasY, _cameraPos, ClientSize.Width, ClientSize.Height);

            activeWorld.Update(dt, isoMove, aimWorld, sprint, sneak);

            if (_mode == AppScreenMode.InRaid && _mouseLeftDown)
                _world.TryFireWeapon();

            Vec2 lookAhead = aimWorld - activeWorld.Player.Position;
            if (lookAhead.Length > 130f) lookAhead = lookAhead.Normalized() * 130f;
            Vec2 targetCam = activeWorld.Player.Position + (_mode == AppScreenMode.SurfaceHub ? lookAhead * 0.12f : lookAhead * 0.30f);
            _cameraPos = _cameraPos + (targetCam - _cameraPos) * Math.Min(1f, 9f * dt);

            if (_mode == AppScreenMode.InRaid && _world.Outcome != RaidOutcome.Active && !_outcomeCommitted)
            {
                _outcomeCommitted = true;
                if (_world.Outcome == RaidOutcome.Extracted)
                {
                    List<WeaponId> carriedWeapons = new List<WeaponId>();
                    for (int i = 0; i < _world.Player.Weapons.Count; i++)
                        carriedWeapons.Add(_world.Player.Weapons[i].Id);
                    _campaign.OnRaidExtracted(_world.Player.RaidInventory, carriedWeapons, _world.RaidKillsByKind);
                }
                else
                {
                    _campaign.OnRaidFailed(_world.RaidKillsByKind);
                }
                _campaign.SaveToFile(SaveFileName);
                _mode = AppScreenMode.RaidSummary;
            }
        }

        private void RenderAndPresent()
        {
            if (WindowState == FormWindowState.Minimized || ClientSize.Width <= 0 || ClientSize.Height <= 0)
                return;

            EnsureBackBuffer();
            if (_mode == AppScreenMode.MainMenu)
                _renderer.Ui.RenderMainMenu(_backG, _bbW, _bbH, _campaign, _mousePos, _animClock);
            else if (_mode == AppScreenMode.Guide)
                _renderer.Ui.RenderGuideScreen(_backG, _bbW, _bbH, _mousePos);
            else if (_mode == AppScreenMode.Bestiary)
                _renderer.Ui.RenderBestiaryScreen(_backG, _bbW, _bbH, _campaign, _mousePos);
            else if (_mode == AppScreenMode.Settings)
                _renderer.Ui.RenderSettingsScreen(_backG, _bbW, _bbH, _campaign, _mousePos);
            else if (_mode == AppScreenMode.SurfaceHub && _hubWorld != null)
            {
                _renderer.RenderRaidToBuffer(_backBuffer, _dibBits, _backG, _hubWorld, _cameraPos, _mousePos, _currentFps, _animClock, _activeHubStation);
                _renderer.Ui.DrawHubRoomHud(_backG, _bbW, _bbH, _campaign, _hubWorld, _activeHubStation, _mousePos, _currentFps);
            }
            else if ((_mode == AppScreenMode.InRaid || _mode == AppScreenMode.Paused) && _world != null)
            {
                _renderer.RenderRaidToBuffer(_backBuffer, _dibBits, _backG, _world, _cameraPos, _mousePos, _currentFps, _animClock, null);
                if (_mode == AppScreenMode.Paused)
                    _renderer.Ui.RenderPauseOverlay(_backG, _bbW, _bbH, _mousePos);
            }
            else if (_mode == AppScreenMode.RaidSummary && _world != null)
                _renderer.Ui.RenderRaidResult(_backG, _bbW, _bbH, _world, _campaign, _mousePos);

            _backG.Flush();
            IntPtr formDc = GetDC(Handle);
            if (formDc != IntPtr.Zero)
            {
                BitBlt(formDc, 0, 0, _bbW, _bbH, _memDc, 0, 0, SRCCOPY);
                ReleaseDC(Handle, formDc);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (_memDc != IntPtr.Zero && _bbW > 0 && _bbH > 0)
            {
                IntPtr hdc = e.Graphics.GetHdc();
                BitBlt(hdc, 0, 0, _bbW, _bbH, _memDc, 0, 0, SRCCOPY);
                e.Graphics.ReleaseHdc(hdc);
            }
        }

        private void StartNewRaid(bool quickDemo)
        {
            Inventory raidGear = new Inventory();
            if (quickDemo)
            {
                raidGear.Add(ItemId.PistolAmmo, 24);
                raidGear.Add(ItemId.ShotgunShells, 8);
                raidGear.Add(ItemId.Medkit, 2);
                raidGear.Add(ItemId.GasFilter, 1);
                raidGear.Add(ItemId.Battery, 1);
                raidGear.Add(ItemId.Flare, 2);
                raidGear.Add(ItemId.Grenade, 1);
                raidGear.Add(ItemId.FuelCanister, 1);
                raidGear.Add(ItemId.Scrap, 2);
                raidGear.Add(ItemId.Planks, 2);
            }
            else
            {
                foreach (KeyValuePair<ItemId, int> kv in _campaign.Loadout.Snapshot())
                    raidGear.Add(kv.Key, kv.Value);
                if (raidGear.GetCount(ItemId.PistolAmmo) == 0) raidGear.Add(ItemId.PistolAmmo, 12);
            }

            _world = new GameWorld(raidGear, Environment.TickCount, _campaign.UnlockedWeapons, _campaign.Settings.HardcoreMode, false);
            _world.EventBus.Subscribe<SoundEffectEvent>(e => _synth.Play(e.EffectName));
            _cameraPos = _world.Player.Position;
            _outcomeCommitted = false;
            _activeHubStation = null;
            _mode = AppScreenMode.InRaid;
            _keysDown.Clear();
            _mouseLeftDown = false;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            _mousePos = e.Location;
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (_mode == AppScreenMode.InRaid && _world != null)
            {
                _world.Player.CycleWeapon(e.Delta > 0 ? 1 : -1);
                _synth.Play("step");
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _mousePos = e.Location;

            if (_mode != AppScreenMode.InRaid)
            {
                for (int i = 0; i < _renderer.Ui.ActiveButtons.Count; i++)
                {
                    UiButtonHitbox btn = _renderer.Ui.ActiveButtons[i];
                    if (btn.Rect.Contains(e.Location))
                    {
                        HandleUiButton(btn.ActionId);
                        break;
                    }
                }
                return;
            }

            if (_world != null)
            {
                Vec2 aimWorld = IsoProjection.ScreenToWorld(_mousePos.X, _mousePos.Y + ChestAimBiasY, _cameraPos, ClientSize.Width, ClientSize.Height);
                if (e.Button == MouseButtons.Left)
                {
                    _mouseLeftDown = true;
                    _world.TryFireWeapon();
                }
                else if (e.Button == MouseButtons.Right)
                {
                    _world.TryThrowGrenade(aimWorld);
                }
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Left)
                _mouseLeftDown = false;
        }

        private void HandleUiButton(string actionId)
        {
            ItemId[] stashOrder = {
                ItemId.PistolAmmo, ItemId.ShotgunShells, ItemId.RifleAmmo,
                ItemId.Medkit, ItemId.GasFilter, ItemId.Battery,
                ItemId.Flare, ItemId.Grenade, ItemId.FuelCanister, ItemId.Scrap, ItemId.Reagent, ItemId.Planks
            };
            ItemId[] shopOrder = {
                ItemId.PistolAmmo, ItemId.ShotgunShells, ItemId.RifleAmmo,
                ItemId.Medkit, ItemId.GasFilter, ItemId.Battery, ItemId.Flare, ItemId.Grenade, ItemId.FuelCanister, ItemId.Planks
            };

            if (actionId == "MENU_HUB") { EnterPlayableHub(); return; }
            if (actionId == "MENU_QUICK") { StartNewRaid(true); return; }
            if (actionId == "MENU_GUIDE") { _mode = AppScreenMode.Guide; return; }
            if (actionId == "MENU_BESTIARY") { _mode = AppScreenMode.Bestiary; return; }
            if (actionId == "MENU_SETTINGS") { _mode = AppScreenMode.Settings; return; }
            if (actionId == "MENU_EXIT") { Close(); return; }
            if (actionId == "BACK_MENU") { _activeHubStation = null; _mode = AppScreenMode.MainMenu; return; }
            if (actionId == "CLOSE_MODAL") { _activeHubStation = null; return; }

            if (actionId == "SET_SOUND")
            {
                _campaign.Settings.SoundMuted = !_campaign.Settings.SoundMuted;
                _synth.Muted = _campaign.Settings.SoundMuted;
                _campaign.SaveToFile(SaveFileName);
                return;
            }
            if (actionId == "SET_FPS")
            {
                int cur = _campaign.Settings.FpsCap;
                _campaign.Settings.FpsCap = cur == 60 ? 120 : cur == 120 ? 144 : cur == 144 ? 0 : 60;
                _campaign.SaveToFile(SaveFileName);
                return;
            }
            if (actionId == "SET_DIFF")
            {
                _campaign.Settings.HardcoreMode = !_campaign.Settings.HardcoreMode;
                _campaign.SaveToFile(SaveFileName);
                return;
            }
            if (actionId == "SET_RESET")
            {
                _campaign = new CampaignState();
                _campaign.SaveToFile(SaveFileName);
                _synth.Play("loot");
                return;
            }

            if (actionId == "PAUSE_RESUME") { _mode = AppScreenMode.InRaid; return; }
            if (actionId == "PAUSE_HELP") { _renderer.Ui.ShowHelpDrawer = true; _mode = AppScreenMode.InRaid; return; }
            if (actionId == "PAUSE_ABORT")
            {
                if (_world != null) _campaign.OnRaidFailed(_world.RaidKillsByKind);
                _campaign.PrepareDefaultRaidLoadout();
                _campaign.SaveToFile(SaveFileName);
                EnterPlayableHub();
                return;
            }
            if (actionId == "PAUSE_MENU") { _mode = AppScreenMode.MainMenu; return; }

            if (actionId == "TAB_PREP") { _renderer.Ui.HubTabIndex = 0; return; }
            if (actionId == "TAB_LORE") { _renderer.Ui.HubTabIndex = 1; return; }
            if (actionId == "START_RAID") { StartNewRaid(false); return; }
            if (actionId == "RETURN_HUB")
            {
                _campaign.PrepareDefaultRaidLoadout();
                EnterPlayableHub();
                return;
            }
            if (actionId == "AUTO_KIT")
            {
                _campaign.PrepareDefaultRaidLoadout();
                _campaign.SaveToFile(SaveFileName);
                return;
            }
            if (actionId == "BUY_SHOTGUN")
            {
                if (_campaign.TryBuyWeapon(WeaponId.Shotgun)) _synth.Play("loot");
                _campaign.SaveToFile(SaveFileName);
                return;
            }
            if (actionId == "BUY_RIFLE")
            {
                if (_campaign.TryBuyWeapon(WeaponId.Rifle)) _synth.Play("loot");
                _campaign.SaveToFile(SaveFileName);
                return;
            }

            if (actionId.StartsWith("EQUIP_"))
            {
                int idx = int.Parse(actionId.Substring(6));
                ItemId id = stashOrder[idx];
                int pack = ItemRegistry.Get(id).BuyPackSize;
                int avail = _campaign.Stash.GetCount(id);
                _campaign.MoveFromStashToLoadout(id, Math.Min(pack, avail));
                _campaign.SaveToFile(SaveFileName);
            }
            else if (actionId.StartsWith("UNEQUIP_"))
            {
                int idx = int.Parse(actionId.Substring(8));
                ItemId id = stashOrder[idx];
                int pack = ItemRegistry.Get(id).BuyPackSize;
                int avail = _campaign.Loadout.GetCount(id);
                _campaign.MoveFromLoadoutToStash(id, Math.Min(pack, avail));
                _campaign.SaveToFile(SaveFileName);
            }
            else if (actionId.StartsWith("BUY_ITEM_"))
            {
                int idx = int.Parse(actionId.Substring(9));
                if (_campaign.TryBuyToStash(shopOrder[idx]))
                    _synth.Play("loot");
                _campaign.SaveToFile(SaveFileName);
            }
            else if (actionId.StartsWith("CRAFT_"))
            {
                int idx = int.Parse(actionId.Substring(6));
                if (CraftingService.TryCraft(_campaign.Stash, ItemRegistry.Recipes[idx]))
                    _synth.Play("barricade");
                _campaign.SaveToFile(SaveFileName);
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            _keysDown.Add(e.KeyCode);

            if (e.KeyCode == Keys.Escape)
            {
                if (_mode == AppScreenMode.SurfaceHub)
                {
                    if (_activeHubStation.HasValue) { _activeHubStation = null; return; }
                    _mode = AppScreenMode.MainMenu;
                    return;
                }
                if (_mode == AppScreenMode.InRaid) { _keysDown.Clear(); _mouseLeftDown = false; _mode = AppScreenMode.Paused; return; }
                if (_mode == AppScreenMode.Paused) { _mode = AppScreenMode.InRaid; return; }
                if (_mode == AppScreenMode.Bestiary || _mode == AppScreenMode.Settings || _mode == AppScreenMode.Guide) { _mode = AppScreenMode.MainMenu; return; }
            }

            if (_mode == AppScreenMode.MainMenu && e.KeyCode == Keys.Enter) { EnterPlayableHub(); return; }
            if (_mode == AppScreenMode.SurfaceHub)
            {
                if (e.KeyCode == Keys.Enter && _activeHubStation == HubStationKind.StashAndLoadout) { StartNewRaid(false); return; }
                if (e.KeyCode == Keys.E && !_activeHubStation.HasValue && _hubWorld != null) { _hubWorld.TryInteractNearest(); return; }
                return;
            }
            if (_mode == AppScreenMode.RaidSummary && e.KeyCode == Keys.Enter)
            {
                _campaign.PrepareDefaultRaidLoadout();
                EnterPlayableHub();
                return;
            }

            if (_mode != AppScreenMode.InRaid || _world == null) return;

            Vec2 aimWorld = IsoProjection.ScreenToWorld(_mousePos.X, _mousePos.Y + ChestAimBiasY, _cameraPos, ClientSize.Width, ClientSize.Height);

            if (e.KeyCode == Keys.F) { _world.Player.FlashlightOn = !_world.Player.FlashlightOn; _synth.Play("step"); }
            else if (e.KeyCode == Keys.T) { _world.Player.CycleWeapon(1); _synth.Play("step"); }
            else if (e.KeyCode == Keys.E) _world.TryInteractNearest();
            else if (e.KeyCode == Keys.Z) _world.TryElevatorDescend();
            else if (e.KeyCode == Keys.B) _world.TryBarricadeNearestDoor();
            else if (e.KeyCode == Keys.V) _world.TryMeleeAttack();
            else if (e.KeyCode == Keys.Q) _world.TryThrowFlare(aimWorld);
            else if (e.KeyCode == Keys.G) _world.TryThrowGrenade(aimWorld);
            else if (e.KeyCode == Keys.R) _world.Player.StartReload();
            else if (e.KeyCode == Keys.D1 || e.KeyCode == Keys.H)
            {
                if (_world.Player.StartUseMedkit()) _world.NotifyHud("Начата перевязка ИПП (2.2с)...", false);
            }
            else if (e.KeyCode == Keys.D2)
            {
                if (_world.Player.StartUseGasFilter()) _world.NotifyHud("Замена фильтра ГП-7 (1.8с)...", false);
            }
            else if (e.KeyCode == Keys.D3)
            {
                if (_world.Player.StartUseBattery()) _world.NotifyHud("Замена батареи КБС (1.3с)...", false);
            }
            else if (e.KeyCode == Keys.Space) _world.TrySpaceBarReflex();
            else if (e.KeyCode == Keys.F1) _renderer.Ui.ShowHelpDrawer = !_renderer.Ui.ShowHelpDrawer;
            else if (e.KeyCode == Keys.F3) _renderer.ShowOopDebugOverlay = !_renderer.ShowOopDebugOverlay;
            else if (e.KeyCode == Keys.M)
            {
                _synth.Muted = !_synth.Muted;
                _campaign.Settings.SoundMuted = _synth.Muted;
                _campaign.SaveToFile(SaveFileName);
            }
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);
            _keysDown.Remove(e.KeyCode);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Tab)
            {
                if (_mode == AppScreenMode.InRaid)
                    _renderer.ShowMapAndBagOverlay = !_renderer.ShowMapAndBagOverlay;
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            _keysDown.Clear();
            _mouseLeftDown = false;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            _isClosing = true;
            Application.Idle -= OnApplicationIdle;
            try { timeEndPeriod(1); } catch { }
            _renderer.Dispose();
            DisposeBackBuffer();
            base.OnFormClosing(e);
        }
    }
}
