using System;
using System.Collections.Generic;
using SubZeroProtocol.Core.Interfaces;
using SubZeroProtocol.Core.Items;
using SubZeroProtocol.Core.Math;

namespace SubZeroProtocol.Core.Entities
{
    public enum MovementPosture
    {
        Sneak,
        Walk,
        Sprint
    }

    public enum TimedActionKind
    {
        None,
        Bandaging,
        ChangingFilter,
        ChangingBattery
    }

    public class Player : Entity, IDamageable
    {
        public float CurrentHp { get; private set; }
        public float MaxHp { get; private set; }
        public bool IsDestroyed { get { return CurrentHp <= 0f; } }

        public float FilterRemaining { get; set; }
        public float MaxFilter { get; private set; }

        public float BatteryRemaining { get; set; }
        public float MaxBattery { get; private set; }

        public float Stamina { get; set; }
        public float MaxStamina { get; private set; }

        public bool FlashlightOn { get; set; }
        public float EmpDisabledTimer { get; set; }
        public MovementPosture Posture { get; set; }

        // Weapons Arsenal (Strategy pattern via IWeapon + caliber-specific ammo)
        private readonly List<IWeapon> _weapons = new List<IWeapon>();
        private readonly Dictionary<WeaponId, int> _magByWeapon = new Dictionary<WeaponId, int>();
        public int ActiveWeaponIndex { get; private set; }
        public IWeapon ActiveWeapon { get { return _weapons[ActiveWeaponIndex]; } }
        public int MagAmmo
        {
            get { return _magByWeapon[ActiveWeapon.Id]; }
            set { _magByWeapon[ActiveWeapon.Id] = value; }
        }
        public int MagSize { get { return ActiveWeapon.MagSize; } }
        public float FireCooldown { get; set; }
        public float ReloadTimer { get; set; }
        public float ReloadDuration { get { return ActiveWeapon.ReloadDuration; } }
        public bool IsReloading { get { return ReloadTimer > 0f; } }

        // Timed item usage (Bandaging / Filter / Battery)
        public TimedActionKind ActiveTimedAction { get; private set; }
        public float TimedActionRemaining { get; private set; }
        public float TimedActionTotal { get; private set; }
        public string TimedActionLabel { get; private set; }
        public bool IsUsingItem { get { return ActiveTimedAction != TimedActionKind.None; } }

        // Rich procedural animation timers
        public float MuzzleFlashTimer { get; set; }
        public float RecoilAnimTimer { get; set; }
        public float MeleeAnimTimer { get; set; }
        public float HurtFlinchTimer { get; set; }
        public float HitMarkerTimer { get; set; }
        public float MeleeCooldown { get; set; }
        public string LastDamageSource { get; private set; }

        // QTE / Grapple states
        public bool IsGrabbedByCrawler { get; set; }
        public float CrawlerGrabTimer { get; set; }
        public float LurkerParryWindow { get; set; }
        public object GrabbingEntity { get; set; }

        // Hazard / Status flags
        public float AcidSlowTimer { get; set; }
        public bool InWater { get; set; }
        public bool InGasLeak { get; set; }
        public float StepNoiseTimer { get; set; }
        public float InvulnTimer { get; set; }

        public Inventory RaidInventory { get; private set; }

        public Action<DamageInfo> OnDamaged;
        public Action OnDied;
        public Action<string> OnTimedActionCompleted;

        public Player(Vec2 spawnPos, Inventory starterInventory, IList<WeaponId> unlockedWeapons)
            : base(spawnPos, 13.0f)
        {
            MaxHp = 100f;
            CurrentHp = 100f;
            MaxFilter = 480f;
            FilterRemaining = MaxFilter;
            MaxBattery = 240f;
            BatteryRemaining = MaxBattery;
            MaxStamina = 100f;
            Stamina = MaxStamina;
            FlashlightOn = true;
            Posture = MovementPosture.Walk;
            RaidInventory = starterInventory ?? new Inventory();
            LastDamageSource = "Неизвестная угроза";

            AddWeapon(WeaponId.Pistol);
            if (unlockedWeapons != null)
            {
                for (int i = 0; i < unlockedWeapons.Count; i++)
                    AddWeapon(unlockedWeapons[i]);
            }
        }

        public Player(Vec2 spawnPos, Inventory starterInventory)
            : this(spawnPos, starterInventory, null) { }

        public bool AddWeapon(WeaponId id)
        {
            for (int i = 0; i < _weapons.Count; i++)
                if (_weapons[i].Id == id) return false;
            IWeapon w = WeaponRegistry.Create(id);
            _weapons.Add(w);
            _magByWeapon[id] = w.MagSize;
            return true;
        }

        public void CycleWeapon(int delta)
        {
            if (_weapons.Count <= 1) return;
            ReloadTimer = 0f;
            CancelTimedAction();
            ActiveWeaponIndex = (ActiveWeaponIndex + delta % _weapons.Count + _weapons.Count) % _weapons.Count;
        }

        public IList<IWeapon> Weapons { get { return _weapons; } }

        public bool IsLightActive
        {
            get { return FlashlightOn && BatteryRemaining > 0f && EmpDisabledTimer <= 0f; }
        }

        public bool IsRadarActive
        {
            get { return EmpDisabledTimer <= 0f; }
        }

