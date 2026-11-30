using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using SubZeroProtocol.Core.Entities;
using SubZeroProtocol.Core.Items;
using SubZeroProtocol.Core.Math;
using SubZeroProtocol.Core.Simulation;
using SubZeroProtocol.Core.World;

namespace SubZeroProtocol.Engine
{
    public class UiButtonHitbox
    {
        public Rectangle Rect;
        public string ActionId;
        public string Tooltip;
    }

    public class UiSystem : IDisposable
    {
        private readonly Font _fontHero = new Font("Segoe UI", 28f, FontStyle.Bold);
        private readonly Font _fontTitle = new Font("Segoe UI", 17f, FontStyle.Bold);
        private readonly Font _fontHeader = new Font("Segoe UI", 11f, FontStyle.Bold);
        private readonly Font _fontBody = new Font("Segoe UI", 9.5f, FontStyle.Regular);
        private readonly Font _fontSmall = new Font("Segoe UI", 8.2f, FontStyle.Regular);
        private readonly Font _fontMono = new Font("Consolas", 9f, FontStyle.Bold);
        private readonly Font _fontMonoSmall = new Font("Consolas", 8f, FontStyle.Regular);

        private static readonly Dictionary<int, SolidBrush> _staticBrushCache = new Dictionary<int, SolidBrush>();
        private readonly Dictionary<int, SolidBrush> _brushCache = new Dictionary<int, SolidBrush>();
        private readonly Dictionary<long, Pen> _penCache = new Dictionary<long, Pen>();
        private Bitmap _radarBgCache;
        private int _radarBgSize;
        private Bitmap _hotbarCache;
        private long _lastHotbarKey;
        private int _lastFpsVal = -1;
        private string _lastFpsStr = "0 FPS  |  [F1] Гайд  [F3] ООП  [ESC] Пауза";
        private float _lastFpsWidth;

        private static SolidBrush GetStaticBrush(Color c)
        {
            int key = c.ToArgb();
            SolidBrush b;
            if (!_staticBrushCache.TryGetValue(key, out b))
            {
                b = new SolidBrush(c);
                _staticBrushCache[key] = b;
            }
            return b;
        }

        public List<UiButtonHitbox> ActiveButtons { get; private set; }
        public int HubTabIndex { get; set; }
        public bool ShowHelpDrawer { get; set; }

        public UiSystem()
        {
            ActiveButtons = new List<UiButtonHitbox>();
        }

        private SolidBrush GetBrush(Color c)
        {
            int k = c.ToArgb();
            SolidBrush b;
            if (!_brushCache.TryGetValue(k, out b))
            {
                b = new SolidBrush(c);
                _brushCache[k] = b;
            }
            return b;
        }

        private Pen GetPen(Color c, float w)
        {
            long k = ((long)(uint)c.ToArgb() << 16) | (long)(uint)(int)(w * 10f);
            Pen p;
            if (!_penCache.TryGetValue(k, out p))
            {
                p = new Pen(c, w);
                _penCache[k] = p;
            }
            return p;
        }

        // --- MAIN MENU ---
        public void RenderMainMenu(Graphics g, int w, int h, CampaignState campaign, Point mousePos, float clock)
        {
            ActiveButtons.Clear();
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            using (LinearGradientBrush bg = new LinearGradientBrush(new Point(0, 0), new Point(w, h),
                Color.FromArgb(11, 13, 15), Color.FromArgb(20, 24, 28)))
                g.FillRectangle(bg, 0, 0, w, h);

            Pen wirePen = GetPen(Color.FromArgb(18, 95, 195, 165), 1f);
            float cx = w * 0.68f;
            float cy = h * 0.52f;
            for (int i = -6; i <= 6; i++)
            {
                g.DrawLine(wirePen, cx + i * 38f - 180f, cy + i * 19f + 95f, cx + i * 38f + 180f, cy + i * 19f - 95f);
                g.DrawLine(wirePen, cx + i * 38f - 180f, cy - i * 19f - 95f, cx + i * 38f + 180f, cy - i * 19f + 95f);
            }

            float sweep = (float)Math.Sin(clock * 0.55f) * 0.35f;
            PointF beamOrigin = new PointF(cx - 40f, cy - 20f);
            PointF b1 = new PointF(beamOrigin.X + (float)Math.Cos(sweep - 0.32f) * 420f, beamOrigin.Y + (float)Math.Sin(sweep - 0.32f) * 260f);
            PointF b2 = new PointF(beamOrigin.X + (float)Math.Cos(sweep + 0.32f) * 420f, beamOrigin.Y + (float)Math.Sin(sweep + 0.32f) * 260f);
            g.FillPolygon(GetBrush(Color.FromArgb(20, 210, 175, 95)), new PointF[] { beamOrigin, b1, b2 });

            for (int s = 0; s < 26; s++)
            {
                float sx = ((s * 97 + clock * (14 + (s % 5) * 4)) % (w + 40)) - 20f;
                float sy = ((s * 61 + (float)Math.Sin(clock + s) * 18f) % h);
                g.FillEllipse(GetBrush(Color.FromArgb(65, 165, 185, 145)), sx, sy, 3 + (s % 3), 3 + (s % 3));
            }

            g.DrawString("НИИ-17  //  ЗАКОНСЕРВИРОВАННЫЙ КОМПЛЕКС «ГОРИЗОНТ-4»", _fontMono, Brushes.DarkKhaki, 64, 68);
            g.DrawString("ОБЪЕКТ-17: ЗАТМЕНИЕ", _fontHero, Brushes.WhiteSmoke, 60, 94);
            g.DrawString("2.5D SURVIVAL HORROR  •  EXTRACTION ROGUELITE", _fontHeader, Brushes.MediumTurquoise, 64, 148);

            DrawGlassCard(g, new RectangleF(60, 198, 400, 412), Color.Goldenrod, 225);
            int by = 222;
            bool hasProgress = campaign.RaidsCompleted > 0 || campaign.RaidsFailed > 0;
            DrawButton(g, mousePos, 84, by, 352, 46, "MENU_HUB", hasProgress ? "ВОЙТИ В УБЕЖИЩЕ (ХАБ)" : "НАЧАТЬ ИГРУ (УБЕЖИЩЕ)", false, true, Color.FromArgb(36, 102, 108), ""); by += 58;
            DrawButton(g, mousePos, 84, by, 352, 44, "MENU_QUICK", "БЫСТРЫЙ РЕЙД (СРАЗУ В ШАХТУ)", false, true, Color.FromArgb(145, 48, 38), ""); by += 56;
            DrawButton(g, mousePos, 84, by, 352, 42, "MENU_GUIDE", "ГАЙД ВЫЖИВАЛЬЩИКА И УПРАВЛЕНИЕ", false, true, Color.FromArgb(75, 88, 44), ""); by += 54;
            DrawButton(g, mousePos, 84, by, 352, 42, "MENU_BESTIARY", "БЕСТИАРИЙ (12 ВИДОВ ТВАРЕЙ)", false, true, Color.FromArgb(42, 62, 82), ""); by += 54;
            DrawButton(g, mousePos, 84, by, 352, 42, "MENU_SETTINGS", "НАСТРОЙКИ И ГРАФИКА (FPS)", false, true, Color.FromArgb(42, 62, 82), ""); by += 54;
            DrawButton(g, mousePos, 84, by, 352, 40, "MENU_EXIT", "ВЫХОД", false, true, Color.FromArgb(55, 36, 40), "");

            RectangleF infoCard = new RectangleF(w - 470, 198, 410, 412);
            DrawGlassCard(g, infoCard, Color.MediumTurquoise, 215);
            g.DrawString("ДОСЬЕ НЫРЯЛЬЩИКА", _fontHeader, Brushes.Gold, infoCard.X + 20, infoCard.Y + 18);
            g.DrawLine(Pens.DimGray, infoCard.X + 18, infoCard.Y + 44, infoCard.Right - 18, infoCard.Y + 44);

            int playboys = campaign.Stash.GetCount(ItemId.PlayboyMagazine) + campaign.Loadout.GetCount(ItemId.PlayboyMagazine);
            string[] summary = {
                string.Format("Кредиты синдиката:  {0} кр.", campaign.Credits),
                string.Format("Успешных эвакуаций:  {0}  (смертей: {1})", campaign.RaidsCompleted, campaign.RaidsFailed),
                string.Format("Доставлено артефактов:  {0}", campaign.ArtifactsDelivered),
                string.Format("Трофейные «Playboy» на полке:  {0}", playboys),
                string.Format("Открытое оружие:  {0} / 3", campaign.UnlockedWeapons.Count),
                string.Format("Сложность:  {0}  |  Лимит: {1}",
                    campaign.Settings.HardcoreMode ? "ХАРДКОР" : "СТАНДАРТ",
                    campaign.Settings.FpsCap == 0 ? "Макс" : campaign.Settings.FpsCap + " FPS")
            };
            float sy2 = infoCard.Y + 62;
            for (int i = 0; i < summary.Length; i++)
            {
                g.DrawString(summary[i], _fontBody, Brushes.Gainsboro, infoCard.X + 22, sy2);
                sy2 += 30;
            }

            g.DrawString("ЧТО ВНУТРИ «ГОРИЗОНТА-4»:", _fontMono, Brushes.MediumTurquoise, infoCard.X + 22, sy2 + 12);
            g.DrawString("Три нелинейных подземных горизонта 1993 года.\nИщите припасы прямо на полу и столах, вскрывайте\nспецхраны через щитовую или фугас, берегите\nфильтры и успейте на грузовой подъёмник.",
                _fontSmall, Brushes.Silver, infoCard.X + 22, sy2 + 34);
        }

