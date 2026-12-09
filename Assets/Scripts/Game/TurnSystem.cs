using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Stokehold;
using Stokehold.Core;

// Ходы, раунды, колода и подсчёт очков. В конце каждого хода постройки на доске
// срабатывают — если подошёл их кулдаун, меряемый в ходах — и приносят очки,
// после чего рука добирается до полного размера. Раунд — 7 ходов; ход
// заканчивается по Space, энергия восстанавливается в начале каждого хода.
// Соседей постройки собирает BoardGrid. Рядом с этим компонентом живёт
// небольшой текстовый индикатор "раунд / ход / энергия / очки / квота / золото".
//
// Пассивки (ветка igpndev) наслаиваются поверх очков построек:
//   • BuildingTypeBonus и BuildingTypeMultiplier — каждый ход к сработавшей
//     постройке указанного типа (бонус — добавка, множитель — поверх);
//   • RoundBonus, BonusPerBuildingOfType, BonusPerDistinctType, RoundMultiplier
//     — один раз в конце раунда, поверх очков за все ходы раунда;
//   • ExtraEnergy — прибавка к энергии каждого хода, читается из
//     PassiveInventory.EnergyBonus (хранится отдельно, не в Effects-цикле).
//
// Золото (магазин — ShopUI): в конце раунда +GoldPerRound и ещё по 1 за каждые
// PointsPerGold очков, набранных за раунд. Покупки: TryBuyBuilding — копия карты
// в сброс колоды, TryBuyPassive — предмет в слот инвентаря.
//
// Квоты и финал (commit "quotas"): после каждого раунда проверяется, набраны ли
// требуемые очки за этот раунд. Не набрал → QuotaFailed, игра заканчивается.
// Прожил все MaxRounds раундов с квотами → GameWon. После окончания партии
// ходы больше не срабатывают (gameOver = true). Состояние читают подписчики
// (GameOverUI), которые сами показывают панель и кнопку "Начать заново".
//
// Dev-читы: "P" — бесплатная пассивка из каталога, "G" — +CheatGold золота.
public class TurnSystem : MonoBehaviour
{
    private const int BaseEnergyPerTurn = 3; // базовая энергия (карт) на ход
    private const int TurnsPerRound = 7;    // ходов в одном раунде
    private const int CopiesPerBuilding = 2; // сколько копий каждой постройки в стартовой колоде
    private const int DefaultHandSize = 4;  // рука по умолчанию для старых перегрузок Setup
    private const int GoldPerRound = 6;     // золото за завершённый раунд
    private const int PointsPerGold = 10;   // каждые столько очков за раунд приносят ещё 1 золото
    private const int CheatGold = 10;       // сколько золота выдаёт dev-ключ "G"

    // Квоты по раундам: на каждом раунде нужно набрать минимум столько очков
    // ЗА РАУНД (не за партию). Небольшие, чтобы команда могла проверить математику:
    // 1-й раунд — 5 (минимум, чтобы научиться), 2-й — 12, ..., 5-й — 50.
    // После 5-го раунда — победа, независимо от очков (но 5-я квота должна быть).
    private static readonly int[] RoundQuotas = { 5, 12, 22, 35, 50 };
    private const int MaxRounds = 5;

    /// <summary>Рука дополнилась: добрана пачка карт (начало партии или хода).</summary>
    public event Action<IReadOnlyList<Card>> CardsDrawn;

    /// <summary>Раунд завершён, золото за него начислено и начат новый ход.</summary>
    public event Action RoundEnded;

    /// <summary>Раунд не прошёл по квоте. Партия окончена поражением.
    /// Параметр — номер раунда (1-индексация), который не пройден.</summary>
    public event Action<int> QuotaFailed;

    /// <summary>Пройдены все раунды. Параметр — число раундов, итоговый счёт.</summary>
    public event Action<int, int> GameWon;

    private BoardGrid grid;
    private Deck deck;
    private PassiveInventory passives; // может быть null — пассивок нет, всё работает как раньше
    private int handSize;         // сколько карт держим в руке
    private int turnsTaken;       // завершённых ходов в текущем раунде
    private int totalTurns;       // завершённых ходов за всю партию — по ним считается кулдаун построек
    private int roundsCompleted; // завершённых раундов
    private int score;            // очки за всю партию (постройки + пассивки)
    private int scoreThisRound;   // очки, набранные в текущем раунде (для RoundMultiplier)
    private int gold;             // золото: награда за раунды, тратится в магазине
    private int energyLeft;
    private bool gameOver;        // true после QuotaFailed или GameWon — ходы больше не срабатывают
    private Text label;

    public int Score { get { return score; } }

