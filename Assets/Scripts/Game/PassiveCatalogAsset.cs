using System.Collections.Generic;
using UnityEngine;

namespace Stokehold
{
    // Список всех доступных пассивок в игре. Ассет: Assets/Resources/Data/PassiveCatalog.asset.
    // Магазин читает из него список предложений; TurnSystem по клавише "P" (dev-ключ)
    // выдаёт пассивки из этого же каталога для теста до того, как магазин готов.
    [CreateAssetMenu(fileName = "PassiveCatalog", menuName = "Stokehold/Passive Catalog")]
    public class PassiveCatalogAsset : ScriptableObject
    {
        [SerializeField] private List<ItemData> items = new List<ItemData>();

        public IReadOnlyList<ItemData> Items { get { return items; } }

        // Загрузить каталог из Resources. Возвращает пустой массив, если ассета нет.
        public static ItemData[] Load()
        {
            PassiveCatalogAsset asset = Resources.Load<PassiveCatalogAsset>("Data/PassiveCatalog");
            if (asset == null || asset.items.Count == 0) return new ItemData[0];

            var result = new List<ItemData>(asset.items.Count);
            foreach (ItemData item in asset.items)
                if (item != null) result.Add(item);
            return result.ToArray();
        }
    }
}