        // --- RESTORED SURVIVAL GUIDE & CONTROLS SCREEN ---
        public void RenderGuideScreen(Graphics g, int w, int h, Point mousePos)
        {
            ActiveButtons.Clear();
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Color.FromArgb(10, 14, 18));

            DrawGlassCard(g, new RectangleF(20, 14, w - 40, 52), Color.Goldenrod, 225);
            g.DrawString("ГАЙД ВЫЖИВАЛЬЩИКА И ПОЛНОЕ УПРАВЛЕНИЕ", _fontTitle, Brushes.Gold, 36, 24);
            DrawButton(g, mousePos, w - 210, 22, 170, 36, "BACK_MENU", "< НАЗАД [ESC]", false, true, Color.FromArgb(45, 70, 82), "");

            int colW = (w - 56) / 2;
            RectangleF left = new RectangleF(20, 82, colW, h - 102);
            RectangleF right = new RectangleF(36 + colW, 82, colW, h - 102);

            DrawGlassCard(g, left, Color.MediumAquamarine, 220);
            DrawGlassCard(g, right, Color.MediumTurquoise, 220);

            DrawSurvivalGuideContent(g, left.X + 20, left.Y + 18, colW - 40);
            DrawControlsGuideContent(g, right.X + 20, right.Y + 18, colW - 40);
        }

        private void DrawSurvivalGuideContent(Graphics g, float x, float y, float w)
        {
            g.DrawString("ГАЙД ВЫЖИВАЛЬЩИКА («ГОРИЗОНТ-4»)", _fontHeader, Brushes.MediumAquamarine, x, y);
            y += 30;
            string[] tips = {
                "1. КОНТЕЙНЕРЫ, ДЕРЕВЯННЫЕ ЯЩИКИ И ПОЛ:",
                "   • Основной лут — в шкафах и сейфах [E]; редкие ценные вещи лежат на полу.",
                "   • Разбивайте деревянные ящики ([V] или ЛКМ) — внутри бывают Доски и 1 вид лута.",
                "",
                "2. БАРРИКАДЫ [B] И ЗАЩИТА ПЕРИМЕТРА:",
                "   • Баррикада двери требует 1 Доску [B]. Взлом сейфа, щитовая и эвакуация",
                "     создают сильный шум — заранее заколотите двери от орд и Амбалов!",
                "   • Медленный тактический темп: бинты (2.2с), фильтр (1.8с) и батарея (1.3с).",
                "",
                "3. СВЕТ, КАЛИБРЫ И ПРОТИВОГАЗ:",
                "   • ПМ-М (9x18), ТОЗ-194 (12к), АКС-74У (5.45). Выключайте фонарь [F] в покое.",
                "   • Вентиль [E] перекрывает утечку хлора. Фальшфейер [Q] отпугивает Гончих.",
                "   • На тихом шаге [Ctrl/C] Штабель и Ветошник вас не слышат.",
                "",
                "4. НЕЛИНЕЙНОСТЬ, ЩИТОВАЯ И ЭВАКУАЦИЯ:",
                "   • Ищите рубильник в Щитовой или взорвите гермодверь Спецхрана [G].",
                "   • На 1-м этаже вызовите подъёмник [E], держите оборону и",
                "     встаньте на жёлтую платформу лифта для эвакуации.",
                "   • Журналы «Playboy» (1992) и диски Ильина дают сотни кредитов в Убежище."
            };
            for (int i = 0; i < tips.Length; i++)
            {
                bool hdr = tips[i].Length > 0 && char.IsDigit(tips[i][0]);
                g.DrawString(tips[i], hdr ? _fontBody : _fontSmall, hdr ? Brushes.Gold : Brushes.Gainsboro, x, y);
                y += hdr ? 22 : 18;
            }
        }

        private void DrawControlsGuideContent(Graphics g, float x, float y, float w)
        {
            g.DrawString("УПРАВЛЕНИЕ И ГОРЯЧИЕ КЛАВИШИ", _fontHeader, Brushes.MediumTurquoise, x, y);
            y += 30;
            string[] keys = {
                "ДВИЖЕНИЕ И СКРЫТНОСТЬ:",
                "   [W A S D] — шаг по изометрии",
                "   [Shift] — бег (громко, привлекает тварей сквозь стены)",
                "   [Ctrl] или [C] — тихий шаг (скрытность от Ветошника и Штабеля)",
                "",
                "БОЙ И ОРУЖИЕ:",
                "   [Мышь] — прицел лазерным целеуказателем",
                "   [ЛКМ] (можно зажать) — выстрел / парирование Ловца",
                "   [T] или [Колесо мыши] — сменить оружие (ПМ-М / ТОЗ-194 / АКС)",
                "   [R] — перезарядка | [V] — удар прикладом в упор",
                "   [Space] — стряхнуть Ползуна / парировать Ловца",
                "",
                "ТАКТИКА, ДВЕРИ И ЛУТ:",
                "   [E] — подобрать предмет с пола, открыть дверь, рубильник, лифт",
                "   [Z] у лифта — спуск на Этаж 2 и 3 | [B] — забаррикадировать дверь",
                "   [F] — фонарь | [Q] — фальшфейер | [G / ПКМ] — граната",
                "",
                "РАСХОДНИКИ И ИНТЕРФЕЙС:",
                "   [1 / H] — бинт (2.2с) | [2] — фильтр (1.8с) | [3] — батарея (1.3с)",
                "   [Tab] — план этажа и рюкзак | [F1] — подсказка | [F3] — ООП Инспектор"
            };
            for (int i = 0; i < keys.Length; i++)
            {
                bool hdr = keys[i].EndsWith(":");
                g.DrawString(keys[i], hdr ? _fontBody : _fontSmall, hdr ? Brushes.Gold : Brushes.LightGray, x, y);
                y += hdr ? 22 : 18;
            }
        }

        // --- BESTIARY SCREEN ---
        public void RenderBestiaryScreen(Graphics g, int w, int h, CampaignState campaign, Point mousePos)
        {
            ActiveButtons.Clear();
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Color.FromArgb(10, 14, 19));

            DrawGlassCard(g, new RectangleF(20, 14, w - 40, 52), Color.MediumTurquoise, 225);
            g.DrawString("БЕСТИАРИЙ «ГОРИЗОНТА-4» (12 КЛАССОВ)", _fontTitle, Brushes.WhiteSmoke, 36, 24);
            DrawButton(g, mousePos, w - 210, 22, 170, 36, "BACK_MENU", "< В ГЛАВНОЕ МЕНЮ", false, true, Color.FromArgb(45, 70, 82), "");