        public void TakeDamage(DamageInfo damage)
        {
            if (IsDestroyed || InvulnTimer > 0f) return;
            CurrentHp -= damage.Amount;
            HurtFlinchTimer = 0.18f;
            LastDamageSource = DescribeDamageSource(damage);
            if (CurrentHp <= 0f)
            {
                CurrentHp = 0f;
                IsAlive = false;
                CancelTimedAction();
                if (OnDied != null) OnDied();
            }
            else
            {
                InvulnTimer = 0.50f;
                if (OnDamaged != null) OnDamaged(damage);
            }
        }

        private string DescribeDamageSource(DamageInfo damage)
        {
            BaseEnemy enemy = damage.Source as BaseEnemy;
            if (enemy != null) return enemy.DisplayName;
            if (damage.Kind == DamageKind.Acid) return "Кислота Плевуна";
            if (damage.Kind == DamageKind.Spore) return "Споровое облако";
            return "Тварь во мраке";
        }

        public bool StartUseMedkit()
        {
            if (IsUsingItem || CurrentHp >= MaxHp || !RaidInventory.Has(ItemId.Medkit, 1)) return false;
            BeginTimedAction(TimedActionKind.Bandaging, 2.2f, "Перевязка ИПП...");
            return true;
        }

        public bool StartUseGasFilter()
        {
            if (IsUsingItem || FilterRemaining >= MaxFilter * 0.98f || !RaidInventory.Has(ItemId.GasFilter, 1)) return false;
            BeginTimedAction(TimedActionKind.ChangingFilter, 1.8f, "Смена фильтра ГП-7...");
            return true;
        }

        public bool StartUseBattery()
        {
            if (IsUsingItem || BatteryRemaining >= MaxBattery * 0.98f || !RaidInventory.Has(ItemId.Battery, 1)) return false;
            BeginTimedAction(TimedActionKind.ChangingBattery, 1.3f, "Замена батареи КБС...");
            return true;
        }

        // Instant helpers preserved for unit test clarity / emergency
        public bool UseMedkitInstant()
        {
            if (CurrentHp >= MaxHp || !RaidInventory.Remove(ItemId.Medkit, 1)) return false;
            CurrentHp = System.Math.Min(MaxHp, CurrentHp + 45f);
            return true;
        }

        public bool UseGasFilterInstant()
        {
            if (FilterRemaining >= MaxFilter * 0.98f || !RaidInventory.Remove(ItemId.GasFilter, 1)) return false;
            FilterRemaining = MaxFilter;
            return true;
        }

        public bool UseBatteryInstant()
        {
            if (BatteryRemaining >= MaxBattery * 0.98f || !RaidInventory.Remove(ItemId.Battery, 1)) return false;
            BatteryRemaining = MaxBattery;
            return true;
        }

        private void BeginTimedAction(TimedActionKind kind, float duration, string label)
        {
            ReloadTimer = 0f;
            ActiveTimedAction = kind;
            TimedActionTotal = duration;
            TimedActionRemaining = duration;
            TimedActionLabel = label;
        }

        public void CancelTimedAction()
        {
            ActiveTimedAction = TimedActionKind.None;
            TimedActionRemaining = 0f;
            TimedActionTotal = 0f;
            TimedActionLabel = null;
        }

        public void UpdateTimedAction(float dt)
        {
            if (ActiveTimedAction == TimedActionKind.None) return;
            TimedActionRemaining -= dt;
            if (TimedActionRemaining <= 0f)
            {
                TimedActionKind done = ActiveTimedAction;
                CancelTimedAction();
                if (done == TimedActionKind.Bandaging && UseMedkitInstant())
                {
                    if (OnTimedActionCompleted != null) OnTimedActionCompleted("Перевязка завершена (+45 HP)");
                }
                else if (done == TimedActionKind.ChangingFilter && UseGasFilterInstant())
                {
                    if (OnTimedActionCompleted != null) OnTimedActionCompleted("Фильтр ГП-7 заменён (100%)");
                }
                else if (done == TimedActionKind.ChangingBattery && UseBatteryInstant())
                {
                    if (OnTimedActionCompleted != null) OnTimedActionCompleted("Батарея КБС установлена (100%)");
                }
            }
        }

        public bool StartReload()
        {
            if (IsReloading || MagAmmo >= MagSize) return false;
            if (RaidInventory.GetCount(ActiveWeapon.AmmoType) <= 0) return false;
            CancelTimedAction();
            ReloadTimer = ReloadDuration;
            return true;
        }

        public void CompleteReload()
        {
            int needed = MagSize - MagAmmo;
            int available = RaidInventory.GetCount(ActiveWeapon.AmmoType);
            int load = System.Math.Min(needed, available);
            if (load > 0)
            {
                RaidInventory.Remove(ActiveWeapon.AmmoType, load);
                MagAmmo += load;
            }
        }

        public float GetEffectiveSpeed()
        {
            float baseSpeed;
            if (Posture == MovementPosture.Sneak) baseSpeed = 66f;
            else if (Posture == MovementPosture.Sprint && Stamina > 5f && !IsUsingItem) baseSpeed = 162f;
            else baseSpeed = 108f;

            if (IsUsingItem) baseSpeed *= 0.48f; // Slow while bandaging/changing filter!
            if (InWater) baseSpeed *= 0.60f;
            if (AcidSlowTimer > 0f) baseSpeed *= 0.55f;
            if (IsGrabbedByCrawler) baseSpeed *= 0.45f;
            return baseSpeed;
        }
    }
}
