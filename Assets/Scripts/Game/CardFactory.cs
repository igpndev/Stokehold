using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Создание карт: инстанцирует префаб Card (Assets/Resources/Prefabs/Card.prefab)
// и настраивает размер под раскладку. Структура префаба:
//   корень (MeshCollider + CardHover + CardDrag) — стоит на базовой позиции и не двигается;
//   дочерний "Visual" (квад с материалом CardTemplate) — выдвигается при наведении.
// Разделение нужно, чтобы коллайдер не уезжал вместе с картой: иначе курсор
// у края карты "теряет" её при выдвижении и карта дёргается.
// Поверх квада фабрика подписывает карту: название постройки и её цена в энергии.
public static class CardFactory
{
    private const string CardPrefabPath = "Prefabs/Card";

    // position — рассчитанная точка на столе (центр карты, базовая позиция).
    // card — логическая карта колоды: по её данным карта подписывается и ставит постройку.
    public static GameObject CreateCard(Vector3 position, Vector2 size, Transform parent, BuildingCard card)
    {
        GameObject prefab = Resources.Load<GameObject>(CardPrefabPath);
        if (prefab == null)
        {
            Debug.LogWarning($"CardFactory: префаб \"{CardPrefabPath}\" не найден в Resources.");
            return null;
        }

        GameObject cardObject = Instantiate(prefab, position, parent);
        cardObject.transform.localScale = new Vector3(size.x, size.y, 1f);

        cardObject.GetComponent<CardHover>().Init(position, cardObject.transform.Find("Visual"));
        cardObject.AddComponent<CardInfo>().Init(card);
        if (card != null && card.Data != null) AddFace(cardObject.transform.Find("Visual"), size, card.Data);

        EnsurePointerRaycaster();
        return cardObject;
    }

    // Поворот берём из префаба (квад лицом вверх, верх карты — вглубь стола)
    private static GameObject Instantiate(GameObject prefab, Vector3 position, Transform parent)
    {
        GameObject card = Object.Instantiate(prefab, position, prefab.transform.rotation, parent);
        card.name = "CardTemplate";
        return card;
    }

    // Лицевая сторона карты: canvas в мировом пространстве чуть выше квада —
    // название постройки и цена в энергии. Без GraphicRaycaster: pointer-события
    // карта ловит коллайдером корня, как и раньше.
    // Квад лежит лицом вверх, его локальная ось Y смотрит на игрока: чтобы текст
    // читался с экрана, он развёрнут на 180°, а масштаб компенсирует растяжение
    // карты (1 единица canvas = 1 мм в мире, буквы не искажаются).
    private static void AddFace(Transform visual, Vector2 size, Stokehold.BuildingData data)
    {
        GameObject faceGO = new GameObject("Face");
        faceGO.transform.SetParent(visual, false);
        faceGO.transform.localPosition = new Vector3(0f, 0f, -0.002f);
        faceGO.transform.localRotation = Quaternion.Euler(0f, 0f, 180f);
        faceGO.transform.localScale = new Vector3(0.001f / Mathf.Max(size.x, 0.0001f), 0.001f / Mathf.Max(size.y, 0.0001f), 0.001f);

        Canvas face = faceGO.AddComponent<Canvas>();
        face.renderMode = RenderMode.WorldSpace;

        RectTransform faceRect = faceGO.GetComponent<RectTransform>();
        faceRect.sizeDelta = new Vector2(size.x * 1000f, size.y * 1000f);

        Color ink = new Color(0.14f, 0.11f, 0.08f);
        AddText(faceRect, data.DisplayName, true, 34, ink);
        AddText(faceRect, "Энергия: " + data.EnergyCost, false, 30, ink);
    }

    // Надпись на карте: atTop — название у верхнего края (сжимается, если не влезает
    // в строку), иначе цена у нижнего. Единицы — миллиметры, как у canvas карты.
    private static void AddText(RectTransform face, string content, bool atTop, int fontSize, Color color)
    {
        GameObject textGO = new GameObject(atTop ? "Title" : "Cost");
        textGO.transform.SetParent(face, false);

        Text text = textGO.AddComponent<Text>();
        text.font = BuiltInUiFont.Load();
        text.text = content;
        text.fontSize = fontSize;
        text.color = color;
        text.alignment = atTop ? TextAnchor.UpperCenter : TextAnchor.LowerCenter;
        text.raycastTarget = false;
        // Длинные строки сжимаются под ширину карты: без этого "Энергия: 1"
        // не влезает, переносится на вторую строку и цифра уходит из виду.
        text.resizeTextForBestFit = true;
        text.resizeTextMinSize = 14;
        text.resizeTextMaxSize = fontSize;

        RectTransform rect = text.rectTransform;
        float edge = atTop ? 1f : 0f;
        rect.anchorMin = new Vector2(0f, edge);
        rect.anchorMax = new Vector2(1f, edge);
        rect.pivot = new Vector2(0.5f, edge);
        rect.anchoredPosition = new Vector2(0f, atTop ? -12f : 12f);
        rect.sizeDelta = new Vector2(-16f, 44f);
    }

    // 3D-объекты ловят pointer-события только при PhysicsRaycaster на камере
    // (EventSystem в сцене уже есть).
    private static void EnsurePointerRaycaster()
    {
        Camera cam = Camera.main;
        if (cam != null && cam.GetComponent<PhysicsRaycaster>() == null)
            cam.gameObject.AddComponent<PhysicsRaycaster>();
    }
}
