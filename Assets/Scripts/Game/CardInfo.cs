using UnityEngine;

// Какую постройку поставит эта карта. Назначается фабрикой при раскладке руки;
// до подключения колоды карты получают постройки по кругу из BuildingCatalogAsset.
public class CardInfo : MonoBehaviour
{
    public Stokehold.BuildingData Data;
}
