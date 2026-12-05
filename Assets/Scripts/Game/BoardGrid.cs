using System.Collections.Generic;
using UnityEngine;
using Stokehold;

// Разметка доски на клетки для зданий.
// Чистая геометрия и учёт размещений: доска — прямоугольник на столешнице
// за рукой карт (где он лежит, считает TableSurface.GetBoardBounds).
// В клетках запоминается, какая постройка стоит (BuildingData) — по этому
// TurnSystem в конце хода собирает соседей и запускает эффекты.
public class BoardGrid
{
    // Цвета куба-заглушки, если у BuildingData не назначен свой префаб
    private static readonly Color NatureColor = new Color(0.32f, 0.44f, 0.22f);
    private static readonly Color CityColor = new Color(0.52f, 0.52f, 0.52f);
    private static readonly Color MechanismColor = new Color(0.55f, 0.38f, 0.16f);

    private readonly Vector3 origin; // ближний угол сетки = ближний угол доски (высота = поверхность стола)
    private readonly float cellSizeX;
    private readonly float cellSizeZ;
    private readonly int columns;
    private readonly int rows;
    private readonly Dictionary<Vector2Int, BuildingData> placed = new Dictionary<Vector2Int, BuildingData>();

    public int Columns { get { return columns; } }
    public int Rows { get { return rows; } }
    public float CellSizeX { get { return cellSizeX; } }
    public float CellSizeZ { get { return cellSizeZ; } }

    /// <summary>Ближний угол сетки; Y = поверхность стола.</summary>
    public Vector3 Origin { get { return origin; } }

    /// <summary>Центр сетки на поверхности стола.</summary>
    public Vector3 Center { get { return origin + new Vector3(columns * cellSizeX * 0.5f, 0f, rows * cellSizeZ * 0.5f); } }

    /// <summary>Размер сетки: X — ширина, Z — глубина.</summary>
    public Vector3 Size { get { return new Vector3(columns * cellSizeX, 0f, rows * cellSizeZ); } }

    // boardBounds — прямоугольник доски (Y = поверхность стола), columns x rows — число клеток.
    public BoardGrid(Bounds boardBounds, int columns, int rows)
    {
        this.columns = Mathf.Max(1, columns);
        this.rows = Mathf.Max(1, rows);

        cellSizeX = boardBounds.size.x / this.columns;
        cellSizeZ = boardBounds.size.z / this.rows;
        origin = new Vector3(boardBounds.min.x, boardBounds.max.y, boardBounds.min.z);
    }

    // Клетка под мировой точкой (по XZ). false — точка вне сетки.
    public bool TryGetCell(Vector3 worldPos, out Vector2Int index)
    {
        index = Vector2Int.zero;
        float localX = worldPos.x - origin.x;
        float localZ = worldPos.z - origin.z;

        int col = Mathf.FloorToInt(localX / cellSizeX);
        int row = Mathf.FloorToInt(localZ / cellSizeZ);
        if (col < 0 || col >= columns || row < 0 || row >= rows) return false;

        index = new Vector2Int(col, row);
        return true;
    }

    public Vector3 GetCellCenter(Vector2Int index)
    {
        return origin + new Vector3((index.x + 0.5f) * cellSizeX, 0f, (index.y + 0.5f) * cellSizeZ);
    }

    // --- размещения: клетка -> постройка ---

    public bool IsOccupied(Vector2Int index) => placed.ContainsKey(index);

    /// <summary>Постройка в клетке (null — клетка пуста).</summary>
    public BuildingData GetAt(Vector2Int index) => placed.TryGetValue(index, out BuildingData data) ? data : null;

    public void Place(Vector2Int index, BuildingData data) => placed[index] = data;

    /// <summary>Убрать постройку из клетки (для будущего молота).</summary>
    public bool RemoveAt(Vector2Int index) => placed.Remove(index);

