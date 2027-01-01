using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>체스 기물의 형태와 이동 경로, 표면 판정 및 부위별 피격 반응을 함께 관리하는 훈련 표적이다.</summary>
internal sealed class PracticePiece : System.IDisposable
{
    public enum Kind { Pawn, Knight, Rook, Bishop, Queen, King }

    /// <summary>같은 종류의 표적이 공유하는 기물 메시와 목재 재질이다.</summary>
    internal sealed class Model : System.IDisposable
    {
        public readonly Kind kind;
        public readonly string piece, name;
        public readonly float height, upper;
        public readonly Mesh shape;
        public readonly Material wood;

        public Model(Kind kind)
        {
            this.kind = kind;
            string color;
            (piece, name, height, upper, color) = kind switch
            {
                Kind.Pawn => ("pawn", "폰", 2.5f, .63f, "F2C684"),
                Kind.Knight => ("knight", "나이트", 3.35f, .64f, "DA8845"),
                Kind.Rook => ("rook", "룩", 3.5f, .71f, "E9B56B"),
                Kind.Bishop => ("bishop", "비숍", 3.9f, .72f, "FFE1A9"),
                Kind.Queen => ("queen", "퀸", 4.15f, .72f, "F2BC79"),
                Kind.King => ("king", "킹", 4.5f, .72f, "E79B63"),
                _ => throw new System.ArgumentOutOfRangeException(nameof(kind))
            };
            shape = kind == Kind.Knight ? PracticeKnight.Create() : ChessWood.Turn(piece, 40);
            wood = ChessWood.Material(color, .45f);

            // 배경용 메시와 분리해 피격 셰이더가 윗부분과 몸통을 구분할 수 있게 한다.
            Vector3[] vertices = shape.vertices;
            var channels = new Vector2[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
                channels[i].x = vertices[i].y >= upper ? 2 : 1;
            shape.uv4 = channels;
        }

        public void Dispose()
        {
            Object.Destroy(shape);
            Object.Destroy(wood);
        }
    }

    static readonly int FlashId = Shader.PropertyToID("_PawnFlash");
    readonly Model model;
    readonly Vector3 start, end;
    readonly float travel, rest;
    readonly MeshRenderer body;
    readonly Collider[] surfaces;
    readonly MaterialPropertyBlock hit = new();
    Vector4 flash;
    float elapsed;

    public Transform Root { get; }
    public string Name => model.name;
    public float Height { get; }
    public float Clearance { get; }

    public PracticePiece(Transform parent, Model model, Vector3 start, Vector3 end = default,
        float travel = 0, float rest = 0, float scale = 1, float phase = 0)
    {
        this.model = model;
        this.start = start;
        this.end = end;
        this.travel = travel;
        this.rest = rest;
        Height = model.height * scale;
        elapsed = travel * phase;
        // 공중 발판 아래로는 자유롭게 지나갈 수 있다.
        Clearance = start.y > 0 ? 0 : model.shape.bounds.extents.z * Height + .38f;
        Root = ChessWood.Mount(parent, model.piece, Height, model.wood, model.shape);
        Root.position = travel > 0 ? MovingPosition() : start;
        if (model.kind == Kind.Knight)
            Root.rotation = Quaternion.Euler(0, 202, 0);
        body = Root.GetComponent<MeshRenderer>();
        var parts = Root.GetComponentsInChildren<MeshFilter>();
        bool pawn = model.kind == Kind.Pawn;
        surfaces = new Collider[parts.Length + (pawn ? 1 : 0)];
        for (int i = 0; i < parts.Length; i++)
        {
            var surface = parts[i].gameObject.AddComponent<MeshCollider>();
            surface.sharedMesh = parts[i].sharedMesh;
            surfaces[i] = surface;
        }

        // 폰 머리의 세로 이음새를 지나는 광선도 잡도록 ChessWood.Turn의 구면을 그대로 쓴다.
        if (pawn)
        {
            var head = Root.gameObject.AddComponent<SphereCollider>();
            head.center = Vector3.up * .806f;
            head.radius = .194f;
            surfaces[^1] = head;
        }
    }

    Vector3 MovingPosition()
    {
        // 원거리 기물과 공중 발판은 경로 양 끝에서 감속한다.
        if (model.kind != Kind.Knight)
            return Vector3.Lerp(start, end, .5f - .5f * Cos(PI * elapsed / travel));

        float step = travel + rest;
        float t = Clamp01(((elapsed % step) - rest) / travel);
        var position = Vector3.Lerp(start, end, elapsed < step ? t : 1 - t);
        position.y += 4 * 2.15f * t * (1 - t);
        return position;
    }

    public void Tick(float dt)
    {
        if (travel > 0)
        {
            elapsed = Repeat(elapsed + dt, 2 * (travel + rest));
            Root.position = MovingPosition();
        }

        if (flash.x == 0 && flash.y == 0) return;
        flash.x = MoveTowards(flash.x, 0, dt * 5);
        flash.y = MoveTowards(flash.y, 0, dt * 5);
        ApplyFlash();
    }

    public bool Raycast(Ray ray, float distance, out RaycastHit nearest)
    {
        nearest = default;
        foreach (var surface in surfaces)
        {
            if (!surface.Raycast(ray, out var contact, distance)) continue;
            nearest = contact;
            distance = contact.distance;
        }
        return nearest.collider != null;
    }

    public bool IsUpper(Vector3 localPoint) => localPoint.y >= model.upper;

    public void Flash(bool high)
    {
        if (high) flash.y = 1;
        else flash.x = 1;
        ApplyFlash();
    }

    void ApplyFlash()
    {
        hit.SetVector(FlashId, flash);
        body.SetPropertyBlock(flash.x == 0 && flash.y == 0 ? null : hit);
    }

    public void Dispose()
    {
        if (Root) Object.Destroy(Root.gameObject);
    }
}
