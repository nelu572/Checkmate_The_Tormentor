using UnityEngine;
using UnityEngine.UI;

/// <summary>보스별 명암과 깊이를 판화로 인쇄하고 선택한 기물을 교체한다.</summary>
public sealed class ChessPoster : System.IDisposable
{
    readonly RawImage cover;
    readonly Material print;
    BossKind shown;
    float swap;

    public ChessPoster(RectTransform canvas, bool results, bool victory)
    {
        cover = Ink.Full(canvas, "Cover art").gameObject.AddComponent<RawImage>();
        cover.enabled = false;
        cover.raycastTarget = false;
        print = new Material(Resources.Load<Shader>("Shaders/CourtPrint"));
        print.SetFloat("_Page", results ? victory ? 1 : 2 : 0);
        cover.material = print;
        var boss = BossCatalog.Get(results ? SceneCut.Boss : BossKind.Tormentor);
        SetCover(boss, results ? victory ? "Win" : "Loss" : "");
    }

    void SetCover(BossDefinition boss, string pose)
    {
        shown = boss.Kind;
        // PieceInk로 구운 명암·깊이·면 방향·마스크를 CourtPrint에서 판화로 합성한다.
        cover.texture = Resources.Load<Texture2D>($"Posters/{boss.Poster}{pose}");
    }

    public void Show(BossDefinition boss)
    {
        if (shown == boss.Kind) return;
        SetCover(boss, "");
        swap = 1;
    }

    public void Draw(float ink, float enter, float time, Vector2 shake, Vector2 shift)
    {
        cover.enabled = true;
        print.SetFloat("_Print", ink);
        print.SetFloat("_Enter", enter);
        print.SetFloat("_Scroll", time);
        print.SetVector("_Shake", shake);
        print.SetVector("_Shift", shift);
        print.SetFloat("_Swap", swap);
        swap = Mathf.MoveTowards(swap, 0, Time.unscaledDeltaTime / .18f);
    }

    public void Dispose() => Object.Destroy(print);
}
