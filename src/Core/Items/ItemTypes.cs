using System.Collections.Generic;

namespace SubZeroProtocol.Core.Items
{
    public enum ItemId
    {
        PistolAmmo,
        ShotgunShells,
        RifleAmmo,
        Medkit,
        GasFilter,
        Battery,
        Flare,
        Grenade,
        FuelCanister,
        Planks,
        Scrap,
        Reagent,
        SporeCapsule,
        PunchCard,
        IlyinDisk,
        PlayboyMagazine
    }

    public enum ItemCategory
    {
        Consumable,
        Tactical,
        Resource,
        QuestArtifact
    }

    public class ItemDefinition
    {
        public ItemId Id { get; private set; }
        public string Name { get; private set; }
        public string ShortCode { get; private set; }
        public ItemCategory Category { get; private set; }
        public int CreditValue { get; private set; }
        public int BuyPrice { get; private set; }
        public int BuyPackSize { get; private set; }
        public string Description { get; private set; }

        public ItemDefinition(ItemId id, string name, string shortCode, ItemCategory category, int creditValue, int buyPrice, int buyPackSize, string description)
        {
            Id = id;
            Name = name;
            ShortCode = shortCode;
            Category = category;
            CreditValue = creditValue;
            BuyPrice = buyPrice;
            BuyPackSize = buyPackSize;
            Description = description;
        }
    }

    public class CraftingRecipe
    {
        public string RecipeName { get; private set; }
        public ItemId OutputItem { get; private set; }
        public int OutputAmount { get; private set; }
        public Dictionary<ItemId, int> Ingredients { get; private set; }

        public CraftingRecipe(string recipeName, ItemId outputItem, int outputAmount, Dictionary<ItemId, int> ingredients)
        {
            RecipeName = recipeName;
            OutputItem = outputItem;
            OutputAmount = outputAmount;
            Ingredients = ingredients;
        }
    }

    public static class ItemRegistry
    {
        private static readonly Dictionary<ItemId, ItemDefinition> _defs = new Dictionary<ItemId, ItemDefinition>();
        private static readonly List<CraftingRecipe> _recipes = new List<CraftingRecipe>();

