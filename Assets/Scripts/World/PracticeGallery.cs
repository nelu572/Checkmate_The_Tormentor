using UnityEngine;
using static PracticePiece.Kind;

/// <summary>무기 훈련장의 거리별 기물과 세 개의 이동식 공중 발판을 관리한다.</summary>
internal sealed class PracticeGallery : System.IDisposable
{
    readonly PracticePiece.Model pawn = new(Pawn), knight = new(Knight), queen = new(Queen);
    readonly PracticePiece.Model bishop = new(Bishop), rook = new(Rook), king = new(King);
    readonly Material outline = new(Resources.Load<Shader>("Shaders/TargetOutline"));
    readonly BoxCollider[] platforms;
    public readonly PracticePiece[] Targets;
    public Mesh KnightShape => knight.shape;

    public PracticeGallery(Transform parent)
    {
        const float pawnX = -Court.PlayerLimit + 1.5f;
        var crossing = new PracticePiece(parent, pawn, new(-16.5f, 15.75f, 21.5f), new(15.5f, 15.75f, 21.5f),
            2.15f, scale: 1.24f, phase: .26f);
        var diagonal = new PracticePiece(parent, rook, new(21.5f, 9.85f, 5.1f), new(9.5f, 7.45f, 18.35f),
            2.9f, scale: .85f, phase: .84f);
        var descending = new PracticePiece(parent, bishop, new(-20, 10.8f, 4), new(-13.8f, 6.55f, 15),
            1.75f, scale: .73f, phase: .31f);
        Targets = new PracticePiece[]
        {
            new(parent, pawn, new(pawnX, 0, 3), scale: .68f),
            new(parent, pawn, new(pawnX, 0, 9), scale: .77f),
            new(parent, pawn, new(pawnX, 0, 15), scale: .84f),
            new(parent, bishop, new(-19.5f, 0, 15), new(-13.5f, 0, 21), 1.95f, phase: .38f),
            // 정면 통로 양옆으로 퀸과 룩의 거리를 엇갈리게 둔다.
            new(parent, queen, new(-5, 0, 3)),
            new(parent, rook, new(10.5f, 0, 10.5f), new(4.5f, 0, 10.5f), 1.4f, scale: 1.2f, phase: .68f),
            new(parent, knight, new(9, 0, -4), new(18, 0, 10), 1.08f, 1.2f),
            new(parent, king, new(21, 0, 1.75f)),
            // 두 룩의 중간에서 방향만 바꿔 번갈아 벨 수 있다.
            new(parent, rook, new(-15, 0, -9), scale: .66f),
            new(parent, rook, new(-15, 0, -15), scale: .66f),
            crossing, diagonal, descending
        };

        // 표적의 메시만 한 번 더 그린다. 발판과 줄은 외곽선을 두르지 않는다.
        foreach (var target in Targets)
        foreach (var part in target.Root.GetComponentsInChildren<MeshRenderer>())
            part.sharedMaterials = new[] { part.sharedMaterial, outline };

        platforms = new[] { Suspend(crossing), Suspend(diagonal), Suspend(descending) };
    }

    /// <summary>기물의 크기와 무관하게 같은 폭의 발판과 황동 줄이 기물을 따라 움직이게 한다.</summary>
    static BoxCollider Suspend(PracticePiece piece)
    {
        var support = Forge.Group(piece.Root, "Hanging platform", Vector3.zero);
        support.localScale = Vector3.one / piece.Height;
        var wood = Forge.Mat("281918", .08f, .32f);
        var brass = Forge.Mat("C89958", .45f, .45f, .1f);
        var size = new Vector3(2.65f, .2f, 2.65f);
        var shelf = Forge.Box(support, Vector3.down * .1f, size, wood);
        Forge.Box(support, Vector3.down * .05f, new(2.67f, .045f, 2.67f), brass);
        for (int side = -1; side <= 1; side += 2)
            Forge.Box(support, new(1.22f * side, 15, 0), new(.035f, 30, .035f), brass);
        return shelf.gameObject.AddComponent<BoxCollider>();
    }

    public float Limit(Ray ray, float distance)
    {
        foreach (var shelf in platforms)
            if (shelf.Raycast(ray, out var hit, distance)) distance = hit.distance;
        return distance;
    }

    public void Dispose()
    {
        foreach (var target in Targets) target.Dispose();
        pawn.Dispose();
        knight.Dispose();
        queen.Dispose();
        bishop.Dispose();
        rook.Dispose();
        king.Dispose();
        Object.Destroy(outline);
    }
}
