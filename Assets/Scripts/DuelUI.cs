using UnityEngine;
using UnityEngine.UI;

/// <summary>메뉴, 컷신 자막과 전투 표시를 관리하는 화면이다.</summary>
public sealed class DuelUI : MonoBehaviour
{
    readonly Color gold = new Color32(229, 191, 125, 255);
    readonly Color pearl = new Color32(255, 243, 215, 255);
    readonly Color ink = new Color32(24, 16, 11, 255);
    readonly Color brass = new Color32(171, 126, 68, 255);
    readonly Color red = new Color32(224, 66, 42, 255);
    readonly Color crimson = new Color32(202, 32, 54, 255);
    static readonly Vector2 Center = new(.5f, .5f);
    Font serif, korean;
    RectTransform menu, hud, hitMarker;
    CanvasGroup cinema, reveal;
    Text shotTitle, shotCaption;
    Text headline, subtitle, primary, secondary, playerHP, phase, bossCue;
    Image button, enemyBar, lifeBar, dashBar, injury, hitTint;

    RectTransform Rect(Transform parent, string label, float x, float y, float w, float h)
    {
        var rect = (RectTransform)new GameObject(label, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.sizeDelta = new Vector2(w, h);
        rect.anchoredPosition = new Vector2(x, y);
        return rect;
    }

    Image Panel(Transform root, float x, float y, float w, float h, Color color, float angle = 0)
    {
        var image = Rect(root, "Inlay", x, y, w, h).gameObject.AddComponent<Image>();
        image.raycastTarget = false;
        image.color = color;
        image.rectTransform.localRotation = Quaternion.Euler(0, 0, angle);
        return image;
    }

    Text Label(Transform root, string words, float x, float y, int size, Color color,
        bool latin = false, float width = 900)
    {
        var label = Rect(root, words, x, y, width, size * 1.8f).gameObject.AddComponent<Text>();
        label.font = latin ? serif : korean;
        label.fontSize = size;
        label.alignment = TextAnchor.MiddleCenter;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        label.raycastTarget = false;
        label.color = color;
        label.text = words;
        return label;
    }

    // 화면비가 달라도 가장자리까지 그라데이션이 이어지도록 한다.
    Image Shade(RectTransform root, Color tone, bool side)
    {
        var texture = new Texture2D(128, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int x = 0; x < 128; ++x)
        for (int y = 0; y < 64; ++y)
        {
            float u = x / 127f, v = y / 63f;
            float rim = Mathf.Pow(Mathf.Abs(2 * v - 1), 4);
            Color pixel = tone;
            if (side)
            {
                float left = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.19f, .58f, u));
                float light = 1 - Mathf.Clamp01((u - .25f) * (u - .25f) * 10 + (v - .57f) * (v - .57f) * 3);
                pixel = Color.Lerp(tone, new Color32(46, 30, 18, 255), .5f * light);
                pixel.a = Mathf.Clamp01(left * .94f + rim * .44f);
            }
            else pixel.a = Mathf.Clamp01(rim + Mathf.Pow(Mathf.Abs(2 * u - 1), 4));
            texture.SetPixel(x, y, pixel);
        }
        texture.Apply(false, true);
        var panel = Panel(root, 0, 0, 0, 0, Color.white);
        panel.sprite = Sprite.Create(texture, new Rect(0, 0, 128, 64), Center);
        panel.rectTransform.anchorMin = Vector2.zero;
        panel.rectTransform.anchorMax = Vector2.one;
        return panel;
    }

    Sprite ParryRings()
    {
        const int size = 64;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float radius = new Vector2(x - 31.5f, y - 31.5f).magnitude;
            bool inner = radius < 20;
            Color line = inner ? pearl : gold;
            line.a = Mathf.Clamp01(2.5f - Mathf.Abs(radius - (inner ? 13 : 26)));
            texture.SetPixel(x, y, line);
        }
        texture.Apply(true, true);
        return Sprite.Create(texture, new Rect(0, 0, size, size), Center, 100, 0, SpriteMeshType.FullRect);
    }

    // 체스 킹의 선반 가공 단면과 둘레의 각인을 하나의 문장으로 그린다.
    Sprite KingSeal()
    {
        const int size = 336;
        var seal = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
        var pixels = new Color32[size * size];
        for (int row = 0; row < size; ++row)
        {
            float y = (row + .5f) / 3 - 56;
            float width = y switch
            {
                < -37 => 0,
                < -33 => 23,
                < -31 => 0,
                < -24 => 21 - (y + 31) * .8f,
                < -21 => 16,
                < -19 => 0,
                < 4 => 6.5f + .021f * (y - 1) * (y - 1),
                < 6 => 12,
                < 8 => 0,
                < 11 => 8,
                < 23 => 10 + .55f * (y - 11),
                < 25 => 0,
                < 27 => 13,
                < 32 => 2.5f,
                < 36 => 8,
                < 42 => 2.5f,
                _ => 0
            };
            for (int col = 0; col < size; ++col)
            {
                float x = (col + .5f) / 3 - 56;
                float r = Mathf.Sqrt(x * x + y * y);
                Color color = Color.clear;
                if (Mathf.Abs(r - 51) < .77f) color = gold;
                if (Mathf.Abs(r - 47) < .52f) color = brass;
                if (Mathf.Abs(x) < width)
                {
                    float u = x / width;
                    float shine = Mathf.Clamp01(1 - Mathf.Abs(u + .38f) * .85f);
                    color = Color.Lerp(brass, pearl, shine);
                    if (u > .36f && u < .8f && y < 24 && Mathf.Repeat(y + x * .6f, 2.8f) < 1)
                        color = ink;
                }
                pixels[row * size + col] = color;
            }
        }
        seal.SetPixels32(pixels);
        seal.Apply(true, true);
        return Sprite.Create(seal, new Rect(0, 0, size, size), Center, 100, 0, SpriteMeshType.FullRect);
    }

    void Ornament(RectTransform parent)
    {
        Panel(parent, 0, 0, 112, 112, Color.white).sprite = KingSeal();
        for (int s = -1; s <= 1; s += 2)
        {
            Panel(parent, s * 130, 0, 149, 1.3f, brass);
            Panel(parent, s * 96, -5, 65, 1, brass);
            Panel(parent, s * 56, 0, 6, 6, gold, 45);
            Panel(parent, s * 205, 0, 5, 5, gold, 45);
        }
    }

    void DropShadow(Text label)
    {
        var shadow = label.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color32(8, 4, 2, 230);
        shadow.effectDistance = new Vector2(1, -2);
    }

    public void Build()
    {
        serif = Font.CreateDynamicFontFromOSFont(new[] { "Georgia", "Times New Roman", "serif" }, 100);
        korean = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Arial" }, 32);
        var canvas = new GameObject("Interface", typeof(Canvas), typeof(CanvasScaler)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        menu = Rect(canvas.transform, "Menu", 0, 0, 0, 0);
        menu.anchorMin = Vector2.zero;
        menu.anchorMax = Vector2.one;
        Shade(menu, new Color32(8, 6, 4, 255), true);
        var left = Rect(menu, "Title", 481, 0, 880, 800);
        left.anchorMax = left.anchorMin = new Vector2(0, .5f);
        Ornament(Rect(left, "King", 0, 252, 420, 112));
        headline = Label(left, "CHECKMATE", 0, 107, 114, pearl, true);
        DropShadow(headline);
        subtitle = Label(left, "T H E    T O R M E N T O R", 0, 9, 33, gold, true);
        DropShadow(subtitle);

        var frame = Panel(left, 0, -168, 326, 76, brass);
        Panel(frame.transform, 0, 0, 323, 73, ink);
        button = Panel(frame.transform, 0, 0, 312, 62, gold);
        Panel(button.transform, 0, 30, 312, 2, pearl);
        Panel(button.transform, 0, -30, 312, 2, brass);
        for (int s = -1; s <= 1; s += 2)
        {
            Panel(button.transform, 116 * s, 0, 48, 1, brass);
            Panel(button.transform, 91 * s, 0, 5.5f, 5.5f, brass, 45);
        }
        primary = Label(button.transform, "전투 시작", 0, 1, 27, ink, false, 312);
        primary.fontStyle = FontStyle.Bold;
        secondary = Label(left, "게임 종료", 0, -259, 24, pearl, false, 312);
        DropShadow(secondary);

        var hints = Rect(menu, "Controls", 32, 72, 0, 0);
        hints.anchorMax = hints.anchorMin = Vector2.zero;
        void Hint(int x, string key, int width, string action)
        {
            var trim = Panel(hints, x + width / 2f, 0, width, 38, brass);
            Panel(trim.transform, 0, 0, width - 2.5f, 35.5f, ink);
            Label(trim.transform, key, 0, 1, 20, gold);
            var caption = Label(hints, action, x + width + 12, 1, 21, pearl, false, action.Length * 24);
            caption.rectTransform.pivot = new Vector2(0, .5f);
            caption.alignment = TextAnchor.MiddleLeft;
            DropShadow(caption);
        }
        Hint(0, "WASD", 79, "이동");
        Hint(155, "좌클릭", 76, "공격");
        Hint(307, "우클릭", 76, "패링");
        Hint(459, "Shift", 64, "대시");
        Hint(599, "Space", 78, "점프");
        Hint(753, "Esc", 54, "일시정지");

        Panel(hints, 164, 61, 32, 32, Color.white).sprite = ParryRings();
        DropShadow(Label(hints, "기물의 두 원이 겹칠 때 우클릭", 326, 62, 21, pearl));
        Panel(hints, 494, 61, 6, 6, brass, 45);
        DropShadow(Label(hints, "충격파는 점프로 피하기", 632, 62, 21, pearl));

        hud = Rect(canvas.transform, "Combat", 0, 0, 0, 0);
        hud.anchorMin = Vector2.zero;
        hud.anchorMax = Vector2.one;
        Shade(hud, new Color32(12, 7, 3, 255), false).color = new Color(1, 1, 1, .56f);
        injury = Shade(hud, new Color(.88f, .06f, .03f), false);
        hitTint = Panel(hud, 0, 0, 0, 0, Color.clear);
        hitTint.rectTransform.anchorMin = Vector2.zero;
        hitTint.rectTransform.anchorMax = Vector2.one;

        var boss = Rect(hud, "Boss", 0, -89, 940, 80);
        boss.anchorMax = boss.anchorMin = new Vector2(.5f, 1);
        DropShadow(Label(boss, "체크메이트의 거신병", 0, 28, 27, pearl, false, 440));
        Panel(boss, -392, 28, 28, 28, brass, 45);
        Panel(boss, -392, 28, 25, 25, ink, 45);
        phase = Label(boss, "I", -392, 28, 21, gold, true, 40);
        bossCue = Label(boss, "", 330, 28, 23, gold, false, 160);
        bossCue.alignment = TextAnchor.MiddleRight;
        bossCue.fontStyle = FontStyle.Bold;
        DropShadow(bossCue);
        enemyBar = Bar(boss, 0, -10, 820, 10, red);

        var player = Rect(hud, "Vitals", 261, 98, 400, 108);
        player.anchorMin = player.anchorMax = Vector2.zero;
        lifeBar = Bar(player, 0, 0, 360, 15, new Color32(240, 94, 63, 255));
        dashBar = Bar(player, -70, -29, 220, 7, gold);
        playerHP = Label(player, "100", -146, 38, 36, pearl, true);
        DropShadow(playerHP);
        DropShadow(Label(player, "/  100", -78, 35, 20, pearl, true));
        DropShadow(Label(player, "대시", 84, -28, 20, pearl));

        Panel(hud, 0, 0, 9, 9, ink, 45);
        Panel(hud, 0, 0, 6, 6, Color.white, 45);
        hitMarker = Rect(hud, "Contact", 0, 0, 60, 60);
        for (int i = 0; i < 4; ++i)
        {
            float angle = i * 90 + 45;
            Vector3 p = Quaternion.Euler(0, 0, angle) * Vector3.right * 17;
            Panel(hitMarker, p.x, p.y, 16, 3.5f, gold, angle);
        }
        BuildCinema(canvas.transform);
    }

    void BuildCinema(Transform canvas)
    {
        var frame = Rect(canvas, "Cinema", 0, 0, 0, 0);
        frame.anchorMin = Vector2.zero;
        frame.anchorMax = Vector2.one;
        cinema = frame.gameObject.AddComponent<CanvasGroup>();
        for (int i = 0; i < 2; i++)
        {
            var bar = Panel(frame, 0, 0, 0, 88, Color.black).rectTransform;
            bar.anchorMin = new Vector2(0, i);
            bar.anchorMax = new Vector2(1, i);
            bar.pivot = new Vector2(.5f, i);
        }
        var skip = Label(frame, "Space    건너뛰기", -48, 44, 20, new Color32(212, 202, 184, 255), false, 214);
        skip.rectTransform.anchorMin = skip.rectTransform.anchorMax = Vector2.right;
        skip.rectTransform.pivot = new Vector2(1, .5f);
        skip.alignment = TextAnchor.MiddleRight;

        var title = Rect(frame, "Reveal", 0, 0, 760, 120);
        title.anchorMin = title.anchorMax = new Vector2(.5f, .215f);
        reveal = title.gameObject.AddComponent<CanvasGroup>();
        shotTitle = Label(title, "", 0, -13, 52, pearl);
        shotTitle.fontStyle = FontStyle.Bold;
        shotCaption = Label(title, "", 0, 43, 21, gold, true);
        DropShadow(shotTitle);
        DropShadow(shotCaption);
        for (int s = -1; s <= 1; s += 2)
        {
            Panel(title, s * 222, 42, 132, 2, brass);
            Panel(title, s * 156, 42, 7, 7, gold, 45);
        }
    }

    public void Cinematic(float progress, bool phase)
    {
        cinema.alpha = Mathf.Clamp01(Mathf.Min(progress, 1 - progress) * 16);
        float enter = phase ? .36f : .52f;
        float exit = phase ? .77f : .94f;
        reveal.alpha = Mathf.SmoothStep(0, 1, Mathf.Min(progress - enter, exit - progress) * 12);
        float rise = Mathf.SmoothStep(-15, 0, (progress - enter) * 6);
        ((RectTransform)reveal.transform).anchoredPosition = new Vector2(0, rise);
    }

    Image Bar(Transform root, float x, float y, float width, float height, Color color)
    {
        var trim = Panel(root, x, y, width + 10, height + 10, brass);
        Panel(trim.transform, 0, 0, width + 7, height + 7, ink);
        var fill = Panel(trim.transform, -width / 2, 0, width, height, color);
        fill.rectTransform.pivot = new Vector2(0, .5f);
        Panel(fill.transform, 0, height * .5f - 1, width, 2, new Color(1, 1, 1, .21f));
        for (int s = -1; s <= 1; s += 2)
        {
            var tip = Panel(trim.transform, s * (width / 2 + 6), 0, height + 2, height + 2, gold, 45);
            Panel(tip.transform, 0, 0, height - 3, height - 3, ink);
        }
        return fill;
    }

    public void Show(Duel.State state)
    {
        bool cutscene = state is Duel.State.Intro or Duel.State.Phase;
        hud.gameObject.SetActive(state == Duel.State.Fighting);
        menu.gameObject.SetActive(!cutscene && state != Duel.State.Fighting && state != Duel.State.Ending);
        cinema.gameObject.SetActive(cutscene);
        if (cutscene)
        {
            bool roar = state == Duel.State.Phase;
            shotTitle.text = roar ? "포효" : "체크메이트의 거신병";
            shotCaption.text = roar ? "P H A S E    II" : "T H E    T O R M E N T O R";
            Cinematic(0, roar);
        }
        if (!menu.gameObject.activeSelf) return;
        bool title = state == Duel.State.Title;
        headline.text = state switch
        {
            Duel.State.Victory => "VICTORY",
            Duel.State.Defeat => "DEFEAT",
            Duel.State.Paused => "PAUSED",
            _ => "CHECKMATE"
        };
        subtitle.text = title ? "T H E    T O R M E N T O R" : "C H E C K M A T E";
        primary.text = title ? "전투 시작" : state == Duel.State.Paused ? "계속하기" : "다시 도전";
        secondary.text = title ? "게임 종료" : "타이틀로";
    }

    public int Hover(Vector2 cursor)
    {
        bool first = RectTransformUtility.RectangleContainsScreenPoint(button.rectTransform, cursor);
        bool second = RectTransformUtility.RectangleContainsScreenPoint(secondary.rectTransform, cursor);
        float fade = 1 - Mathf.Exp(-20 * Time.unscaledDeltaTime);
        button.color = Color.Lerp(button.color, first ? pearl : gold, fade);
        secondary.color = Color.Lerp(secondary.color, second ? gold : pearl, fade);
        return first ? 1 : second ? 2 : 0;
    }

    public void UpdateCombat(int hp, float enemy, float dash, float hurt, float hit,
        bool enraged, bool counter, bool transitioning)
    {
        void ScaleBar(Image bar, float level) => bar.rectTransform.localScale = new Vector3(level, 1, 1);
        ScaleBar(lifeBar, hp / 100f);
        ScaleBar(enemyBar, enemy);
        ScaleBar(dashBar, dash);
        bool secondPhase = enraged || transitioning;
        phase.text = secondPhase ? "II" : "I";
        enemyBar.color = secondPhase ? crimson : red;
        bossCue.text = transitioning ? "포효" : counter ? "킹 노출" : "";
        bossCue.color = transitioning ? pearl : gold;
        if (lastHP != hp)
        {
            lastHP = hp;
            playerHP.text = hp.ToString();
        }
        injury.color = new Color(1, 1, 1, hurt * .92f);
        hitTint.color = new Color(1, .92f, .68f, hit * .065f);
        hitMarker.gameObject.SetActive(hit > .05f);
    }

    int lastHP;
}