    /// <summary>Золото игрока: начисляется за раунды, тратится в магазине.</summary>
    public int Gold { get { return gold; } }

    /// <summary>Колода партии: добор, рука, сброс.</summary>
    public Deck Cards { get { return deck; } }

    /// <summary>Сколько раундов пройдено (0 в начале, MaxRounds в конце).</summary>
    public int RoundsCompleted { get { return roundsCompleted; } }

    /// <summary>Очки, набранные в текущем раунде (для UI прогресса по квоте).</summary>
    public int ScoreThisRound { get { return scoreThisRound; } }

    /// <summary>Квота текущего раунда. Если текущий раунд — последний, всё равно его квота.</summary>
    public int CurrentQuota
    {
        get
        {
            int idx = Mathf.Min(roundsCompleted, RoundQuotas.Length - 1);
            return RoundQuotas[idx];
        }
    }

    /// <summary>Всего раундов в партии (для UI).</summary>
    public int TotalRounds { get { return MaxRounds; } }

    /// <summary>Партия окончена (победа или поражение). Ходы игнорируются.</summary>
    public bool IsGameOver { get { return gameOver; } }

    // Сколько энергии выдаётся в начале хода: базовая + бонус от пассивок.
    // Читается каждый ход заново — если пассивку купили посреди раунда, бонус
    // включится со следующего хода.
    private int EnergyPerTurn => BaseEnergyPerTurn + (passives != null ? passives.EnergyBonus : 0);

    // Старые сигнатуры — для совместимости: рука по умолчанию DefaultHandSize карт.
    public void Setup(BoardGrid boardGrid) => Setup(boardGrid, DefaultHandSize, null);

    public void Setup(BoardGrid boardGrid, PassiveInventory passiveInventory) => Setup(boardGrid, DefaultHandSize, passiveInventory);

    // Основная сигнатура: сетка + размер руки + инвентарь пассивок (можно null).
    // handSize — сколько карт держим в руке; совпадает с числом клеток руки у CardSpawner.
    public void Setup(BoardGrid boardGrid, int handSize, PassiveInventory passiveInventory)
    {
        grid = boardGrid;
        passives = passiveInventory;
        this.handSize = Mathf.Max(1, handSize);
        energyLeft = EnergyPerTurn;

        // колода перемешивается; сид случайный, чтобы каждая партия была другой
        deck = new Deck(BuildStartingDeck(), Guid.NewGuid().GetHashCode());
        deck.HandLimit = this.handSize;
        deck.Shuffle();
        if (deck.TotalCards == 0)
            Debug.LogWarning("TurnSystem: каталог построек пуст (Resources/Data/BuildingCatalog) — колода пустая, карт в руке не будет.");

        CreateLabel();
        Refresh();
    }

    // Начало партии: первая рука.
    public void Begin()
    {
        DrawToFullHand();
    }

    // Сыграть карту. Проверяет энергию; если хватает — списывает её и отправляет
    // карту в сброс. false — энергии не хватило, карта остаётся в руке.
    public bool TryPlay(Card card, BuildingData data)
    {
        if (gameOver) return false;
        int cost = data != null ? data.EnergyCost : 0;
        if (cost > energyLeft) return false;

        energyLeft -= cost;
        if (card != null) deck.DiscardFromHand(card);
        Refresh();
        return true;
    }

    // Покупка в магазине. Золото списывается, копия карты уходит в сброс колоды —
    // в руку она придёт, когда сброс перетасуют обратно в добор.
    // false — не хватило золота, золото не тронуто.
    public bool TryBuyBuilding(BuildingData data)
    {
        if (gameOver) return false;
        if (data == null || gold < data.Price) return false;

        gold -= data.Price;
        deck.Discard(new BuildingCard(data));
        Debug.Log($"Магазин: куплена постройка «{data.DisplayName}» за {data.Price} золота, карта в сбросе. Осталось {gold}.");
        Refresh();
        return true;
    }

    // Покупка пассивки: занимает слот инвентаря и действует до конца партии.
    // false — не хватило золота, нет свободного слота или такая пассивка уже куплена.
    public bool TryBuyPassive(ItemData item)
    {
        if (gameOver) return false;
        if (item == null || passives == null || gold < item.Price) return false;
        if (passives.Contains(item) || passives.IsFull) return false;

        gold -= item.Price;
        passives.TryAdd(item); // инвентарь сообщит подписчикам (Changed) — золото уже списано
        Debug.Log($"Магазин: куплена пассивка «{item.DisplayName}» за {item.Price} золота. Осталось {gold}.");
        Refresh();
        return true;
    }

