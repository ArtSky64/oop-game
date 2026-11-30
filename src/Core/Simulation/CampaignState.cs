using System;
using System.Collections.Generic;
using System.IO;
using SubZeroProtocol.Core.Entities;
using SubZeroProtocol.Core.Items;

namespace SubZeroProtocol.Core.Simulation
{
    public class GameSettings
    {
        public bool SoundMuted { get; set; }
        public int FpsCap { get; set; } // 60, 120, 144, 0 = unlimited
        public bool HardcoreMode { get; set; }

        public GameSettings()
        {
            SoundMuted = false;
            FpsCap = 144;
            HardcoreMode = false;
        }
    }

    /// <summary>
    /// Persistent Surface Hub state: Stash inventory, Credits, Unlocked Weapons, Bestiary Kills, Settings & Lore.
    /// </summary>
    public class CampaignState
    {
        public int Credits { get; set; }
        public int RaidsCompleted { get; set; }
        public int RaidsFailed { get; set; }
        public int ArtifactsDelivered { get; set; }
        public Inventory Stash { get; private set; }
        public Inventory Loadout { get; private set; }
        public List<WeaponId> UnlockedWeapons { get; private set; }
        public Dictionary<EnemyKind, int> BestiaryKills { get; private set; }
        public List<string> UnlockedLore { get; private set; }
        public GameSettings Settings { get; private set; }

        public CampaignState()
        {
            Credits = 200;
            Stash = new Inventory();
            Loadout = new Inventory();
            UnlockedWeapons = new List<WeaponId>();
            BestiaryKills = new Dictionary<EnemyKind, int>();
            UnlockedLore = new List<string>();
            Settings = new GameSettings();
            SeedStarterKit();
        }

        public void SeedStarterKit()
        {
            Stash.Clear();
            Loadout.Clear();
            UnlockedWeapons.Clear();
            UnlockedWeapons.Add(WeaponId.Pistol);

            Stash.Add(ItemId.PistolAmmo, 24);
            Stash.Add(ItemId.ShotgunShells, 8);
            Stash.Add(ItemId.RifleAmmo, 15);
            Stash.Add(ItemId.Medkit, 2);
            Stash.Add(ItemId.GasFilter, 2);
            Stash.Add(ItemId.Battery, 2);
            Stash.Add(ItemId.Flare, 2);
            Stash.Add(ItemId.Grenade, 1);
            Stash.Add(ItemId.FuelCanister, 1);
            Stash.Add(ItemId.Planks, 4);
            Stash.Add(ItemId.Scrap, 4);
            Stash.Add(ItemId.Reagent, 3);

            PrepareDefaultRaidLoadout();
        }

        public void PrepareDefaultRaidLoadout()
        {
            MoveFromStashToLoadout(ItemId.PistolAmmo, 16);
            if (UnlockedWeapons.Contains(WeaponId.Shotgun)) MoveFromStashToLoadout(ItemId.ShotgunShells, 6);
            if (UnlockedWeapons.Contains(WeaponId.Rifle)) MoveFromStashToLoadout(ItemId.RifleAmmo, 15);
            MoveFromStashToLoadout(ItemId.Medkit, 1);
            MoveFromStashToLoadout(ItemId.GasFilter, 1);
            MoveFromStashToLoadout(ItemId.Battery, 1);
            MoveFromStashToLoadout(ItemId.Flare, 2);
            MoveFromStashToLoadout(ItemId.Grenade, 1);
            MoveFromStashToLoadout(ItemId.FuelCanister, 1);
            MoveFromStashToLoadout(ItemId.Planks, 2);
            MoveFromStashToLoadout(ItemId.Scrap, 2);
        }

        public bool MoveFromStashToLoadout(ItemId id, int amount)
        {
            if (Stash.Remove(id, amount))
            {
                Loadout.Add(id, amount);
                return true;
            }
            return false;
        }

