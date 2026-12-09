using System.Collections.Generic;
using UnityEngine;

namespace Stokehold
{
    // Визуал доски на столе: плашка с процедурной текстурой "тёмное дерево с латунной
    // рамкой" видна всегда, линии-границы клеток показываются только на время
    // перетаскивания карты, клетка под курсором подсвечивается зелёным/красным.
    // Создаётся спавнером.
    //
    // Радиус действия: при наведении на здание BuildingHover зовёт ShowRadius,
    // и все клетки в радиусе здания подсвечиваются голубым полупрозрачным
    // оверлеем. Оверлеи переиспользуются (пул), чтобы не дёргать Instantiate/Destroy.
    public class BoardGridView : MonoBehaviour
    {
        private const float PlateLift = 0.002f;      // плашка чуть выше сукна
        private const float LineWidth = 0.004f;
        private const float LineLift = 0.004f;       // чуть выше сукна, чтобы не тонуло в нём
        private const float HighlightLift = 0.0035f; // подсветка клетки между плашкой и линиями
        private const float RadiusLift = 0.0030f;    // оверлеи радиуса — чуть ниже подсветки клетки

        private static readonly Color FreeCellColor = new Color(0.25f, 0.62f, 0.28f);
        private static readonly Color BusyCellColor = new Color(0.72f, 0.16f, 0.10f);
        private static readonly Color RadiusColor = new Color(0.32f, 0.70f, 0.92f, 0.45f); // голубой, прозрачный

        private readonly List<LineRenderer> lines = new List<LineRenderer>();
        private BoardGrid grid;
        private Transform linesRoot;     // линии клеток: включаются только при перетаскивании
        private Transform highlight;     // подсветка клетки под курсором
        private MeshRenderer highlightRenderer;

        // --- радиус: пул оверлеев ---
        private Transform radiusRoot;
        private readonly List<MeshRenderer> radiusQuads = new List<MeshRenderer>();
        private Material radiusMaterial;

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
            PrepareRadius();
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

        // --- радиус действия ---

        // Подготавливает корень, материал и общий mesh для оверлеев радиуса.
        // Оверлеи создаются лениво и используют общий sharedMesh — это важно для
        // производительности: mesh не пересоздаётся при каждом ShowRadius, а
        // RecalculateNormals/Bonds делается один раз за запуск.
        private Mesh sharedRadiusMesh;

        private void PrepareRadius()
        {
            radiusRoot = new GameObject("RadiusOverlay").transform;
            radiusRoot.SetParent(transform, false);
            radiusRoot.gameObject.SetActive(false);

            // Общий quad-mesh для всех оверлеев. Квад 1×1 в плоскости XZ,
            // лицом вверх (нормаль +Y).
            sharedRadiusMesh = new Mesh { name = "RadiusQuad" };
            sharedRadiusMesh.SetVertices(new List<Vector3>
            {
                new Vector3(-0.5f, 0f, -0.5f), new Vector3(0.5f, 0f, -0.5f),
                new Vector3(-0.5f, 0f, 0.5f),  new Vector3(0.5f, 0f, 0.5f)
            });
            sharedRadiusMesh.SetIndices(new[] { 0, 2, 1, 1, 2, 3 }, MeshTopology.Triangles, 0);
            sharedRadiusMesh.SetNormals(new List<Vector3>
            {
                Vector3.up, Vector3.up, Vector3.up, Vector3.up
            });
            // bounds не важны — quad всегда в кадре; пропускаем RecalculateBounds.

            Shader simpleLit = Shader.Find("Universal Render Pipeline/Simple Lit");
            if (simpleLit != null)
            {
                radiusMaterial = new Material(simpleLit);
                radiusMaterial.SetColor("_BaseColor", RadiusColor);
                if (radiusMaterial.HasProperty("_Smoothness")) radiusMaterial.SetFloat("_Smoothness", 0f);
            }
            else
            {
                radiusMaterial = Resources.Load<Material>("Materials/GridLine");
            }
        }

        // Подсветить все клетки в радиусе действия здания, стоящего в cell.
        // Сама клетка cell НЕ подсвечивается (это и так понятно по стоящей на
        // ней модели). Использует BuildingData.IsInRange — ту же функцию, что
        // и EffectContext, поэтому показанное ровно то, что сработает.
        public void ShowRadius(Vector2Int center, BuildingData data)
        {
            if (grid == null || data == null || radiusRoot == null) return;

            // Собираем клетки в радиусе — проходим по всей сетке и спрашиваем IsInRange.
            // Для 6x6 это 36 проверок — дешевле, чем городить геометрию по форме.
            var cells = new List<Vector2Int>();
            for (int x = 0; x < grid.Columns; x++)
                for (int y = 0; y < grid.Rows; y++)
                {
                    var c = new Vector2Int(x, y);
                    if (c == center) continue; // сама клетка здания — не подсвечиваем
                    if (data.IsInRange(center, c)) cells.Add(c);
                }

            // Расширяем пул под нужное количество.
            EnsureRadiusQuads(Mathf.Max(cells.Count, radiusQuads.Count));

            // Оверлеи лежат чуть выше плашки доски (RadiusLift). Явная переменная
            // не нужна — (Origin.y + RadiusLift) - Origin.y = RadiusLift.
            for (int i = 0; i < radiusQuads.Count; i++)
            {
                MeshRenderer quad = radiusQuads[i];
                if (i < cells.Count)
                {
                    Vector3 cellCenter = grid.GetCellCenter(cells[i]);
                    quad.transform.position = cellCenter + Vector3.up * RadiusLift;
                    quad.transform.localScale = new Vector3(grid.CellSizeX * 0.92f, 1f, grid.CellSizeZ * 0.92f);
                    quad.gameObject.SetActive(true);
                }
                else
                {
                    quad.gameObject.SetActive(false);
                }
            }

            radiusRoot.gameObject.SetActive(cells.Count > 0);
        }

        // Скрыть подсветку радиуса (вызывается при OnPointerExit здания).
        public void HideRadius()
        {
            if (radiusRoot == null) return;
            foreach (var quad in radiusQuads) quad.gameObject.SetActive(false);
            radiusRoot.gameObject.SetActive(false);
        }

        // Создаёт нужное число quad-ов в пуле.已有的 не пересоздаём.
        private void EnsureRadiusQuads(int count)
        {
            while (radiusQuads.Count < count)
                radiusQuads.Add(CreateRadiusQuad());
        }

        private MeshRenderer CreateRadiusQuad()
        {
            GameObject quad = new GameObject("RadiusCell");
            quad.transform.SetParent(radiusRoot, false);

            // Используем общий sharedMesh — не создаём свой на каждый quad.
            // Меньше аллокаций и работы при первом ShowRadius.
            quad.AddComponent<MeshFilter>().sharedMesh = sharedRadiusMesh;
            MeshRenderer r = quad.AddComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sharedMaterial = radiusMaterial;
            quad.SetActive(false);
            return r;
        }
    }
}
