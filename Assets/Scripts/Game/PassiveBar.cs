using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Stokehold
{
    // Панель пассивок: ряд квадратных иконок в правом верхнем углу экрана
    // (обычный Canvas, ScreenSpaceOverlay, sortingOrder=900 — ниже HUD-текста
    // TurnSystem, который 1000). Пустые слоты показываются тёмными квадратами,
    // по наведению на иконку — подсказка с названием и описанием. Если у предмета
    // нет спрайта, рисуется заглушка с первой буквой.
    //
    // Решение "UI vs доска": пассивки отображаем в UI-полосе, а не на доске.
    // Причины:
    //   • пассивка — это "владение", а не "объект на местности"; её место рядом
    //     со счетом и энергией, а не между мельницей и кузницей;
    //   • 2D-спрайт пассивки не конфликтует с 3D-моделями построек на доске
    //     (модели — perspective, иконки — overlay, у них разные задачи);
    //   • на доске и так тесно (6x6 клеток) — ещё один слой спрайтов будет
    //     мешать читать размещение;
    //   • подсказку с описанием удобно показывать рядом с иконкой, а не
    //     выводить всплывающий world-space quad.
    public class PassiveBar : MonoBehaviour
    {
        private const float SlotSize = 64f;
        private const float Gap = 8f;

        private PassiveInventory inventory;
        private Transform root;
        private GameObject tooltipPanel;
        private Text tooltipText;
        private readonly List<GameObject> slots = new List<GameObject>();

        public void Setup(PassiveInventory passiveInventory)
        {
            inventory = passiveInventory;
            BuildCanvas();
            inventory.Changed += Rebuild;
            Rebuild();
        }

        private void OnDestroy()
        {
            if (inventory != null) inventory.Changed -= Rebuild;
        }

        private void BuildCanvas()
        {
            var canvasGO = new GameObject("PassiveBarCanvas");
            canvasGO.transform.SetParent(transform, false);
            var canvas = canvasGO.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 900;

            var scaler = canvasGO.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGO.AddComponent<GraphicRaycaster>();
            root = canvasGO.transform;

            // подсказка: тёмная панель с текстом, скрыта до наведения
            tooltipPanel = new GameObject("Tooltip");
            tooltipPanel.transform.SetParent(root, false);
            var panelImage = tooltipPanel.AddComponent<Image>();
            panelImage.color = new Color(0.08f, 0.08f, 0.1f, 0.92f);
            panelImage.raycastTarget = false;
            var panelRect = panelImage.rectTransform;
            panelRect.anchorMin = panelRect.anchorMax = panelRect.pivot = new Vector2(1f, 1f);
            panelRect.anchoredPosition = new Vector2(-16f, -16f - SlotSize - Gap);
            panelRect.sizeDelta = new Vector2(340f, 120f);

            var textGO = new GameObject("Text");
            textGO.transform.SetParent(tooltipPanel.transform, false);
            tooltipText = textGO.AddComponent<Text>();
            tooltipText.font = LoadBuiltinFont();
            tooltipText.fontSize = 22;
            tooltipText.color = new Color(0.93f, 0.89f, 0.8f);
            tooltipText.alignment = TextAnchor.UpperLeft;
            tooltipText.raycastTarget = false;
            var textRect = tooltipText.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(12f, 8f);
            textRect.offsetMax = new Vector2(-12f, -8f);

            tooltipPanel.SetActive(false);
        }

        private void Rebuild()
        {
            foreach (GameObject s in slots) Destroy(s);
            slots.Clear();
            tooltipPanel.SetActive(false);

            for (int i = 0; i < inventory.MaxSlots; i++)
            {
                ItemData item = i < inventory.Items.Count ? inventory.Items[i] : null;
                slots.Add(CreateSlot(i, item));
            }
        }

        private GameObject CreateSlot(int index, ItemData item)
        {
            var go = new GameObject(item != null ? "Slot_" + item.DisplayName : "Slot_empty");
            go.transform.SetParent(root, false);

            var image = go.AddComponent<Image>();
            RectTransform rect = image.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 1f);
            rect.sizeDelta = new Vector2(SlotSize, SlotSize);
            rect.anchoredPosition = new Vector2(-16f - index * (SlotSize + Gap), -16f);

            if (item == null)
            {
                image.color = new Color(0.1f, 0.1f, 0.12f, 0.6f);
                image.raycastTarget = false;
                return go;
            }

            if (item.Icon != null)
            {
                image.sprite = item.Icon;
                image.color = Color.white;
                image.preserveAspect = true;
            }
            else
            {
                image.color = new Color(0.45f, 0.3f, 0.15f, 1f); // заглушка: медный квадрат с буквой
                var letterGO = new GameObject("Letter");
                letterGO.transform.SetParent(go.transform, false);
                var letter = letterGO.AddComponent<Text>();
                letter.font = LoadBuiltinFont();
                letter.fontSize = 34;
                letter.alignment = TextAnchor.MiddleCenter;
                letter.color = new Color(0.97f, 0.93f, 0.82f);
                letter.raycastTarget = false;
                string name = item.DisplayName ?? "?";
                letter.text = name.Length > 0 ? name.Substring(0, 1) : "?";
                var letterRect = letter.rectTransform;
                letterRect.anchorMin = Vector2.zero;
                letterRect.anchorMax = Vector2.one;
                letterRect.offsetMin = letterRect.offsetMax = Vector2.zero;
            }

            var slot = go.AddComponent<PassiveSlot>();
            slot.Init(
                () => { tooltipText.text = item.DisplayName + "\n" + item.Description; tooltipPanel.SetActive(true); },
                () => tooltipPanel.SetActive(false));
            return go;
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

    // Один слот: сообщает панели о наведении курсора.
    public class PassiveSlot : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private System.Action onEnter;
        private System.Action onExit;

        public void Init(System.Action enter, System.Action exit)
        {
            onEnter = enter;
            onExit = exit;
        }

        public void OnPointerEnter(PointerEventData eventData) { if (onEnter != null) onEnter(); }
        public void OnPointerExit(PointerEventData eventData) { if (onExit != null) onExit(); }
    }
}
