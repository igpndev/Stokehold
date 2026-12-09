using System.Collections.Generic;
using UnityEngine;

namespace Stokehold
{
    // Список построек, которые получают карты. Ассет: Assets/Resources/Data/BuildingCatalog.asset.
    // Пока колода не подключена к руке, карты берут постройки из этого списка по кругу.
    [CreateAssetMenu(fileName = "BuildingCatalog", menuName = "Stokehold/Building Catalog")]
    public class BuildingCatalogAsset : ScriptableObject
    {
        [SerializeField] private List<BuildingData> buildings = new List<BuildingData>();

        public IReadOnlyList<BuildingData> Buildings { get { return buildings; } }

        // Загрузить каталог из Resources. Возвращает пустой массив, если ассета нет.
        public static BuildingData[] Load()
        {
            BuildingCatalogAsset asset = Resources.Load<BuildingCatalogAsset>("Data/BuildingCatalog");
            if (asset == null || asset.buildings.Count == 0) return new BuildingData[0];

            var result = new List<BuildingData>(asset.buildings.Count);
            foreach (BuildingData data in asset.buildings)
                if (data != null) result.Add(data);
            return result.ToArray();
        }
    }
}
