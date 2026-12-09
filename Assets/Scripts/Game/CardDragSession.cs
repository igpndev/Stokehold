using UnityEngine;
using Stokehold;

// Сессия перетаскивания карты: ведёт карту за курсором по плоскости стола,
// показывает разметку доски и подсветку клетки, по отпусканию кнопки ставит
// здание из BuildingData карты (если энергии хватило) или возвращает карту
// на место (мимо доски / клетка занята / нет энергии).
// Единственный экземпляр создаётся лениво при первом перетаскивании.
//
// После установки здания на доску вешает на него BuildingHover — компонент,
// который при наведении показывает тултип с описанием и подсвечивает радиус
// действия (через BoardGridView.ShowRadius).
//
// Радиус при перетаскивании (commit "card radius"): пока ведёшь карту над
// доской, на свободной клетке под курсором подсвечивается не только сама
// клетка, но и радиус действия здания — все клетки, в которые оно достанет.
// Использует ту же функцию data.IsInRange, что и EffectContext, так что
// показанное ровно то, что сработает. Радиус рисуется только над СВОБОДНОЙ
// клеткой — над занятой его не показываем, чтобы не намекать на невозможное.
public class CardDragSession : MonoBehaviour
{
    public static CardDragSession Instance { get; private set; }

    public static CardDragSession Ensure()
    {
        if (Instance == null)
            Instance = new GameObject("CardDragSession").AddComponent<CardDragSession>();
        return Instance;
    }

    private CardDrag card;            // карта в руке (null — ничего не тащим)
    private BoardGrid grid;
    private BoardGridView gridView;
    private TurnSystem turns;
    private Transform buildingParent;
    private Plane tablePlane;
    private Camera cam;
    private Vector3 lastPoint;        // последняя точка курсора на плоскости стола
    private bool dragging;
    private Hand hand;

    private BuildingData dragData;     // постройка перетаскиваемой карты (кэшируется в Begin)

    // Настройка один раз при раскладке карт
    public void Configure(BoardGrid boardGrid, BoardGridView boardView, float feltTopY,
                          Transform buildingsParent, TurnSystem turnSystem,Hand cardHand)
    {
        grid = boardGrid;
        gridView = boardView;
        buildingParent = buildingsParent;
        turns = turnSystem;
        tablePlane = new Plane(Vector3.up, new Vector3(0f, feltTopY, 0f));
        hand = cardHand;
    }

    public void Begin(CardDrag draggedCard)
    {
        if (dragging && card != null) card.EndDrag(); // прервать предыдущую карту

        card = draggedCard;
        card.BeginDrag();

        // Кэшируем постройку перетаскиваемой карты — не делать GetComponent каждый кадр.
        var info = card.GetComponent<CardInfo>();
        dragData = info != null ? info.Data : null;

        cam = Camera.main;
        dragging = true;
        lastPoint = card.transform.position; // до первого кадра ведения — не прыгать по столу
        if (gridView != null) gridView.SetVisible(true);
    }

    private void Update()
    {
        if (!dragging || card == null) return;

        var mouse = UnityEngine.InputSystem.Mouse.current;
        if (mouse != null && cam != null)
        {
            Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
            if (tablePlane.Raycast(ray, out float enter))
                lastPoint = ray.GetPoint(enter);

            card.SetDragPosition(lastPoint);

            // подсветка клетки под курсором: зелёная — можно ставить, красная — занята.
            // Попутно — радиус действия здания на свободной клетке: голубые оверлеи
            // по всем клеткам в радиусе. На занятой клетке радиус не показываем.
            if (gridView != null)
            {
                // hoverCell инициализируем явно: иначе C# жалуется CS0165, что в
                // ветке grid==null TryGetCell не зовётся и out остаётся неназначенным.
                Vector2Int hoverCell = Vector2Int.zero;
                bool hasCell = grid != null && grid.TryGetCell(lastPoint, out hoverCell);
                gridView.ShowCell(hasCell ? hoverCell : (Vector2Int?)null);

                if (hasCell && dragData != null && !grid.IsOccupied(hoverCell))
                    gridView.ShowRadius(hoverCell, dragData);
                else
                    gridView.HideRadius();
            }

            // Отпустил кнопку — сброс карты
            if (mouse.leftButton.wasReleasedThisFrame)
            {
                FinishDrag();
                return;
            }
        }
    }