        public bool MoveFromLoadoutToStash(ItemId id, int amount)
        {
            if (Loadout.Remove(id, amount))
            {
                Stash.Add(id, amount);
                return true;
            }
            return false;
        }

        public bool TryBuyToStash(ItemId id)
        {
            ItemDefinition def = ItemRegistry.Get(id);
            if (def.BuyPrice <= 0 || Credits < def.BuyPrice) return false;
            Credits -= def.BuyPrice;
            Stash.Add(id, def.BuyPackSize);
            return true;
        }

        public bool TryBuyWeapon(WeaponId id)
        {
            if (UnlockedWeapons.Contains(id)) return false;
            IWeapon w = WeaponRegistry.Create(id);
            if (w.BuyPrice <= 0 || Credits < w.BuyPrice) return false;
            Credits -= w.BuyPrice;
            UnlockedWeapons.Add(id);
            return true;
        }

        public void RecordKills(Dictionary<EnemyKind, int> raidKills)
        {
            if (raidKills == null) return;
            foreach (KeyValuePair<EnemyKind, int> kv in raidKills)
            {
                int prev;
                BestiaryKills.TryGetValue(kv.Key, out prev);
                BestiaryKills[kv.Key] = prev + kv.Value;
            }
        }

        public void OnRaidExtracted(Inventory raidLoot, IList<WeaponId> raidWeapons, Dictionary<EnemyKind, int> raidKills)
        {
            RaidsCompleted++;
            RecordKills(raidKills);
            int artifacts = raidLoot.CountQuestArtifacts();
            ArtifactsDelivered += artifacts;

            if (raidWeapons != null)
            {
                for (int i = 0; i < raidWeapons.Count; i++)
                    if (!UnlockedWeapons.Contains(raidWeapons[i]))
                        UnlockedWeapons.Add(raidWeapons[i]);
            }

            Dictionary<ItemId, int> snap = raidLoot.Snapshot();
            foreach (KeyValuePair<ItemId, int> kv in snap)
            {
                ItemDefinition def = ItemRegistry.Get(kv.Key);
                if (def.Category == ItemCategory.QuestArtifact)
                {
                    Credits += def.CreditValue * kv.Value;
                    UnlockLoreForArtifact(kv.Key);
                }
                else
                {
                    Stash.Add(kv.Key, kv.Value);
                }
            }
            raidLoot.Clear();
            Loadout.Clear();
        }

        public void OnRaidFailed(Dictionary<EnemyKind, int> raidKills)
        {
            RaidsFailed++;
            RecordKills(raidKills);
            Loadout.Clear();
            if (Credits < 40 && Stash.GetCount(ItemId.PistolAmmo) < 8)
            {
                Credits += 80;
                Stash.Add(ItemId.PistolAmmo, 12);
                Stash.Add(ItemId.Flare, 1);
            }
        }

        private void UnlockLoreForArtifact(ItemId id)
        {
            string entry = null;
            if (id == ItemId.PunchCard)
                entry = "ПЕРФОКАРТА #1993-А: «Скачок давления в 3-м контуре. Мицелий пророс сквозь кабель-каналы за 14 минут».";
            else if (id == ItemId.SporeCapsule)
                entry = "ОБРАЗЕЦ MYCO-SAPIENS: «Плесень запоминает моторные рефлексы носителей и координируется через низкочастотные вибрации».";
            else if (id == ItemId.IlyinDisk)
                entry = "ДИСК ПРОФ. ИЛЬИНА: «Протокол 'Затмение' провален. Мы думали, что выращиваем нейросеть, но она выращивала себе стражей».";
            else if (id == ItemId.PlayboyMagazine)
                entry = "ЖУРНАЛ «PLAYBOY» (1992): «На обложке пометка начальника смены: \"Настоящая валюта под землёй — не рубли, а эти глянцевые страницы\"».";

            if (entry != null && !UnlockedLore.Contains(entry))
                UnlockedLore.Add(entry);
        }

