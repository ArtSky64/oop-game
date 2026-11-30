using System;
using System.Collections.Generic;

namespace SubZeroProtocol.Core.Items
{
    public class Inventory
    {
        private readonly Dictionary<ItemId, int> _items = new Dictionary<ItemId, int>();

        public int GetCount(ItemId id)
        {
            int count;
            return _items.TryGetValue(id, out count) ? count : 0;
        }

        public bool Has(ItemId id, int amount)
        {
            return GetCount(id) >= amount;
        }

        public void Add(ItemId id, int amount)
        {
            if (amount <= 0) return;
            _items[id] = GetCount(id) + amount;
        }

        public bool Remove(ItemId id, int amount)
        {
            if (amount <= 0) return true;
            int current = GetCount(id);
            if (current < amount) return false;
            int next = current - amount;
            if (next == 0)
                _items.Remove(id);
            else
                _items[id] = next;
            return true;
        }

        public void Clear()
        {
            _items.Clear();
        }

        public Dictionary<ItemId, int> Snapshot()
        {
            return new Dictionary<ItemId, int>(_items);
        }

        public int CalculateTotalCreditValue()
        {
            int total = 0;
            foreach (KeyValuePair<ItemId, int> kv in _items)
            {
                total += ItemRegistry.Get(kv.Key).CreditValue * kv.Value;
            }
            return total;
        }

        public int CountQuestArtifacts()
        {
            int total = 0;
            foreach (KeyValuePair<ItemId, int> kv in _items)
            {
                if (ItemRegistry.Get(kv.Key).Category == ItemCategory.QuestArtifact)
                    total += kv.Value;
            }
            return total;
        }

        public void TransferAllTo(Inventory target)
        {
            if (target == null) return;
            foreach (KeyValuePair<ItemId, int> kv in _items)
            {
                target.Add(kv.Key, kv.Value);
            }
            _items.Clear();
        }
    }

    public static class CraftingService
    {
        public static bool CanCraft(Inventory inv, CraftingRecipe recipe)
        {
            if (inv == null || recipe == null) return false;
            foreach (KeyValuePair<ItemId, int> ing in recipe.Ingredients)
            {
                if (!inv.Has(ing.Key, ing.Value))
                    return false;
            }
            return true;
        }

        public static bool TryCraft(Inventory inv, CraftingRecipe recipe)
        {
            if (!CanCraft(inv, recipe)) return false;
            foreach (KeyValuePair<ItemId, int> ing in recipe.Ingredients)
            {
                inv.Remove(ing.Key, ing.Value);
            }
            inv.Add(recipe.OutputItem, recipe.OutputAmount);
            return true;
        }
    }
}
