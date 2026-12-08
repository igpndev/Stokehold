using System;
using System.Collections.Generic;

namespace Stokehold
{
    // Купленные пассивки. Чистый C#: магазин добавляет сюда предметы,
    // UI (PassiveBar) слушает Changed, TurnSystem читает Items и EnergyBonus.
    public class PassiveInventory
    {
        private readonly List<ItemData> items = new List<ItemData>();

        public int MaxSlots { get; set; } = 5;

        public event Action Changed;

        public IReadOnlyList<ItemData> Items { get { return items; } }
        public bool IsFull { get { return items.Count >= MaxSlots; } }

        // Суммарный бонус к энергии за ход от всех предметов (ExtraEnergy).
        // TurnSystem читает это каждый ход при выдаче энергии.
        public int EnergyBonus
        {
            get
            {
                int sum = 0;
                foreach (ItemData item in items)
                    if (item != null)
                        foreach (PassiveEntry e in item.Effects)
                            if (e.kind == PassiveKind.ExtraEnergy) sum += e.amount;
                return sum;
            }
        }

        // false, если слотов нет или предмет null.
        public bool TryAdd(ItemData item)
        {
            if (item == null || IsFull) return false;
            items.Add(item);
            if (Changed != null) Changed();
            return true;
        }

        public bool Remove(ItemData item)
        {
            bool removed = items.Remove(item);
            if (removed && Changed != null) Changed();
            return removed;
        }

        // true, если предмет уже куплен (для магазина — не предлагать повторно).
        public bool Contains(ItemData item)
        {
            return items.Contains(item);
        }
    }
}