    // Сколько копий постройки во ВСЕЙ колоде (добор + рука + сброс) — для магазина.
    public int CountCopies(BuildingData data)
    {
        int count = 0;
        CountCopies(deck.DrawPile, data, ref count);
        CountCopies(deck.Hand, data, ref count);
        CountCopies(deck.DiscardPile, data, ref count);
        return count;
    }

    // Сколько копий постройки прямо сейчас в стопке добора — рука и сброс не считаются.
    // Уменьшается при каждом доборе, растёт при перетасовке сброса обратно в добор.
    public int CountInDrawPile(BuildingData data)
    {
        int count = 0;
        CountCopies(deck.DrawPile, data, ref count);
        return count;
    }

    private static void CountCopies(IReadOnlyList<Card> pile, BuildingData data, ref int count)
    {
        foreach (Card card in pile)
        {
            var building = card as BuildingCard;
            if (building != null && building.Data == data) count++;
        }
    }

    private void Update()
    {
        if (Keyboard.current == null) return;

        if (Keyboard.current.spaceKey.wasPressedThisFrame)
            EndTurn();

        // Dev-читы для проверки (перед сдачей удалить):
        //   "P" — выдать пассивку из каталога бесплатно, в инвентарь как из магазина;
        //   "G" — добавить золото, чтобы проверять магазин без отыгрыша раунда.
        if (Keyboard.current.pKey.wasPressedThisFrame && passives != null && !passives.IsFull)
        {
            ItemData[] catalog = PassiveCatalogAsset.Load();
            if (catalog.Length > 0)
            {
                ItemData pick = null;
                foreach (ItemData it in catalog)
                    if (it != null && !passives.Contains(it)) { pick = it; break; }
                if (pick == null) pick = catalog[0]; // все уже выданы — повторяем первую
                if (passives.TryAdd(pick))
                    Debug.Log($"[dev] Выдана пассивка: {pick.DisplayName}");
            }
        }

        if (Keyboard.current.gKey.wasPressedThisFrame)
        {
            gold += CheatGold;
            Debug.Log($"[dev] +{CheatGold} золота, всего {gold}.");
            Refresh();
        }
    }

    // Конец хода: постройки приносят очки (с per-turn пассивками), затем энергия
    // восстанавливается и рука добирается. Седьмой ход закрывает раунд — к очкам
    // за ходы добавляются пассивки на весь раунд (RoundBonus, BonusPerBuildingOfType,
    // BonusPerDistinctType, RoundMultiplier), начисляется золото, проверяется квота.
    private void EndTurn()
    {
        if (gameOver) return;
        if (grid == null) return;

        int gainedThisTurn = TriggerBuildings();
        score += gainedThisTurn;
        scoreThisRound += gainedThisTurn;

        turnsTaken++;
        totalTurns++;
        bool roundEnded = turnsTaken >= TurnsPerRound;
        if (roundEnded)
        {
            int roundPassiveBonus = ApplyRoundPassives();
            score += roundPassiveBonus;
            scoreThisRound += roundPassiveBonus;

            // Золото за раунд: фиксированная часть плюс надбавка за очки, набранные за раунд
            int roundGold = GoldPerRound + Mathf.Max(0, scoreThisRound) / PointsPerGold;
            Debug.Log($"Раунд {roundsCompleted + 1} завершён: +{scoreThisRound} очков за раунд (из них пассивки: {roundPassiveBonus}), всего {score}. Золото: +{roundGold}, всего {gold + roundGold}.");
            gold += roundGold;

            // Квота: прошла или нет. Не прошла — поражение, партия окончена.
            int roundIndex = roundsCompleted; // 0-индексация: после 1-го раунда = 0
            int quota = roundIndex < RoundQuotas.Length ? RoundQuotas[roundIndex] : 0;
            if (scoreThisRound < quota)
            {
                Debug.Log($"Партия окончена: раунд {roundIndex + 1} не пройден (набрано {scoreThisRound}, надо {quota}).");
                gameOver = true;
                if (QuotaFailed != null) QuotaFailed(roundIndex + 1);
                // Не сбрасываем scoreThisRound — пусть UI покажет, на сколько не хватило.
                // Не зовём RoundEnded — магазин не должен открываться после поражения.
                Refresh();
                return;
            }

            // Прошёл раунд: счётчик раунда, ноль очков раунда, дальше — игра.
            scoreThisRound = 0;
            turnsTaken = 0;
            roundsCompleted++;

            // Победа: прошли все MaxRounds раундов с квотами.
            if (roundsCompleted >= MaxRounds)
            {
                Debug.Log($"Партия окончена: пройдено {roundsCompleted} раундов, итоговый счёт {score}.");
                gameOver = true;
                if (GameWon != null) GameWon(roundsCompleted, score);
                Refresh();
                return;
            }
        }

        energyLeft = EnergyPerTurn; // начинается новый ход (с учётом ExtraEnergy)
        DrawToFullHand();           // добор руки (Deck сам перетасует сброс, когда добор кончится)
        Refresh();

        // Событие в самом конце: подписчики (магазин) видят уже начисленное золото
        if (roundEnded && RoundEnded != null) RoundEnded();
    }

