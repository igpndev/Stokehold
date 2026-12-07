using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Stokehold;

// Ходы, раунды и подсчёт очков. В конце каждого хода постройки на доске
// срабатывают — если подошёл их кулдаун, меряемый в ходах — и приносят очки.
// Раунд — 7 ходов; ход заканчивается по Space, энергия восстанавливается
// в начале каждого хода. Соседи постройки собираются из BoardGrid.
// Рядом с этим компонентом живёт небольшой текстовый индикатор
// "раунд / ход / энергия / очки".
public class TurnSystem : MonoBehaviour
{
    private const int EnergyPerTurn = 3; // сколько энергии (карт) на ход
    private const int TurnsPerRound = 7; // ходов в одном раунде

    private BoardGrid grid;
    private int turnsTaken;       // завершённых ходов в текущем раунде
    private int totalTurns;       // завершённых ходов за всю партию — по ним считается кулдаун построек
    private int roundsCompleted; // завершённых раундов
    private int score;            // очки за все завершённые раунды
    private int energyLeft;
    private Text label;

    public int Score { get { return score; } }

    public void Setup(BoardGrid boardGrid)
    {
        grid = boardGrid;
        energyLeft = EnergyPerTurn;
        CreateLabel();
        Refresh();
    }

    // Попытка потратить энергию на разыгрывание карты. false — энергии не хватило.
    public bool TrySpendEnergy(int cost)
    {
        if (cost > energyLeft) return false;
        energyLeft -= cost;
        Refresh();
        return true;
    }

    private void Update()
    {
        if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
            EndTurn();
    }

    // Конец хода. Седьмой ход закрывает раунд — очки считаются только в этот момент.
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
        Refresh();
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
