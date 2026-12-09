using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Stokehold;
using Stokehold.Core;

// Колода на столе: стопка карт + кликабельная область. По клику открывает
// панель "Колода" со списком построек и количеством каждой.
// Список обёрнут в ScrollRect, чтобы строки не вылезали за панель.
public class DeckView : MonoBehaviour
{
    private Deck deck;
    private Transform stackTransform;       // видимая стопка на столе
    private Text stackCountText;             // надпись "N" над стопкой
    private GameObject panel;                // модальная панель "Колода"
    private GameObject dim;                  // затемняющий фон (активен только с панелью)
    private Text panelTitle;
    private Transform panelListRoot;         // контейнер строк (Content)
    private RectTransform panelListContent;  // RectTransform того же Content
    private ScrollRect panelScroll;          // для сброса прокрутки
    private bool panelOpen;
    private bool initialized;

    private const float PanelW = 460f;
    private const float PanelH = 620f;
    private const float RowH = 52f;
    private const float RowGap = 6f;
    private const float SidePad = 22f;
    private const float HeaderH = 64f;       // заголовок + кнопка X
    private const float CloseBtnSize = 44f;

    private static readonly Color PanelColor = new Color(0.10f, 0.08f, 0.06f, 0.97f);
    private static readonly Color RowColor = new Color(0.18f, 0.14f, 0.09f, 0.80f);
    private static readonly Color RowAltColor = new Color(0.14f, 0.10f, 0.07f, 0.80f);
    private static readonly Color TextColor = new Color(0.93f, 0.89f, 0.80f, 1f);
    private static readonly Color AccentColor = new Color(0.93f, 0.76f, 0.44f, 1f);
    private static readonly Color DimColor = new Color(0.50f, 0.46f, 0.36f, 1f);
    private static readonly Color StackColor = new Color(0.18f, 0.14f, 0.10f, 1f);
    private static readonly Color BtnColor = new Color(0.40f, 0.28f, 0.14f, 1f);

    public void Setup(Deck deck, Vector3 stackPosition, Vector2 stackSize, Transform parent)
    {
        this.deck = deck;
        BuildStack(stackPosition, stackSize, parent);
        BuildPanel();
        initialized = true;

        if (deck != null) deck.PilesChanged += OnPilesChanged;
        OnPilesChanged();
    }

    private void OnDestroy()
    {
        if (deck != null) deck.PilesChanged -= OnPilesChanged;
    }

    // Берём префаб Card (правильная ориентация/размер/материал) и снимаем
    // CardHover/CardDrag/CardInfo, чтобы клик по стопке открывал панель,
    // а не перетаскивал её как карту.
    private void BuildStack(Vector3 stackPosition, Vector2 stackSize, Transform parent)
    {
        GameObject stackGO;
        GameObject cardPrefab = Resources.Load<GameObject>("Prefabs/Card");

        if (cardPrefab != null)
        {
            stackGO = Object.Instantiate(cardPrefab, stackPosition, cardPrefab.transform.rotation, parent);
            stackGO.transform.localScale = new Vector3(stackSize.x, stackSize.y, 1f);
            stackGO.name = "DeckStack";

            foreach (var c in stackGO.GetComponents<Component>())
            {
                if (c is CardHover || c is CardDrag || c is CardInfo)
                    Object.Destroy(c);
            }
        }
        else
        {
            // Запасной вариант: quad с "рубашкой" карты.
            stackGO = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var defaultCol = stackGO.GetComponent<Collider>();
            if (defaultCol != null) Object.Destroy(defaultCol);

            stackGO.transform.SetParent(parent, false);
            stackGO.transform.position = stackPosition;
            // -90° по X: нормаль квада (+Z) смотрит вверх (+Y), как карта на столе.
            stackGO.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
            stackGO.transform.localScale = new Vector3(stackSize.x, stackSize.y, 1f);
            stackGO.name = "DeckStack";

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            MeshRenderer mr = stackGO.GetComponent<MeshRenderer>();
            if (mr != null)
            {
                if (lit != null)
                {
                    var mat = new Material(lit);
                    mat.SetColor("_BaseColor", StackColor);
                    if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.10f);
                    mr.sharedMaterial = mat;
                }
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            var box = stackGO.AddComponent<BoxCollider>();
            box.size = new Vector3(1f, 1f, 0.01f);
            box.center = Vector3.zero;
        }

        stackTransform = stackGO.transform;

        Transform visual = stackTransform.Find("Visual");
        if (visual == null) visual = stackTransform;
        AddCountLabel(visual, stackSize);

        stackGO.AddComponent<DeckStackClick>().Init(this);
    }

