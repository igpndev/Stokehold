using System.Collections.Generic;
using UnityEngine;

// Визуал доски на столе: плашка с процедурной текстурой "тёмное дерево с латунной
// рамкой" видна всегда, линии-границы клеток показываются только на время
// перетаскивания карты, клетка под курсором подсвечивается зелёным/красным.
// Создаётся спавнером.
public class BoardGridView : MonoBehaviour
{
    private const float PlateLift = 0.002f;      // плашка чуть выше сукна
    private const float LineWidth = 0.004f;
    private const float LineLift = 0.004f;       // чуть выше сукна, чтобы не тонуло в нём
    private const float HighlightLift = 0.0035f; // подсветка клетки между плашкой и линиями

    private static readonly Color FreeCellColor = new Color(0.25f, 0.62f, 0.28f);
    private static readonly Color BusyCellColor = new Color(0.72f, 0.16f, 0.10f);

    private readonly List<LineRenderer> lines = new List<LineRenderer>();
    private BoardGrid grid;
    private Transform linesRoot;     // линии клеток: включаются только при перетаскивании
    private Transform highlight;     // подсветка клетки под курсором
    private MeshRenderer highlightRenderer;

    public void Build(BoardGrid boardGrid)
    {
        grid = boardGrid;
        linesRoot = new GameObject("GridLines").transform;
        linesRoot.SetParent(transform, false);

        float y = grid.Origin.y + LineLift;

        // Материал линий — ассет из Resources (Assets/Resources/Materials/GridLine.mat)
        Material lineMaterial = Resources.Load<Material>("Materials/GridLine");

        float gridWidth = grid.Columns * grid.CellSizeX;
        float gridDepth = grid.Rows * grid.CellSizeZ;

        // вертикальные линии (вдоль Z)
        for (int c = 0; c <= grid.Columns; c++)
        {
            float x = grid.Origin.x + c * grid.CellSizeX;
            AddLine(new Vector3(x, y, grid.Origin.z),
                    new Vector3(x, y, grid.Origin.z + gridDepth), lineMaterial);
        }

        // горизонтальные линии (вдоль X)
        for (int r = 0; r <= grid.Rows; r++)
        {
            float z = grid.Origin.z + r * grid.CellSizeZ;
            AddLine(new Vector3(grid.Origin.x, y, z),
                    new Vector3(grid.Origin.x + gridWidth, y, z), lineMaterial);
        }

        AddPlate(grid);
        AddHighlight(grid);
        SetVisible(false); // по умолчанию линии скрыты
    }

    private void AddLine(Vector3 from, Vector3 to, Material material)
    {
        GameObject lineGO = new GameObject("GridLine");
        lineGO.transform.SetParent(linesRoot, false);

        LineRenderer line = lineGO.AddComponent<LineRenderer>();
        line.positionCount = 2;
        line.SetPosition(0, from);
        line.SetPosition(1, to);
        line.startWidth = LineWidth;
        line.endWidth = LineWidth;
        line.useWorldSpace = true;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        if (material != null) line.sharedMaterial = material;

        lines.Add(line);
    }

