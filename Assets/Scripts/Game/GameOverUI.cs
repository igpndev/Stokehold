using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Stokehold;

namespace Stokehold
{
    // Финальная панель: появляется, когда TurnSystem рапортует о поражении по квоте
    // или о победе по раундам. Затемняет экран, показывает заголовок, краткое
    // описание и кнопку "Начать заново", которая перезагружает активную сцену.
    //
    // Создаётся CardSpawner после TurnSystem. Слушает события TurnSystem, сам
    // ничего не решает — логика победы/поражения только в TurnSystem. Если UI не
    // собрался, на саму партию это не влияет — события просто некому показывать.
    public class GameOverUI : MonoBehaviour
    {
        private const int CanvasOrder = 2000; // выше всех: HUD=1000, магазин=950, тултип=1500
        private const float PanelW = 560f;
        private const float PanelH = 360f;
        private const float SidePad = 28f;

        private static readonly Color DimColor = new Color(0f, 0f, 0f, 0.72f);
        private static readonly Color PanelColor = new Color(0.10f, 0.08f, 0.06f, 0.98f);
        private static readonly Color AccentColor = new Color(0.93f, 0.76f, 0.44f, 1f);
        private static readonly Color TextColor = new Color(0.93f, 0.89f, 0.80f, 1f);
        private static readonly Color MutedColor = new Color(0.72f, 0.66f, 0.56f, 1f);
        private static readonly Color WinColor = new Color(0.93f, 0.84f, 0.40f, 1f);
        private static readonly Color LoseColor = new Color(0.95f, 0.47f, 0.40f, 1f);

        private GameObject panel;
        private GameObject dim;            // затемняющий фон — активен только с панелью
        private Text titleText;
        private Text descText;
        private Text buttonText;

        public void Setup(TurnSystem turns)
        {
            if (turns == null) { Debug.LogWarning("GameOverUI: TurnSystem не задан — UI не создан."); return; }

            BuildCanvas();
            turns.QuotaFailed += round => Show(false, round, turns.Score, turns.RoundsCompleted, turns.TotalRounds);
            turns.GameWon += (rounds, score) => Show(true, -1, score, rounds, turns.TotalRounds);
        }