    // Надпись "N" — тот же шаблон, что CardFactory.AddFace: Canvas в world
    // space + localRotation (0, 0, 180), чтобы текст читался с экрана.
    private void AddCountLabel(Transform visual, Vector2 stackSize)
    {
        GameObject faceGO = new GameObject("DeckCountFace");
        faceGO.transform.SetParent(visual, false);
        faceGO.transform.localPosition = new Vector3(0f, 0f, -0.002f);
        faceGO.transform.localRotation = Quaternion.Euler(0f, 0f, 180f);
        faceGO.transform.localScale = new Vector3(
            0.001f / Mathf.Max(stackSize.x, 0.0001f),
            0.001f / Mathf.Max(stackSize.y, 0.0001f),
            0.001f);

        Canvas face = faceGO.AddComponent<Canvas>();
        face.renderMode = RenderMode.WorldSpace;
        RectTransform faceRect = faceGO.GetComponent<RectTransform>();
        faceRect.sizeDelta = new Vector2(stackSize.x * 1000f, stackSize.y * 1000f);

        var textGO = new GameObject("Count");
        textGO.transform.SetParent(faceRect, false);
        stackCountText = textGO.AddComponent<Text>();
        stackCountText.font = BuiltInUiFont.Load();
        stackCountText.fontSize = 56;
        stackCountText.color = new Color(0.05f, 0.05f, 0.05f, 1f);
        stackCountText.alignment = TextAnchor.MiddleCenter;
        stackCountText.raycastTarget = false;
        var textRect = stackCountText.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = textRect.offsetMax = Vector2.zero;
    }

