using UnityEngine;

// Встроенный шрифт Unity для надписей, которые создаются из кода (панель
// ход/энергия/очки и лицевая сторона карт). Своих ассетов шрифтов в проекте нет.
public static class BuiltInUiFont
{
    // null, если встроенный шрифт недоступен — надпись просто не выводится.
    public static Font Load()
    {
        Font font = null;
        try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch { }
        if (font == null)
        {
            try { font = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch { }
        }
        return font;
    }
}
