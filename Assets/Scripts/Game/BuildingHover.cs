using UnityEngine;
using UnityEngine.EventSystems;

namespace Stokehold
{
    // Компонент на здании (на доске): при наведении показывает BoardTooltip
    // с названием и описанием, и подсвечивает радиус действия здания через
    // BoardGridView.ShowRadius. Наведение ловится через PhysicsRaycaster на
    // камере (его уже обеспечивает CardFactory.EnsurePointerRaycaster). Если
    // у префаба нет коллайдера — наведение не сработает; добавьте BoxCollider
    // в префаб или в дочерний меш.
    //
    // Вешается на корневой GameObject здания. Pointer-события всплывают по
    // иерархии (EventSystem использует ExecuteHierarchy), поэтому коллайдер
    // может быть на дочернем объекте — компонент на корне всё равно сработает.
    public class BuildingHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private BuildingData data;
        private Vector2Int cell;
        private BoardGrid grid;
        private BoardGridView gridView;

        // false, если Setup не звали — тогда hover молчит (не падает).
        private bool ready;

        public void Setup(BuildingData data, Vector2Int cell, BoardGrid grid, BoardGridView gridView)
        {
            this.data = data;
            this.cell = cell;
            this.grid = grid;
            this.gridView = gridView;
            ready = data != null && grid != null && gridView != null;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (!ready) return;
            BoardTooltip tooltip = BoardTooltip.Ensure();
            tooltip.Show(data.DisplayName, data.Description, data.Type, data.EnergyCost);
            gridView.ShowRadius(cell, data);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (!ready) return;
            if (BoardTooltip.Instance != null) BoardTooltip.Instance.Hide();
            gridView.HideRadius();
        }

        // Если здание убирают молотком (когда будет готов) — прячем тултип.
        private void OnDisable()
        {
            if (!ready) return;
            if (BoardTooltip.Instance != null) BoardTooltip.Instance.Hide();
            gridView.HideRadius();
        }
    }
}