    private void BuildPanel()
    {
        var canvasGO = new GameObject("DeckViewCanvas");
        canvasGO.transform.SetParent(transform, false);
        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1100;
        canvasGO.AddComponent<GraphicRaycaster>();

        // Затемняющий фон. Активен ТОЛЬКО вместе с панелью, иначе перекрывает
        // клики по картам/доске.
        var dimGO = new GameObject("Dim");
        dimGO.transform.SetParent(canvasGO.transform, false);
        var dimImg = dimGO.AddComponent<Image>();
        dimImg.color = new Color(0f, 0f, 0f, 0.55f);
        dimImg.raycastTarget = true; // клик по фону закрывает
        var dimRect = dimImg.rectTransform;
        dimRect.anchorMin = Vector2.zero;
        dimRect.anchorMax = Vector2.one;
        dimRect.offsetMin = dimRect.offsetMax = Vector2.zero;
        dim = dimGO;

        panel = new GameObject("Panel");
        panel.transform.SetParent(canvasGO.transform, false);
        var panelImg = panel.AddComponent<Image>();
        panelImg.color = PanelColor;
        panelImg.raycastTarget = true;
        var panelRect = panelImg.rectTransform;
        panelRect.sizeDelta = new Vector2(PanelW, PanelH);
        panelRect.anchorMin = panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.pivot = new Vector2(0.5f, 0.5f);
        panelRect.anchoredPosition = Vector2.zero;

        var titleGO = new GameObject("Title");
        titleGO.transform.SetParent(panel.transform, false);
        panelTitle = titleGO.AddComponent<Text>();
        panelTitle.font = BuiltInUiFont.Load();
        panelTitle.fontSize = 30;
        panelTitle.color = TextColor;
        panelTitle.alignment = TextAnchor.MiddleLeft;
        panelTitle.raycastTarget = false;
        var tRect = panelTitle.rectTransform;
        tRect.anchorMin = new Vector2(0f, 1f);
        tRect.anchorMax = new Vector2(1f, 1f);
        tRect.pivot = new Vector2(0f, 1f);
        tRect.offsetMin = new Vector2(SidePad, -HeaderH - 6f);
        tRect.offsetMax = new Vector2(-SidePad - CloseBtnSize - 8f, -10f);

        // Кнопка "X" в правом верхнем углу панели.
        var btnGO = new GameObject("CloseBtn");
        btnGO.transform.SetParent(panel.transform, false);
        var btnImg = btnGO.AddComponent<Image>();
        btnImg.color = BtnColor;
        var btnRect = btnImg.rectTransform;
        btnRect.anchorMin = new Vector2(1f, 1f);
        btnRect.anchorMax = new Vector2(1f, 1f);
        btnRect.pivot = new Vector2(1f, 1f);
        btnRect.sizeDelta = new Vector2(CloseBtnSize, CloseBtnSize);
        btnRect.anchoredPosition = new Vector2(-SidePad, -SidePad);

        var btn = btnGO.AddComponent<Button>();
        btn.targetGraphic = btnImg;
        var nav = new Navigation { mode = Navigation.Mode.None };
        btn.navigation = nav;

        var btnTextGO = new GameObject("X");
        btnTextGO.transform.SetParent(btnGO.transform, false);
        var btnText = btnTextGO.AddComponent<Text>();
        btnText.font = BuiltInUiFont.Load();
        btnText.fontSize = 28;
        btnText.color = TextColor;
        btnText.alignment = TextAnchor.MiddleCenter;
        btnText.text = "X";
        btnText.raycastTarget = false;
        var btnTextRect = btnText.rectTransform;
        btnTextRect.anchorMin = Vector2.zero;
        btnTextRect.anchorMax = Vector2.one;
        btnTextRect.offsetMin = btnTextRect.offsetMax = Vector2.zero;

        btn.onClick.AddListener(Close);

        var dimButton = dimGO.AddComponent<Button>();
        dimButton.targetGraphic = dimImg;
        dimButton.navigation = nav;
        dimButton.onClick.AddListener(Close);

        // --- ScrollRect: Viewport -> Content ---
        // RectMask2D обрезает строки по границам viewport, ScrollRect катает
        // Content вертикально. Высоту Content задаём вручную в RebuildPanel,
        // поэтому ContentSizeFitter тут не нужен.
        var scrollGO = new GameObject("ListScroll");
        scrollGO.transform.SetParent(panel.transform, false);
        panelScroll = scrollGO.AddComponent<ScrollRect>();
        var scrollRt = panelScroll.GetComponent<RectTransform>();
        scrollRt.anchorMin = new Vector2(0f, 0f);
        scrollRt.anchorMax = new Vector2(1f, 1f);
        scrollRt.pivot = new Vector2(0.5f, 1f);
        scrollRt.offsetMin = new Vector2(SidePad, SidePad);
        scrollRt.offsetMax = new Vector2(-SidePad, -HeaderH - 10f);
        panelScroll.horizontal = false;
        panelScroll.vertical = true;
        panelScroll.movementType = ScrollRect.MovementType.Clamped;
        panelScroll.scrollSensitivity = 40f;

        // Viewport с маской. raycastTarget = true нужен, чтобы колесо мыши
        // доходило до ScrollRect.
        var viewportGO = new GameObject("Viewport");
        viewportGO.transform.SetParent(scrollGO.transform, false);
        var viewportImg = viewportGO.AddComponent<Image>();
        viewportImg.color = new Color(0f, 0f, 0f, 0f);
        viewportImg.raycastTarget = true;
        var viewportRt = viewportImg.rectTransform;
        viewportRt.anchorMin = Vector2.zero;
        viewportRt.anchorMax = Vector2.one;
        viewportRt.offsetMin = viewportRt.offsetMax = Vector2.zero;
        var mask = viewportGO.AddComponent<RectMask2D>();
        mask.padding = Vector4.zero;

        // Content: растёт вниз, строки кладутся с anchoredPosition = -y.
        var contentGO = new GameObject("Content");
        contentGO.transform.SetParent(viewportGO.transform, false);
        var contentRt = contentGO.AddComponent<RectTransform>();
        contentRt.anchorMin = new Vector2(0f, 1f);
        contentRt.anchorMax = new Vector2(1f, 1f);
        contentRt.pivot = new Vector2(0.5f, 1f);
        contentRt.offsetMin = new Vector2(0f, 0f);
        contentRt.offsetMax = new Vector2(0f, 0f);
        contentRt.sizeDelta = new Vector2(0f, 0f);

        panelScroll.viewport = viewportRt;
        panelScroll.content = contentRt;

        panelListRoot = contentRt;
        panelListContent = contentRt;

        dim.SetActive(false);
        panel.SetActive(false);
    }

