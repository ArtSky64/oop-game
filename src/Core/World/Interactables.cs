using System;
using System.Collections.Generic;
using SubZeroProtocol.Core.Interfaces;
using SubZeroProtocol.Core.Items;
using SubZeroProtocol.Core.Math;

namespace SubZeroProtocol.Core.World
{
    public class DoorInteractable : IInteractable, IDamageable
    {
        public int TileX { get; private set; }
        public int TileY { get; private set; }
        public bool IsHorizontal { get; private set; }
        public Vec2 Position { get; private set; }
        public float InteractionRadius { get { return 58f; } }

        public bool IsOpen { get; private set; }
        public bool IsBarricaded { get; private set; }
        public bool IsSecurityLocked { get; set; }
        public float CurrentHp { get; private set; }
        public float MaxHp { get; private set; }
        public bool IsDestroyed { get { return CurrentHp <= 0f; } }
        public DoorInteractable PartnerDoor { get; set; }

        public Action<DoorInteractable> OnOpenedOrClosed;
        public Action<DoorInteractable> OnBarricaded;
        public Action<DoorInteractable> OnBroken;

        public DoorInteractable(int tileX, int tileY, bool isHorizontal, float baseHp)
        {
            TileX = tileX;
            TileY = tileY;
            IsHorizontal = isHorizontal;
            Position = new Vec2((tileX + 0.5f) * FloorMap.TileSize, (tileY + 0.5f) * FloorMap.TileSize);
            MaxHp = baseHp;
            CurrentHp = baseHp;
            IsOpen = false;
            IsBarricaded = false;
        }

        public bool OccupiesTile(int tx, int ty)
        {
            return tx == TileX && ty == TileY;
        }

        public string PromptText
        {
            get
            {
                if (IsDestroyed) return "";
                if (IsSecurityLocked) return "ГЕРМОДВЕРЬ ЗАБЛОКИРОВАНА (Включите щиток или взорвите [G])";
                if (IsOpen) return "[E] Закрыть дверь";
                if (IsBarricaded) return string.Format("[E] Снять засов ({0}/{1} HP)", (int)CurrentHp, (int)MaxHp);
                return "[E] Открыть дверь | [B] Забаррикадировать";
            }
        }

        public bool CanInteract(object actor)
        {
            return !IsDestroyed;
        }

        public void UnlockSecurityDoor()
        {
            IsSecurityLocked = false;
            if (PartnerDoor != null) PartnerDoor.IsSecurityLocked = false;
        }

        public void Interact(object actor)
        {
            if (IsDestroyed || IsSecurityLocked) return;
            if (IsBarricaded)
            {
                IsBarricaded = false;
                if (PartnerDoor != null && !PartnerDoor.IsDestroyed) PartnerDoor.IsBarricaded = false;
                return;
            }
            IsOpen = !IsOpen;
            if (PartnerDoor != null && !PartnerDoor.IsDestroyed && !PartnerDoor.IsBarricaded && !PartnerDoor.IsSecurityLocked)
                PartnerDoor.IsOpen = IsOpen;
            if (OnOpenedOrClosed != null) OnOpenedOrClosed(this);
        }

        public bool TryBarricade(bool extraScrapStrength)
        {
            if (IsDestroyed || IsSecurityLocked) return false;
            ApplyBarricadeState(extraScrapStrength);
            if (PartnerDoor != null && !PartnerDoor.IsDestroyed)
                PartnerDoor.ApplyBarricadeState(extraScrapStrength);
            if (OnBarricaded != null) OnBarricaded(this);
            return true;
        }

        private void ApplyBarricadeState(bool extraScrapStrength)
        {
            if (IsOpen) IsOpen = false;
            IsBarricaded = true;
            float bonus = extraScrapStrength ? 120f : 65f;
            MaxHp = System.Math.Max(MaxHp, 90f + bonus);
            CurrentHp = MaxHp;
        }

        public void TakeDamage(DamageInfo damage)
        {
            if (IsDestroyed || IsOpen) return;
            if (IsSecurityLocked && damage.Kind != DamageKind.Explosive) return;
            float mult = damage.Kind == DamageKind.Explosive ? 2.5f : 1.0f;
            CurrentHp -= damage.Amount * mult;
            if (CurrentHp <= 0f)
            {
                CurrentHp = 0f;
                IsOpen = true;
                IsBarricaded = false;
                IsSecurityLocked = false;
                if (OnBroken != null) OnBroken(this);
            }
        }
    }