    // Клетки с постройками в стабильном порядке: по рядам от ближнего края.
    // Порядок важен: он задаёт детерминированный порядок срабатывания эффектов.
    public List<Vector2Int> PlacedCells()
    {
        var cells = new List<Vector2Int>(placed.Keys);
        cells.Sort((a, b) => a.y != b.y ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
        return cells;
    }

    // Все постройки на доске, в порядке PlacedCells.
    public List<BuildingData> AllBuildings()
    {
        var all = new List<BuildingData>(placed.Count);
        foreach (Vector2Int cell in PlacedCells())
            all.Add(placed[cell]);
        return all;
    }

    // Постройки в радиусе действия source вокруг клетки cell (сама клетка не входит).
    public List<BuildingData> GetNeighbors(BuildingData source, Vector2Int cell)
    {
        var result = new List<BuildingData>();
        foreach (KeyValuePair<Vector2Int, BuildingData> other in placed)
            if (other.Key != cell && source.IsInRange(cell, other.Key))
                result.Add(other.Value);
        return result;
    }

    // --- визуал здания в клетке ---

    // Здание в клетке: модель из BuildingData (если назначена) или куб-заглушка,
    // окрашенный по типу постройки.
    public GameObject SpawnBuilding(Vector2Int index, Transform parent, BuildingData data = null)
    {
        if (data != null && data.Prefab != null)
            return SpawnModel(data, index, parent);

        GameObject cube = SpawnPlaceholderCube(data, index, parent);
        Renderer renderer = cube != null ? cube.GetComponent<Renderer>() : null;
        if (renderer != null && data != null)
            renderer.material.SetColor("_BaseColor", TypeColor(data.Type)); // свой экземпляр материала
        return cube;
    }

    // Модель из префаба постройки: вписываем в клетку и ставим на поверхность доски.
    private GameObject SpawnModel(BuildingData data, Vector2Int index, Transform parent)
    {
        Vector3 basePoint = GetCellCenter(index);
        // фронт модели к игроку задаётся в данных постройки (modelYaw)
        Quaternion rotation = data.Prefab.transform.rotation * Quaternion.Euler(0f, data.ModelYaw, 0f);
        GameObject model = Object.Instantiate(data.Prefab, basePoint, rotation, parent);
        model.name = data.DisplayName + "_" + index.x + "_" + index.y;

        Renderer[] renderers = model.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return model;

        Bounds bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);

        // вписываем в клетку: по ширине и по высоте (модели вроде мельницы высокие)
        float target = Mathf.Min(cellSizeX, cellSizeZ) * 0.8f;
        float widest = Mathf.Max(bounds.size.x, bounds.size.z);
        float scale = Mathf.Min(target / Mathf.Max(widest, 0.0001f), target * 1.5f / Mathf.Max(bounds.size.y, 0.0001f));
        model.transform.localScale = model.transform.localScale * scale;

        // ставим точно в клетку: пивот модели может быть смещён относительно меша
        // (mill.fbx собран из несведённых объектов), поэтому выравниваем по
        // фактическим границам: центр по XZ — в центр клетки, низ — на поверхность
        // доски. Границы пересчитываем после масштабирования.
        bounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
        model.transform.position += new Vector3(
            basePoint.x - bounds.center.x,
            basePoint.y - bounds.min.y + 0.002f,
            basePoint.z - bounds.center.z);
        return model;
    }

    // Куб-заглушка: префаб Building (Assets/Resources/Prefabs), вдвое меньше клетки.
    private GameObject SpawnPlaceholderCube(BuildingData data, Vector2Int index, Transform parent)
    {
        GameObject prefab = Resources.Load<GameObject>("Prefabs/Building");
        if (prefab == null)
        {
            Debug.LogWarning("BoardGrid: префаб \"Prefabs/Building\" не найден в Resources.");
            return null;
        }

        GameObject cube = Object.Instantiate(prefab, GetCellCenter(index), prefab.transform.rotation, parent);
        cube.name = (data != null ? data.DisplayName : "Building") + "_" + index.x + "_" + index.y;

        float size = Mathf.Min(cellSizeX, cellSizeZ) * 0.5f;
        cube.transform.localScale = new Vector3(size, size, size);
        cube.transform.position = GetCellCenter(index) + Vector3.up * (size * 0.5f + 0.002f);
        return cube;
    }

    private static Color TypeColor(BuildingType type)
    {
        switch (type)
        {
            case BuildingType.Nature: return NatureColor;
            case BuildingType.City: return CityColor;
            default: return MechanismColor;
        }
    }
}