    private void Update()
    {
        if (!initialized) return;

        if (panelOpen && UnityEngine.InputSystem.Keyboard.current != null
            && UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame)
            Close();
    }

    public void Open()
    {
        if (!initialized || panel == null) return;
        panelOpen = true;
        panel.SetActive(true);
        if (dim != null) dim.SetActive(true);
        RebuildPanel();
    }

    public void Close()
    {
        if (!initialized || panel == null) return;
        panelOpen = false;
        panel.SetActive(false);
        if (dim != null) dim.SetActive(false);
        if (BoardTooltip.Instance != null) BoardTooltip.Instance.Hide();
    }

    private void OnPilesChanged()
    {
        if (!initialized) return;

        int inDraw = deck != null ? deck.DrawPile.Count : 0;
        if (stackCountText != null)
            stackCountText.text = inDraw.ToString();

        if (panelOpen) RebuildPanel();
    }

    private void RebuildPanel()
    {
        if (deck == null || panelListRoot == null) return;

        for (int i = panelListRoot.childCount - 1; i >= 0; i--)
        {
            var child = panelListRoot.GetChild(i);
            if (child != null) Object.Destroy(child.gameObject);
        }

        // Группируем карты по BuildingData (по ссылке SO — уникальные объекты).
        var groups = new Dictionary<BuildingData, int>();
        foreach (Card c in deck.DrawPile) AddTo(groups, c);
        foreach (Card c in deck.Hand) AddTo(groups, c);
        foreach (Card c in deck.DiscardPile) AddTo(groups, c);

        if (panelTitle != null)
            panelTitle.text = $"Колода ({deck.TotalCards} карт)";

        // Сортируем: по типу, потом по имени — так удобнее читать.
        var entries = new List<KeyValuePair<BuildingData, int>>(groups);
        entries.Sort((a, b) =>
        {
            int t = a.Key.Type.CompareTo(b.Key.Type);
            return t != 0 ? t : string.Compare(a.Key.DisplayName, b.Key.DisplayName, System.StringComparison.OrdinalIgnoreCase);
        });

        float y = 0f;
        for (int i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            var row = CreateRow(e.Key, e.Value, i, y);
            row.transform.SetParent(panelListRoot, false);
            y += RowH + RowGap;
        }

        // ContentSizeFitter не учтёт строки (они позиционируются вручную),
        // поэтому высоту Content задаём сами. Без зазора после последней строки.
        if (panelListContent != null)
        {
            float h = entries.Count > 0 ? y - RowGap : 0f;
            panelListContent.sizeDelta = new Vector2(panelListContent.sizeDelta.x, h);
        }

        // Сбросить прокрутку вверх при открытии / перестройке.
        if (panelScroll != null)
            panelScroll.verticalNormalizedPosition = 1f;
    }