        static ItemRegistry()
        {
            Register(new ItemDefinition(ItemId.PistolAmmo, "Патроны 9x18 (ПМ-М)", "9x18", ItemCategory.Tactical, 6, 20, 8, "Боеприпасы для пистолета ПМ-М."));
            Register(new ItemDefinition(ItemId.ShotgunShells, "Картечь 12к (ТОЗ-194)", "12К", ItemCategory.Tactical, 12, 35, 6, "Дробовые патроны 12 калибра для ТОЗ-194."));
            Register(new ItemDefinition(ItemId.RifleAmmo, "Патроны 5.45 (АКС-74У)", "5.45", ItemCategory.Tactical, 9, 45, 15, "Автоматные патроны 5.45x39 для АКС-74У."));
            Register(new ItemDefinition(ItemId.Medkit, "ИПП / Бинты", "БИНТ", ItemCategory.Consumable, 25, 45, 1, "Перевязка (2.2с): восстанавливает +45 HP."));
            Register(new ItemDefinition(ItemId.GasFilter, "Фильтр ГП-7", "ФЛТР", ItemCategory.Consumable, 30, 50, 1, "Смена фильтра (1.8с): дыхание 100%."));
            Register(new ItemDefinition(ItemId.Battery, "Батарея КБС", "БАТ", ItemCategory.Consumable, 20, 35, 1, "Замена элемента (1.3с): заряд фонаря 100%."));
            Register(new ItemDefinition(ItemId.Flare, "Фальшфейер", "ФАКЛ", ItemCategory.Tactical, 22, 40, 1, "Освещает зону 20с и отпугивает тварей."));
            Register(new ItemDefinition(ItemId.Grenade, "Взрывпакет", "ВЗРВ", ItemCategory.Tactical, 40, 75, 1, "Фугас против брони Штабеля и завалов."));
            Register(new ItemDefinition(ItemId.FuelCanister, "Канистра бензина", "БЕНЗ", ItemCategory.Tactical, 35, 60, 1, "Топливо для грузового лифта."));
            Register(new ItemDefinition(ItemId.Planks, "Доски для баррикад", "ДОСК", ItemCategory.Resource, 12, 22, 2, "Расходник для укрепления дверей [B]. Добываются из деревянных ящиков."));
            Register(new ItemDefinition(ItemId.Scrap, "Металлолом", "ЛОМ", ItemCategory.Resource, 10, 0, 1, "Сырьё для верстака."));
            Register(new ItemDefinition(ItemId.Reagent, "Химреагент", "ХИМ", ItemCategory.Resource, 18, 0, 1, "Реактивы вивария для крафта расходников."));
            Register(new ItemDefinition(ItemId.SporeCapsule, "Споровая капсула", "КАПС", ItemCategory.QuestArtifact, 140, 0, 1, "Образец Myco-Sapiens для заказчиков."));
            Register(new ItemDefinition(ItemId.PunchCard, "Перфокарта АСУ", "ПЕРФ", ItemCategory.QuestArtifact, 95, 0, 1, "Архив телеметрии аварии 1993 года."));
            Register(new ItemDefinition(ItemId.IlyinDisk, "Диск проф. Ильина", "ДИСК", ItemCategory.QuestArtifact, 260, 0, 1, "Секретный отчёт «Разрыв оболочки»."));
            Register(new ItemDefinition(ItemId.PlayboyMagazine, "Журнал «Playboy» (1992)", "ПЛБЙ", ItemCategory.QuestArtifact, 190, 0, 1, "Редкий коллекционный трофей ликвидаторов."));

            _recipes.Add(new CraftingRecipe("ИПП / Бинты x1", ItemId.Medkit, 1,
                new Dictionary<ItemId, int> { { ItemId.Reagent, 1 }, { ItemId.Scrap, 1 } }));
            _recipes.Add(new CraftingRecipe("Фильтр ГП-7 x1", ItemId.GasFilter, 1,
                new Dictionary<ItemId, int> { { ItemId.Reagent, 2 }, { ItemId.Scrap, 1 } }));
            _recipes.Add(new CraftingRecipe("Фальшфейер x2", ItemId.Flare, 2,
                new Dictionary<ItemId, int> { { ItemId.Reagent, 1 }, { ItemId.Scrap, 1 } }));
            _recipes.Add(new CraftingRecipe("Взрывпакет x1", ItemId.Grenade, 1,
                new Dictionary<ItemId, int> { { ItemId.Reagent, 2 }, { ItemId.Scrap, 2 } }));
            _recipes.Add(new CraftingRecipe("Патроны 9x18 x8", ItemId.PistolAmmo, 8,
                new Dictionary<ItemId, int> { { ItemId.Scrap, 2 } }));
            _recipes.Add(new CraftingRecipe("Картечь 12к x6", ItemId.ShotgunShells, 6,
                new Dictionary<ItemId, int> { { ItemId.Scrap, 2 }, { ItemId.Reagent, 1 } }));
            _recipes.Add(new CraftingRecipe("Патроны 5.45 x15", ItemId.RifleAmmo, 15,
                new Dictionary<ItemId, int> { { ItemId.Scrap, 3 }, { ItemId.Reagent, 1 } }));
            _recipes.Add(new CraftingRecipe("Батарея КБС x1", ItemId.Battery, 1,
                new Dictionary<ItemId, int> { { ItemId.Scrap, 1 }, { ItemId.Reagent, 1 } }));
        }

        private static void Register(ItemDefinition def)
        {
            _defs[def.Id] = def;
        }

        public static ItemDefinition Get(ItemId id)
        {
            return _defs[id];
        }

        public static IList<ItemDefinition> AllDefinitions
        {
            get { return new List<ItemDefinition>(_defs.Values); }
        }

        public static IList<CraftingRecipe> Recipes
        {
            get { return _recipes; }
        }
    }
}