    /// <summary>
    /// Physical loose item lying on floors/tables (replaces generic lootbox spam).
    /// </summary>
    public class GroundItemInteractable : IInteractable
    {
        public Vec2 Position { get; private set; }
        public float InteractionRadius { get { return 48f; } }
        public ItemId Item { get; private set; }
        public int Amount { get; private set; }
        public WeaponId? WeaponGrant { get; private set; }
        public bool IsPickedUp { get; private set; }

        public Action<GroundItemInteractable, object> OnPickedUp;

        public GroundItemInteractable(Vec2 pos, ItemId item, int amount, WeaponId? weaponGrant)
        {
            Position = pos;
            Item = item;
            Amount = amount;
            WeaponGrant = weaponGrant;
            IsPickedUp = false;
        }

        public string PromptText
        {
            get
            {
                if (IsPickedUp) return "";
                if (WeaponGrant.HasValue)
                    return string.Format("[E] Подобрать оружие: {0}", WeaponRegistry.Create(WeaponGrant.Value).Name);
                return string.Format("[E] Подобрать: {0} x{1}", ItemRegistry.Get(Item).Name, Amount);
            }
        }

        public bool CanInteract(object actor) { return !IsPickedUp; }

        public void Interact(object actor)
        {
            if (IsPickedUp) return;
            IsPickedUp = true;
            if (OnPickedUp != null) OnPickedUp(this, actor);
        }
    }

    public class LootCrateInteractable : IInteractable
    {
        public Vec2 Position { get; private set; }
        public float InteractionRadius { get { return 54f; } }
        public string Label { get; private set; }
        public bool IsLooted { get; private set; }
        public bool RequiresUnlock { get; private set; }
        public float UnlockProgress { get; set; }
        public Dictionary<ItemId, int> Contents { get; private set; }

        public Action<LootCrateInteractable, object> OnLooted;

        public LootCrateInteractable(Vec2 pos, string label, bool requiresUnlock, Dictionary<ItemId, int> contents)
        {
            Position = pos;
            Label = label;
            RequiresUnlock = requiresUnlock;
            Contents = contents;
            IsLooted = false;
        }

        public string PromptText
        {
            get
            {
                if (IsLooted) return "";
                if (RequiresUnlock) return string.Format("[E] Взломать {0} ({1}%)", Label, (int)(UnlockProgress * 100f));
                return string.Format("[E] Обыскать {0}", Label);
            }
        }

        public bool CanInteract(object actor) { return !IsLooted; }

        public void Interact(object actor)
        {
            if (IsLooted) return;
            if (RequiresUnlock && UnlockProgress < 1.0f)
            {
                UnlockProgress += 0.35f;
                if (OnCrackingNoise != null) OnCrackingNoise(this);
                if (UnlockProgress < 1.0f) return;
            }
            IsLooted = true;
            if (OnLooted != null) OnLooted(this, actor);
        }

        public Action<LootCrateInteractable> OnCrackingNoise;
    }

    /// <summary>
    /// Breakable wooden shipping box (IDamageable + IInteractable):
    /// smashable via melee [V] or gunfire; drops Planks for door barricading + 1 small single-type item.
    /// </summary>
    public class WoodenBoxInteractable : IInteractable, IDamageable
    {
        public Vec2 Position { get; private set; }
        public float InteractionRadius { get { return 52f; } }
        public float CurrentHp { get; private set; }
        public float MaxHp { get { return 35f; } }
        public bool IsDestroyed { get { return CurrentHp <= 0f; } }

        public bool DropsPlanks { get; set; }
        public int PlankCount { get; set; }
        public ItemId? SingleDropItem { get; set; }
        public int SingleDropAmount { get; set; }

        public Action<WoodenBoxInteractable> OnBroken;

        public WoodenBoxInteractable(Vec2 pos, bool dropsPlanks, int plankCount, ItemId? singleItem, int singleAmount)
        {
            Position = pos;
            CurrentHp = MaxHp;
            DropsPlanks = dropsPlanks;
            PlankCount = plankCount;
            SingleDropItem = singleItem;
            SingleDropAmount = singleAmount;
        }

        public string PromptText
        {
            get { return IsDestroyed ? "" : string.Format("[V / E] Сломать деревянный ящик ({0} HP)", (int)CurrentHp); }
        }

        public bool CanInteract(object actor) { return !IsDestroyed; }

        public void Interact(object actor)
        {
            TakeDamage(new DamageInfo(18f, DamageKind.Melee, Vec2.Zero, actor));
        }