    // Плашка-подложка доски: плоский квадрат без коллайдера — не участвует
    // в pointer-событиях.
    private void AddPlate(BoardGrid grid)
    {
        GameObject plateGO = new GameObject("BoardPlate");
        plateGO.transform.SetParent(transform, false);
        plateGO.transform.position = grid.Center + Vector3.up * PlateLift;
        plateGO.transform.localScale = new Vector3(grid.Size.x, 1f, grid.Size.z);

        Mesh mesh = new Mesh { name = "BoardPlate" };
        mesh.SetVertices(new List<Vector3>
        {
            new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f),
            new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f)
        });
        mesh.SetUVs(0, new List<Vector2>
        {
            new Vector2(0f, 0f), new Vector2(1f, 0f),
            new Vector2(0f, 1f), new Vector2(1f, 1f)
        });
        mesh.SetIndices(new[] { 0, 2, 1, 1, 2, 3 }, MeshTopology.Triangles, 0); // лицом вверх
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        plateGO.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer plate = plateGO.AddComponent<MeshRenderer>();
        plate.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        plate.receiveShadows = false;
        plate.sharedMaterial = MakePlateMaterial();
    }

    // Материал плашки: URP Lit с процедурной текстурой. Если шейдер не найден —
    // однотонный ассет Materials/Board из Resources.
    private static Material MakePlateMaterial()
    {
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null) return Resources.Load<Material>("Materials/Board");

        var material = new Material(lit);
        material.SetTexture("_BaseMap", MakeWoodTexture());
        material.SetColor("_BaseColor", Color.white);
        material.SetFloat("_Metallic", 0f);
        material.SetFloat("_Smoothness", 0.12f);
        return material;
    }

    // Тёмное дерево с волокнами вдоль X и латунной рамкой по краю. Генерируется
    // один раз за запуск, картинка детерминированная (фиксированный seed).
    private static Texture2D MakeWoodTexture()
    {
        const int size = 256;
        const int border = 6;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, true);
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;

        var wood = new Color(0.26f, 0.12f, 0.05f);
        var brass = new Color(0.55f, 0.38f, 0.16f);
        var rnd = new System.Random(20261130);

        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                bool inBorder = x < border || y < border || x >= size - border || y >= size - border;
                Color color;
                if (inBorder)
                {
                    color = brass * (0.85f + 0.15f * (float)rnd.NextDouble());
                }
                else
                {
                    // волокна: полосы вдоль X, слегка гуляющие по y, плюс мелкий шум
                    float grain = Mathf.Sin((y + Mathf.Sin(x * 0.045f) * 4f) * 0.55f);
                    float shade = 0.82f + 0.10f * grain + 0.08f * (float)rnd.NextDouble();

                    // мягкое затемнение у краёв, чтобы плашка не выглядела наклейкой
                    float ex = Mathf.Min(x, size - 1 - x) / (float)size;
                    float ey = Mathf.Min(y, size - 1 - y) / (float)size;
                    float edge = Mathf.Clamp01(Mathf.Min(ex, ey) * 16f);
                    color = wood * shade * (0.6f + 0.4f * edge);
                }
                pixels[y * size + x] = color;
            }
        }
        texture.SetPixels(pixels);
        texture.Apply(true);
        return texture;
    }

    // Подсветка клетки под курсором при перетаскивании: зелёная — можно ставить,
    // красная — клетка занята.
    private void AddHighlight(BoardGrid grid)
    {
        GameObject highlightGO = new GameObject("CellHighlight");
        highlightGO.transform.SetParent(transform, false);
        highlightGO.transform.localScale = new Vector3(grid.CellSizeX * 0.96f, 1f, grid.CellSizeZ * 0.96f);

        Mesh mesh = new Mesh { name = "CellHighlight" };
        mesh.SetVertices(new List<Vector3>
        {
            new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f),
            new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f)
        });
        mesh.SetIndices(new[] { 0, 2, 1, 1, 2, 3 }, MeshTopology.Triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();

        highlightGO.AddComponent<MeshFilter>().sharedMesh = mesh;
        highlightRenderer = highlightGO.AddComponent<MeshRenderer>();
        highlightRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        highlightRenderer.receiveShadows = false;

        Shader simpleLit = Shader.Find("Universal Render Pipeline/Simple Lit");
        Material material = simpleLit != null ? new Material(simpleLit) : Resources.Load<Material>("Materials/GridLine");
        if (material != null)
        {
            material.SetColor("_BaseColor", FreeCellColor);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0f);
            highlightRenderer.sharedMaterial = material;
        }

        highlight = highlightGO.transform;
        highlight.position = grid.GetCellCenter(Vector2Int.zero) + Vector3.up * HighlightLift;
        highlightGO.SetActive(false);
    }

    // Показать подсветку клетки (null — скрыть). Цвет зависит от занятости клетки.
    public void ShowCell(Vector2Int? cell)
    {
        if (highlight == null) return;
        if (cell.HasValue)
        {
            highlight.gameObject.SetActive(true);
            highlight.position = grid.GetCellCenter(cell.Value) + Vector3.up * HighlightLift;
            if (highlightRenderer != null && highlightRenderer.sharedMaterial != null)
                highlightRenderer.sharedMaterial.SetColor("_BaseColor",
                    grid.IsOccupied(cell.Value) ? BusyCellColor : FreeCellColor);
        }
        else
        {
            highlight.gameObject.SetActive(false);
        }
    }

    // Линии клеток показываются только на время перетаскивания (плашка не трогается)
    public void SetVisible(bool visible)
    {
        if (linesRoot != null) linesRoot.gameObject.SetActive(visible);
    }
}
