using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Stokehold;

// Раскладывает стартовую руку карт-шаблонов у начала стола.
// Только оркестрация: поиск стола — TableSurface, создание карт — CardFactory,
// наведение — CardHover. Создаётся из кода (TableTransition), в сцену вешать не нужно.
//
// Изменения для пассивок (новое по сравнению с исходной версией):
//   • создаётся PassiveInventory (чистый C#) на всю партию;
//   • инвентарь передаётся в TurnSystem.Setup(grid, inventory) — теперь
//     TurnSystem знает о пассивках и применяет их в конце хода/раунда;
//   • рядом со счётчиком хода поднимается PassiveBar (UI в правом верхнем углу),
//     он же слушает inventory.Changed и сам перерисовывается, когда пассивку
//     купят в магазине или выдадут через dev-клавишу "P".
public class CardSpawner : MonoBehaviour
{
    [Header("Стол")]
    [SerializeField] private string tableObjectName = "GameTable_PrefVarial";
    [SerializeField] private string surfaceObjectName = "table"; // меш столешницы (зелёное сукно)

    [Header("Точка обзора камеры")]
    [SerializeField] private float pitch = 50f;            // наклон камеры к столу, градусы
    [SerializeField] private float distanceScale = 0.85f;  // дистанция = ширина стола * этот множитель
    [SerializeField] private float lookAhead = 0.6f;       // насколько глубже в стол смотрит камера (карты уходят вниз кадра)

    [Header("Карты")]
    [SerializeField] private int cardCount = 4;
    [SerializeField] private float appearDuration = 0.3f;  // появление одной карты, сек
    [SerializeField] private float stagger = 0.08f;        // задержка между появлениями, сек

    [Header("Доска")]
    [SerializeField] private float boardWidthFraction = 0.6f;  // ширина доски = ширина столешницы * этот множитель
    [SerializeField] private int gridColumns = 6;              // клеток по ширине доски
    [SerializeField] private int gridRows = 6;                 // клеток по глубине доски

    [Header("Пассивки")]
    [SerializeField] private int passiveSlots = 5;             // сколько слотов пассивок у игрока

    private TableSurface surface;
    private BoardGrid grid;
    private PassiveInventory passives;  // инвентарь пассивок на всю партию
    private bool spawned;

    /// <summary>Стол найден — можно получать точку камеры и спавнить карты.</summary>
    public bool Ready { get { return surface != null; } }

    /// <summary>Центр ряда карт на столе.</summary>
    public Vector3 CardsCenter { get { return surface != null ? surface.CardsCenter : Vector3.zero; } }

    /// <summary>Инвентарь пассивок. null, если SpawnHand ещё не отработал.</summary>
    public PassiveInventory Passives { get { return passives; } }

    private void Awake()
    {
        surface = TableSurface.Find(tableObjectName, surfaceObjectName);
        if (surface == null)
            Debug.LogWarning($"CardSpawner: стол \"{tableObjectName}\" не найден — карты не появятся.");
    }

    // Куда встать камере, чтобы смотреть на начало стола.
    public void GetCameraTarget(out Vector3 position, out Quaternion rotation)
    {
        Camera cam = Camera.main;
        if (surface == null)
        {
            // Стола нет — камера остаётся где была
            position = cam != null ? cam.transform.position : Vector3.zero;
            rotation = cam != null ? cam.transform.rotation : Quaternion.identity;
            return;
        }

        surface.GetCameraTarget(pitch, distanceScale, lookAhead, out position, out rotation);
    }