    private static void AddTo(Dictionary<BuildingData, int> g, Card card)
    {
        var bc = card as BuildingCard;
        if (bc == null || bc.Data == null) return;
        BuildingData d = bc.Data;
        if (!g.ContainsKey(d)) g[d] = 0;
        g[d] = g[d] + 1;
    }

    // Строка: цветной индикатор типа + имя (слева) + "×N" (справа).
    // При наведении показывает BoardTooltip — тот же, что у карт и зданий.
    private GameObject CreateRow(BuildingData data, int count, int index, float y)
    {
        var go = new GameObject("Row_" + data.DisplayName);
        var img = go.AddComponent<Image>();
        img.color = (index & 1) == 0 ? RowColor : RowAltColor;
        img.raycastTarget = true; // для тултипа по наведению
        var rect = img.rectTransform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.sizeDelta = new Vector2(0f, RowH);
        rect.anchoredPosition = new Vector2(0f, -y);

        var indGO = new GameObject("TypeInd");
        indGO.transform.SetParent(go.transform, false);
        var indImg = indGO.AddComponent<Image>();
        indImg.color = BoardTooltip.TypeColor(data.Type);
        indImg.raycastTarget = false;
        var indRect = indImg.rectTransform;
        indRect.anchorMin = new Vector2(0f, 0.5f);
        indRect.anchorMax = new Vector2(0f, 0.5f);
        indRect.pivot = new Vector2(0f, 0.5f);
        indRect.sizeDelta = new Vector2(8f, RowH - 12f);
        indRect.anchoredPosition = new Vector2(8f, 0f);

        var nameGO = new GameObject("Name");
        nameGO.transform.SetParent(go.transform, false);
        var nameText = nameGO.AddComponent<Text>();
        nameText.font = BuiltInUiFont.Load();
        nameText.fontSize = 22;
        nameText.color = TextColor;
        nameText.alignment = TextAnchor.MiddleLeft;
        nameText.horizontalOverflow = HorizontalWrapMode.Overflow;
        nameText.raycastTarget = false;
        nameText.text = data.DisplayName;
        var nRect = nameText.rectTransform;
        nRect.anchorMin = new Vector2(0f, 0.5f);
        nRect.anchorMax = new Vector2(1f, 0.5f);
        nRect.pivot = new Vector2(0f, 0.5f);
        nRect.sizeDelta = new Vector2(0f, RowH);
        nRect.anchoredPosition = new Vector2(28f, 0f);

        var cntGO = new GameObject("Count");
        cntGO.transform.SetParent(go.transform, false);
        var cntText = cntGO.AddComponent<Text>();
        cntText.font = BuiltInUiFont.Load();
        cntText.fontSize = 24;
        cntText.color = AccentColor;
        cntText.alignment = TextAnchor.MiddleRight;
        cntText.horizontalOverflow = HorizontalWrapMode.Overflow;
        cntText.raycastTarget = false;
        cntText.text = "×" + count;
        var cRect = cntText.rectTransform;
        cRect.anchorMin = new Vector2(1f, 0.5f);
        cRect.anchorMax = new Vector2(1f, 0.5f);
        cRect.pivot = new Vector2(1f, 0.5f);
        cRect.sizeDelta = new Vector2(90f, RowH);
        cRect.anchoredPosition = new Vector2(-14f, 0f);

        go.AddComponent<DeckRowHover>().Init(data);

        return go;
    }
}

// Тултип при наведении на строку списка колоды — через BoardTooltip.
public class DeckRowHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    private BuildingData data;

    public void Init(BuildingData data) { this.data = data; }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (data == null) return;
        BoardTooltip.Ensure().Show(data.DisplayName, data.Description, data.Type, data.EnergyCost);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (BoardTooltip.Instance != null) BoardTooltip.Instance.Hide();
    }
}

// Клик-приёмник на стопке колоды. Отдельный класс — одна ответственность.
public class DeckStackClick : MonoBehaviour, IPointerDownHandler
{
    private DeckView owner;

    public void Init(DeckView owner) { this.owner = owner; }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (owner != null) owner.Open();
    }
}