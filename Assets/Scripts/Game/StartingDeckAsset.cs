using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stokehold
{
    // Стартовая колода партии: какие постройки и по сколько копий. Отдельный ассет
    // (как BuildingCatalog и PassiveCatalog): Assets/Resources/Data/StartingDeck.asset.
    // Каталог остаётся списком ВСЕХ построек (его читает магазин), а здесь только то,
    // с чем игрок начинает. В самих зданиях никаких флажков не нужно.
    [CreateAssetMenu(fileName = "StartingDeck", menuName = "Stokehold/Starting Deck")]
    public class StartingDeckAsset : ScriptableObject
    {
        [Serializable]
        public class Entry
        {
            public BuildingData building;
            [Min(1)] public int copies = 1;
        }

        [SerializeField] private List<Entry> entries = new List<Entry>();

        public IReadOnlyList<Entry> Entries { get { return entries; } }

        // Загрузить из Resources. Пустой массив, если ассета нет или он пуст.
        public static Entry[] Load()
        {
            var asset = Resources.Load<StartingDeckAsset>("Data/StartingDeck");
            if (asset == null || asset.entries.Count == 0) return new Entry[0];

            var result = new List<Entry>(asset.entries.Count);
            foreach (Entry e in asset.entries)
                if (e != null && e.building != null && e.copies > 0) result.Add(e);
            return result.ToArray();
        }
    }
}