    // Добор в начале хода: рука заполняется до handSize. Когда добор кончился,
    // Deck сам перетасовывает сброс обратно в добор.
    private void DrawToFullHand()
    {
        var drawn = new List<Card>();
        while (deck.Hand.Count < handSize)
        {
            Card card = deck.DrawToHand();
            if (card == null) break; // брать больше нечего
            drawn.Add(card);
        }

        if (drawn.Count == 0) return;

        Debug.Log($"Добор: +{drawn.Count} (рука {deck.Hand.Count}, добор {deck.DrawPile.Count}, сброс {deck.DiscardPile.Count})");
        if (CardsDrawn != null) CardsDrawn(drawn);
    }

    // Стартовая колода: по CopiesPerBuilding копий каждой постройки из каталога в Resources.
    private static List<Card> BuildStartingDeck()
    {
        var cards = new List<Card>();
        foreach (BuildingData data in BuildingCatalogAsset.Load())
        {
            for (int i = 0; i < CopiesPerBuilding; i++)
                cards.Add(new BuildingCard(data));
        }
        return cards;
    }

    // Постройки срабатывают в конце каждого хода, по рядам от ближнего края
    // (порядок PlacedCells). Кулдаун меряется ходами: BuildingData.ShouldTrigger
    // ждёт число завершённых ходов ДО текущего, поэтому постройка срабатывает,
    // когда номер хода делится на её кулдаун (кулдаун 3 — на ходах 3, 6, 9…).
    // После срабатывания каждой постройки к её очкам применяются пассивки
    // BuildingTypeBonus (добавка) и BuildingTypeMultiplier (множитель) для её типа.
    private int TriggerBuildings()
    {
        int gained = 0;
        var log = new StringBuilder();

        foreach (Vector2Int cell in grid.PlacedCells())
        {
            BuildingData data = grid.GetAt(cell);
            if (data == null || !data.ShouldTrigger(totalTurns)) continue;

            var context = new EffectContext(data, cell, grid.GetNeighbors(data, cell), grid.AllBuildings());
            data.Trigger(context);

            int baseScore = context.TotalScore;
            int passiveBonus = ApplyPerTurnPassives(data, baseScore);
            int total = baseScore + passiveBonus;
            gained += total;

            foreach (ScoreEvent e in context.Events)
                log.Append($"\n  {data.DisplayName}: {e.Reason} (+{e.Amount})");
            if (passiveBonus != 0)
                log.Append($"\n    +{passiveBonus} от пассивок");
        }

        if (gained > 0)
            Debug.Log($"Ход {totalTurns + 1}: +{gained} очков, всего {score}.{log}");
        return gained;
    }

    // Применяет к сработавшей постройке пассивки для её типа:
    //   1) BuildingTypeBonus — добавка amount к очкам постройки;
    //   2) BuildingTypeMultiplier — множитель (базовые очки + добавка) × multiplier.
    // Возвращает итоговую ДОБАВКУ к очкам постройки (итог minus baseScore).
    // Пассивки применяются в порядке покупки; несколько множителей перемножаются.
    private int ApplyPerTurnPassives(BuildingData source, int baseScore)
    {
        if (passives == null) return 0;

        int bonus = 0;
        foreach (ItemData item in passives.Items)
        {
            if (item == null) continue;
            foreach (PassiveEntry e in item.Effects)
                if (e.kind == PassiveKind.BuildingTypeBonus && e.targetType == source.Type)
                    bonus += e.amount;
        }

        float scaled = baseScore + bonus;
        foreach (ItemData item in passives.Items)
        {
            if (item == null) continue;
            foreach (PassiveEntry e in item.Effects)
                if (e.kind == PassiveKind.BuildingTypeMultiplier && e.targetType == source.Type)
                    scaled *= e.multiplier;
        }

        return Mathf.RoundToInt(scaled) - baseScore;
    }