        public void SaveToFile(string path)
        {
            try
            {
                using (StreamWriter sw = new StreamWriter(path))
                {
                    sw.WriteLine("CREDITS=" + Credits);
                    sw.WriteLine("COMPLETED=" + RaidsCompleted);
                    sw.WriteLine("FAILED=" + RaidsFailed);
                    sw.WriteLine("ARTIFACTS=" + ArtifactsDelivered);
                    sw.WriteLine("MUTED=" + Settings.SoundMuted);
                    sw.WriteLine("FPSCAP=" + Settings.FpsCap);
                    sw.WriteLine("HARDCORE=" + Settings.HardcoreMode);
                    for (int i = 0; i < UnlockedWeapons.Count; i++)
                        sw.WriteLine("WEAPON=" + UnlockedWeapons[i]);
                    foreach (KeyValuePair<EnemyKind, int> kv in BestiaryKills)
                        sw.WriteLine("KILL=" + kv.Key + ":" + kv.Value);
                    foreach (KeyValuePair<ItemId, int> kv in Stash.Snapshot())
                        sw.WriteLine("STASH=" + kv.Key + ":" + kv.Value);
                    foreach (KeyValuePair<ItemId, int> kv in Loadout.Snapshot())
                        sw.WriteLine("LOADOUT=" + kv.Key + ":" + kv.Value);
                    foreach (string lore in UnlockedLore)
                        sw.WriteLine("LORE=" + lore);
                }
            }
            catch { }
        }

        public static CampaignState LoadOrCreate(string path)
        {
            CampaignState state = new CampaignState();
            if (!File.Exists(path)) return state;

            try
            {
                state.Stash.Clear();
                state.Loadout.Clear();
                state.UnlockedWeapons.Clear();
                string[] lines = File.ReadAllLines(path);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq);
                    string val = line.Substring(eq + 1);
                    if (key == "CREDITS") state.Credits = int.Parse(val);
                    else if (key == "COMPLETED") state.RaidsCompleted = int.Parse(val);
                    else if (key == "FAILED") state.RaidsFailed = int.Parse(val);
                    else if (key == "ARTIFACTS") state.ArtifactsDelivered = int.Parse(val);
                    else if (key == "MUTED") state.Settings.SoundMuted = bool.Parse(val);
                    else if (key == "FPSCAP") state.Settings.FpsCap = int.Parse(val);
                    else if (key == "HARDCORE") state.Settings.HardcoreMode = bool.Parse(val);
                    else if (key == "WEAPON")
                    {
                        WeaponId wid = (WeaponId)Enum.Parse(typeof(WeaponId), val);
                        if (!state.UnlockedWeapons.Contains(wid)) state.UnlockedWeapons.Add(wid);
                    }
                    else if (key == "KILL")
                    {
                        string[] parts = val.Split(':');
                        EnemyKind ek = (EnemyKind)Enum.Parse(typeof(EnemyKind), parts[0]);
                        state.BestiaryKills[ek] = int.Parse(parts[1]);
                    }
                    else if (key == "STASH" || key == "LOADOUT")
                    {
                        string[] parts = val.Split(':');
                        string rawItem = parts[0] == "Ammo" ? "PistolAmmo" : parts[0];
                        ItemId itemId = (ItemId)Enum.Parse(typeof(ItemId), rawItem);
                        int count = int.Parse(parts[1]);
                        if (key == "STASH") state.Stash.Add(itemId, count);
                        else state.Loadout.Add(itemId, count);
                    }
                    else if (key == "LORE" && !state.UnlockedLore.Contains(val))
                    {
                        state.UnlockedLore.Add(val);
                    }
                }
                if (!state.UnlockedWeapons.Contains(WeaponId.Pistol))
                    state.UnlockedWeapons.Insert(0, WeaponId.Pistol);
            }
            catch
            {
                return new CampaignState();
            }
            return state;
        }
    }
}
