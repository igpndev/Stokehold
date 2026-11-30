using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Stokehold;

// Ход игрока и подсчёт очков: по Space все постройки на доске срабатывают
// (с учётом кулдаунов), соседи каждой собираются из BoardGrid, очки складываются.
// Энергия ограничивает, сколько карт можно сыграть за ход. Рядом с этим
// компонентом живёт небольшой текстовый индикатор "ход / энергия / очки".
public class TurnSystem : MonoBehaviour
{
    private const int EnergyPerTurn = 3; // сколько энергии (карт) на ход

    private BoardGrid grid;
    private int completedTurns;
    private int score;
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

    // Конец хода: постройки срабатывают по рядам от ближнего края (порядок PlacedCells).
    private void EndTurn()
    {
        if (grid == null) return;

        int gained = 0;
        var log = new StringBuilder();

        foreach (Vector2Int cell in grid.PlacedCells())
        {
            BuildingData data = grid.GetAt(cell);
            if (data == null || !data.ShouldTrigger(completedTurns)) continue;

            var context = new EffectContext(data, cell, grid.GetNeighbors(data, cell), grid.AllBuildings());
            data.Trigger(context);
            gained += context.TotalScore;

            foreach (ScoreEvent e in context.Events)
                log.Append($"\n  {data.DisplayName}: {e.Reason} (+{e.Amount})");
        }

        completedTurns++;
        score += gained;
        energyLeft = EnergyPerTurn; // начинается новый ход

        Debug.Log($"Ход {completedTurns}: +{gained} очков, всего {score}.{log}");
        Refresh();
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
        label.font = LoadBuiltinFont();
        label.fontSize = 26;
        label.color = new Color(0.93f, 0.89f, 0.80f);
        label.alignment = TextAnchor.UpperLeft;
        label.raycastTarget = false;

        RectTransform rect = label.rectTransform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(14f, -12f);
        rect.sizeDelta = new Vector2(520f, 60f);
    }

    private void Refresh()
    {
        if (label != null)
            label.text = $"Ход: {completedTurns + 1}   Энергия: {energyLeft}   Очки: {score}";
    }

    private static Font LoadBuiltinFont()
    {
        Font font = null;
        try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
        if (font == null)
        {
            try { font = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { }
        }
        return font;
    }
}