            int colW = (w - 56) / 2;
            int y = 82;
            BestiaryEntry[] entries = BestiaryCatalog.Entries;
            for (int i = 0; i < entries.Length; i++)
            {
                int col = i % 2;
                int row = i / 2;
                float x = 20 + col * (colW + 16);
                float ey = y + row * 94;

                BestiaryEntry be = entries[i];
                Color tierC = be.Tier == "Boss" ? Color.Crimson : be.Tier == "Elite" ? Color.OrangeRed : be.Tier == "Medium" ? Color.Gold : Color.MediumAquamarine;
                DrawGlassCard(g, new RectangleF(x, ey, colW, 84), tierC, 220);

                int kills;
                campaign.BestiaryKills.TryGetValue(be.Kind, out kills);

                g.DrawString(string.Format("[{0}] {1}", be.Tier.ToUpperInvariant(), be.Name), _fontHeader, GetBrush(tierC), x + 14, ey + 8);
                g.DrawString("Убито: " + kills, _fontMonoSmall, Brushes.Silver, x + colW - 86, ey + 10);
                g.DrawString(be.Behavior, _fontSmall, Brushes.WhiteSmoke, x + 14, ey + 34);
                g.DrawString("Контрмера: " + be.Counter, _fontSmall, Brushes.PaleGreen, x + 14, ey + 54);
            }
        }

        // --- SETTINGS SCREEN ---
        public void RenderSettingsScreen(Graphics g, int w, int h, CampaignState campaign, Point mousePos)
        {
            ActiveButtons.Clear();
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Color.FromArgb(10, 14, 19));

            RectangleF card = new RectangleF(w * 0.5f - 300, h * 0.5f - 210, 600, 420);
            DrawGlassCard(g, card, Color.MediumTurquoise, 232);
            g.DrawString("НАСТРОЙКИ ИГРЫ И ПРОИЗВОДИТЕЛЬНОСТИ", _fontTitle, Brushes.WhiteSmoke, card.X + 26, card.Y + 22);

            int sx = (int)card.X + 36;
            int sy = (int)card.Y + 86;

            g.DrawString("Звуковые эффекты (WAV-синтез):", _fontHeader, Brushes.Gainsboro, sx, sy + 6);
            DrawButton(g, mousePos, sx + 340, sy, 180, 34, "SET_SOUND", campaign.Settings.SoundMuted ? "ВЫКЛ (M)" : "ВКЛ", false, true,
                campaign.Settings.SoundMuted ? Color.FromArgb(115, 45, 45) : Color.FromArgb(38, 105, 78), "");
            sy += 62;

            g.DrawString("Целевой лимит FPS:", _fontHeader, Brushes.Gainsboro, sx, sy + 6);
            string fpsLbl = campaign.Settings.FpsCap == 0 ? "БЕЗ ЛИМИТА" : campaign.Settings.FpsCap + " FPS";
            DrawButton(g, mousePos, sx + 340, sy, 180, 34, "SET_FPS", fpsLbl, false, true, Color.FromArgb(42, 78, 96), "");
            sy += 62;

            g.DrawString("Режим сложности:", _fontHeader, Brushes.Gainsboro, sx, sy + 6);
            DrawButton(g, mousePos, sx + 340, sy, 180, 34, "SET_DIFF", campaign.Settings.HardcoreMode ? "ХАРДКОР (18с)" : "СТАНДАРТ (14с)", false, true,
                campaign.Settings.HardcoreMode ? Color.FromArgb(145, 45, 45) : Color.FromArgb(42, 78, 96), "");
            sy += 68;

            DrawButton(g, mousePos, sx, sy, 250, 38, "SET_RESET", "СБРОСИТЬ ПРОГРЕСС КАМПАНИИ", false, true, Color.FromArgb(115, 36, 36), "");
            DrawButton(g, mousePos, sx + 280, sy, 240, 38, "BACK_MENU", "< НАЗАД В МЕНЮ [ESC]", false, true, Color.FromArgb(45, 82, 95), "");
        }

        // --- PLAYABLE HUB ROOM HUD + STATION MODAL OVERLAYS ---
        public void DrawHubRoomHud(Graphics g, int w, int h, CampaignState campaign, GameWorld hubWorld, HubStationKind? activeStation, Point mousePos, int fps)
        {
            ActiveButtons.Clear();
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            DrawGlassCard(g, new RectangleF(14, 14, 490, 62), Color.Goldenrod, 222);
            g.DrawString("ПОВЕРХНОСТНОЕ УБЕЖИЩЕ  •  КОМПЛЕКС «ГОРИЗОНТ-4»", _fontHeader, Brushes.Gold, 28, 22);
            g.DrawString(string.Format("Кредиты: {0} кр.  |  Оружие: {1}/3  |  Playboy: {2}  |  Подойдите к станции и жмите [E]",
                campaign.Credits, campaign.UnlockedWeapons.Count, campaign.Stash.GetCount(ItemId.PlayboyMagazine)),
                _fontSmall, Brushes.WhiteSmoke, 28, 46);

            DrawButton(g, mousePos, w - 210, 16, 196, 34, "BACK_MENU", "< В ГЛАВНОЕ МЕНЮ [ESC]", false, true, Color.FromArgb(48, 56, 66), "");

            if (activeStation.HasValue)
            {
                g.FillRectangle(GetBrush(Color.FromArgb(160, 4, 6, 10)), 0, 0, w, h);
                if (activeStation.Value == HubStationKind.StashAndLoadout)
                    RenderHubStashModal(g, w, h, campaign, mousePos);
                else if (activeStation.Value == HubStationKind.Workbench)
                    RenderHubWorkbenchModal(g, w, h, campaign, mousePos);
                else if (activeStation.Value == HubStationKind.ArmoryShop)
                    RenderHubArmoryModal(g, w, h, campaign, mousePos);
                else if (activeStation.Value == HubStationKind.ArchiveAndGuide)
                    RenderHubArchiveModal(g, w, h, campaign, mousePos);
            }
        }

        private void RenderHubStashModal(Graphics g, int w, int h, CampaignState campaign, Point mousePos)
        {
            RectangleF modal = new RectangleF(w * 0.5f - 450, h * 0.5f - 295, 900, 590);
            DrawGlassCard(g, modal, Color.MediumTurquoise, 240);
            g.DrawString("СЕЙФ: ХРАНИЛИЩЕ И СБОР РЮКЗАКА НА РЕЙД", _fontTitle, Brushes.WhiteSmoke, modal.X + 22, modal.Y + 16);
            DrawButton(g, mousePos, (int)modal.Right - 140, (int)modal.Y + 14, 120, 32, "CLOSE_MODAL", "Закрыть [ESC]", false, true, Color.FromArgb(110, 42, 42), "");

            ItemId[] order = {
                ItemId.PistolAmmo, ItemId.ShotgunShells, ItemId.RifleAmmo,
                ItemId.Medkit, ItemId.GasFilter, ItemId.Battery,
                ItemId.Flare, ItemId.Grenade, ItemId.FuelCanister, ItemId.Scrap, ItemId.Reagent, ItemId.Planks
            };

            int y = (int)modal.Y + 60;
            for (int i = 0; i < order.Length; i++)
            {
                ItemId id = order[i];
                ItemDefinition def = ItemRegistry.Get(id);
                int stashCnt = campaign.Stash.GetCount(id);
                int loadCnt = campaign.Loadout.GetCount(id);
                int stepAmt = def.BuyPackSize;

                DrawItemVectorIcon(g, id, modal.X + 34, y + 14, 10f, stashCnt > 0 || loadCnt > 0);
                g.DrawString(def.Name, _fontBody, Brushes.WhiteSmoke, modal.X + 54, y + 2);
                g.DrawString(string.Format("Склад: {0}", stashCnt), _fontSmall, Brushes.MediumAquamarine, modal.X + 310, y + 4);
                DrawButton(g, mousePos, (int)modal.X + 410, y, 88, 25, "EQUIP_" + i, "В рейд +" + stepAmt, false, stashCnt > 0, Color.FromArgb(38, 88, 98), "");
                DrawButton(g, mousePos, (int)modal.X + 506, y, 88, 25, "UNEQUIP_" + i, "< На склад", false, loadCnt > 0, Color.FromArgb(65, 65, 75), "");
                g.DrawString(string.Format("В рюкзаке: {0}", loadCnt), _fontSmall, loadCnt > 0 ? Brushes.Gold : Brushes.Gray, modal.X + 610, y + 4);
                y += 36;
            }

            DrawButton(g, mousePos, (int)modal.X + 24, (int)modal.Bottom - 50, 260, 34, "AUTO_KIT", "Собрать стандартный комплект", false, true, Color.FromArgb(45, 75, 90), "");
            DrawButton(g, mousePos, (int)modal.Right - 300, (int)modal.Bottom - 50, 276, 34, "START_RAID", "СПУСК В «ГОРИЗОНТ-4» [ENTER]", false, true, Color.FromArgb(148, 46, 38), "");
        }

        private void RenderHubWorkbenchModal(Graphics g, int w, int h, CampaignState campaign, Point mousePos)
        {
            RectangleF modal = new RectangleF(w * 0.5f - 360, h * 0.5f - 280, 720, 560);
            DrawGlassCard(g, modal, Color.Gold, 240);
            g.DrawString("ВЕРСТАК: КРАФТ ПАТРОНОВ И РАСХОДНИКОВ", _fontTitle, Brushes.Gold, modal.X + 22, modal.Y + 16);
            g.DrawString(string.Format("Ресурсы на складе: Лом x{0}  |  Химреагент x{1}",
                campaign.Stash.GetCount(ItemId.Scrap), campaign.Stash.GetCount(ItemId.Reagent)),
                _fontSmall, Brushes.Silver, modal.X + 24, modal.Y + 46);
            DrawButton(g, mousePos, (int)modal.Right - 140, (int)modal.Y + 14, 120, 32, "CLOSE_MODAL", "Закрыть [ESC]", false, true, Color.FromArgb(110, 42, 42), "");

            int y = (int)modal.Y + 78;
            IList<CraftingRecipe> recipes = ItemRegistry.Recipes;
            for (int i = 0; i < recipes.Count; i++)
            {
                CraftingRecipe r = recipes[i];
                bool can = CraftingService.CanCraft(campaign.Stash, r);
                List<string> ing = new List<string>();
                foreach (KeyValuePair<ItemId, int> kv in r.Ingredients)
                    ing.Add(ItemRegistry.Get(kv.Key).Name + " x" + kv.Value);

                DrawItemVectorIcon(g, r.OutputItem, modal.X + 36, y + 16, 10f, can);
                g.DrawString(r.RecipeName, _fontBody, can ? Brushes.White : Brushes.Gray, modal.X + 56, y + 2);
                g.DrawString(string.Join(" + ", ing.ToArray()), _fontSmall, Brushes.DarkKhaki, modal.X + 56, y + 20);
                DrawButton(g, mousePos, (int)modal.Right - 138, y + 4, 114, 30, "CRAFT_" + i, "Скрафтить", false, can, Color.FromArgb(115, 85, 32), "");
                y += 54;
            }
        }

        private void RenderHubArmoryModal(Graphics g, int w, int h, CampaignState campaign, Point mousePos)
        {
            RectangleF modal = new RectangleF(w * 0.5f - 410, h * 0.5f - 285, 820, 570);
            DrawGlassCard(g, modal, Color.OrangeRed, 240);
            g.DrawString(string.Format("ОРУЖЕЙНЫЙ ШКАФ И РЫНОК (БАЛАНС: {0} КР.)", campaign.Credits), _fontTitle, Brushes.WhiteSmoke, modal.X + 22, modal.Y + 16);
            DrawButton(g, mousePos, (int)modal.Right - 140, (int)modal.Y + 14, 120, 32, "CLOSE_MODAL", "Закрыть [ESC]", false, true, Color.FromArgb(110, 42, 42), "");

            ItemId[] shopItems = {
                ItemId.PistolAmmo, ItemId.ShotgunShells, ItemId.RifleAmmo,
                ItemId.Medkit, ItemId.GasFilter, ItemId.Battery, ItemId.Flare, ItemId.Grenade, ItemId.FuelCanister, ItemId.Planks
            };
            int y = (int)modal.Y + 62;
            for (int i = 0; i < shopItems.Length; i++)
            {
                ItemId id = shopItems[i];
                ItemDefinition def = ItemRegistry.Get(id);
                DrawItemVectorIcon(g, id, modal.X + 34, y + 14, 10f, true);
                g.DrawString(string.Format("{0} (+{1} шт.)", def.Name, def.BuyPackSize), _fontBody, Brushes.WhiteSmoke, modal.X + 54, y + 2);
                g.DrawString("На складе: " + campaign.Stash.GetCount(id), _fontSmall, Brushes.Silver, modal.X + 350, y + 4);
                DrawButton(g, mousePos, (int)modal.Right - 160, y, 136, 26, "BUY_ITEM_" + i, "Купить за " + def.BuyPrice + " кр.", false, campaign.Credits >= def.BuyPrice, Color.FromArgb(95, 78, 32), "");
                y += 36;
            }

            y += 10;
            g.DrawLine(Pens.DimGray, modal.X + 20, y, modal.Right - 20, y);
            y += 14;
            bool hasShotgun = campaign.UnlockedWeapons.Contains(WeaponId.Shotgun);
            bool hasRifle = campaign.UnlockedWeapons.Contains(WeaponId.Rifle);
            DrawButton(g, mousePos, (int)modal.X + 24, y, 370, 38, "BUY_SHOTGUN",
                hasShotgun ? "ТОЗ-194 (12к) — В АРСЕНАЛЕ" : "Купить ТОЗ-194 Дробовик (160 кр.)", false, !hasShotgun && campaign.Credits >= 160,
                hasShotgun ? Color.FromArgb(35, 85, 55) : Color.FromArgb(115, 65, 35), "");
            DrawButton(g, mousePos, (int)modal.X + 414, y, 370, 38, "BUY_RIFLE",
                hasRifle ? "АКС-74У (5.45) — В АРСЕНАЛЕ" : "Купить АКС-74У Автомат (220 кр.)", false, !hasRifle && campaign.Credits >= 220,
                hasRifle ? Color.FromArgb(35, 85, 55) : Color.FromArgb(115, 65, 35), "");
        }

        private void RenderHubArchiveModal(Graphics g, int w, int h, CampaignState campaign, Point mousePos)
        {
            RectangleF modal = new RectangleF(w * 0.5f - 470, h * 0.5f - 300, 940, 600);
            DrawGlassCard(g, modal, Color.MediumTurquoise, 240);
            g.DrawString("ТЕРМИНАЛ УБЕЖИЩА: ГАЙД И АРХИВ «ГОРИЗОНТА-4»", _fontTitle, Brushes.MediumTurquoise, modal.X + 22, modal.Y + 16);
            DrawButton(g, mousePos, (int)modal.Right - 140, (int)modal.Y + 14, 120, 32, "CLOSE_MODAL", "Закрыть [ESC]", false, true, Color.FromArgb(110, 42, 42), "");

            DrawButton(g, mousePos, (int)modal.X + 22, (int)modal.Y + 56, 200, 30, "TAB_PREP", "ГАЙД ВЫЖИВАЛЬЩИКА", HubTabIndex == 0, true, Color.FromArgb(32, 95, 105), "");
            DrawButton(g, mousePos, (int)modal.X + 232, (int)modal.Y + 56, 200, 30, "TAB_LORE", string.Format("АРХИВ ИЛЬИНА ({0})", campaign.UnlockedLore.Count), HubTabIndex == 1, true, Color.FromArgb(32, 95, 105), "");

            if (HubTabIndex == 0)
            {
                DrawSurvivalGuideContent(g, modal.X + 26, modal.Y + 100, 450);
                DrawControlsGuideContent(g, modal.X + 490, modal.Y + 100, 430);
            }
            else
            {
                float y = modal.Y + 106;
                if (campaign.UnlockedLore.Count == 0)
                {
                    g.DrawString("Данных пока нет. Доставьте Перфокарты, Споровые капсулы, Диск Ильина или журналы «Playboy»!", _fontBody, Brushes.Gray, modal.X + 26, y);
                }
                else
                {
                    for (int i = 0; i < campaign.UnlockedLore.Count; i++)
                    {
                        g.DrawString(campaign.UnlockedLore[i], _fontBody, Brushes.PaleGreen, modal.X + 26, y);
                        y += 30;
                    }
                }
            }
        }

        // --- IN-RAID PAUSE OVERLAY ---
        public void RenderPauseOverlay(Graphics g, int w, int h, Point mousePos)
        {
            ActiveButtons.Clear();
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.FillRectangle(GetBrush(Color.FromArgb(165, 4, 6, 10)), 0, 0, w, h);

            RectangleF card = new RectangleF(w * 0.5f - 210, h * 0.5f - 190, 420, 380);
            DrawGlassCard(g, card, Color.Gold, 240);
            g.DrawString("ПАУЗА  //  ГОРИЗОНТ-4", _fontTitle, Brushes.Gold, card.X + 86, card.Y + 24);

            int bx = (int)card.X + 38;
            int by = (int)card.Y + 80;
            DrawButton(g, mousePos, bx, by, 344, 44, "PAUSE_RESUME", "ПРОДОЛЖИТЬ РЕЙД [ESC]", false, true, Color.FromArgb(35, 105, 112), ""); by += 56;
            DrawButton(g, mousePos, bx, by, 344, 42, "PAUSE_HELP", "ГАЙД И УПРАВЛЕНИЕ [F1]", false, true, Color.FromArgb(48, 66, 82), ""); by += 54;
            DrawButton(g, mousePos, bx, by, 344, 42, "PAUSE_ABORT", "ПРЕРВАТЬ РЕЙД (В УБЕЖИЩЕ)", false, true, Color.FromArgb(135, 55, 42), ""); by += 54;
            DrawButton(g, mousePos, bx, by, 344, 42, "PAUSE_MENU", "ВЫЙТИ В ГЛАВНОЕ МЕНЮ", false, true, Color.FromArgb(65, 40, 45), "");
        }

        // --- IN-RAID TACTICAL HUD ---
        public void DrawRaidHud(Graphics g, int w, int h, GameWorld world, Point mousePos, int fps, float animClock, bool showMapOverlay, bool showOopOverlay, bool hasTargetLock)
        {
            g.SmoothingMode = SmoothingMode.HighSpeed;
            g.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
            Player p = world.Player;

            DrawFastHudCard(g, new RectangleF(14, 14, 294, 146), Color.FromArgb(40, 195, 175), 222);

            DrawModernBar(g, 26, 25, 270, 16, p.CurrentHp / p.MaxHp,
                Color.FromArgb(195, 55, 62), Color.FromArgb(125, 25, 32),
                "ЗДОРОВЬЕ", string.Format("{0}/{1}", (int)p.CurrentHp, (int)p.MaxHp));

            Color fCol1 = p.InGasLeak ? Color.FromArgb(100, 225, 70) : Color.FromArgb(55, 195, 190);
            Color fCol2 = p.InGasLeak ? Color.FromArgb(45, 130, 35) : Color.FromArgb(28, 105, 115);
            DrawModernBar(g, 26, 48, 270, 16, p.FilterRemaining / p.MaxFilter, fCol1, fCol2,
                p.InGasLeak ? "ФИЛЬТР (ХЛОР x3!)" : "ФИЛЬТР ГП-7", FormatTime(p.FilterRemaining));

            Color bCol1 = p.EmpDisabledTimer > 0f ? Color.Crimson : Color.FromArgb(235, 185, 60);
            Color bCol2 = p.EmpDisabledTimer > 0f ? Color.DarkRed : Color.FromArgb(140, 95, 20);
            DrawModernBar(g, 26, 71, 270, 14, p.BatteryRemaining / p.MaxBattery, bCol1, bCol2,
                p.EmpDisabledTimer > 0f ? "ЭМИ-ПОДАВЛЕНИЕ" : "ФОНАРЬ",
                p.EmpDisabledTimer > 0f ? "ОФФЛАЙН" : string.Format("{0}%", (int)(p.BatteryRemaining / p.MaxBattery * 100)));

            DrawModernBar(g, 26, 91, 270, 7, p.Stamina / p.MaxStamina, Color.FromArgb(95, 165, 235), Color.FromArgb(40, 80, 130), "", "");

            string bagInfo = string.Format("ДОБЫЧА: {0} кр.  |  АРТЕФАКТЫ: {1}  |  УБИТО: {2}",
                p.RaidInventory.CalculateTotalCreditValue(), p.RaidInventory.CountQuestArtifacts(), world.KillsCount);
            g.DrawString(bagInfo, _fontSmall, Brushes.Silver, 26, 106);

            string objText = world.ExtractionLiftReady ? "ЦЕЛЬ: Встаньте на платформу лифта (Этаж 1)" :
                             world.ExtractionInProgress ? "ЦЕЛЬ: Держите периметр у подъёмника!" :
                             p.RaidInventory.CountQuestArtifacts() > 0 ? "ЦЕЛЬ: Вернитесь на Этаж 1 и вызовите эвакуацию" :
                             "ЦЕЛЬ: Обыщите комнаты (с пола [E]) или спуститесь [Z]";
            g.DrawString(objText, _fontSmall, Brushes.Gold, 26, 128);

            DrawZomboidMoodles(g, w, world);

            RoomInfo room = world.Map.GetRoomAt(p.Position);
            string roomName = room != null ? room.DisplayName : "Соединительный шлюз";
            string sectorHeader = string.Format("ЭТАЖ {0}  •  {1}", world.CurrentFloorNumber, roomName.ToUpperInvariant());
            SizeF shSize = g.MeasureString(sectorHeader, _fontMono);
            float pillW = Math.Max(320f, shSize.Width + 36f);
            RectangleF topPill = new RectangleF(w * 0.5f - pillW * 0.5f, 14, pillW, 30);
            DrawFastHudCard(g, topPill, Color.FromArgb(215, 175, 75), 220);
            g.DrawString(sectorHeader, _fontMono, Brushes.WhiteSmoke, topPill.X + (pillW - shSize.Width) * 0.5f, topPill.Y + 7);

            if (fps != _lastFpsVal || _lastFpsWidth <= 0f)
            {
                _lastFpsVal = fps;
                _lastFpsStr = string.Format("{0} FPS  |  [F1] Гайд  [F3] ООП  [ESC] Пауза", fps);
                _lastFpsWidth = g.MeasureString(_lastFpsStr, _fontMonoSmall).Width;
            }
            RectangleF fpsRect = new RectangleF(w - _lastFpsWidth - 28, 14, _lastFpsWidth + 16, 24);
            DrawFastHudCard(g, fpsRect, Color.FromArgb(80, 210, 140), 205);
            g.DrawString(_lastFpsStr, _fontMonoSmall, Brushes.LightGreen, fpsRect.X + 8, fpsRect.Y + 5);

            if (world.ExtractionInProgress)
            {
                float pulse = 0.5f + 0.5f * (float)Math.Sin(animClock * 8f);
                Color ac = Color.FromArgb(225, 190, (int)(70 + 60 * pulse), 25);
                DrawAlertBanner(g, w, 54, string.Format("ПОДЪЁМНИК ИДЁТ: {0:0.0} С — ДЕРЖИТЕСЬ У ШАХТЫ!", world.ExtractionTimer), ac);
            }
            else if (world.ExtractionLiftReady)
            {
                DrawAlertBanner(g, w, 54, "ШЛЮЗ ЭВАКУАЦИИ ОТКРЫТ! ВСТАНЬТЕ НА ПЛАТФОРМУ ЛИФТА ИЛИ ЖМИТЕ [E]!", Color.FromArgb(225, 35, 145, 70));
            }
            else if (world.ActiveHudMessageTimer > 0f && !string.IsNullOrEmpty(world.ActiveHudMessage))
            {
                Color mc = world.ActiveHudMessageIsAlert ? Color.FromArgb(225, 165, 32, 38) : Color.FromArgb(220, 25, 85, 95);
                DrawAlertBanner(g, w, 54, world.ActiveHudMessage, mc);
            }

            if (p.IsGrabbedByCrawler)
                DrawAlertBanner(g, w, h * 0.30f, "ПОЛЗУН ВЦЕПИЛСЯ! ЖМИТЕ [SPACE] ЧТОБЫ СТРЯХНУТЬ!", Color.FromArgb(235, 190, 45, 30));
            if (p.LurkerParryWindow > 0f)
                DrawAlertBanner(g, w, h * 0.24f, "ТЕНЬ АТАКУЕТ СЗАДИ! [SPACE] ИЛИ [ЛКМ] — ПАРИРОВАТЬ!", Color.FromArgb(240, 210, 25, 45));

            DrawBottomHotbar(g, w, h, world);
            DrawPdcRadarPanel(g, w - 188, h - 188, 174, world, animClock);

            if (ShowHelpDrawer) DrawHelpPanel(g);
            if (showMapOverlay) DrawTabMapAndInventory(g, w, h, world);
            if (showOopOverlay) DrawOopPoolInspector(g, w, world);

            DrawCrosshair(g, mousePos, p, hasTargetLock);
        }

        private void DrawZomboidMoodles(Graphics g, int w, GameWorld world)
        {
            Player p = world.Player;
            int my = 48;
            if (p.InGasLeak) { DrawMoodleBadge(g, w - 134, my, "ХЛОР x3", Color.FromArgb(110, 220, 65)); my += 34; }
            if (p.InWater) { DrawMoodleBadge(g, w - 134, my, "ВОДА -40%", Color.FromArgb(65, 155, 235)); my += 34; }
            if (p.AcidSlowTimer > 0f) { DrawMoodleBadge(g, w - 134, my, "КИСЛОТА", Color.FromArgb(160, 240, 45)); my += 34; }
            if (p.EmpDisabledTimer > 0f) { DrawMoodleBadge(g, w - 134, my, "ЭМИ СБОЙ", Color.FromArgb(235, 65, 85)); my += 34; }
            if (p.IsUsingItem) { DrawMoodleBadge(g, w - 134, my, "ДЕЙСТВИЕ", Color.FromArgb(75, 210, 120)); my += 34; }
            if (p.Posture == MovementPosture.Sneak) { DrawMoodleBadge(g, w - 134, my, "ТИХО", Color.FromArgb(95, 195, 165)); my += 34; }
            else if (p.Posture == MovementPosture.Sprint) { DrawMoodleBadge(g, w - 134, my, "ШУМ!", Color.FromArgb(235, 155, 55)); my += 34; }
            if (p.CurrentHp < 35f) { DrawMoodleBadge(g, w - 134, my, "РАНЕНИЕ", Color.FromArgb(220, 45, 55)); my += 34; }
            if (p.FilterRemaining < 90f) { DrawMoodleBadge(g, w - 134, my, "УДУШЬЕ", Color.FromArgb(220, 120, 45)); }
        }

        private void DrawMoodleBadge(Graphics g, int x, int y, string label, Color col)
        {
            RectangleF r = new RectangleF(x, y, 120, 28);
            DrawFastHudCard(g, r, col, 215);
            g.FillEllipse(GetBrush(col), r.X + 8, r.Y + 7, 14, 14);
            g.DrawString(label, _fontMonoSmall, Brushes.White, r.X + 28, r.Y + 7);
        }

        private void DrawBottomHotbar(Graphics g, int w, int h, GameWorld world)
        {
            Player p = world.Player;
            int slotW = 66;
            int slotH = 66;
            int gap = 6;
            int count = 9;
            int totalW = count * slotW + (count - 1) * gap + 28;
            int totalH = slotH + 16;
            int startX = (w - totalW) / 2;
            int y = h - slotH - 16;

            ItemId activeAmmo = p.ActiveWeapon.AmmoType;
            int resAmmo = p.RaidInventory.GetCount(activeAmmo);
            int cMed = p.RaidInventory.GetCount(ItemId.Medkit);
            int cFil = p.RaidInventory.GetCount(ItemId.GasFilter);
            int cBat = p.RaidInventory.GetCount(ItemId.Battery);
            int cFla = p.RaidInventory.GetCount(ItemId.Flare);
            int cGre = p.RaidInventory.GetCount(ItemId.Grenade);
            int cPlk = p.RaidInventory.GetCount(ItemId.Planks);
            int cFul = p.RaidInventory.GetCount(ItemId.FuelCanister);

            long key = ((long)p.Weapons.Count * 13L) ^ ((long)p.ActiveWeapon.Id * 31L) ^ ((long)p.MagAmmo * 131L) ^ ((long)resAmmo * 997L)
                     ^ (p.IsLightActive ? 104729L : 0L) ^ (p.BatteryRemaining > 0f ? 224737L : 0L) ^ (p.IsReloading ? 350377L : 0L)
                     ^ ((long)cMed * 1009L) ^ ((long)cFil * 2003L) ^ ((long)cBat * 3001L) ^ ((long)cFla * 4001L)
                     ^ ((long)cGre * 5003L) ^ ((long)cPlk * 6007L) ^ ((long)cFul * 7001L);

            if (_hotbarCache == null || _hotbarCache.Width != totalW || _hotbarCache.Height != totalH || _lastHotbarKey != key)
            {
                _lastHotbarKey = key;
                if (_hotbarCache == null || _hotbarCache.Width != totalW || _hotbarCache.Height != totalH)
                {
                    if (_hotbarCache != null) _hotbarCache.Dispose();
                    _hotbarCache = new Bitmap(totalW, totalH, PixelFormat.Format32bppPArgb);
                }
                using (Graphics hg = Graphics.FromImage(_hotbarCache))
                {
                    hg.SmoothingMode = SmoothingMode.HighSpeed;
                    hg.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit;
                    hg.Clear(Color.Transparent);
                    DrawFastHudCard(hg, new RectangleF(0, 0, totalW - 1, totalH - 1), Color.FromArgb(80, 130, 155), 220);

                    int sx = 12;
                    int sy = 8;
                    string weaponKey = p.Weapons.Count > 1 ? "[T/Колесо]" : "ЛКМ";
                    DrawHotbarSlot(hg, sx, sy, slotW + 20, slotH, weaponKey, p.ActiveWeapon.ShortName,
                        string.Format("{0}/{1}", p.MagAmmo, resAmmo),
                        p.MagAmmo > 0, activeAmmo, p.IsReloading ? "ПЕРЕЗАР." : null);
                    sx += slotW + 20 + gap;

                    DrawHotbarSlot(hg, sx, sy, slotW - 2, slotH, "F", "СВЕТ", p.IsLightActive ? "ВКЛ" : "ВЫКЛ", p.BatteryRemaining > 0, ItemId.Battery, p.IsLightActive ? "ON" : null); sx += slotW - 2 + gap;
                    DrawHotbarSlot(hg, sx, sy, slotW - 2, slotH, "1 / H", "БИНТ", "x" + cMed, cMed > 0, ItemId.Medkit, null); sx += slotW - 2 + gap;
                    DrawHotbarSlot(hg, sx, sy, slotW - 2, slotH, "2", "ФИЛЬТР", "x" + cFil, cFil > 0, ItemId.GasFilter, null); sx += slotW - 2 + gap;
                    DrawHotbarSlot(hg, sx, sy, slotW - 2, slotH, "3", "БАТАР.", "x" + cBat, cBat > 0, ItemId.Battery, null); sx += slotW - 2 + gap;
                    DrawHotbarSlot(hg, sx, sy, slotW - 2, slotH, "Q", "ФАКЛ", "x" + cFla, cFla > 0, ItemId.Flare, null); sx += slotW - 2 + gap;
                    DrawHotbarSlot(hg, sx, sy, slotW - 2, slotH, "G/ПКМ", "ВЗРЫВ", "x" + cGre, cGre > 0, ItemId.Grenade, null); sx += slotW - 2 + gap;
                    DrawHotbarSlot(hg, sx, sy, slotW - 2, slotH, "B", "ДОСКИ", "x" + cPlk, cPlk > 0, ItemId.Planks, null); sx += slotW - 2 + gap;
                    DrawHotbarSlot(hg, sx, sy, slotW - 2, slotH, "ЛИФТ", "БЕНЗИН", "x" + cFul, cFul > 0, ItemId.FuelCanister, null);
                }
            }
            g.DrawImageUnscaled(_hotbarCache, startX, y - 8);
        }

        private void DrawHotbarSlot(Graphics g, int x, int y, int w, int h, string keyLabel, string title, string countLabel, bool available, ItemId iconId, string badgeOverride)
        {
            Color fill = available ? Color.FromArgb(210, 22, 29, 36) : Color.FromArgb(190, 14, 17, 21);
            Color border = badgeOverride != null ? Color.FromArgb(245, 220, 170, 60) : (available ? Color.FromArgb(165, 70, 110, 125) : Color.FromArgb(110, 45, 50, 58));

            g.FillRectangle(GetBrush(fill), x, y, w, h);
            g.DrawRectangle(GetPen(border, 1.3f), x, y, w, h);

            g.DrawString(keyLabel, _fontMonoSmall, Brushes.DarkGray, x + 4, y + 3);
            DrawItemVectorIcon(g, iconId, x + w * 0.5f, y + 31, 12f, available);

            string bottom = badgeOverride ?? (title == "ПМ-М" || title == "ТОЗ-194" || title == "АКС-74У" ? title + " " + countLabel : countLabel);
            SizeF bsz = g.MeasureString(bottom, _fontMonoSmall);
            g.DrawString(bottom, _fontMonoSmall, available ? Brushes.WhiteSmoke : Brushes.DimGray, x + (w - bsz.Width) * 0.5f, y + h - 16);
        }

        private void EnsureRadarBgCache(int size)
        {
            if (_radarBgCache != null && _radarBgSize == size) return;
            if (_radarBgCache != null) _radarBgCache.Dispose();
            _radarBgSize = size;
            _radarBgCache = new Bitmap(size, size, PixelFormat.Format32bppPArgb);
            using (Graphics rg = Graphics.FromImage(_radarBgCache))
            {
                rg.SmoothingMode = SmoothingMode.AntiAlias;
                rg.Clear(Color.Transparent);
                DrawGlassCard(rg, new RectangleF(0, 0, size - 1, size - 1), Color.FromArgb(55, 200, 155), 225);
                float cx = size * 0.5f;
                float cy = size * 0.5f - 4f;
                float rad = size * 0.39f;

                rg.FillEllipse(GetBrush(Color.FromArgb(220, 6, 16, 15)), cx - rad, cy - rad, rad * 2f, rad * 2f);
                Pen grid = GetPen(Color.FromArgb(95, 50, 190, 140), 1f);
                rg.DrawEllipse(grid, cx - rad, cy - rad, rad * 2f, rad * 2f);
                rg.DrawEllipse(grid, cx - rad * 0.55f, cy - rad * 0.55f, rad * 1.1f, rad * 1.1f);
                rg.DrawLine(grid, cx - rad, cy, cx + rad, cy);
                rg.DrawLine(grid, cx, cy - rad, cx, cy + rad);
                rg.DrawString("PDC-ВИБРОРАДАР", _fontMonoSmall, Brushes.MediumAquamarine, 32, size - 19);
            }
        }

        private void DrawPdcRadarPanel(Graphics g, int x, int y, int size, GameWorld world, float clock)
        {
            EnsureRadarBgCache(size);
            g.DrawImageUnscaled(_radarBgCache, x, y);

            float cx = x + size * 0.5f;
            float cy = y + size * 0.5f - 4f;
            float rad = size * 0.39f;

            if (!world.Player.IsRadarActive)
            {
                g.DrawString("PDC ОФФЛАЙН", _fontMonoSmall, Brushes.Crimson, cx - 38, cy - 6);
                return;
            }

            float sweepAngle = (clock * 2.4f) % (float)(Math.PI * 2.0);
            Vec2 sweepDir = Vec2.FromAngle(sweepAngle);
            g.DrawLine(GetPen(Color.FromArgb(145, 70, 240, 175), 2f), cx, cy, cx + sweepDir.X * rad, cy + sweepDir.Y * rad);

            Vec2 facing = Vec2.FromAngle(world.Player.FacingAngle);
            Vec2 isoFace = new Vec2((facing.X - facing.Y) * IsoProjection.IsoX, (facing.X + facing.Y) * IsoProjection.IsoY).Normalized();
            g.DrawLine(GetPen(Color.WhiteSmoke, 2f), cx, cy, cx + isoFace.X * 14f, cy + isoFace.Y * 14f);

            for (int i = 0; i < world.RadarBlips.Count; i++)
            {
                RadarBlip b = world.RadarBlips[i];
                Vec2 isoDir = new Vec2((b.Direction.X - b.Direction.Y) * IsoProjection.IsoX, (b.Direction.X + b.Direction.Y) * IsoProjection.IsoY).Normalized();
                float rDist = (b.Distance / 460f) * (rad - 6f);
                float bx = cx + isoDir.X * rDist;
                float by = cy + isoDir.Y * rDist;
                int a = Vec2.ClampInt((int)(b.Remaining / 0.85f * 255f), 25, 255);
                Color bc = b.IsElite ? Color.FromArgb(a, 255, 55, 65) : Color.FromArgb(a, 255, 200, 55);
                float sz = b.IsElite ? 9f : 6f;
                g.FillEllipse(GetBrush(bc), bx - sz * 0.5f, by - sz * 0.5f, sz, sz);
            }
        }

        private void DrawHelpPanel(Graphics g)
        {
            RectangleF r = new RectangleF(14, 168, 415, 290);
            DrawGlassCard(g, r, Color.Gold, 236);
            DrawSurvivalGuideContent(g, r.X + 14, r.Y + 12, r.Width - 28);
        }

        private void DrawTabMapAndInventory(Graphics g, int w, int h, GameWorld world)
        {
            int pw = 620;
            int ph = 430;
            RectangleF r = new RectangleF((w - pw) * 0.5f, (h - ph) * 0.5f, pw, ph);
            DrawGlassCard(g, r, Color.MediumTurquoise, 240);

            g.DrawString("ПЛАН СЕКТОРА И РЮКЗАК [TAB]", _fontHeader, Brushes.MediumTurquoise, r.X + 18, r.Y + 14);

            float mx = r.X + 24;
            float my = r.Y + 54;
            for (int i = 0; i < world.Map.Rooms.Count; i++)
            {
                RoomInfo rm = world.Map.Rooms[i];
                RectangleF cell = new RectangleF(mx + rm.GridX * 82, my + rm.GridY * 72, 74, 64);
                Color c = !rm.Discovered ? Color.FromArgb(20, 24, 28) :
                          rm.Theme == RoomTheme.ElevatorShaft ? Color.FromArgb(65, 72, 42) :
                          rm.Theme == RoomTheme.SecurityVault ? Color.FromArgb(85, 62, 28) :
                          rm.Theme == RoomTheme.GeneratorRoom ? Color.FromArgb(68, 52, 74) :
                          rm.Hazard == HazardType.GasLeak && !rm.HazardCleared ? Color.FromArgb(35, 92, 45) :
                          rm.Hazard == HazardType.Flooded ? Color.FromArgb(28, 66, 95) :
                          Color.FromArgb(46, 56, 68);
                g.FillRectangle(GetBrush(c), cell);
                g.DrawRectangle(Pens.SlateGray, cell.X, cell.Y, cell.Width, cell.Height);
                if (rm.Discovered)
                {
                    string lbl = rm.Theme == RoomTheme.ElevatorShaft ? "ЛИФТ" :
                                 rm.Theme == RoomTheme.SecurityVault ? "СПЕЦХРАН" :
                                 rm.Theme == RoomTheme.GeneratorRoom ? "ЩИТОВАЯ" :
                                 rm.Hazard == HazardType.None ? "ОК" : rm.Hazard.ToString().ToUpperInvariant();
                    g.DrawString(lbl, _fontMonoSmall, Brushes.WhiteSmoke, cell.X + 4, cell.Y + 5);
                }
                if (rm.ContainsWorldPoint(world.Player.Position, FloorMap.TileSize))
                    g.FillEllipse(Brushes.Cyan, cell.X + 30, cell.Y + 28, 12, 12);
            }

            float ix = r.X + 292;
            float iy = r.Y + 54;
            g.DrawString("ИНВЕНТАРЬ РЕЙДА:", _fontHeader, Brushes.Gold, ix, iy);
            iy += 28;
            foreach (KeyValuePair<ItemId, int> kv in world.Player.RaidInventory.Snapshot())
            {
                ItemDefinition def = ItemRegistry.Get(kv.Key);
                DrawItemVectorIcon(g, kv.Key, ix + 10, iy + 8, 8f, true);
                g.DrawString(string.Format("{0}  x{1}  ({2} кр.)", def.Name, kv.Value, def.CreditValue * kv.Value),
                    _fontBody, Brushes.WhiteSmoke, ix + 24, iy);
                iy += 24;
            }
        }

        private void DrawOopPoolInspector(Graphics g, int w, GameWorld world)
        {
            RectangleF r = new RectangleF(w - 388, 48, 374, 195);
            DrawGlassCard(g, r, Color.Cyan, 232);
            g.DrawString("OOP ARCHITECTURE INSPECTOR [F3]", _fontMono, Brushes.Cyan, r.X + 12, r.Y + 10);
            string[] lines = {
                string.Format("Observer Bus:   {0} INoiseListener", world.EventBus.NoiseListenerCount),
                string.Format("WeaponStrategy: {0} ({1})", world.Player.ActiveWeapon.GetType().Name, world.Player.ActiveWeapon.AmmoType),
                string.Format("Pool<Bullet>:   {0} act / {1} idle (tot {2})", world.ProjectilePool.ActiveCount, world.ProjectilePool.PooledCount, world.ProjectilePool.TotalCreated),
                string.Format("Pool<Acid>:     {0} act / {1} idle", world.AcidPuddlePool.ActiveCount, world.AcidPuddlePool.PooledCount),
                string.Format("Pool<Flare>:    {0} act / {1} idle", world.FlarePool.ActiveCount, world.FlarePool.PooledCount),
                string.Format("Pool<FloatTxt>: {0} act / {1} idle", world.FloatingTextPool.ActiveCount, world.FloatingTextPool.PooledCount),
                string.Format("Pool<Particle>: {0} act / {1} idle", world.ParticlePool.ActiveCount, world.ParticlePool.PooledCount),
                string.Format("Factory Fl.{0}:   {1} entities | Pickups: {2}", world.CurrentFloorNumber, world.Enemies.Count, world.Map.GroundItems.Count)
            };
            for (int i = 0; i < lines.Length; i++)
                g.DrawString(lines[i], _fontMonoSmall, Brushes.LightCyan, r.X + 12, r.Y + 34 + i * 18);
        }

        private void DrawCrosshair(Graphics g, Point m, Player p, bool hasTargetLock)
        {
            Color c = (p.LurkerParryWindow > 0f || hasTargetLock) ? Color.FromArgb(245, 255, 70, 75) :
                      p.IsReloading ? Color.Gold : Color.FromArgb(225, 130, 245, 220);

            Pen pen = GetPen(c, hasTargetLock ? 2.0f : 1.6f);
            int r = hasTargetLock ? 9 : 8;
            g.DrawEllipse(pen, m.X - r, m.Y - r, r * 2, r * 2);
            g.DrawLine(pen, m.X - 14, m.Y, m.X - 5, m.Y);
            g.DrawLine(pen, m.X + 5, m.Y, m.X + 14, m.Y);
            g.DrawLine(pen, m.X, m.Y - 14, m.X, m.Y - 5);
            g.DrawLine(pen, m.X, m.Y + 5, m.X, m.Y + 14);

            if (hasTargetLock)
                g.FillEllipse(Brushes.Red, m.X - 2, m.Y - 2, 4, 4);

            if (p.HitMarkerTimer > 0f)
            {
                Pen hm = GetPen(Color.White, 2.2f);
                g.DrawLine(hm, m.X - 11, m.Y - 11, m.X - 5, m.Y - 5);
                g.DrawLine(hm, m.X + 5, m.Y - 5, m.X + 11, m.Y - 11);
                g.DrawLine(hm, m.X - 11, m.Y + 11, m.X - 5, m.Y + 5);
                g.DrawLine(hm, m.X + 5, m.Y + 5, m.X + 11, m.Y + 11);
            }

            if (p.IsReloading)
            {
                float progress = 1.0f - (p.ReloadTimer / p.ReloadDuration);
                g.DrawArc(GetPen(Color.Gold, 2.6f), m.X - 15, m.Y - 15, 30, 30, -90f, 360f * Vec2.Clamp(progress, 0f, 1f));
            }
        }

        public void RenderRaidResult(Graphics g, int w, int h, GameWorld world, CampaignState campaign, Point mousePos)
        {
            ActiveButtons.Clear();
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Color.FromArgb(9, 12, 16));

            bool win = world.Outcome == RaidOutcome.Extracted;
            Color accent = win ? Color.LimeGreen : Color.Crimson;

            RectangleF card = new RectangleF(w * 0.5f - 320, h * 0.5f - 205, 640, 410);
            DrawGlassCard(g, card, accent, 238);

            string title = win ? "ЭВАКУАЦИЯ ЗАВЕРШЕНА УСПЕШНО" :
                           world.Outcome == RaidOutcome.DeadAsphyxiation ? "ПОГИБ: ОТКАЗ ФИЛЬТРА ПРОТИВОГАЗА" :
                           string.Format("ПОГИБ В «ГОРИЗОНТ-4» (УБИЛ: {0})", world.Player.LastDamageSource.ToUpperInvariant());

            g.DrawString(title, _fontTitle, win ? Brushes.LightGreen : Brushes.IndianRed, card.X + 32, card.Y + 28);
            g.DrawLine(Pens.DimGray, card.X + 28, card.Y + 68, card.Right - 28, card.Y + 68);

            string[] stats = {
                string.Format("Максимальная глубина: Этаж {0}", world.MaxFloorReached),
                string.Format("Длительность вылазки: {0}", FormatTime(world.RaidElapsedTime)),
                string.Format("Уничтожено существ: {0}", world.KillsCount),
                string.Format("Баланс синдиката: {0} кр.", campaign.Credits),
                win ? "Весь лут и артефакты зачислены в Хранилище." : "Несохранённое снаряжение рейда потеряно."
            };
            float y = card.Y + 90;
            for (int i = 0; i < stats.Length; i++)
            {
                g.DrawString(stats[i], _fontHeader, Brushes.WhiteSmoke, card.X + 36, y);
                y += 38;
            }

            DrawButton(g, mousePos, (int)card.X + 36, (int)card.Bottom - 72, 270, 48, "RETURN_HUB", "В УБЕЖИЩЕ [ENTER]", false, true, Color.FromArgb(35, 95, 110), "");
            DrawButton(g, mousePos, (int)card.X + 324, (int)card.Bottom - 72, 270, 48, "BACK_MENU", "В ГЛАВНОЕ МЕНЮ", false, true, Color.FromArgb(52, 62, 74), "");
        }

        // --- HELPERS & VECTOR ICONS ---
        private void DrawFastHudCard(Graphics g, RectangleF r, Color accent, int alpha)
        {
            g.FillRectangle(GetBrush(Color.FromArgb(alpha, 12, 16, 22)), r.X, r.Y, r.Width, r.Height);
            g.DrawRectangle(GetPen(Color.FromArgb(145, accent), 1.2f), r.X, r.Y, r.Width, r.Height);
            g.FillRectangle(GetBrush(Color.FromArgb(200, accent)), r.X + 1, r.Y + 5, 3, Math.Max(6, r.Height - 10));
        }

        private void DrawGlassCard(Graphics g, RectangleF r, Color accent, int alpha)
        {
            using (GraphicsPath path = IsoProjection.CreateRoundedRect(r, 8f))
            {
                g.FillPath(GetBrush(Color.FromArgb(alpha, 12, 16, 22)), path);
                g.DrawPath(GetPen(Color.FromArgb(145, accent), 1.3f), path);
            }
            g.FillRectangle(GetBrush(Color.FromArgb(200, accent)), r.X + 1, r.Y + 8, 3, Math.Max(8, r.Height - 16));
        }

        private void DrawModernBar(Graphics g, float x, float y, float w, float h, float pct, Color c1, Color c2, string label, string val)
        {
            pct = Vec2.Clamp(pct, 0f, 1f);
            g.FillRectangle(GetBrush(Color.FromArgb(215, 6, 8, 12)), x, y, w, h);

            if (pct > 0.01f)
            {
                float fillW = (w - 2) * pct;
                float fillH = Math.Max(2, h - 2);
                float topH = fillH * 0.52f;
                g.FillRectangle(GetBrush(c1), x + 1, y + 1, fillW, topH);
                g.FillRectangle(GetBrush(c2), x + 1, y + 1 + topH, fillW, Math.Max(1f, fillH - topH));
            }
            g.DrawRectangle(Pens.DimGray, x, y, w, h);

            if (!string.IsNullOrEmpty(label))
                g.DrawString(label, _fontMonoSmall, Brushes.White, x + 5, y + 1);
            if (!string.IsNullOrEmpty(val))
            {
                SizeF sz = g.MeasureString(val, _fontMonoSmall);
                g.DrawString(val, _fontMonoSmall, Brushes.WhiteSmoke, x + w - sz.Width - 5, y + 1);
            }
        }

        private void DrawStatPill(Graphics g, int x, int y, string label, string value, Color accent)
        {
            RectangleF r = new RectangleF(x, y, 160, 34);
            DrawGlassCard(g, r, accent, 210);
            g.DrawString(label, _fontMonoSmall, Brushes.Silver, x + 10, y + 3);
            g.DrawString(value, _fontMono, GetBrush(accent), x + 10, y + 16);
        }

        private void DrawButton(Graphics g, Point mousePos, int x, int y, int w, int h, string actionId, string label, bool activeTab, bool enabled, Color baseColor, string tooltip)
        {
            Rectangle r = new Rectangle(x, y, w, h);
            bool hovered = enabled && r.Contains(mousePos);

            Color fill = !enabled ? Color.FromArgb(28, 32, 38) :
                         activeTab ? Color.FromArgb(Math.Min(255, baseColor.R + 30), Math.Min(255, baseColor.G + 35), Math.Min(255, baseColor.B + 35)) :
                         hovered ? Color.FromArgb(Math.Min(255, baseColor.R + 24), Math.Min(255, baseColor.G + 24), Math.Min(255, baseColor.B + 24)) :
                         baseColor;
            Color border = !enabled ? Color.FromArgb(65, 70, 78) :
                           (hovered || activeTab) ? Color.Cyan : Color.FromArgb(145, 95, 165, 175);

            using (GraphicsPath path = IsoProjection.CreateRoundedRect(r, 5f))
            {
                g.FillPath(GetBrush(fill), path);
                g.DrawPath(GetPen(border, hovered ? 1.8f : 1.1f), path);
            }

            SizeF sz = g.MeasureString(label, _fontSmall);
            g.DrawString(label, _fontSmall, enabled ? Brushes.White : Brushes.DimGray,
                x + (w - sz.Width) * 0.5f, y + (h - sz.Height) * 0.5f);

            if (enabled)
                ActiveButtons.Add(new UiButtonHitbox { Rect = r, ActionId = actionId, Tooltip = tooltip });
        }

        private void DrawAlertBanner(Graphics g, int w, float y, string text, Color bg)
        {
            SizeF sz = g.MeasureString(text, _fontHeader);
            float bw = sz.Width + 32f;
            RectangleF r = new RectangleF(w * 0.5f - bw * 0.5f, y, bw, 30f);
            g.FillRectangle(GetBrush(bg), r.X, r.Y, r.Width, r.Height);
            g.DrawRectangle(GetPen(Color.WhiteSmoke, 1.2f), r.X, r.Y, r.Width, r.Height);
            g.DrawString(text, _fontHeader, Brushes.White, r.X + 16, r.Y + 5);
        }

        public static void DrawItemVectorIcon(Graphics g, ItemId id, float cx, float cy, float size, bool bright)
        {
            int a = bright ? 240 : 85;
            if (id == ItemId.Medkit)
            {
                Brush b = GetStaticBrush(Color.FromArgb(a, 225, 225, 230));
                Brush red = GetStaticBrush(Color.FromArgb(a, 215, 45, 55));
                g.FillRectangle(b, cx - size * 0.8f, cy - size * 0.65f, size * 1.6f, size * 1.3f);
                g.FillRectangle(red, cx - size * 0.2f, cy - size * 0.45f, size * 0.4f, size * 0.9f);
                g.FillRectangle(red, cx - size * 0.45f, cy - size * 0.2f, size * 0.9f, size * 0.4f);
            }
            else if (id == ItemId.GasFilter)
            {
                Brush b = GetStaticBrush(Color.FromArgb(a, 75, 170, 155));
                g.FillEllipse(b, cx - size * 0.75f, cy - size * 0.55f, size * 1.5f, size * 1.1f);
                g.DrawEllipse(Pens.Black, cx - size * 0.4f, cy - size * 0.25f, size * 0.8f, size * 0.5f);
            }
            else if (id == ItemId.Battery)
            {
                Brush b = GetStaticBrush(Color.FromArgb(a, 235, 185, 45));
                g.FillRectangle(b, cx - size * 0.5f, cy - size * 0.7f, size, size * 1.4f);
                g.FillRectangle(Brushes.Silver, cx - size * 0.25f, cy - size * 0.95f, size * 0.5f, size * 0.25f);
            }
            else if (id == ItemId.Flare)
            {
                Brush b = GetStaticBrush(Color.FromArgb(a, 235, 75, 45));
                g.FillRectangle(b, cx - size * 0.25f, cy - size * 0.55f, size * 0.5f, size * 1.3f);
                g.FillEllipse(Brushes.Gold, cx - size * 0.35f, cy - size * 0.95f, size * 0.7f, size * 0.5f);
            }
            else if (id == ItemId.Grenade)
            {
                Brush b = GetStaticBrush(Color.FromArgb(a, 95, 125, 70));
                g.FillEllipse(b, cx - size * 0.6f, cy - size * 0.5f, size * 1.2f, size * 1.3f);
                g.DrawRectangle(Pens.LightGray, cx - size * 0.2f, cy - size * 0.85f, size * 0.4f, size * 0.35f);
            }
            else if (id == ItemId.FuelCanister)
            {
                Brush b = GetStaticBrush(Color.FromArgb(a, 200, 55, 45));
                g.FillRectangle(b, cx - size * 0.65f, cy - size * 0.65f, size * 1.3f, size * 1.4f);
                g.DrawLine(Pens.Gold, cx - size * 0.3f, cy - size * 0.2f, cx + size * 0.3f, cy + size * 0.4f);
            }
            else if (id == ItemId.PistolAmmo)
            {
                Brush b = GetStaticBrush(Color.FromArgb(a, 225, 185, 75));
                for (int k = -1; k <= 1; k++)
                    g.FillRectangle(b, cx + k * size * 0.42f - 2, cy - size * 0.5f, 3, size);
            }
            else if (id == ItemId.ShotgunShells)
            {
                Brush b = GetStaticBrush(Color.FromArgb(a, 205, 48, 48));
                Brush brass = GetStaticBrush(Color.FromArgb(a, 220, 185, 65));
                g.FillRectangle(b, cx - size * 0.55f, cy - size * 0.55f, 4.5f, size * 1.1f);
                g.FillRectangle(b, cx + size * 0.1f, cy - size * 0.55f, 4.5f, size * 1.1f);
                g.FillRectangle(brass, cx - size * 0.55f, cy + size * 0.25f, 4.5f, 3f);
                g.FillRectangle(brass, cx + size * 0.1f, cy + size * 0.25f, 4.5f, 3f);
            }
            else if (id == ItemId.RifleAmmo)
            {
                Brush b = GetStaticBrush(Color.FromArgb(a, 185, 125, 65));
                g.FillRectangle(b, cx - size * 0.35f, cy - size * 0.65f, size * 0.7f, size * 1.35f);
            }
            else if (id == ItemId.PlayboyMagazine)
            {
                Brush b = GetStaticBrush(Color.FromArgb(a, 215, 55, 135));
                g.FillRectangle(b, cx - size * 0.55f, cy - size * 0.7f, size * 1.1f, size * 1.4f);
                g.FillEllipse(Brushes.White, cx - 2.5f, cy - 3.5f, 5, 5);
            }
            else if (id == ItemId.Planks)
            {
                Brush b1 = GetStaticBrush(Color.FromArgb(a, 178, 122, 68));
                Brush b2 = GetStaticBrush(Color.FromArgb(a, 138, 92, 48));
                g.FillRectangle(b1, cx - size * 0.75f, cy - size * 0.45f, size * 1.5f, size * 0.36f);
                g.FillRectangle(b2, cx - size * 0.65f, cy + size * 0.08f, size * 1.45f, size * 0.36f);
                g.FillEllipse(Brushes.Silver, cx - size * 0.5f, cy - size * 0.33f, 2.5f, 2.5f);
                g.FillEllipse(Brushes.Silver, cx + size * 0.35f, cy + size * 0.18f, 2.5f, 2.5f);
            }
            else
            {
                Brush b = GetStaticBrush(Color.FromArgb(a, 140, 175, 205));
                g.FillPolygon(b, new PointF[] {
                    new PointF(cx, cy - size * 0.75f),
                    new PointF(cx + size * 0.75f, cy),
                    new PointF(cx, cy + size * 0.75f),
                    new PointF(cx - size * 0.75f, cy)
                });
            }
        }

        private static string FormatTime(float sec)
        {
            int t = (int)Math.Max(0, sec);
            return string.Format("{0:00}:{1:00}", t / 60, t % 60);
        }

        public void Dispose()
        {
            if (_radarBgCache != null) { _radarBgCache.Dispose(); _radarBgCache = null; }
            if (_hotbarCache != null) { _hotbarCache.Dispose(); _hotbarCache = null; }
            foreach (SolidBrush b in _brushCache.Values) b.Dispose();
            _brushCache.Clear();
            foreach (Pen p in _penCache.Values) p.Dispose();
            _penCache.Clear();
        }
    }
}
