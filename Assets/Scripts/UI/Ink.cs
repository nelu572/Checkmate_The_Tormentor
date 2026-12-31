using UnityEngine;
using UnityEngine.UI;
using static PaperCut.Form;

/// <summary>체스판의 문양을 공유하는 포스터, 버튼, HUD의 색과 활자이다.</summary>
public static class Ink
{
    public static readonly Color Black = new Color32(12, 11, 18, 255);
    public static readonly Color Paper = new Color32(255, 249, 227, 255);
    public static readonly Color Red = new Color32(239, 22, 49, 255);
    public static readonly Color Gold = new Color32(255, 207, 42, 255);
    public static readonly Vector2 Middle = new(.5f, .5f);
    static Font display, korean;

    public static string BossName(BossKind boss) => boss switch
    {
        BossKind.BigRook => "빅룩",
        BossKind.Omega => "오메가 체스트론",
        _ => "거신병"
    };

    // 끝 위치를 살짝 지나쳤다가 되돌아오는 한 번의 반동이다.
    public static float Pop(float progress)
    {
        float t = Mathf.Clamp01(progress);
        return 1 + (t - 1) * (t - 1) * (2.55f * t - 1);
    }

    public static RectTransform Canvas(string name)
    {
        var canvas = new GameObject(name, typeof(Canvas), typeof(CanvasScaler)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        return (RectTransform)canvas.transform;
    }

    public static RectTransform Group(Transform parent, string name, float x = 0, float y = 0,
        float w = 0, float h = 0, float angle = 0)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.sizeDelta = new Vector2(w, h);
        rect.anchoredPosition = new Vector2(x, y);
        rect.localRotation = Quaternion.Euler(0, 0, angle);
        return rect;
    }

    public static RectTransform Full(Transform parent, string name)
    {
        var rect = Group(parent, name);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        return rect;
    }

    public static Image Panel(Transform parent, float x, float y, float w, float h, Color color, float angle = 0)
    {
        var panel = Group(parent, "Paper", x, y, w, h, angle).gameObject.AddComponent<Image>();
        panel.color = color;
        panel.raycastTarget = false;
        return panel;
    }

    public static PaperCut Cut(Transform parent, PaperCut.Form shape, float x, float y,
        float w, float h, Color color, float angle = 0)
    {
        var graphic = Group(parent, shape.ToString(), x, y, w, h, angle).gameObject.AddComponent<PaperCut>();
        graphic.shape = shape;
        graphic.color = color;
        graphic.raycastTarget = false;
        return graphic;
    }

    public static Text Label(Transform parent, string words, float x, float y, int size, Color color,
        bool latin = false, float angle = 0, float width = 600)
    {
#if UNITY_WEBGL
        // 브라우저에서는 운영체제의 한글 글꼴을 직접 불러올 수 없다.
        if (!korean)
            display = korean = Resources.Load<Font>("Fonts/CheckmateUI");
#else
        if (!display)
            display = Font.CreateDynamicFontFromOSFont(new[] { "Impact", "Haettenschweiler", "Arial Black", "Arial" }, 120);
        if (!korean)
            korean = Font.CreateDynamicFontFromOSFont(new[] { "HYGothic-Extra", "Malgun Gothic Bold", "Malgun Gothic",
                "Apple SD Gothic Neo", "Noto Sans CJK KR", "Arial" }, 40);
#endif
        var text = Group(parent, words, x, y, width, size * 1.7f, angle).gameObject.AddComponent<Text>();
        text.font = latin ? display : korean;
        text.fontSize = size;
        text.alignment = TextAnchor.MiddleCenter;
        text.alignByGeometry = true;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        text.color = color;
        text.text = words;
        return text;
    }

    public static void Shadow(Text text, float x = 2, float y = -3)
    {
        var shadow = text.gameObject.AddComponent<Shadow>();
        shadow.effectColor = Black;
        shadow.effectDistance = new Vector2(x, y);
    }

    // 큰 제목은 잉크가 종이 바깥으로 밀려 인쇄된 것처럼 밑색과 활자를 따로 둔다.
    public static RectTransform Headline(Transform parent, string words, float x, float y, float w, float h,
        Color color, float angle)
    {
        var root = Group(parent, words, x, y, w, h, angle);
        var back = Label(root, words, 10, -12, 164, Black, true);
        var front = Label(root, words, 0, 0, 164, color, true);
        Vector3 stretch = new(w / Mathf.Max(1, front.preferredWidth), h / 132, 1);
        back.rectTransform.localScale = front.rectTransform.localScale = stretch;
        var outline = back.gameObject.AddComponent<Outline>();
        outline.effectColor = Black;
        outline.effectDistance = new Vector2(5, 5);
        return root;
    }

    public static RectTransform Meter(Transform parent, float x, float y, float width, float height, Color fill)
    {
        var strip = Group(parent, "Meter", x, y, width, height);
        Cut(strip, Band, 0, 0, width + 8, height + 8, Black);
        Cut(strip, Band, 0, 0, width, height, new Color32(72, 57, 61, 255));
        var bar = Cut(strip, Band, -width * .5f, 0, width, height, fill).rectTransform;
        bar.pivot = new Vector2(0, .5f);
        return bar;
    }
}