    private void FinishDrag()
    {
        if (grid != null && grid.TryGetCell(lastPoint, out Vector2Int index) && !grid.IsOccupied(index))
        {
            var info = card.GetComponent<CardInfo>();
            BuildingData data = info != null ? info.Data : null;

            // TurnSystem проверяет энергию и отправляет карту в сброс;
            // не хватило энергии — карта возвращается в руку
            if (turns != null && !turns.TryPlay(info != null ? info.Card : null, data))
            {
                card.EndDrag();
            }
            else
            {
                grid.Place(index, data);
                GameObject building = grid.SpawnBuilding(index, buildingParent, data);

                // Вешаем на здание обработчик наведения: тултип + радиус.
                // BuildingHover ловит pointer-события через PhysicsRaycaster на камере;
                // коллайдер может быть и на дочернем меше. Если на здании нет НИ ОДНОГО
                // коллайдера, добавляем BoxCollider по габаритам модели.
                if (data != null && building != null && gridView != null)
                {
                    EnsureBoxCollider(building);
                    var hover = building.AddComponent<BuildingHover>();
                    hover.Setup(data, index, grid, gridView);
                }

                if (hand != null) hand.RemoveCard(card.transform);
                Destroy(card.gameObject); // карта "сыграна"
            }
        }
        else
        {
            card.EndDrag(); // мимо доски или клетка занята — карта вернётся на своё место
        }

        if (gridView != null)
        {
            gridView.ShowCell(null);
            gridView.HideRadius();
            gridView.SetVisible(false);
        }
        dragging = false;
        card = null;
        dragData = null;
    }

    // Если на здании (корне или детях) уже есть коллайдер — ничего не делаем:
    // pointer-события от PhysicsRaycaster всплывают по иерархии, так что
    // коллайдер на дочернем меше тоже сработает. Если коллайдера нет совсем —
    // добавим BoxCollider на корень, с габаритами по всем Renderer-ам модели.
    // Это снимает с команды необходимость вручную править каждый префаб
    // (Поле, Мельница, Дом, Кузница, Завод) — префабы остаются «просто модельками».
    private static void EnsureBoxCollider(GameObject go)
    {
        if (go == null) return;

        // Уже есть коллайдер на корне?
        if (go.GetComponent<Collider>() != null) return;

        // Или на ком-то из детей? (Renderer'ы обычно на детях, как у mill.fbx)
        if (go.GetComponentsInChildren<Collider>().Length > 0) return;

        // Нет ни одного — считаем bounds по всем Renderer-ам и добавляем BoxCollider.
        // Bounds берём уже ПОСЛЕ того, как BoardGrid.SpawnModel выставил позицию,
        // масштаб и поправил пивот — поэтому bounds отражает реальное положение модели.
        Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return;  // модели нет (не должно случаться) — коллайдер не нужен

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
            if (renderers[i] != null) bounds.Encapsulate(renderers[i].bounds);

        var box = go.AddComponent<BoxCollider>();
        // bounds.center — мировая точка; переводим в локальные координаты go,
        // потому что BoxCollider.center — в локальном пространстве.
        box.center = go.transform.InverseTransformPoint(bounds.center);
        // bounds.size — размер в мире; переводим в локальный размер с учётом scale.
        box.size = go.transform.InverseTransformVector(bounds.size);

        // Защита от вырожденного коллайдера (если bounds пустой): ставим минимум 0.1
        if (box.size.magnitude < 0.1f)
            box.size = new Vector3(0.5f, 0.5f, 0.5f);
    }
}
