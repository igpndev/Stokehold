using System;
using System.Collections.Generic;
using UnityEngine;

namespace Stokehold
{
    // Порядок подсчёта в TurnSystem:
    //  1. BuildingTypeBonus       +N очков каждой сработавшей постройке типа X
    //  (применяется каждый ход к сработавшей постройке)
    //  2. BuildingTypeMultiplier  очки сработавшей постройки типа X умножаются на multiplier
    //  (применяется каждый ход к сработавшей постройке, ПОСЛЕ бонуса)
    //  3. RoundBonus              +N к итогу раунда
    //  (применяется один раз в конце раунда)
    //  4. BonusPerBuildingOfType  +N за каждую постройку типа X на доске
    //  (применяется один раз в конце раунда)
    //  5. BonusPerDistinctType   +N за каждый РАЗНЫЙ тип построек на доске
    //  (применяется один раз в конце раунда)
    //  6. RoundMultiplier         итог раунда умножается на multiplier
    //  (применяется один раз в конце раунда, ПОСЛЕ всех предыдущих)
    //  ExtraEnergy                +N энергии каждый ход (не очки) — учитывается в
    //  PassiveInventory.EnergyBonus и читается TurnSystem-ом в начале хода
    public enum PassiveKind
    {
        BuildingTypeBonus,
        BuildingTypeMultiplier,
        RoundBonus,
        BonusPerBuildingOfType,
        BonusPerDistinctType,
        RoundMultiplier,
        ExtraEnergy
    }

    // Один эффект пассивки. Лежит внутри ItemData, отдельные ассеты не нужны.
    // Поля, не относящиеся к выбранному kind, игнорируются.
    [Serializable]
    public class PassiveEntry
    {
        public PassiveKind kind = PassiveKind.RoundBonus;

        [Tooltip("Для видов с добавкой очков или энергии")]
        public int amount = 1;

        [Tooltip("Для BuildingTypeMultiplier и RoundMultiplier (1.5 = умножить на 1.5)")]
        public float multiplier = 1.5f;

        [Tooltip("Для видов, которые смотрят на тип постройки")]
        public BuildingType targetType;
    }
}
