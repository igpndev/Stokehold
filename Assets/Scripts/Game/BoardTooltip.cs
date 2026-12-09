using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace Stokehold
{
    // Плавающая панель-подсказка у курсора: карта в руке и здание на доске.
    // API прежний: Ensure(), Show(title, description), Hide(), Instance.
    //
    // Что исправлено по сравнению с предыдущей версией:
    //  1) Описание не показывалось: у Text описания якоря были растянуты только по X,
    //     а offsetMin/offsetMax по Y давали высоту -46 (отрицательную). Теперь описание
    //     растянуто по обеим осям с отступами сверху (под заголовок) и снизу.
    //  2) Показ/скрытие через CanvasGroup.alpha, а не SetActive: при каждом наведении
    //     больше не пересоздаётся вся иерархия UI.
    //  3) Символы (латиница, кириллица, цифры, знаки) один раз запрашиваются у
    //     динамического шрифта при создании. Раньше каждый новый символ в описании
    //     перестраивал текстуру шрифта, а при этом перегенерировались все Text на экране.
    //  4) Заголовок без Bold: жирное начертание это отдельный набор глифов в атласе.
    public class BoardTooltip : MonoBehaviour
    {
        public static BoardTooltip Instance { get; private set; }

        public static BoardTooltip Ensure()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("BoardTooltip");
            Instance = go.AddComponent<BoardTooltip>();
            Instance.Initialize();
            return Instance;
        }

        private const float PanelW = 380f;
        private const float PanelH = 210f;
        private const float DescBottomWithFooter = 38f;
        private const float DescBottomNoFooter = 10f;
        private const float EdgeOffset = 16f;
        private const int TitleSize = 22;
        private const int SubSize = 17;
        private const int DescSize = 19;
        private const float DescTopWithType = -70f;
        private const float DescTopNoType = -46f;

        private GameObject panel;
        private RectTransform panelRect;
        private CanvasGroup group;
        private Text titleText;
        private Text subtitleText;
        private Text footerText;
        private Text descText;
        private RectTransform descRect;
        private bool visible;

        private Vector2 lastMousePos;
        private bool mouseInitialized;

        private void Awake()
        {
            Initialize();
            Hide();
        }

        private void Initialize()
        {
            if (panel != null) return;
            BuildCanvas();
        }

        private void BuildCanvas()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1500;
            // Без CanvasScaler: координаты это пиксели экрана. GraphicRaycaster не нужен.

            panel = new GameObject("Panel");
            panel.transform.SetParent(canvas.transform, false);
            var image = panel.AddComponent<Image>();
            image.color = new Color(0.08f, 0.08f, 0.1f, 0.94f);
            image.raycastTarget = false;

            group = panel.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;

            panelRect = image.rectTransform;
            panelRect.sizeDelta = new Vector2(PanelW, PanelH);
            panelRect.pivot = new Vector2(0f, 1f);                       // pivot: верхний левый угол
            panelRect.anchorMin = panelRect.anchorMax = Vector2.zero;    // anchoredPosition от левого нижнего угла

            Font font = BuiltInUiFont.Load();

            // Заголовок: полоса сверху на всю ширину, высота 36.
            var titleGO = new GameObject("Title");
            titleGO.transform.SetParent(panel.transform, false);
            titleText = titleGO.AddComponent<Text>();
            titleText.font = font;
            titleText.fontSize = TitleSize;
            titleText.color = new Color(0.97f, 0.93f, 0.82f);
            titleText.alignment = TextAnchor.UpperLeft;
            titleText.horizontalOverflow = HorizontalWrapMode.Wrap;
            titleText.verticalOverflow = VerticalWrapMode.Truncate;
            titleText.raycastTarget = false;
            var tRect = titleText.rectTransform;
            tRect.anchorMin = new Vector2(0f, 1f);
            tRect.anchorMax = new Vector2(1f, 1f);
            tRect.pivot = new Vector2(0.5f, 1f);
            tRect.sizeDelta = new Vector2(-24f, 36f);        // по X: ширина панели минус по 12 с боков
            tRect.anchoredPosition = new Vector2(0f, -10f);  // 10 px от верха

            // Строка с типом здания под заголовком (цвет зависит от типа).
            var subGO = new GameObject("Subtitle");
            subGO.transform.SetParent(panel.transform, false);
            subtitleText = subGO.AddComponent<Text>();
            subtitleText.font = font;
            subtitleText.fontSize = SubSize;
            subtitleText.alignment = TextAnchor.UpperLeft;
            subtitleText.horizontalOverflow = HorizontalWrapMode.Overflow;
            subtitleText.verticalOverflow = VerticalWrapMode.Truncate;
            subtitleText.raycastTarget = false;
            var sRect = subtitleText.rectTransform;
            sRect.anchorMin = new Vector2(0f, 1f);
            sRect.anchorMax = new Vector2(1f, 1f);
            sRect.pivot = new Vector2(0.5f, 1f);
            sRect.sizeDelta = new Vector2(-24f, 24f);
            sRect.anchoredPosition = new Vector2(0f, -40f);

            // Нижняя строка (стоимость в энергии), прижата к низу панели.
            var footGO = new GameObject("Footer");
            footGO.transform.SetParent(panel.transform, false);
            footerText = footGO.AddComponent<Text>();
            footerText.font = font;
            footerText.fontSize = SubSize;
            footerText.color = new Color(0.96f, 0.84f, 0.45f);
            footerText.alignment = TextAnchor.LowerLeft;
            footerText.horizontalOverflow = HorizontalWrapMode.Overflow;
            footerText.verticalOverflow = VerticalWrapMode.Truncate;
            footerText.raycastTarget = false;
            var fRect = footerText.rectTransform;
            fRect.anchorMin = new Vector2(0f, 0f);
            fRect.anchorMax = new Vector2(1f, 0f);
            fRect.pivot = new Vector2(0.5f, 0f);
            fRect.sizeDelta = new Vector2(-24f, 26f);
            fRect.anchoredPosition = new Vector2(0f, 10f);

            // Описание: растянуто на всю панель, с отступами 12 по бокам, 10 снизу и 46 сверху
            // (под заголовок). Обе оси растянуты, поэтому offsetMin/offsetMax работают как ожидается.
            var descGO = new GameObject("Description");
            descGO.transform.SetParent(panel.transform, false);
            descText = descGO.AddComponent<Text>();
            descText.font = font;
            descText.fontSize = DescSize;
            descText.color = new Color(0.86f, 0.83f, 0.74f);
            descText.alignment = TextAnchor.UpperLeft;
            descText.horizontalOverflow = HorizontalWrapMode.Wrap;
            descText.verticalOverflow = VerticalWrapMode.Overflow;
            descText.raycastTarget = false;
            var dRect = descText.rectTransform;
            descRect = dRect;
            dRect.anchorMin = Vector2.zero;
            dRect.anchorMax = Vector2.one;
            dRect.offsetMin = new Vector2(12f, DescBottomNoFooter);
            dRect.offsetMax = new Vector2(-12f, DescTopNoType);

            PrewarmGlyphs(font);
        }

        // Один раз просим шрифт сразу создать нужные символы в текстуре: чтобы первое
        // наведение на новое описание не вызывало перестройку текстуры шрифта.
        private static void PrewarmGlyphs(Font font)
        {
            if (font == null) return;
            var sb = new StringBuilder();
            for (char c = ' '; c <= '~'; c++) sb.Append(c);           // латиница, цифры, знаки
            for (char c = '\u0410'; c <= '\u044F'; c++) sb.Append(c); // А-я
            sb.Append('\u0401').Append('\u0451');                     // Ё, ё
            sb.Append("\u00D7\u2192\u2014\u00AB\u00BB");              // × → — « »
            string chars = sb.ToString();
            font.RequestCharactersInTexture(chars, TitleSize, FontStyle.Normal);
            font.RequestCharactersInTexture(chars, SubSize, FontStyle.Normal);
            font.RequestCharactersInTexture(chars, DescSize, FontStyle.Normal);
        }

        // Без типа (для подсказок, где тип не нужен).
        public void Show(string title, string description)
        {
            ShowInternal(title, description, null, Color.white, null);
        }

        // С типом здания: под заголовком строка с названием типа («Природа») в цвете типа.
        public void Show(string title, string description, BuildingType type)
        {
            ShowInternal(title, description, TypeName(type), TypeColor(type), null);
        }

        // С типом и стоимостью в энергии: стоимость выводится самой нижней строкой.
        public void Show(string title, string description, BuildingType type, int energyCost)
        {
            ShowInternal(title, description, TypeName(type), TypeColor(type), "Энергия: " + energyCost);
        }

        public static string TypeName(BuildingType type)
        {
            switch (type)
            {
                case BuildingType.Nature: return "Природа";
                case BuildingType.City: return "Город";
                case BuildingType.Mechanism: return "Механизм";
                default: return type.ToString();
            }
        }

        public static Color TypeColor(BuildingType type)
        {
            switch (type)
            {
                case BuildingType.Nature: return new Color(0.55f, 0.82f, 0.45f);
                case BuildingType.City: return new Color(0.72f, 0.78f, 0.92f);
                case BuildingType.Mechanism: return new Color(0.92f, 0.62f, 0.35f);
                default: return Color.white;
            }
        }

        private void ShowInternal(string title, string description, string subtitle, Color subtitleColor, string footer)
        {
            if (string.IsNullOrEmpty(title)) { Hide(); return; }
            if (panel == null) Initialize();

            string desc = description ?? "";
            if (titleText.text != title) titleText.text = title;
            if (descText.text != desc) descText.text = desc;

            bool hasSubtitle = !string.IsNullOrEmpty(subtitle);
            if (subtitleText.gameObject.activeSelf != hasSubtitle) subtitleText.gameObject.SetActive(hasSubtitle);
            if (hasSubtitle)
            {
                if (subtitleText.text != subtitle) subtitleText.text = subtitle;
                subtitleText.color = subtitleColor;
            }
            bool hasFooter = !string.IsNullOrEmpty(footer);
            if (footerText.gameObject.activeSelf != hasFooter) footerText.gameObject.SetActive(hasFooter);
            if (hasFooter && footerText.text != footer) footerText.text = footer;

            descRect.offsetMax = new Vector2(-12f, hasSubtitle ? DescTopWithType : DescTopNoType);
            descRect.offsetMin = new Vector2(12f, hasFooter ? DescBottomWithFooter : DescBottomNoFooter);

            visible = true;
            group.alpha = 1f;

            Vector2 mouse = GetMousePos();
            lastMousePos = mouse;
            mouseInitialized = true;
            UpdatePosition(mouse);
        }

        public void Hide()
        {
            visible = false;
            if (group != null) group.alpha = 0f;
        }

        private void Update()
        {
            if (!visible) return;
            Vector2 mouse = GetMousePos();
            if (mouseInitialized && (mouse - lastMousePos).sqrMagnitude < 1f) return;
            lastMousePos = mouse;
            mouseInitialized = true;
            UpdatePosition(mouse);
        }

        private void UpdatePosition(Vector2 mouse)
        {
            float x = mouse.x + EdgeOffset;
            float y = mouse.y - EdgeOffset;

            if (x + PanelW > Screen.width - EdgeOffset) x = mouse.x - PanelW - EdgeOffset;
            if (y - PanelH < EdgeOffset) y = mouse.y + EdgeOffset + PanelH;

            if (x < EdgeOffset) x = EdgeOffset;
            if (x + PanelW > Screen.width - EdgeOffset) x = Screen.width - PanelW - EdgeOffset;
            if (y > Screen.height - EdgeOffset) y = Screen.height - EdgeOffset;
            if (y - PanelH < EdgeOffset) y = PanelH + EdgeOffset;

            panelRect.anchoredPosition = new Vector2(x, y);
        }

        private static Vector2 GetMousePos()
        {
            return UnityEngine.InputSystem.Mouse.current != null
                ? UnityEngine.InputSystem.Mouse.current.position.ReadValue()
                : Vector2.zero;
        }
    }
}