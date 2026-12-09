using UnityEngine;
using Stokehold;
using Stokehold.Core;

// Карта колоды, которая ставит постройку: логическая карта (Stokehold.Core.Card)
// плюс данные этой постройки. Живёт в Deck; физическую карту на столе по ней
// создаёт CardFactory.
public class BuildingCard : Card
{
    public BuildingData Data { get; private set; }

    public BuildingCard(BuildingData data)
        : base(data != null && !string.IsNullOrEmpty(data.name) ? data.name : "Building",
               data != null ? data.DisplayName : null)
    {
        Data = data;
    }
}
