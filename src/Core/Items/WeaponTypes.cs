namespace SubZeroProtocol.Core.Items
{
    public enum WeaponId
    {
        Pistol = 0,
        Shotgun = 1,
        Rifle = 2
    }

    /// <summary>
    /// Strategy / Polymorphism contract for switchable firearms with dedicated caliber ammo types.
    /// </summary>
    public interface IWeapon
    {
        WeaponId Id { get; }
        ItemId AmmoType { get; }
        string Name { get; }
        string ShortName { get; }
        int MagSize { get; }
        int Pellets { get; }
        float SpreadRad { get; }
        float DamagePerPellet { get; }
        float FireCooldown { get; }
        float ReloadDuration { get; }
        float ProjectileSpeed { get; }
        float NoiseRadius { get; }
        int BuyPrice { get; }
    }

    public class PistolWeapon : IWeapon
    {
        public WeaponId Id { get { return WeaponId.Pistol; } }
        public ItemId AmmoType { get { return ItemId.PistolAmmo; } }
        public string Name { get { return "ПМ-М (9x18)"; } }
        public string ShortName { get { return "ПМ-М"; } }
        public int MagSize { get { return 8; } }
        public int Pellets { get { return 1; } }
        public float SpreadRad { get { return 0.03f; } }
        public float DamagePerPellet { get { return 28f; } }
        public float FireCooldown { get { return 0.20f; } }
        public float ReloadDuration { get { return 0.90f; } }
        public float ProjectileSpeed { get { return 840f; } }
        public float NoiseRadius { get { return 460f; } }
        public int BuyPrice { get { return 0; } }
    }

    public class ShotgunWeapon : IWeapon
    {
        public WeaponId Id { get { return WeaponId.Shotgun; } }
        public ItemId AmmoType { get { return ItemId.ShotgunShells; } }
        public string Name { get { return "ТОЗ-194 (12к)"; } }
        public string ShortName { get { return "ТОЗ-194"; } }
        public int MagSize { get { return 6; } }
        public int Pellets { get { return 5; } }
        public float SpreadRad { get { return 0.24f; } }
        public float DamagePerPellet { get { return 18f; } }
        public float FireCooldown { get { return 0.58f; } }
        public float ReloadDuration { get { return 1.35f; } }
        public float ProjectileSpeed { get { return 760f; } }
        public float NoiseRadius { get { return 640f; } }
        public int BuyPrice { get { return 160; } }
    }

    public class RifleWeapon : IWeapon
    {
        public WeaponId Id { get { return WeaponId.Rifle; } }
        public ItemId AmmoType { get { return ItemId.RifleAmmo; } }
        public string Name { get { return "АКС-74У (5.45)"; } }
        public string ShortName { get { return "АКС-74У"; } }
        public int MagSize { get { return 24; } }
        public int Pellets { get { return 1; } }
        public float SpreadRad { get { return 0.065f; } }
        public float DamagePerPellet { get { return 25f; } }
        public float FireCooldown { get { return 0.11f; } }
        public float ReloadDuration { get { return 1.25f; } }
        public float ProjectileSpeed { get { return 920f; } }
        public float NoiseRadius { get { return 560f; } }
        public int BuyPrice { get { return 220; } }
    }

    public static class WeaponRegistry
    {
        public static IWeapon Create(WeaponId id)
        {
            if (id == WeaponId.Shotgun) return new ShotgunWeapon();
            if (id == WeaponId.Rifle) return new RifleWeapon();
            return new PistolWeapon();
        }
    }
}
