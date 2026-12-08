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
// Соседи постройки собираются из BoardGrid. Рядом с этим компонентом живёт
// небольшой текстовый индикатор "раунд / ход / энергия / очки".
public class TurnSystem : MonoBehaviour
{
    private const int EnergyPerTurn = 3; // сколько энергии на ход
    private const int TurnsPerRound = 7; // ходов в одном раунде
    private const int CopiesPerBuilding = 2; // сколько копий каждой постройки в стартовой колоде

    /// <summary>Рука дополнилась: добрана пачка карт (начало партии или хода).</summary>
    public event Action<IReadOnlyList<Card>> CardsDrawn;

    private BoardGrid grid;
    private Deck deck;
    private int handSize;         // сколько карт держим в руке
    private int turnsTaken;       // завершённых ходов в текущем раунде
    private int totalTurns;       // завершённых ходов за всю партию — по ним считается кулдаун построек
    private int roundsCompleted; // завершённых раундов
    private int score;            // очки за всю партию
    private int energyLeft;
    private Text label;

    public int Score { get { return score; } }

    /// <summary>Колода партии: добор, рука, сброс.</summary>
    public Deck Cards { get { return deck; } }

    // handSize — сколько карт держим в руке; совпадает с числом клеток руки у CardSpawner.
    public void Setup(BoardGrid boardGrid, int handSize)
    {
        grid = boardGrid;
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
        int cost = data != null ? data.EnergyCost : 0;
        if (cost > energyLeft) return false;

        energyLeft -= cost;
        if (card != null) deck.DiscardFromHand(card);
        Refresh();
        return true;
    }

    private void Update()
    {
        if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
            EndTurn();
    }

    // Конец хода: постройки приносят очки, затем энергия восстанавливается и рука
    // добирается. Седьмой ход закрывает раунд.
    private void EndTurn()
    {
        if (grid == null) return;

        TriggerBuildings();

        turnsTaken++;
        totalTurns++;
        if (turnsTaken >= TurnsPerRound)
        {
            turnsTaken = 0;
            roundsCompleted++;
            Debug.Log($"Раунд {roundsCompleted} завершён, всего {score} очков.");
        }

        energyLeft = EnergyPerTurn; // начинается новый ход
        DrawToFullHand();
        Refresh();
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
    private void TriggerBuildings()
    {
        int gained = 0;
        var log = new StringBuilder();

        foreach (Vector2Int cell in grid.PlacedCells())
        {
            BuildingData data = grid.GetAt(cell);
            if (data == null || !data.ShouldTrigger(totalTurns)) continue;

            var context = new EffectContext(data, cell, grid.GetNeighbors(data, cell), grid.AllBuildings());
            data.Trigger(context);
            gained += context.TotalScore;

            foreach (ScoreEvent e in context.Events)
                log.Append($"\n  {data.DisplayName}: {e.Reason} (+{e.Amount})");
        }

        score += gained;
        Debug.Log($"Ход {totalTurns + 1}: +{gained} очков, всего {score}.{log}");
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
        label.fontSize = 26;
        label.color = new Color(0.93f, 0.89f, 0.80f);
        label.alignment = TextAnchor.UpperLeft;
        label.horizontalOverflow = HorizontalWrapMode.Overflow; // строка длинная — не переносить
        label.raycastTarget = false;

        RectTransform rect = label.rectTransform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(14f, -12f);
        rect.sizeDelta = new Vector2(900f, 60f);
    }

    private void Refresh()
    {
        if (label != null)
            label.text = $"Раунд: {roundsCompleted + 1}   Ход: {turnsTaken + 1}/{TurnsPerRound}   Энергия: {energyLeft}   Очки: {score}";
    }
}
