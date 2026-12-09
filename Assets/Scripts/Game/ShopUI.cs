using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Stokehold
{
    // Магазин-лавка: панель слева, внутри две деревянные полки. На полках лежит
    // случайный товар карточками: сверху постройки (карта уходит в сброс колоды),
    // снизу пассивки (слот инвентаря до конца партии). Каждая карточка чуть
    // наклонена, под ней бирка с ценой, купленный товар накрывается табличкой
    // "ПРОДАНО". В конце раунда товар раскладывается на полки заново.
    //
    // Раскладка подстраивается под экран: панель занимает почти всю высоту, её ширина
    // ограничена MaxPanelWidth, а все размеры макета умножаются на k = ширина панели /
    // DesignWidth. Так на маленьком окне Game (где CanvasScaler ужимает весь canvas)
    // текст остаётся читаемым. Пересчёт — при первом кадре и при изменении окна.
    //
    // UI собран из кода, как PassiveBar: Canvas ScreenSpaceOverlay, sortingOrder 950
    // (выше полосы пассивок 900, ниже HUD-текста 1000). Правила покупки — золото,
    // колода, слоты — в TurnSystem; здесь только показ и раскладка товара.
    public class ShopUI : MonoBehaviour
    {
        private const float MaxPanelWidth = 840f;    // шире не делаем даже на большом экране
        private const float MinPanelWidth = 360f;
        private const float EdgeMargin = 74f;        // справа оставляем место под ярлык, если экран уже панели
        private const float PanelTopMargin = 72f;    // отступ сверху: под строкой "Раунд / Ход / ..." из TurnSystem
        private const float PanelBottomMargin = 24f;
        private const float TabWidth = 44f;
        private const float SlideSpeed = 10f;        // скорость выезда: больше — резче
        private const int CanvasOrder = 950;

        // Макет ниже задан для панели шириной DesignWidth; реальные размеры — × k.
        private const float DesignWidth = 560f;
        private const float HeaderHeight = 84f;      // шапка: название и золото
        private const float ShelfGap = 14f;          // между полками
        private const float StatusRow = 46f;         // строка-статус внизу (с запасом на свисающие бирки)
        private const float DesignFitHeight = 760f;  // при такой высоте макет шириной 560 помещается целиком
        private const float SidePadding = 24f;       // поля полки слева и справа
        private const float SlotGap = 22f;           // между карточками
        private const float CaptionRow = 30f;        // строка подписи полки
        private const float PlankHeight = 14f;       // доска полки
        private const float CardAspect = 1.4f;       // карточка не выше, чем ширина × 1.4
        private const int ShelfCount = 2;
        private const int SlotsPerShelf = 3;

        private static readonly Color PanelColor = new Color(0.13f, 0.09f, 0.06f, 0.97f);
        private static readonly Color AccentColor = new Color(0.83f, 0.62f, 0.30f, 1f); // латунь
        private static readonly Color TagColor = new Color(0.93f, 0.76f, 0.44f, 1f);    // светлая латунь бирки цены
        private static readonly Color TagDimColor = new Color(0.80f, 0.50f, 0.40f, 1f); // терракота: товар не по карману
        private static readonly Color TextColor = new Color(0.93f, 0.89f, 0.80f, 1f);
        private static readonly Color MutedColor = new Color(0.72f, 0.66f, 0.56f, 1f);
        private static readonly Color GoldColor = new Color(1f, 0.84f, 0.35f, 1f);
        private static readonly Color ShortageColor = new Color(0.95f, 0.47f, 0.40f, 1f); // яркий красный для строки статуса

        // Карточки: пергамент с тёмной кромкой. Постройки — тёплый беж, пассивки —
        // приглушённый зелёный, чтобы полки различались с первого взгляда.
        private static readonly Color BuildingRim = new Color(0.36f, 0.25f, 0.15f, 1f);
        private static readonly Color BuildingFace = new Color(0.87f, 0.80f, 0.65f, 1f);
        private static readonly Color PassiveRim = new Color(0.30f, 0.36f, 0.19f, 1f);
        private static readonly Color PassiveFace = new Color(0.80f, 0.84f, 0.67f, 1f);
        private static readonly Color InkColor = new Color(0.16f, 0.12f, 0.08f, 1f);
        private static readonly Color InkMuted = new Color(0.40f, 0.31f, 0.21f, 1f);
        private static readonly Color ShortageInk = new Color(0.58f, 0.16f, 0.10f, 1f);
        private static readonly Color SoldColor = new Color(0.08f, 0.06f, 0.05f, 0.84f);

        // Кнопки с Navigation.None не берут фокус при клике: Space после покупки
        // не повторит её, а закончит ход, как обычно.
        private static readonly Navigation NoNavigation = new Navigation { mode = Navigation.Mode.None };

        // Место на полке: либо постройка (Building задан), либо пассивка (Item).
        private class ShelfSlot
        {
            public bool IsBuildingShelf;
            public BuildingData Building;
            public ItemData Item;
            public bool Sold;               // куплен в этом раунде — до новой раскладки
            public RectTransform Root;      // точка на доске, на которой стоит карточка
            public RectTransform Card;      // сама карточка (наклонена)
            public RectTransform Face;
            public RectTransform Plaque;    // латунная плашка с первой буквой названия
            public RectTransform Tag;       // бирка с ценой под карточкой
            public GameObject SoldMark;
            public Text NameText;
            public Text DescText;
            public Text LetterText;
            public Text TagText;
            public Text SoldText;
            public CanvasGroup Group;
            public Button Button;

            public int Price { get { return Building != null ? Building.Price : Item.Price; } }
            public string Title { get { return Building != null ? Building.DisplayName : Item.DisplayName; } }
            public string Description { get { return Building != null ? Building.Description : Item.Description; } }
        }

        private TurnSystem turns;
        private PassiveInventory passives;
        private Canvas shopCanvas;
        private RectTransform canvasRect;
        private RectTransform panel;        // сама панель, ездит влево-вправо
        private Vector2 shownPosition;
        private Vector2 hiddenPosition;
        private Vector2 laidOutFor = -Vector2.one; // размер canvas, под который разложено
        private bool isOpen;
        private Text titleText;
        private Text goldText;
        private Text statusText;
        private readonly RectTransform[] shelfAreas = new RectTransform[ShelfCount];
        private readonly Text[] captions = new Text[ShelfCount];
        private readonly Text[] hints = new Text[ShelfCount];
        private readonly RectTransform[] planks = new RectTransform[ShelfCount];
        private readonly ShelfSlot[][] shelfSlots = new ShelfSlot[ShelfCount][];
        private readonly System.Random rng = new System.Random(Guid.NewGuid().GetHashCode());
        private int shownGold = -1; // золото на момент последнего Refresh: чит "G" меняет его без покупок

        // Общие спрайты: белый скруглённый прямоугольник (тонируется под всё, чему
        // нужны мягкие углы) и доска полки с волокнами. Создаются лениво.
        private Sprite shape;
        private Sprite plank;

        public bool IsOpen { get { return isOpen; } }

        public void Setup(TurnSystem turnSystem, PassiveInventory passiveInventory)
        {
            turns = turnSystem;
            passives = passiveInventory;

            BuildPanel();
            if (turns != null) turns.RoundEnded += RestockAndOpen;
            if (passives != null) passives.Changed += Refresh;
            if (turns != null && turns.Cards != null) turns.Cards.PilesChanged += Refresh;

            Restock();
            SetOpen(false);
        }

        private void OnDestroy()
        {
            if (turns != null) turns.RoundEnded -= RestockAndOpen;
            if (passives != null) passives.Changed -= Refresh;
            if (turns != null && turns.Cards != null) turns.Cards.PilesChanged -= Refresh;
        }

        private void Update()
        {
            if (panel == null) return;

            // Раскладка подстраивается под экран: в первом кадре (когда CanvasScaler уже
            // применил масштаб) и если окно изменили по ходу игры
            Vector2 canvasSize = CanvasSize();
            if (canvasSize != laidOutFor) ApplyLayout(canvasSize);

            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.mKey.wasPressedThisFrame) Toggle();
                else if (keyboard.escapeKey.wasPressedThisFrame) SetOpen(false);
            }

            // Золото могло измениться без покупки (dev-чит "G") — догоняем цифру в шапке
            if (turns != null && turns.Gold != shownGold) Refresh();

            // Выезд: экспоненциальное сглаживание — быстро стартует, мягко докатывается
            Vector2 target = isOpen ? shownPosition : hiddenPosition;
            Vector2 current = panel.anchoredPosition;
            if ((target - current).sqrMagnitude < 0.01f) return;

            float k = 1f - Mathf.Exp(-SlideSpeed * Time.unscaledDeltaTime);
            panel.anchoredPosition = Vector2.Lerp(current, target, k);
        }

        public void Toggle() { SetOpen(!isOpen); }
        public void Open() { SetOpen(true); }
        public void Close() { SetOpen(false); }

        private void SetOpen(bool open)
        {
            isOpen = open;
            if (open)
            {
                SetStatus("", MutedColor);
                Refresh();
            }
        }

        // Конец раунда: товар раскладывается заново и лавка сама выезжает
        private void RestockAndOpen()
        {
            Restock();
            Open();
        }

        // Покупка: правила и списание золота — в TurnSystem, лавка только показывает
        // итог. Отказ должен быть заметен сразу: яркая строка статуса и мигающая
        // бирка цены на той карточке, которую не хватило купить.
        private void Buy(ShelfSlot slot)
        {
            if (turns == null || slot.Sold) return;

            bool isBuilding = slot.Building != null;
            bool bought = isBuilding ? turns.TryBuyBuilding(slot.Building) : turns.TryBuyPassive(slot.Item);
            if (bought)
            {
                slot.Sold = true;
                SetStatus(isBuilding
                    ? "Куплено: " + slot.Title + ". Карта ушла в сброс колоды."
                    : "Куплено: " + slot.Title + ".", GoldColor);
            }
            else
            {
                SetStatus("Не хватает золота: нужно " + slot.Price + ", есть " + turns.Gold + ".", ShortageColor);
                if (tagFlash != null) StopCoroutine(tagFlash);
                tagFlash = StartCoroutine(FlashTag(slot));
            }

            Refresh();
        }

        private Coroutine tagFlash; // текущий сигнал "не хватило" — новый перебивает старый

        // Бирка цены трижды мигает красным и возвращается к своему цвету
        private System.Collections.IEnumerator FlashTag(ShelfSlot slot)
        {
            Text tag = slot.TagText;
            if (tag == null) yield break;
            Color normal = tag.color;
            Color alarm = new Color(1f, 0.35f, 0.25f, 1f);
            for (int i = 0; i < 3; i++)
            {
                tag.color = alarm;
                yield return new WaitForSecondsRealtime(0.12f);
                tag.color = normal;
                yield return new WaitForSecondsRealtime(0.12f);
            }
        }

        private void SetStatus(string message, Color color)
        {
            if (statusText == null) return;
            statusText.text = message;
            statusText.color = color;
        }

        // Обновить золото и полки: цены краснеют, когда денег не хватает; купленное
        // накрывается табличкой, уже купленная пассивка тускнеет с биркой "Куплено".
        private void Refresh()
        {
            int gold = turns != null ? turns.Gold : 0;
            shownGold = gold;
            goldText.text = "Золото: " + gold;

            foreach (ShelfSlot[] row in shelfSlots)
            {
                if (row == null) continue;
                foreach (ShelfSlot slot in row)
                {
                if (slot.Building == null && slot.Item == null) continue;

                // Товар не по карману видно заранее: бирка терракотовая, цена тёмно-красная
                bool affordable = slot.Price <= gold;
                slot.TagText.color = affordable ? InkColor : ShortageInk;
                Image tagImage = slot.Tag != null ? slot.Tag.GetComponent<Image>() : null;
                if (tagImage != null) tagImage.color = affordable ? TagColor : TagDimColor;

                if (slot.Sold)
                    {
                        slot.SoldMark.SetActive(true);
                        slot.Button.interactable = false;
                        continue;
                    }

                    slot.SoldMark.SetActive(false);
                    if (slot.Item == null)
                    {
                        slot.Button.interactable = true;
                        continue;
                    }

                    bool owned = passives != null && passives.Contains(slot.Item);
                    bool noSlot = passives == null || passives.IsFull;
                    slot.TagText.text = owned ? "Куплено" : noSlot ? "Нет места" : slot.Item.Price + " зол.";
                    slot.Button.interactable = !owned && !noSlot;
                    slot.Group.alpha = owned ? 0.55f : 1f;
                }
            }
        }

        // --- раскладка товара ---

        // Новая партия товара: на каждое место полки — случайная постройка или
        // пассивка, без повторов внутри одной полки. Вызывается при старте и в конце
        // каждого раунда.
        private void Restock()
        {
            var buildings = new List<BuildingData>();
            foreach (BuildingData data in BuildingCatalogAsset.Load())
                if (data != null) buildings.Add(data);
            Shuffle(buildings);

            var items = new List<ItemData>();
            foreach (ItemData item in PassiveCatalogAsset.Load())
                if (item != null) items.Add(item);
            Shuffle(items);

            int buildingIndex = 0;
            int itemIndex = 0;
            foreach (ShelfSlot[] row in shelfSlots)
            {
                if (row == null) continue;
                foreach (ShelfSlot slot in row)
                {
                    slot.Sold = false;
                    if (slot.IsBuildingShelf)
                    {
                        slot.Building = buildingIndex < buildings.Count ? buildings[buildingIndex++] : null;
                        slot.Item = null;
                    }
                    else
                    {
                        slot.Item = itemIndex < items.Count ? items[itemIndex++] : null;
                        slot.Building = null;
                    }

                    // Товар переложили: новый наклон и небольшая сдвижка по высоте
                    slot.Card.localEulerAngles = new Vector3(0f, 0f, NextTilt());
                    slot.Card.anchoredPosition = new Vector2(0f, rng.Next(0, 5));
                    RedrawCard(slot);
                }
            }

            Refresh();
        }

        // Перетасовка Фишера–Йетса поверх копии каталога
        private void Shuffle<T>(List<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                T tmp = list[i];
                list[i] = list[j];
                list[j] = tmp;
            }
        }

        private float NextTilt()
        {
            return rng.Next(-350, 351) / 100f; // наклон карточки ±3.5 градуса
        }

        // Заполнить карточку содержимым слота (пустое место — карточка убирается)
        private void RedrawCard(ShelfSlot slot)
        {
            bool hasItem = slot.Building != null || slot.Item != null;
            slot.Card.gameObject.SetActive(hasItem);
            if (!hasItem) return;

            slot.NameText.text = slot.Title;
            slot.DescText.text = slot.Description;
            slot.LetterText.text = Letter(slot.Title);
            slot.TagText.text = slot.Price + " зол.";
            slot.Group.alpha = 1f;
            slot.SoldMark.SetActive(false);
            slot.Button.interactable = true;
        }

        private static string Letter(string title)
        {
            return string.IsNullOrEmpty(title) ? "?" : title.Substring(0, 1);
        }

        // --- раскладка интерфейса под размер экрана ---

        // Размер canvas в его единицах. У overlay-канваса корневой RectTransform равен
        // экрану, поделённому на масштаб CanvasScaler.
        private Vector2 CanvasSize()
        {
            if (canvasRect != null)
            {
                Rect r = canvasRect.rect;
                if (r.width > 1f && r.height > 1f) return r.size;
            }

            float scale = shopCanvas != null && shopCanvas.scaleFactor > 0f ? shopCanvas.scaleFactor : 1f;
            return new Vector2(Screen.width / scale, Screen.height / scale);
        }

        // Разложить лавку под текущий размер экрана. Панель занимает почти всю высоту,
        // ширина — не больше MaxPanelWidth; все размеры макета умножаются на
        // k = ширина панели / DesignWidth. Карточки делят ширину полки поровну, а их
        // высоту ограничивает место между подписью полки и доской.
        private void ApplyLayout(Vector2 canvasSize)
        {
            laidOutFor = canvasSize;

            float w = Mathf.Clamp(Mathf.Min(MaxPanelWidth, canvasSize.x - EdgeMargin), MinPanelWidth, MaxPanelWidth);
            float panelHeight = canvasSize.y - PanelTopMargin - PanelBottomMargin;
            // Масштаб макета ограничен и шириной, и высотой: на низком окне панель
            // сужается, чтобы обе полки с карточками поместились, а не сплющились
            float k = Mathf.Min(w / DesignWidth, panelHeight / DesignFitHeight);
            w = DesignWidth * k;

            // Панель прижата к левому краю и тянется почти на всю высоту экрана.
            // Выезд — сдвиг anchoredPosition.x между hiddenPosition и shownPosition.
            panel.offsetMin = new Vector2(0f, PanelBottomMargin);
            panel.offsetMax = new Vector2(w, -PanelTopMargin);
            shownPosition = panel.anchoredPosition;
            hiddenPosition = shownPosition - new Vector2(w + 2f, 0f); // за левым краем, ярлык остаётся виден
            if (!isOpen) panel.anchoredPosition = hiddenPosition;

            float innerWidth = w - 2f * SidePadding * k;

            // Шапка: название слева, золото справа
            Pin(titleText.rectTransform, new Vector2(0f, 1f), new Vector2(24f * k, -18f * k), new Vector2(innerWidth * 0.5f, 48f * k));
            titleText.fontSize = Mathf.RoundToInt(34f * k);
            Pin(goldText.rectTransform, new Vector2(1f, 1f), new Vector2(-20f * k, -22f * k), new Vector2(innerWidth * 0.5f, 40f * k));
            goldText.fontSize = Mathf.RoundToInt(26f * k);

            // Полки делят высоту между шапкой и строкой-статусом
            float shelfHeight = (panelHeight - (HeaderHeight + ShelfGap + StatusRow) * k) / 2f;
            float cardWidth = (innerWidth - 2f * SlotGap * k) / SlotsPerShelf;
            float cardHeight = Mathf.Min(cardWidth * CardAspect, shelfHeight - (CaptionRow + PlankHeight + 12f) * k);

            for (int s = 0; s < ShelfCount; s++)
            {
                float top = HeaderHeight * k + s * (shelfHeight + ShelfGap * k);
                RectTransform area = shelfAreas[s];
                area.offsetMin = new Vector2(SidePadding * k, -(top + shelfHeight));
                area.offsetMax = new Vector2(-SidePadding * k, -top);

                // Подпись полки слева, пояснение — на той же строке справа
                Text caption = captions[s];
                Pin(caption.rectTransform, new Vector2(0f, 1f), new Vector2(2f * k, -2f * k), new Vector2(innerWidth * 0.5f, CaptionRow * k));
                caption.fontSize = Mathf.RoundToInt(21f * k);

                Text hint = hints[s];
                Pin(hint.rectTransform, new Vector2(1f, 1f), new Vector2(-2f * k, -5f * k), new Vector2(innerWidth * 0.5f, 22f * k));
                hint.fontSize = Mathf.RoundToInt(14f * k);

                // Доска прижата к НИЖНЕМУ краю полки: якоря по нижней грани, высота — PlankHeight
                RectTransform plankRect = planks[s];
                plankRect.anchorMin = new Vector2(0f, 0f);
                plankRect.anchorMax = new Vector2(1f, 0f);
                plankRect.pivot = new Vector2(0.5f, 0f);
                plankRect.anchoredPosition = Vector2.zero;
                plankRect.sizeDelta = new Vector2(16f * k, PlankHeight * k);

                // Карточки стоят на доске, поровну по ширине полки
                ShelfSlot[] row = shelfSlots[s];
                for (int i = 0; i < row.Length; i++)
                {
                    row[i].Root.anchoredPosition = new Vector2(cardWidth / 2f + i * (cardWidth + SlotGap * k), PlankHeight * k);
                    row[i].Root.sizeDelta = new Vector2(cardWidth, cardHeight);
                    LayoutCard(row[i], cardWidth, cardHeight);
                }
            }

            // Строка под полками: чем закончилась последняя покупка
            Pin(statusText.rectTransform, new Vector2(0f, 0f), new Vector2(24f * k, 10f * k), new Vector2(w - 48f * k, 26f * k));
            statusText.fontSize = Mathf.RoundToInt(17f * k);
        }

        // Внутренности карточки — в долях её ширины c: плашка с буквой сверху, под ней
        // название и описание, бирка свисает с нижнего края.
        private void LayoutCard(ShelfSlot slot, float c, float h)
        {
            slot.Card.sizeDelta = new Vector2(c, h);

            float inset = Mathf.Max(2f, c * 0.02f); // кромка видна по контуру
            Stretch(slot.Face, inset, inset, inset, inset);

            Pin(slot.Plaque, new Vector2(0.5f, 1f), new Vector2(0f, -c * 0.07f), new Vector2(c * 0.36f, c * 0.36f));
            slot.LetterText.fontSize = Mathf.RoundToInt(c * 0.18f);

            // Длинные названия сжимаются под ширину карточки
            Pin(slot.NameText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -c * 0.47f), new Vector2(c * 0.86f, c * 0.17f));
            slot.NameText.resizeTextForBestFit = true;
            slot.NameText.resizeTextMaxSize = Mathf.RoundToInt(c * 0.115f);
            slot.NameText.resizeTextMinSize = Mathf.RoundToInt(c * 0.085f);

            float descHeight = Mathf.Max(c * 0.2f, h - c * 0.71f);
            Pin(slot.DescText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0f, c * 0.06f), new Vector2(c * 0.86f, descHeight));
            slot.DescText.fontSize = Mathf.RoundToInt(c * 0.082f);

            Pin(slot.Tag, new Vector2(0.5f, 0f), new Vector2(0f, -c * 0.12f), new Vector2(c * 0.6f, c * 0.2f));
            slot.TagText.fontSize = Mathf.RoundToInt(c * 0.1f);

            slot.SoldText.fontSize = Mathf.RoundToInt(c * 0.15f);
        }

        // --- постройка интерфейса (иерархия; размеры задаёт ApplyLayout) ---

        // Холст, панель с ярлыком, шапка с золотом, две полки и строка-статус.
        private void BuildPanel()
        {
            var canvasGO = new GameObject("ShopCanvas");
            canvasGO.transform.SetParent(transform, false);
            shopCanvas = canvasGO.AddComponent<Canvas>();
            shopCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            shopCanvas.sortingOrder = CanvasOrder;
            canvasRect = canvasGO.GetComponent<RectTransform>();

            var scaler = canvasGO.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGO.AddComponent<GraphicRaycaster>();

            var panelImage = CreateImage(canvasGO.transform, "Panel", PanelColor);
            panel = panelImage.rectTransform;
            panel.anchorMin = new Vector2(0f, 0f);
            panel.anchorMax = new Vector2(0f, 1f);
            panel.pivot = new Vector2(0f, 0f);

            // Ярлык торчит СНАРУЖИ правого края панели: при открытой панели висит над
            // столом у её правого края, при спрятанной — остаётся прижатым к левому
            // краю экрана, и по нему магазин открывают снова
            var tabImage = CreateImage(panel, "Tab", AccentColor);
            var tabButton = tabImage.gameObject.AddComponent<Button>();
            tabButton.targetGraphic = tabImage;
            tabButton.navigation = NoNavigation;
            tabButton.onClick.AddListener(OnTabClicked);
            RectTransform tab = tabImage.rectTransform;
            tab.anchorMin = tab.anchorMax = new Vector2(1f, 0.5f);
            tab.pivot = new Vector2(0f, 0.5f); // отсчёт от ЛЕВОГО края ярлыка — он целиком за пределами панели
            tab.anchoredPosition = new Vector2(2f, 0f);
            tab.sizeDelta = new Vector2(TabWidth, 190f);

            // Надпись на ярлыке повёрнута на 90°: текст читается снизу вверх
            Text tabLabel = CreateText(tab, "Label", "МАГАЗИН", 22, FontStyle.Bold, InkColor, TextAnchor.MiddleCenter);
            RectTransform tabLabelRect = tabLabel.rectTransform;
            tabLabelRect.anchorMin = tabLabelRect.anchorMax = tabLabelRect.pivot = new Vector2(0.5f, 0.5f);
            tabLabelRect.anchoredPosition = Vector2.zero;
            tabLabelRect.sizeDelta = new Vector2(190f, TabWidth);
            tabLabelRect.localEulerAngles = new Vector3(0f, 0f, 90f);

            titleText = CreateText(panel, "Title", "МАГАЗИН", 34, FontStyle.Bold, AccentColor, TextAnchor.MiddleLeft);
            goldText = CreateText(panel, "Gold", "", 26, FontStyle.Bold, GoldColor, TextAnchor.MiddleRight);

            BuildShelf(0, "BuildingShelf", "Постройки", "карта уходит в колоду", true);
            BuildShelf(1, "PassiveShelf", "Пассивки", "действуют до конца партии", false);

            statusText = CreateText(panel, "Status", "", 17, FontStyle.Normal, MutedColor, TextAnchor.MiddleLeft);
            statusText.horizontalOverflow = HorizontalWrapMode.Overflow;
        }

        private void OnTabClicked()
        {
            Toggle();
        }

        // Одна полка: подпись с пояснением, деревянная доска и SlotsPerShelf мест под
        // карточки. typeof(RectTransform) в конструкторе обязателен: у нового GameObject
        // обычный Transform, GetComponent<RectTransform>() вернул бы null.
        private void BuildShelf(int index, string objectName, string caption, string hint, bool buildingShelf)
        {
            var areaGO = new GameObject(objectName, typeof(RectTransform));
            areaGO.transform.SetParent(panel, false);
            RectTransform area = areaGO.GetComponent<RectTransform>();
            area.anchorMin = new Vector2(0f, 1f);
            area.anchorMax = new Vector2(1f, 1f);
            area.pivot = new Vector2(0.5f, 1f);
            shelfAreas[index] = area;

            captions[index] = CreateText(area, "Caption", caption, 21, FontStyle.Bold, AccentColor, TextAnchor.MiddleLeft);
            hints[index] = CreateText(area, "Hint", hint, 14, FontStyle.Normal, MutedColor, TextAnchor.MiddleRight);

            Image plankImage = CreateImage(area, "Plank", Color.white);
            plankImage.sprite = Plank;
            plankImage.type = Image.Type.Simple; // спрайт доски без рамок — тянется целиком
            plankImage.raycastTarget = false;
            planks[index] = plankImage.rectTransform;

            var row = new ShelfSlot[SlotsPerShelf];
            for (int i = 0; i < SlotsPerShelf; i++)
                row[i] = CreateSlot(area, buildingShelf);
            shelfSlots[index] = row;
        }

        // Карточка товара: тёмная кромка, пергамент, латунная плашка с первой буквой
        // названия (иконок в ассетах пока нет), название, описание и бирка с ценой.
        // Клик по карточке — покупка.
        private ShelfSlot CreateSlot(Transform shelf, bool buildingShelf)
        {
            var slot = new ShelfSlot { IsBuildingShelf = buildingShelf };

            GameObject rootGO = new GameObject("Slot", typeof(RectTransform));
            rootGO.transform.SetParent(shelf, false);
            RectTransform root = rootGO.GetComponent<RectTransform>();
            root.anchorMin = root.anchorMax = new Vector2(0f, 0f);
            root.pivot = new Vector2(0.5f, 0f);
            slot.Root = root;

            GameObject cardGO = new GameObject("Card", typeof(RectTransform));
            cardGO.transform.SetParent(rootGO.transform, false);
            RectTransform card = cardGO.GetComponent<RectTransform>();
            card.anchorMin = card.anchorMax = card.pivot = new Vector2(0.5f, 0f);
            slot.Card = card;

            Image rim = cardGO.AddComponent<Image>(); // тёмная кромка по контуру
            rim.sprite = Shape;
            rim.type = Image.Type.Sliced;
            rim.color = buildingShelf ? BuildingRim : PassiveRim;

            Image face = CreateImage(cardGO.transform, "Face", buildingShelf ? BuildingFace : PassiveFace);
            slot.Face = face.rectTransform;

            Image plaque = CreateImage(cardGO.transform, "Plaque", AccentColor);
            slot.Plaque = plaque.rectTransform;
            slot.LetterText = CreateText(plaque.rectTransform, "Letter", "?", 26, FontStyle.Bold, InkColor, TextAnchor.MiddleCenter);

            slot.NameText = CreateText(cardGO.transform, "Name", "", 17, FontStyle.Bold, InkColor, TextAnchor.MiddleCenter);
            slot.DescText = CreateText(cardGO.transform, "Description", "", 12, FontStyle.Normal, InkMuted, TextAnchor.UpperCenter);

            Image tag = CreateImage(cardGO.transform, "Tag", TagColor);
            slot.Tag = tag.rectTransform;
            slot.TagText = CreateText(tag.rectTransform, "Caption", "", 15, FontStyle.Bold, InkColor, TextAnchor.MiddleCenter);

            var button = cardGO.AddComponent<Button>();
            button.targetGraphic = face;
            button.navigation = NoNavigation;
            var colors = button.colors;
            colors.highlightedColor = new Color(1.06f, 1.06f, 1.06f, 1f);
            colors.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
            colors.disabledColor = new Color(0.72f, 0.72f, 0.72f, 1f);
            button.colors = colors;
            button.onClick.AddListener(() => Buy(slot)); // клик по карточке — покупка
            slot.Button = button;

            // При наведении карточка приподнимается над полкой
            cardGO.AddComponent<ShelfCard>().Init(card, slot);
            slot.Group = cardGO.AddComponent<CanvasGroup>();

            // Табличка "ПРОДАНО" накрывает карточку целиком, когда товар купили.
            // Добавляется последней — рисуется поверх остального.
            GameObject soldGO = new GameObject("Sold", typeof(RectTransform));
            soldGO.transform.SetParent(cardGO.transform, false);
            RectTransform soldRect = soldGO.GetComponent<RectTransform>();
            soldRect.anchorMin = Vector2.zero;
            soldRect.anchorMax = Vector2.one;
            soldRect.offsetMin = soldRect.offsetMax = Vector2.zero;
            Image soldImage = CreateImage(soldGO.transform, "Shade", SoldColor);
            soldImage.raycastTarget = false;
            Text soldText = CreateText(soldGO.transform, "Caption", "ПРОДАНО", 22, FontStyle.Bold, MutedColor, TextAnchor.MiddleCenter);
            soldText.rectTransform.localEulerAngles = new Vector3(0f, 0f, -8f);
            slot.SoldMark = soldGO;
            slot.SoldText = soldText;

            return slot;
        }

        // Наведение на товар: карточка чуть приподнимается над полкой (если её можно купить)
        private class ShelfCard : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
        {
            private RectTransform card;
            private ShelfSlot slot;
            private float liftedBy;

            public void Init(RectTransform cardRect, ShelfSlot owner)
            {
                card = cardRect;
                slot = owner;
            }

            public void OnPointerEnter(PointerEventData eventData)
            {
                if (card == null || slot == null || liftedBy > 0f) return;
                if (slot.Sold || (slot.Button != null && !slot.Button.interactable)) return;
                liftedBy = card.sizeDelta.x * 0.04f;
                card.anchoredPosition += new Vector2(0f, liftedBy);
            }

            public void OnPointerExit(PointerEventData eventData)
            {
                PutDown();
            }

            private void OnDisable()
            {
                PutDown();
            }

            private void PutDown()
            {
                if (card == null || liftedBy <= 0f) return;
                card.anchoredPosition -= new Vector2(0f, liftedBy);
                liftedBy = 0f;
            }
        }

        // --- спрайты ---

        // Белый скруглённый прямоугольник: тонируется Image.color под любой материал
        // лавки (карточки, бирки, плашки, табличка). Рамка спрайта позволяет резать
        // его (Image.Type.Sliced) на любые размеры без сплющенных углов.
        private Sprite Shape
        {
            get
            {
                if (shape == null) shape = MakeRoundedSprite(64, 14);
                return shape;
            }
        }

        private Sprite Plank
        {
            get
            {
                if (plank == null) plank = MakePlankSprite();
                return plank;
            }
        }

        private Image CreateImage(Transform parent, string objectName, Color color)
        {
            var go = new GameObject(objectName);
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<Image>();
            image.sprite = Shape;
            image.type = Image.Type.Sliced;
            image.color = color;
            return image;
        }

        // Скруглённый прямоугольник со сглаженным краем: расстояние до границы
        // считается по формуле, альфа на границе размывается на один пиксель.
        private static Sprite MakeRoundedSprite(int size, int radius)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;

            var pixels = new Color[size * size];
            float half = size / 2f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = Mathf.Abs(x + 0.5f - half) - (half - radius);
                    float py = Mathf.Abs(y + 0.5f - half) - (half - radius);
                    float outside = Mathf.Sqrt(Mathf.Max(px, 0f) * Mathf.Max(px, 0f) + Mathf.Max(py, 0f) * Mathf.Max(py, 0f));
                    float dist = outside + Mathf.Min(Mathf.Max(px, py), 0f) - radius;
                    float alpha = Mathf.Clamp01(0.5f - dist);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply(true);
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0u,
                                 SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
        }

        // Доска полки: волокна вдоль длины, светлее сверху (падает свет), темнее
        // передний край. Детерминированный seed — доска одинаковая при каждом запуске.
        private static Sprite MakePlankSprite()
        {
            const int width = 128;
            const int height = 16;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, true);
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;

            var baseColor = new Color(0.44f, 0.30f, 0.18f);
            var litColor = new Color(0.58f, 0.43f, 0.26f);
            var edgeColor = new Color(0.28f, 0.19f, 0.11f);
            var rnd = new System.Random(20261209);

            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float grain = 0.88f + 0.12f * Mathf.Sin((y + Mathf.Sin(x * 0.09f) * 1.6f) * 0.9f)
                                        + 0.05f * (float)rnd.NextDouble();
                    Color color = baseColor * grain;
                    if (y >= height - 4) color = litColor * grain;  // верхняя грань ловит свет
                    else if (y <= 2) color = edgeColor * grain;     // передний край в тени
                    pixels[y * width + x] = color;
                }
            }

            texture.SetPixels(pixels);
            texture.Apply(true);
            return Sprite.Create(texture, new Rect(0f, 0f, width, height), new Vector2(0.5f, 0.5f), 100f);
        }

        // --- мелочи ---

        // Надпись, по умолчанию растянутая на всю область родителя. Клики не перехватывает.
        private static Text CreateText(Transform parent, string name, string content, int fontSize,
                                       FontStyle style, Color color, TextAnchor alignment)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            text.font = BuiltInUiFont.Load();
            text.text = content;
            text.fontSize = fontSize;
            text.fontStyle = style;
            text.color = color;
            text.alignment = alignment;
            text.raycastTarget = false;

            RectTransform rect = text.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            return text;
        }

        // Привязать прямоугольник к точке родителя (anchor — доли 0..1 его ширины и высоты):
        // position — сдвиг этой точки, size — размер.
        private static void Pin(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        // Растянуть прямоугольник на всю область родителя с отступами от краёв.
        private static void Stretch(RectTransform rect, float left, float bottom, float right, float top)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }
    }
}