    // Раскладываем руку карт. Вызывается после прилёта камеры (или сразу, если камеры нет).
    public void SpawnHand()
    {
        if (surface == null)
        {
            Debug.LogWarning("CardSpawner: стол не найден — карты не созданы.");
            return;
        }
        if (spawned) return;
        spawned = true;

        float cardWidth = Mathf.Clamp(surface.TopBounds.size.x / 16f, 0.1f, 1.5f); // вдвое мельче привычной
        float cardHeight = cardWidth * 1.4f;
        float spacing = cardWidth * 1.15f;
        float z = Mathf.Max(surface.TopBounds.min.z + cardHeight * 0.65f, CardsCenter.z);

        // Доска за рукой (где она лежит, считает TableSurface). Клетки квадратные,
        // размер — по более жёсткому из двух ограничений: ширина столешницы или
        // глубина, оставшаяся за рукой.
        int columns = Mathf.Max(1, gridColumns);
        int rows = Mathf.Max(1, gridRows);
        float handBack = z + cardHeight * 0.5f; // дальний край руки
        float cellByWidth = surface.TopBounds.size.x * boardWidthFraction / columns;
        float cellByDepth = surface.GetBoardAvailableDepth(handBack) / rows;
        float cellSize = Mathf.Min(cellByWidth, cellByDepth);
        Bounds boardBounds = surface.GetBoardBounds(cellSize * columns, cellSize * rows);

        // Сетка доски + разметка + инвентарь пассивок + ход/энергия/очки + общая сессия перетаскивания
        grid = new BoardGrid(boardBounds, columns, rows);
        var gridView = new GameObject("BoardGridVisual").AddComponent<BoardGridView>();
        gridView.transform.SetParent(transform, false);
        gridView.Build(grid);

        // Инвентарь пассивок: один на всю партию, читается TurnSystem-ом и
        // магазином (когда будет готов). Слотов столько, сколько укажешь в инспекторе.
        passives = new PassiveInventory { MaxSlots = Mathf.Max(1, passiveSlots) };

        var turns = new GameObject("TurnSystem").AddComponent<TurnSystem>();
        turns.Setup(grid, passives);

        // UI-полоса пассивок в правом верхнем углу. Слушает inventory.Changed.
        var barGO = new GameObject("PassiveBar");
        barGO.transform.SetParent(transform, false);
        var bar = barGO.AddComponent<PassiveBar>();
        bar.Setup(passives);

        // Тултип-подсказка: создаём заранее, чтобы при первом OnPointerEnter на карте
        // или здании не дёргать Ensure() синхронно (это создание Canvas + Image + 2×Text,
        // что может дать лаг первого наведения). Сразу скрыт.
        BoardTooltip.Ensure();

        var session = CardDragSession.Ensure();
        session.Configure(grid, gridView, surface.TopBounds.max.y, transform, turns);

        // Пока колоды нет: карты получают постройки по кругу из каталога в Resources
        BuildingData[] catalog = BuildingCatalogAsset.Load();
        if (catalog.Length == 0)
            Debug.LogWarning("CardSpawner: каталог построек (Resources/Data/BuildingCatalog) пуст — карты будут без данных.");

        List<Transform> cards = new List<Transform>(cardCount);
        float startX = CardsCenter.x - (cardCount - 1) * spacing * 0.5f;
        for (int i = 0; i < cardCount; i++)
        {
            Vector3 position = new Vector3(startX + i * spacing, surface.TopBounds.max.y + 0.005f, z);
            BuildingData data = catalog.Length > 0 ? catalog[i % catalog.Length] : null;
            GameObject card = CardFactory.CreateCard(position, new Vector2(cardWidth, cardHeight), transform, data);
            card.name = (data != null ? "Card_" + data.DisplayName : "CardTemplate") + (i + 1);

            // drag&drop: зажать карту — вести за курсором, отпустить на клетке — здание
            var drag = card.GetComponent<CardDrag>();
            drag.Init(session, card.GetComponent<CardHover>(), card.transform.Find("Visual"));

            cards.Add(card.transform);
        }

        if (appearDuration > 0f)
            StartCoroutine(AppearAnimation(cards));
    }

    // Карты "вырастают" из нулевого масштаба одна за другой.
    private IEnumerator AppearAnimation(List<Transform> cards)
    {
        Vector3[] fullScales = new Vector3[cards.Count];
        for (int i = 0; i < cards.Count; i++)
        {
            fullScales[i] = cards[i].localScale;
            cards[i].localScale = fullScales[i] * 0.001f;
        }

        for (int i = 0; i < cards.Count; i++)
        {
            yield return new WaitForSecondsRealtime(stagger);

            float t = 0f;
            while (t < appearDuration)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / appearDuration));
                cards[i].localScale = Vector3.Lerp(fullScales[i] * 0.001f, fullScales[i], k);
                yield return null;
            }
            cards[i].localScale = fullScales[i];
        }
    }
}