    // Применяет пассивки на весь раунд: RoundBonus, BonusPerBuildingOfType,
    // BonusPerDistinctType, RoundMultiplier. Считает от scoreThisRound (сумма
    // очков за все 7 ходов раунда, включая per-turn пассивки). Возвращает
    // прибавку, которую нужно прибавить к score.
    private int ApplyRoundPassives()
    {
        if (passives == null || passives.Items.Count == 0) return 0;

        float subtotal = scoreThisRound;
        var log = new StringBuilder();
        var allBuildings = grid.AllBuildings();

        // RoundBonus: плоская добавка
        foreach (ItemData item in passives.Items)
            if (item != null)
                foreach (PassiveEntry e in item.Effects)
                    if (e.kind == PassiveKind.RoundBonus)
                    {
                        subtotal += e.amount;
                        log.Append($"\n  [{item.DisplayName}] +{e.amount} (бонус раунда)");
                    }

        // BonusPerBuildingOfType: +amount за каждую постройку типа X на доске
        foreach (ItemData item in passives.Items)
            if (item != null)
                foreach (PassiveEntry e in item.Effects)
                    if (e.kind == PassiveKind.BonusPerBuildingOfType)
                    {
                        int count = 0;
                        foreach (BuildingData b in allBuildings)
                            if (b != null && b.Type == e.targetType) count++;
                        int bonus = count * e.amount;
                        if (bonus != 0)
                        {
                            subtotal += bonus;
                            log.Append($"\n  [{item.DisplayName}] +{bonus} ({count} x {e.targetType})");
                        }
                    }

        // BonusPerDistinctType: +amount за каждый РАЗНЫЙ тип построек на доске
        foreach (ItemData item in passives.Items)
            if (item != null)
                foreach (PassiveEntry e in item.Effects)
                    if (e.kind == PassiveKind.BonusPerDistinctType)
                    {
                        var types = new HashSet<BuildingType>();
                        foreach (BuildingData b in allBuildings)
                            if (b != null) types.Add(b.Type);
                        int bonus = types.Count * e.amount;
                        if (bonus != 0)
                        {
                            subtotal += bonus;
                            log.Append($"\n  [{item.DisplayName}] +{bonus} ({types.Count} разных типов)");
                        }
                    }

        // RoundMultiplier: умножает итог раунда. Несколько множителей перемножаются.
        float mult = 1f;
        foreach (ItemData item in passives.Items)
            if (item != null)
                foreach (PassiveEntry e in item.Effects)
                    if (e.kind == PassiveKind.RoundMultiplier)
                        mult *= e.multiplier;
        if (mult != 1f)
        {
            float before = subtotal;
            subtotal *= mult;
            log.Append($"\n  [множитель раунда] x{mult}: +{Mathf.RoundToInt(subtotal - before)}");
        }

        if (log.Length > 0)
            Debug.Log($"Пассивки в конце раунда:{log}");

        return Mathf.RoundToInt(subtotal) - scoreThisRound;
    }

    // Небольшая надпись в углу экрана; raycast выключен, чтобы не мешать кликам.
    private void CreateLabel()
    {
        GameObject canvasGO = new GameObject("GameHud");
        Canvas canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;

        GameObject textGO = new GameObject("TurnLabel");
        textGO.transform.SetParent(canvas.transform, false);

        label = textGO.AddComponent<Text>();
        label.font = BuiltInUiFont.Load();
        label.fontSize = 24;
        label.color = new Color(0.93f, 0.89f, 0.80f);
        label.alignment = TextAnchor.UpperLeft;
        label.horizontalOverflow = HorizontalWrapMode.Overflow; // строка длинная — не переносить
        label.raycastTarget = false;

        RectTransform rect = label.rectTransform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(14f, -12f);
        rect.sizeDelta = new Vector2(1200f, 60f);
    }

    private void Refresh()
    {
        if (label == null) return;

        // Когда партия окончена, HUD показывает итог иначе — без "Ход N/7", зато
        // с пометкой "Партия окончена".
        if (gameOver)
        {
            label.text = $"Партия окончена   Раунд: {roundsCompleted}/{MaxRounds}   Очки: {score}   Золото: {gold}";
            return;
        }

        // Квота показывается как "набрано/надо" — по ней видно прогресс в реальном времени.
        int quota = CurrentQuota;
        string quotaLine = scoreThisRound >= quota
            ? $"<color=#9CD68B>{scoreThisRound}/{quota}</color>"  // набрали — зелёным
            : $"{scoreThisRound}/{quota}";

        label.text = $"Раунд: {roundsCompleted + 1}/{MaxRounds}   Ход: {turnsTaken + 1}/{TurnsPerRound}   " +
                     $"Энергия: {energyLeft}/{EnergyPerTurn}   Квота: {quotaLine}   Очки: {score}   Золото: {gold}";
    }
}
