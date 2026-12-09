using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Stokehold;
using Stokehold.Core;

// Готовит стол к партии и показывает руку: доска, ходы с колодой и карты у ближнего
// края стола. Только оркестрация: поиск стола — TableSurface, создание карт — CardFactory,
// наведение — CardHover, раскладка руки — Hand, правила — TurnSystem.
// Создаётся из кода (TableTransition), в сцену вешать не нужно.
//
// Пассивки (ветка igpndev): здесь создаётся PassiveInventory (чистый C#) на всю
// партию и передаётся в TurnSystem.Setup(grid, handSize, inventory) — TurnSystem
// применяет пассивки в конце хода/раунда. Рядом со счётчиком хода поднимается
// PassiveBar (UI в правом верхнем углу): он слушает inventory.Changed и сам
// перерисовывается, когда пассивку купят в магазине или выдадут dev-ключом "P".
//
// Колода (commit "deck view"): слева от руки появляется стопка карт — это колода
// игрока. По клику открывается панель DeckView со списком всех построек в колоде.
// Создаётся после TurnSystem, потому что колода живёт там (TurnSystem.Cards).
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
    [SerializeField] private int cardCount = 4;              // клеток под карты в руке = размер руки
    [SerializeField] private float appearDuration = 0.3f;  // появление одной карты, сек
    [SerializeField] private float stagger = 0.08f;        // задержка между появлениями, сек

    [Header("Доска")]
    [SerializeField] private float boardWidthFraction = 0.6f;  // ширина доски = ширина столешницы * этот множитель
    [SerializeField] private int gridColumns = 6;              // клеток по ширине доски
    [SerializeField] private int gridRows = 6;                 // клеток по глубине доска

    [Header("Пассивки")]
    [SerializeField] private int passiveSlots = 5;             // сколько слотов пассивок у игрока

    private TableSurface surface;
    private BoardGrid grid;
    private PassiveInventory passives;  // инвентарь пассивок на всю партию
    private bool spawned;

    private CardDragSession session;
    private Hand hand;
    private Vector2 cardSize;   // размер карты (ширина, высота), м
    private Vector3 handCenter; // центр ряда руки

    /// <summary>Сколько карт держим в руке (и клеток под них).</summary>
    public int HandSize { get { return Mathf.Max(1, cardCount); } }

    /// <summary>Стол найден — можно получать точку камеры и начинать партию.</summary>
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

    // Начало партии за столом: доска, ходы с колодой, первая рука.
    // Вызывается после прилёта камеры (или сразу, если камеры нет).
    public void SpawnHand()
    {
        if (surface == null)
        {
            Debug.LogWarning("CardSpawner: стол не найден — карты не созданы.");
            return;
        }
        if (spawned) return;
        spawned = true;

        // Клетки руки у ближнего края стола
        float cardWidth = Mathf.Clamp(surface.TopBounds.size.x / 16f, 0.1f, 1.5f); // вдвое мельче привычной
        cardSize = new Vector2(cardWidth, cardWidth * 1.4f);
        float spacing = cardWidth * 1.15f;
        float z = Mathf.Max(surface.TopBounds.min.z + cardSize.y * 0.65f, CardsCenter.z);
        handCenter = new Vector3(CardsCenter.x, surface.TopBounds.max.y + 0.005f, z);

        // Раскладкой руки занимается Hand (ветка hand): ряд всегда по центру,
        // карты плавно съезжаются после добора и розыгрыша
        hand = new GameObject("Hand").AddComponent<Hand>();
        hand.transform.SetParent(transform, false);
        hand.Setup(handCenter, spacing);

        // Доска за рукой (где она лежит, считает TableSurface). Клетки квадратные,
        // размер — по более жёсткому из двух ограничений: ширина столешницы или
        // глубина, оставшаяся за рукой.
        int columns = Mathf.Max(1, gridColumns);
        int rows = Mathf.Max(1, gridRows);
        float handBack = z + cardSize.y * 0.5f; // дальний край руки
        float cellByWidth = surface.TopBounds.size.x * boardWidthFraction / columns;
        float cellByDepth = surface.GetBoardAvailableDepth(handBack) / rows;
        float cellSize = Mathf.Min(cellByWidth, cellByDepth);
        Bounds boardBounds = surface.GetBoardBounds(cellSize * columns, cellSize * rows);

        // Сетка доски + разметка + инвентарь пассивок + ходы с колодой + общая сессия перетаскивания
        grid = new BoardGrid(boardBounds, columns, rows);
        var gridView = new GameObject("BoardGridVisual").AddComponent<BoardGridView>();
        gridView.transform.SetParent(transform, false);
        gridView.Build(grid);

        // Инвентарь пассивок: один на всю партию, читается TurnSystem-ом и
        // магазином. Слотов столько, сколько укажешь в инспекторе.
        passives = new PassiveInventory { MaxSlots = Mathf.Max(1, passiveSlots) };

        // Ходы с колодой: физическая рука повторяет логическую — по событиям TurnSystem
        var turns = new GameObject("TurnSystem").AddComponent<TurnSystem>();
        turns.Setup(grid, HandSize, passives);
        turns.CardsDrawn += ShowCards;

        // UI-полоса пассивок в правом верхнем углу. Слушает inventory.Changed.
        var barGO = new GameObject("PassiveBar");
        barGO.transform.SetParent(transform, false);
        var bar = barGO.AddComponent<PassiveBar>();
        bar.Setup(passives);

        // Колода на столе: стопка карт слева от руки, по клику — панель со списком
        // построек в колоде. Создаётся после TurnSystem — там живёт Deck.
        BuildDeckView(turns.Cards);

        // Финальная панель (победа/поражение): слушает события TurnSystem и сама
        // показывается, когда партия окончена. Создаётся тут, чтобы подписаться
        // на события до того, как они произойдут (а они могут произойти в первый
        // же ход, если бы квоты были мелкие и быстрые).
        BuildGameOverUI(turns);

        // Магазин: панель слева. Продаёт постройки (карта уходит в сброс колоды) и
        // пассивки (в инвентарь) за золото; сам открывается в конце раунда.
        // Лавка — надстройка над партией: если в ней что-то сломается, партия
        // продолжается без неё (рука, доска и ходы не должны зависеть от UI).
        var shopGO = new GameObject("Shop");
        shopGO.transform.SetParent(transform, false);
        try
        {
            shopGO.AddComponent<ShopUI>().Setup(turns, passives);
        }
        catch (Exception e)
        {
            Debug.LogError($"CardSpawner: магазин не собрался, партия продолжится без него: {e}");
        }

        // Тултип-подсказка: создаём заранее, чтобы при первом наведении не создавать
        // Canvas синхронно (может дать лаг первого наведения). Сразу скрыт.
        BoardTooltip.Ensure();

        session = CardDragSession.Ensure();
        session.Configure(grid, gridView, surface.TopBounds.max.y, transform, turns, hand);

        turns.Begin(); // первая рука
    }

    // Стопка колоды слева от руки. Размер — как у карты, позиция — у левого
    // края ряда руки с отступом в одну карту. Лежит на поверхности стола,
    // как и карты.
    private void BuildDeckView(Stokehold.Core.Deck deck)
    {
        if (deck == null) return;
        try
        {
            // Где стопка: левее руки на (handSize/2 + 1) промежутков.
            int handCount = HandSize;
            float handHalfWidth = (handCount - 1) * 0.5f * (cardSize.x * 1.15f);
            float deckOffset = handHalfWidth + cardSize.x * 1.4f; // отступ: 1.4 ширины карты от края руки
            Vector3 deckPos = new Vector3(handCenter.x - deckOffset, handCenter.y, handCenter.z);

            var deckGO = new GameObject("DeckView");
            deckGO.transform.SetParent(transform, false);
            var deckView = deckGO.AddComponent<DeckView>();
            deckView.Setup(deck, deckPos, cardSize, transform);
        }
        catch (Exception e)
        {
            Debug.LogError($"CardSpawner: DeckView не собрался, партия продолжится без него: {e}");
        }
    }

    // Финальная панель победы/поражения. Подписывается на события TurnSystem,
    // сама появляется, когда партия окончена. Обёрнута в try/catch, чтобы
    // при ошибке UI партия продолжалась (хотя события уже никто не покажет).
    private void BuildGameOverUI(TurnSystem turns)
    {
        try
        {
            var go = new GameObject("GameOverUI");
            go.transform.SetParent(transform, false);
            var ui = go.AddComponent<GameOverUI>();
            ui.Setup(turns);
        }
        catch (System.Exception e)
        {
            Debug.LogError($"CardSpawner: GameOverUI не собрался, партия продолжится без него: {e}");
        }
    }

    // Добранные карты рождаются в центре руки, и Hand плавно разводит их по местам.
    private void ShowCards(IReadOnlyList<Card> drawn)
    {
        var cards = new List<Transform>(drawn.Count);
        foreach (Card logical in drawn)
        {
            var building = logical as BuildingCard;
            GameObject cardObject = CardFactory.CreateCard(handCenter, cardSize, transform, building);
            if (cardObject == null) break;
            cardObject.name = (building != null && building.Data != null ? "Card_" + building.Data.DisplayName : "Card") + (hand.Count + 1);

            // drag&drop: зажать карту — вести за курсором, отпустить на клетке — здание
            cardObject.GetComponent<CardDrag>().Init(session, cardObject.GetComponent<CardHover>(), cardObject.transform.Find("Visual"));

            hand.AddCard(cardObject.transform);
            cards.Add(cardObject.transform);
        }

        if (cards.Count > 0 && appearDuration > 0f)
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
