using System.Collections.Generic;
using UnityEngine;

namespace Stokehold
{
    // Предмет с пассивным эффектом: куплен один раз и работает до конца забега.
    // Создаётся как ScriptableObject: Assets/Create → Stokehold → Item, либо
    // сгенерён меню-скриптом StakeholdAssetBuilder (5 готовых пассивок).
    [CreateAssetMenu(fileName = "Item_", menuName = "Stokehold/Item")]
    public class ItemData : ScriptableObject
    {
        [SerializeField] private string displayName;
        [SerializeField, TextArea] private string description;
        [SerializeField] private Sprite icon;
        [SerializeField, Min(0)] private int price = 5;
        [SerializeField] private List<PassiveEntry> effects = new List<PassiveEntry>();

        public string DisplayName => displayName;
        public string Description => description;
        public Sprite Icon => icon;
        public int Price => price;
        public IReadOnlyList<PassiveEntry> Effects => effects;
    }
}
