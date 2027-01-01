using UnityEngine;
using UnityEngine.UI;
using static Ink;

/// <summary>설정 화면의 사선 체스판과 배경 인쇄 무늬를 한 메시로 그린다.</summary>
[RequireComponent(typeof(CanvasRenderer))]
internal sealed class SettingsBackdrop : Graphic
{
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var bounds = rectTransform.rect;
        void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color tint)
        {
            int index = mesh.currentVertCount;
            mesh.AddVert(a, tint, Vector2.zero);
            mesh.AddVert(b, tint, Vector2.zero);
            mesh.AddVert(c, tint, Vector2.zero);
            mesh.AddVert(d, tint, Vector2.zero);
            mesh.AddTriangle(index, index + 1, index + 2);
            mesh.AddTriangle(index + 2, index + 3, index);
        }

        Quad(bounds.min, new Vector2(bounds.xMin, bounds.yMax), bounds.max,
            new Vector2(bounds.xMax, bounds.yMin), Black);

        // 오른쪽 가장자리의 인쇄점은 조절 항목 쪽으로 갈수록 작아진다.
        var dot = new Color32(47, 41, 57, 255);
        for (int y = -720; y <= 720; y += 12)
        for (int x = 520; x <= 1230; x += 12)
        {
            float r = Mathf.Clamp((x + .32f * y - 640) * .008f, 0, 4);
            if (r < .7f) continue;
            Vector2 p = new(x + (y / 12 % 2) * 6, y);
            Quad(p + Vector2.left * r, p + Vector2.up * r, p + Vector2.right * r, p + Vector2.down * r, dot);
        }

        Vector2 Board(float x, float y) => new(-358 + x + .26f * y, y - .26f * x);
        float span = bounds.width + bounds.height;
        void Strip(float from, float to, Color tint) =>
            Quad(Board(from, -span), Board(from, span), Board(to, span), Board(to, -span), tint);
        Strip(-span, 0, new Color32(176, 12, 39, 255));
        const int cell = 106;
        for (int i = -12; i < 0; i++)
        for (int j = -12; j < 9; j++)
        {
            if ((i + j) % 2 != 0) continue;
            int x = i * cell, y = j * cell;
            Quad(Board(x, y), Board(x, y + cell), Board(x + cell, y + cell), Board(x + cell, y), Red);
        }
        Strip(-24, 0, Black);
        Strip(-15, -5, Paper);
        Strip(3, 10, Red);
    }
}