        private void BuildCanvas()
        {
            var canvasGO = new GameObject("GameOverCanvas");
            canvasGO.transform.SetParent(transform, false);
            var canvas = canvasGO.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = CanvasOrder;
            canvasGO.AddComponent<GraphicRaycaster>();

            // Затемнение на весь экран. Активен ТОЛЬКО когда панель показана —
            // иначе перекрывает весь экран (sortingOrder 2000 выше HUD/магазина/
            // DeckView/тултипа) и блокирует все клики по картам/доске.
            var dimGO = new GameObject("Dim");
            dimGO.transform.SetParent(canvasGO.transform, false);
            var dimImg = dimGO.AddComponent<Image>();
            dimImg.color = DimColor;
            dimImg.raycastTarget = true; // чтобы клик по фону не «проваливался»
            var dimRect = dimImg.rectTransform;
            dimRect.anchorMin = Vector2.zero;
            dimRect.anchorMax = Vector2.one;
            dimRect.offsetMin = dimRect.offsetMax = Vector2.zero;
            dim = dimGO;

            // Панель по центру.
            panel = new GameObject("Panel");
            panel.transform.SetParent(canvasGO.transform, false);
            var panelImg = panel.AddComponent<Image>();
            panelImg.color = PanelColor;
            var panelRect = panelImg.rectTransform;
            panelRect.sizeDelta = new Vector2(PanelW, PanelH);
            panelRect.anchorMin = panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.pivot = new Vector2(0.5f, 0.5f);
            panelRect.anchoredPosition = Vector2.zero;

            // Заголовок: «Поражение» или «Победа!».
            var titleGO = new GameObject("Title");
            titleGO.transform.SetParent(panel.transform, false);
            titleText = titleGO.AddComponent<Text>();
            titleText.font = BuiltInUiFont.Load();
            titleText.fontSize = 44;
            titleText.alignment = TextAnchor.MiddleCenter;
            titleText.raycastTarget = false;
            var tRect = titleText.rectTransform;
            tRect.anchorMin = new Vector2(0f, 1f);
            tRect.anchorMax = new Vector2(1f, 1f);
            tRect.pivot = new Vector2(0.5f, 1f);
            tRect.sizeDelta = new Vector2(-SidePad * 2f, 80f);
            tRect.anchoredPosition = new Vector2(0f, -28f);

            // Подробное описание: какой раунд не пройден / сколько набрано.
            var descGO = new GameObject("Desc");
            descGO.transform.SetParent(panel.transform, false);
            descText = descGO.AddComponent<Text>();
            descText.font = BuiltInUiFont.Load();
            descText.fontSize = 22;
            descText.color = TextColor;
            descText.alignment = TextAnchor.MiddleCenter;
            descText.horizontalOverflow = HorizontalWrapMode.Wrap;
            descText.verticalOverflow = VerticalWrapMode.Overflow;
            descText.raycastTarget = false;
            var dRect = descText.rectTransform;
            dRect.anchorMin = new Vector2(0f, 0.5f);
            dRect.anchorMax = new Vector2(1f, 0.5f);
            dRect.pivot = new Vector2(0.5f, 0.5f);
            dRect.sizeDelta = new Vector2(-SidePad * 2f, 140f);
            dRect.anchoredPosition = new Vector2(0f, 18f);

            // Кнопка "Начать заново" — внизу по центру.
            var btnGO = new GameObject("RestartBtn");
            btnGO.transform.SetParent(panel.transform, false);
            var btnImg = btnGO.AddComponent<Image>();
            btnImg.color = new Color(0.40f, 0.28f, 0.14f, 1f);
            var btnRect = btnImg.rectTransform;
            btnRect.anchorMin = new Vector2(0.5f, 0f);
            btnRect.anchorMax = new Vector2(0.5f, 0f);
            btnRect.pivot = new Vector2(0.5f, 0f);
            btnRect.sizeDelta = new Vector2(280f, 56f);
            btnRect.anchoredPosition = new Vector2(0f, 28f);

            var btn = btnGO.AddComponent<Button>();
            btn.targetGraphic = btnImg;
            btn.navigation = new Navigation { mode = Navigation.Mode.None };
            btn.onClick.AddListener(Restart);

            var btnTextGO = new GameObject("Text");
            btnTextGO.transform.SetParent(btnGO.transform, false);
            buttonText = btnTextGO.AddComponent<Text>();
            buttonText.font = BuiltInUiFont.Load();
            buttonText.fontSize = 24;
            buttonText.color = TextColor;
            buttonText.alignment = TextAnchor.MiddleCenter;
            buttonText.text = "Начать заново";
            buttonText.raycastTarget = false;
            var btnTextRect = buttonText.rectTransform;
            btnTextRect.anchorMin = Vector2.zero;
            btnTextRect.anchorMax = Vector2.one;
            btnTextRect.offsetMin = btnTextRect.offsetMax = Vector2.zero;

            dim.SetActive(false);
            panel.SetActive(false);
        }

        // Показать панель. won = true → победа, false → поражение.
        // round — номер раунда, на котором провалили квоту (1-индексация); -1 для победы.
        private void Show(bool won, int round, int score, int roundsCompleted, int totalRounds)
        {
            if (panel == null) return;

            titleText.text = won ? "Победа!" : "Поражение";
            titleText.color = won ? WinColor : LoseColor;

            if (won)
            {
                descText.text = $"Пройдено раундов: {roundsCompleted}/{totalRounds}\nИтоговый счёт: {score}";
                buttonText.text = "Сыграть ещё";
            }
            else
            {
                descText.text = $"Раунд {round} не пройден по квоте.\nИтоговый счёт: {score}";
                buttonText.text = "Начать заново";
            }

            if (dim != null) dim.SetActive(true);
            panel.SetActive(true);
            Debug.Log($"[GameOverUI] Показана панель: {(won ? "победа" : "поражение")}.");
        }

        // Перезагрузка активной сцены — самый надёжный способ сбросить всё состояние
        // партии (колоду, постройки, золото, пассивки). Сцена должна быть добавлена
        // в Build Settings. Если активная сцена — это меню, перезагрузка вернёт в меню;
        // если сцена игры, начнёт её заново с нуля.
        private static void Restart()
        {
            Debug.Log("[GameOverUI] Перезагрузка сцены — партия начинается заново.");
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }
    }
}
