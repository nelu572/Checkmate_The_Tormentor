using UnityEngine;
using UnityEngine.UI;
using static UnityEngine.Mathf;

/// <summary>조준 영역을 비우고 전투 화면 가장자리에만 속도선과 충격선을 그리는 그래픽이다.</summary>
public sealed class DuelImpulse : Graphic
{
    static readonly Color32 Ink = new(16, 12, 15, 255);
    static readonly Color32 Cream = new(255, 242, 208, 255);
    static readonly Color32 Red = new(244, 42, 28, 255);

    float rush, impact;
    bool injured;
    Vector2 dash;

    public static DuelImpulse Create()
    {
        var canvas = new GameObject("Combat strokes", typeof(Canvas)).GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -1;
        var ink = new GameObject("Ink", typeof(RectTransform), typeof(CanvasRenderer), typeof(DuelImpulse))
            .GetComponent<DuelImpulse>();
        var rect = ink.rectTransform;
        rect.SetParent(canvas.transform, false);
        rect.anchorMin = rect.offsetMin = rect.offsetMax = Vector2.zero;
        rect.anchorMax = Vector2.one;
        ink.raycastTarget = false;
        return ink;
    }

    public void Show(float kick, float hurt, float speed, Vector2 localDash)
    {
        rush = speed;
        dash = localDash;
        float injury = hurt * hurt;
        injured = injury > kick || hurt > .4f;
        impact = Max(injury, kick);
        enabled = GameSettings.ScreenEffects > 0 && Max(impact, rush) > .035f;
        if (enabled) SetVerticesDirty();
    }

    /// <summary>대시는 이동 반대쪽 선을 늘리고, 충격 순간에는 굵은 먹선 위에 가는 펜선을 겹친다.</summary>
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var half = rectTransform.rect.size * .5f;
        var focus = new Vector2(half.x * dash.x * .32f, half.y * dash.y * -.13f) * rush;
        float weight = Max(rush * .72f, impact);
        float alpha = Clamp01(rush * .58f + impact * .85f) * GameSettings.ScreenEffects;
        var accent = injured ? Red : Cream;

        // 네 변을 고르게 채우되 한 번의 대시 동안 선마다 같은 자리를 유지한다.
        for (int i = 0; i < 72; i++)
        {
            float u = Repeat((i + 1) * .618034f, 1) * 2 - 1;
            float side = (i & 1) == 0 ? -1 : 1;
            var edge = (i & 2) == 0 ? new Vector2(side, u) : new Vector2(u, side);
            var root = Vector2.Scale(edge, half) * 1.015f;
            float size = Repeat(i * .3719f, 1);
            float reach = (.09f + .3f * size * size) * (.32f + .68f * weight);
            var tip = Vector2.Lerp(root, focus, reach);
            var normal = Vector2.Perpendicular(tip - root).normalized;
            float width = Max(1, half.y * (.003f + .005f * size + .009f * impact));

            Stroke(mesh, root, tip, normal * width, Ink, alpha);
            if (i % 3 != 0)
                Stroke(mesh, root + normal * (.4f * width), tip, normal * (.52f * width), accent, alpha);
            if (size > .72f)
            {
                var offset = normal * (width * 2.25f);
                Stroke(mesh, root + offset, Vector2.Lerp(root, tip, .61f) + offset,
                    normal * (.24f * width), accent, alpha * .79f);
            }
        }
    }

    static void Stroke(VertexHelper mesh, Vector2 root, Vector2 tip, Vector2 radius, Color32 tint, float alpha)
    {
        int start = mesh.currentVertCount;
        tint.a = (byte)(255 * alpha);
        mesh.AddVert(root - radius, tint, Vector2.zero);
        mesh.AddVert(root + radius, tint, Vector2.zero);
        tint.a /= 2;
        mesh.AddVert(tip, tint, Vector2.zero);
        mesh.AddTriangle(start, start + 1, start + 2);
    }
}
