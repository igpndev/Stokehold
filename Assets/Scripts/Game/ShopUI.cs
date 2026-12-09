using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Stokehold
{
    // Магазин: панель слева, выезжает по клику на ярлык у левого края экрана, клавишей M
    // или сама — в конце раунда, когда начислено золото. Продаёт постройки (копия карты
    // уходит в сброс колоды) и пассивки (в слот инвентаря, до конца партии).
    //
    // UI собран из кода, как PassiveBar: обычный Canvas (ScreenSpaceOverlay,
    // sortingOrder 950 — выше полосы пассивок (900), ниже HUD-текста (1000)).
    // Правила покупки (золото, колода, слоты) — в TurnSystem, здесь только показ.
    public class ShopUI : MonoBehaviour
    {
        private const float PanelWidth = 560f;       // ширина панели
        private const float PanelTopMargin = 100f;   // отступ сверху: под строкой "Раунд / Ход / ..." из TurnSystem
        private const float PanelBottomMargin = 40f; // отступ снизу
        private const float TabWidth = 44f;          // ярлык на правом краю панели: по нему её открывают и закрывают
        private const float SlideSpeed = 10f;        // скорость выезда: больше — резче
        private const float RowHeight = 90f;
        private const int CanvasOrder = 950;

        private static readonly Color PanelColor = new Color(0.13f, 0.09f, 0.06f, 0.97f);
        private static readonly Color RowColor = new Color(0.21f, 0.15f, 0.10f, 1f);
        private static readonly Color AccentColor = new Color(0.83f, 0.62f, 0.30f, 1f);
        private static readonly Color TextColor = new Color(0.93f, 0.89f, 0.80f, 1f);
        private static readonly Color MutedColor = new Color(0.72f, 0.66f, 0.56f, 1f);
        private static readonly Color InkColor = new Color(0.14f, 0.11f, 0.08f, 1f);
        private static readonly Color GoldColor = new Color(1f, 0.84f, 0.35f, 1f);
        private static readonly Color ShortageColor = new Color(0.95f, 0.47f, 0.40f, 1f);

        // Кнопки с Navigation.None не берут фокус при клике: Space после покупки
        // не повторит её, а закончит ход, как обычно.
        private static readonly Navigation NoNavigation = new Navigation { mode = Navigation.Mode.None };

        // Одна строка товара: постройка (Building задан) или пассивка (Item задан).
        private class Offer
        {
            public BuildingData Building;
            public ItemData Item;
            public Button BuyButton;
            public Text BuyLabel;
            public Text PriceText;
            public Text NoteText;

            public int Price { get { return Building != null ? Building.Price : Item.Price; } }
            public string Title { get { return Building != null ? Building.DisplayName : Item.DisplayName; } }
        }

        private TurnSystem turns;
        private PassiveInventory passives;
        private RectTransform panel;        // сама панель, ездит влево-вправо
        private RectTransform contentRoot;  // столбец строк внутри прокрутки
        private Vector2 shownPosition;
        private Vector2 hiddenPosition;
        private bool isOpen;
        private Text goldText;
        private Text statusText;
        private int shownGold = -1; // золото на момент последнего Refresh: чит "G" меняет его без покупок
        private readonly List<Offer> offers = new List<Offer>();

        public bool IsOpen { get { return isOpen; } }

        public void Setup(TurnSystem turnSystem, PassiveInventory passiveInventory)
        {
            turns = turnSystem;
            passives = passiveInventory;

            BuildPanel();
            BuildOffers();
            if (turns != null) turns.RoundEnded += Open;
            if (passives != null) passives.Changed += Refresh;

            SetOpen(false);
            panel.anchoredPosition = hiddenPosition; // при старте спрятана, без анимации
            Refresh();
        }

        private void OnDestroy()
        {
            if (turns != null) turns.RoundEnded -= Open;
            if (passives != null) passives.Changed -= Refresh;
        }

        private void Update()
        {
            if (panel == null) return;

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

        public void Toggle()
        {
            SetOpen(!isOpen);
        }

        public void Open()
        {
            SetOpen(true);
        }

        public void Close()
        {
            SetOpen(false);
        }

        private void SetOpen(bool open)
        {
            isOpen = open;
            if (open)
            {
                statusText.text = "";
                Refresh();
            }
        }

        private void OnTabClicked()
        {
            Toggle();
        }

        // Покупка: правила и списание золота — в TurnSystem, панель только показывает итог.
        private void Buy(Offer offer)
        {
            if (turns == null) return;

            bool isBuilding = offer.Building != null;
            bool bought = isBuilding ? turns.TryBuyBuilding(offer.Building) : turns.TryBuyPassive(offer.Item);
            if (bought)
                statusText.text = isBuilding
                    ? "Куплено: " + offer.Title + ". Карта ушла в сброс колоды."
                    : "Куплено: " + offer.Title + ".";
            else
                statusText.text = "Не хватает золота: нужно " + offer.Price + ", есть " + turns.Gold + ".";

            Refresh();
        }

        // Обновить золото и строки: цена краснеет, когда денег не хватает; пассивка,
        // которая уже куплена или для которой нет слота, — с неактивной кнопкой.
        private void Refresh()
        {
            int gold = turns != null ? turns.Gold : 0;
            shownGold = gold;
            goldText.text = "Золото: " + gold;

            foreach (Offer offer in offers)
            {
                offer.PriceText.color = offer.Price <= gold ? GoldColor : ShortageColor;
                if (offer.Item == null)
                {
                    offer.NoteText.text = "в колоде: " + (turns != null ? turns.CountCopies(offer.Building) : 0);
                    continue;
                }

                bool owned = passives != null && passives.Contains(offer.Item);
                bool noSlot = passives == null || passives.IsFull;
                offer.BuyLabel.text = owned ? "Куплено" : noSlot ? "Нет места" : "Купить";
                offer.BuyButton.interactable = !owned && !noSlot;
            }
        }

        // Холст, панель, ярлык для выдвижения, шапка с золотом и список товаров.
        private void BuildPanel()
        {
            var canvasGO = new GameObject("ShopCanvas");
            canvasGO.transform.SetParent(transform, false);
            var canvas = canvasGO.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = CanvasOrder;

            var scaler = canvasGO.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGO.AddComponent<GraphicRaycaster>();

            // Панель прижата к левому краю и тянется почти на всю высоту экрана.
            // Выезд — сдвиг anchoredPosition.x между hiddenPosition и shownPosition.
            var panelImage = CreateImage(canvasGO.transform, "Panel", PanelColor);
            panel = panelImage.rectTransform;
            panel.anchorMin = new Vector2(0f, 0f);
            panel.anchorMax = new Vector2(0f, 1f);
            panel.pivot = new Vector2(0f, 0f);
            panel.offsetMin = new Vector2(0f, PanelBottomMargin);
            panel.offsetMax = new Vector2(PanelWidth, -PanelTopMargin);
            shownPosition = panel.anchoredPosition;
            hiddenPosition = shownPosition - new Vector2(PanelWidth + 2f, 0f); // за левым краем, ярлык остаётся виден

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

            // Шапка: название слева, золото справа
            Text title = CreateText(panel, "Title", "МАГАЗИН", 34, FontStyle.Bold, AccentColor, TextAnchor.MiddleLeft);
            Pin(title.rectTransform, new Vector2(0f, 1f), new Vector2(24f, -18f), new Vector2(300f, 48f));

            goldText = CreateText(panel, "Gold", "", 26, FontStyle.Bold, GoldColor, TextAnchor.MiddleRight);
            Pin(goldText.rectTransform, new Vector2(1f, 1f), new Vector2(-20f, -22f), new Vector2(220f, 40f));

            // Строка под списком: чем закончилась последняя покупка
            statusText = CreateText(panel, "Status", "", 18, FontStyle.Normal, MutedColor, TextAnchor.MiddleLeft);
            Pin(statusText.rectTransform, new Vector2(0f, 0f), new Vector2(24f, 10f), new Vector2(PanelWidth - 48f, 28f));

            BuildList();
        }

        // Список товаров: прокручивается колесом мыши и перетаскиванием.
        private void BuildList()
        {
            var scrollGO = new GameObject("Scroll");
            scrollGO.transform.SetParent(panel, false);
            var scroll = scrollGO.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;
            RectTransform scrollRect = scrollGO.GetComponent<RectTransform>();
            Stretch(scrollRect, 14f, 44f, 14f, 72f);

            // Рамка просмотра обрезает строки, которые не поместились
            var viewportImage = CreateImage(scrollRect, "Viewport", new Color(0f, 0f, 0f, 0.22f));
            RectTransform viewport = viewportImage.rectTransform;
            Stretch(viewport, 0f, 0f, 12f, 0f); // справа место под полосу прокрутки
            viewport.gameObject.AddComponent<RectMask2D>();

            // Тонкая полоса прокрутки справа; сама прячется, когда весь список помещается
            var trackImage = CreateImage(scrollRect, "Scrollbar", new Color(0f, 0f, 0f, 0.3f));
            RectTransform track = trackImage.rectTransform;
            track.anchorMin = new Vector2(1f, 0f);
            track.anchorMax = Vector2.one;
            track.pivot = new Vector2(1f, 0.5f);
            track.anchoredPosition = Vector2.zero;
            track.sizeDelta = new Vector2(10f, 0f);

            var handleImage = CreateImage(track, "Handle", AccentColor);
            RectTransform handle = handleImage.rectTransform;
            handle.anchorMin = Vector2.zero;
            handle.anchorMax = Vector2.one;
            handle.offsetMin = handle.offsetMax = Vector2.zero; // длину ползунка Scrollbar задаёт якорями сам

            var scrollbar = trackImage.gameObject.AddComponent<Scrollbar>();
            scrollbar.navigation = NoNavigation;
            scrollbar.handleRect = handleImage.rectTransform;
            scrollbar.targetGraphic = handleImage;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHide;

            // Содержимое: столбец строк, высоту задаёт ContentSizeFitter
            var contentGO = new GameObject("Content");
            contentGO.transform.SetParent(viewport, false);
            var layout = contentGO.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 6f;
            layout.padding = new RectOffset(8, 8, 8, 8);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            contentGO.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            contentRoot = contentGO.GetComponent<RectTransform>();
            contentRoot.anchorMin = new Vector2(0f, 1f);
            contentRoot.anchorMax = Vector2.one;
            contentRoot.pivot = new Vector2(0.5f, 1f);
            contentRoot.anchoredPosition = Vector2.zero;
            contentRoot.sizeDelta = Vector2.zero;

            scroll.viewport = viewport;
            scroll.content = contentRoot;
        }

        // Заполнить список: сначала постройки из каталога, потом пассивки.
        private void BuildOffers()
        {
            var buildings = new List<BuildingData>();
            foreach (BuildingData data in BuildingCatalogAsset.Load())
                if (data != null) buildings.Add(data);

            var items = new List<ItemData>();
            foreach (ItemData item in PassiveCatalogAsset.Load())
                if (item != null) items.Add(item);

            if (buildings.Count > 0)
            {
                AddHeader("Постройки — карта уходит в колоду");
                foreach (BuildingData data in buildings) offers.Add(CreateOffer(data, null));
            }
            if (items.Count > 0)
            {
                AddHeader("Пассивки — до конца партии");
                foreach (ItemData item in items) offers.Add(CreateOffer(null, item));
            }
        }

        private void AddHeader(string caption)
        {
            Text header = CreateText(contentRoot, "Header", caption, 20, FontStyle.Bold, AccentColor, TextAnchor.MiddleLeft);
            header.gameObject.AddComponent<LayoutElement>().preferredHeight = 34f;
        }

        // Строка товара: иконка, название, описание, цена и кнопка "Купить".
        private Offer CreateOffer(BuildingData building, ItemData item)
        {
            bool isBuilding = building != null;
            string title = isBuilding ? building.DisplayName : item.DisplayName;
            string description = isBuilding ? building.Description : item.Description;
            Sprite icon = isBuilding ? building.Icon : item.Icon;

            var rowImage = CreateImage(contentRoot, "Offer_" + title, RowColor);
            RectTransform row = rowImage.rectTransform;
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = RowHeight;

            // Иконка слева; если спрайта нет — плашка с первой буквой названия, как в PassiveBar
            var iconImage = CreateImage(row, "Icon", AccentColor);
            iconImage.raycastTarget = false;
            Pin(iconImage.rectTransform, new Vector2(0f, 0.5f), new Vector2(10f, 0f), new Vector2(60f, 60f));
            if (icon != null)
            {
                iconImage.sprite = icon;
                iconImage.color = Color.white;
                iconImage.preserveAspect = true;
            }
            else
            {
                CreateText(iconImage.rectTransform, "Letter", Letter(title), 32, FontStyle.Bold, InkColor, TextAnchor.MiddleCenter);
            }

            // Название сверху, описание под ним; справа место для цены и кнопки
            Text nameText = CreateText(row, "Name", title, 23, FontStyle.Bold, TextColor, TextAnchor.MiddleLeft);
            Stretch(nameText.rectTransform, 82f, 54f, 128f, 6f);

            Text descriptionText = CreateText(row, "Description", description, 16, FontStyle.Normal, MutedColor, TextAnchor.UpperLeft);
            Stretch(descriptionText.rectTransform, 82f, 7f, 128f, 41f);

            Text priceText = CreateText(row, "Price", "", 19, FontStyle.Bold, GoldColor, TextAnchor.MiddleRight);
            Pin(priceText.rectTransform, new Vector2(1f, 1f), new Vector2(-10f, -6f), new Vector2(108f, 26f));

            Button buyButton = CreateButton(row, "Buy", "Купить", out Text buyLabel);
            Pin((RectTransform)buyButton.transform, new Vector2(1f, 0f), new Vector2(-10f, 26f), new Vector2(108f, 32f));

            Text noteText = CreateText(row, "Note", "", 15, FontStyle.Normal, MutedColor, TextAnchor.MiddleRight);
            Pin(noteText.rectTransform, new Vector2(1f, 0f), new Vector2(-10f, 6f), new Vector2(108f, 18f));

            var offer = new Offer
            {
                Building = building,
                Item = item,
                BuyButton = buyButton,
                BuyLabel = buyLabel,
                PriceText = priceText,
                NoteText = noteText
            };
            priceText.text = offer.Price + " зол.";
            buyButton.onClick.AddListener(() => Buy(offer));
            return offer;
        }

        // Кнопка: латунная плашка с тёмной надписью. Прямоугольник задаёт вызывающий.
        private Button CreateButton(Transform parent, string name, string caption, out Text captionText)
        {
            var image = CreateImage(parent, name, AccentColor);
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.navigation = NoNavigation;

            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f, 1f);
            colors.pressedColor = new Color(0.78f, 0.78f, 0.78f, 1f);
            colors.disabledColor = new Color(0.55f, 0.55f, 0.55f, 0.6f);
            button.colors = colors;

            captionText = CreateText(image.rectTransform, "Caption", caption, 18, FontStyle.Bold, InkColor, TextAnchor.MiddleCenter);
            captionText.horizontalOverflow = HorizontalWrapMode.Overflow; // подпись всегда в одну строку
            return button;
        }

        private static string Letter(string title)
        {
            return string.IsNullOrEmpty(title) ? "?" : title.Substring(0, 1);
        }

        private static Image CreateImage(Transform parent, string name, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var image = go.AddComponent<Image>();
            image.color = color;
            return image;
        }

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