        public void TakeDamage(DamageInfo damage)
        {
            if (IsDestroyed) return;
            CurrentHp -= damage.Amount;
            if (CurrentHp <= 0f)
            {
                CurrentHp = 0f;
                if (OnBroken != null) OnBroken(this);
            }
        }
    }

    public class GasValveInteractable : IInteractable
    {
        public Vec2 Position { get; private set; }
        public float InteractionRadius { get { return 56f; } }
        public RoomInfo TargetRoom { get; private set; }
        public float TurnProgress { get; private set; }
        public bool IsClosed { get; private set; }

        public Action<GasValveInteractable> OnGasCleared;

        public GasValveInteractable(Vec2 pos, RoomInfo targetRoom)
        {
            Position = pos;
            TargetRoom = targetRoom;
            IsClosed = false;
            TurnProgress = 0f;
        }

        public string PromptText
        {
            get
            {
                if (IsClosed) return "Вентиль перекрыт";
                return string.Format("[E] Перекрыть утечку хлора ({0}%)", (int)(TurnProgress * 100f));
            }
        }

        public bool CanInteract(object actor) { return !IsClosed; }

        public void Interact(object actor)
        {
            if (IsClosed) return;
            TurnProgress += 0.50f;
            if (TurnProgress >= 1.0f)
            {
                TurnProgress = 1.0f;
                IsClosed = true;
                TargetRoom.HazardCleared = true;
                if (OnGasCleared != null) OnGasCleared(this);
            }
        }
    }

    public class BreakerSwitchInteractable : IInteractable
    {
        public Vec2 Position { get; private set; }
        public float InteractionRadius { get { return 56f; } }
        public bool IsActivated { get; private set; }
        public Action<BreakerSwitchInteractable> OnActivated;

        public BreakerSwitchInteractable(Vec2 pos)
        {
            Position = pos;
        }

        public string PromptText
        {
            get { return IsActivated ? "Питание сектора подано" : "[E] Включить рубильник (снять гермозамки)"; }
        }

        public bool CanInteract(object actor) { return !IsActivated; }

        public void Interact(object actor)
        {
            if (IsActivated) return;
            IsActivated = true;
            if (OnActivated != null) OnActivated(this);
        }
    }

    public enum HubStationKind
    {
        StashAndLoadout,
        Workbench,
        ArmoryShop,
        ArchiveAndGuide,
        ElevatorDescend
    }

    public class HubStationInteractable : IInteractable
    {
        public Vec2 Position { get; private set; }
        public float InteractionRadius { get { return 64f; } }
        public HubStationKind StationKind { get; private set; }
        public string Label { get; private set; }
        public Action<HubStationKind> OnUsed;

        public HubStationInteractable(Vec2 pos, HubStationKind kind, string label)
        {
            Position = pos;
            StationKind = kind;
            Label = label;
        }

        public string PromptText { get { return "[E] " + Label; } }
        public bool CanInteract(object actor) { return true; }
        public void Interact(object actor)
        {
            if (OnUsed != null) OnUsed(StationKind);
        }
    }

    public class ElevatorConsoleInteractable : IInteractable
    {
        public Vec2 Position { get; private set; }
        public float InteractionRadius { get { return 64f; } }
        public int FloorNumber { get; private set; }
        public bool ExtractionActive { get; set; }
        public bool ExtractionReady { get; set; }

        public Action<int, bool> OnElevatorAction;

        public ElevatorConsoleInteractable(Vec2 pos, int floorNumber)
        {
            Position = pos;
            FloorNumber = floorNumber;
        }

        public string PromptText
        {
            get
            {
                if (FloorNumber == 1)
                {
                    if (ExtractionReady) return "ШЛЮЗ ОТКРЫТ! Встаньте на платформу или жмите [E]!";
                    if (ExtractionActive) return "Подъёмник идёт! Держите периметр!";
                    return "[E] Вызвать шлюз эвакуации | [Z] Спуститься на Этаж 2";
                }
                if (FloorNumber == 2)
                    return "[E] Подняться на Этаж 1 | [Z] Спуститься на Этаж 3";
                return "[E] Подняться на Этаж 2 (лифт)";
            }
        }

        public bool CanInteract(object actor) { return !ExtractionActive; }

        public void Interact(object actor)
        {
            if (OnElevatorAction != null)
            {
                if (FloorNumber == 1) OnElevatorAction(0, true);
                else OnElevatorAction(-1, false);
            }
        }

        public void Descend()
        {
            if (FloorNumber < 3 && OnElevatorAction != null)
                OnElevatorAction(1, false);
        }
    }
}
