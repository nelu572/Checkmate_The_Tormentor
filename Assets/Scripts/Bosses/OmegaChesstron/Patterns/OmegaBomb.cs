using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

/// <summary>오메가체스트론이 던지거나 쏜 뒤 플레이어가 받아칠 수 있는 시한폭탄이다.</summary>
internal sealed class OmegaBomb
{
    public const float Radius = 6.3f;
    public const float HitRadius = 1.35f;
    const float ContactRadius = 3.8f;
    const float Size = 1.12f;
    public const float FuseTime = 4.8f;
    const float Flight = .9f;
    const float ReturnSpeed = 23;

    // 기물은 본 하나에 고정되어 있으므로 메시 표면은 처음 한 번만 본 좌표로 옮긴다.
    sealed class Piece
    {
        public readonly Transform bone;
        public readonly List<Vector3> surface = new();
        public Bounds bounds;
        public Vector3 previous; // 직전 프레임의 본 기준 폭탄 중심

        public Piece(Transform bone) => this.bone = bone;
    }

    readonly Piece[] pieces;
    readonly CombatEffects effects;
    readonly CombatAudio sound;
    readonly Transform shell, spark, shadow;
    readonly Transform[] fuse = new Transform[5];
    Vector3 origin, boss, landing, destination;
    float beat, returnAt, returnDuration;
    bool thrown;

    public Transform Target { get; }
    public Vector3 Center => Target.position;
    public Vector3 BlastPoint => thrown ? destination : Center;
    public bool Active => Remaining > 0;
    public float Remaining { get; private set; }
    public bool Pushed { get; private set; }
    public bool DirectHit { get; private set; }

    public OmegaBomb(Transform parent, CombatEffects effects, CombatAudio sound, Transform body)
    {
        this.effects = effects;
        this.sound = sound;
        var skin = body.GetComponentInChildren<SkinnedMeshRenderer>(true);
        pieces = System.Array.ConvertAll(skin.bones, bone => new Piece(bone));
        var mesh = skin.sharedMesh;
        var bind = mesh.bindposes;
        var weights = mesh.boneWeights;
        var vertices = mesh.vertices;
        // 같은 기물의 25cm 격자마다 실제 표면 점 하나만 남긴다.
        var cells = new HashSet<(int, Vector3Int)>();
        for (int i = 0; i < vertices.Length; i++)
        {
            int index = weights[i].boneIndex0;
            var point = bind[index].MultiplyPoint3x4(vertices[i]);
            if (!cells.Add((index, Vector3Int.RoundToInt(point * 4)))) continue;
            pieces[index].surface.Add(point);
            pieces[index].bounds.Encapsulate(point);
        }

        Target = Forge.Group(parent, "Time bomb", Vector3.zero);
        shell = Forge.Group(Target, "Rolling shell", Vector3.zero);
        var brass = Forge.Mat("EDAB48", .62f, .58f, .12f);
        var iron = Forge.Mat("302129", .42f, .56f);
        var fire = Forge.Mat("FF5619", 0, .25f, 3.2f);
        var light = Forge.Mat("FFDF8B", 0, .25f, 4);
        Forge.Orb(shell, Vector3.zero, Vector3.one * 1.09f, iron);
        Forge.Ring(shell, Vector3.zero, .21f, Size, Size, brass, 32);
        Forge.Ring(shell, Vector3.zero, .07f, 1.13f, 1.13f, fire, 32);
        Forge.Ring(shell, Vector3.zero, .15f, 1.11f, 1.11f, brass, 32).localRotation = Quaternion.Euler(0, 0, 90);
        for (int i = 0; i < 8; i++)
        {
            var radial = Quaternion.Euler(0, 45 * i, 0) * Vector3.forward;
            Forge.Orb(shell, radial * 1.1f, Vector3.one * .08f, brass);
        }

        // 1초마다 한 칸씩 타는 심지는 중심에 고정하고 겉껍질만 굴린다.
        Forge.Ring(Target, Vector3.up * 1.11f, .22f, .35f, .27f, brass);
        for (int i = 0; i < fuse.Length; i++)
            fuse[i] = Forge.Ring(Target, Vector3.up * (1.29f + .14f * i), .11f, .13f, .13f, fire);
        spark = Forge.Orb(Target, Vector3.zero, Vector3.one, light);
        for (int i = 0; i < 3; i++)
            Forge.Box(spark, Vector3.zero, new Vector3(.21f, 2.7f, .21f), light).localRotation =
                Quaternion.Euler(0, i * 120, 55);
        shadow = Forge.MeshPart(Target, "Contact",
            new Vector3[] { new(-1, 0, -1), new(-1, 0, 1), new(1, 0, 1), new(1, 0, -1) },
            new[] { 0, 1, 2, 0, 2, 3 }, new Material(Resources.Load<Shader>("Shaders/ContactShadow")));
        shadow.localPosition = Vector3.down * Size;
        shadow.localScale = Vector3.one * 1.65f;
        shadow.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        Clear();
    }

    public static Vector3 Landing(Vector3 boss, Vector3 player) =>
        player - Vector3.ClampMagnitude((player - boss) * .46f, 8) + Vector3.up * Size;

    /// <summary>투척 전에는 팔에 붙어 있는 폭탄의 심지를 태우지 않는다.</summary>
    public void Hold(Vector3 point, float progress)
    {
        shadow.gameObject.SetActive(false);
        Target.position = point;
        Target.localScale = Vector3.one * SmoothStep(0, 1, progress);
        Target.gameObject.SetActive(true);
        shell.rotation = Quaternion.identity;
        foreach (var part in fuse) part.gameObject.SetActive(true);
        spark.localPosition = Vector3.up * (1.24f + fuse.Length * .14f);
        spark.localScale = Vector3.one * .18f;
    }

    public void Launch(Vector3 origin, Vector3 boss, Vector3 player, bool thrown = false)
    {
        this.thrown = thrown;
        shadow.gameObject.SetActive(!thrown);
        Target.localScale = Vector3.one;
        this.origin = origin;
        landing = Landing(boss, player);
        boss.y = player.y = Size;
        this.boss = boss;
        Vector3 line = player - boss;
        // 가만히 서 있어도 카메라를 가로지르지 않게 발사 시점의 플레이어 앞에서 멈춘다.
        destination = player - Vector3.ClampMagnitude(line * .41f, 2.45f);
        Pushed = false;
        DirectHit = false;
        Remaining = FuseTime;
        beat = .5f;
        Target.position = origin;
        Target.gameObject.SetActive(true);
        shell.rotation = Quaternion.identity;
        Fuse();
        effects.Clash(origin, 2.1f, 16);
        sound.Play("heavy", .7f);
    }

    /// <summary>투척 폭탄은 타격한 수평 방향으로 날리고, 박격포탄은 착지 후 보스 쪽으로 보정해 굴린다.</summary>
    public void Push(Vector3 direction)
    {
        if (!Active) return;
        Pushed = true;
        direction.y = 0;
        direction.Normalize();
        if (thrown)
        {
            origin = Center;
            foreach (var piece in pieces)
                if (piece.bone.localScale != Vector3.zero) piece.previous = piece.bone.InverseTransformPoint(origin);
            returnAt = Remaining;
            // 타격 순간의 거리로 체공 시간만 정하고, 빗나가면 같은 방향으로 계속 굴러간다.
            returnDuration = Clamp(Vector3.Distance(origin, boss) / ReturnSpeed, .32f, 1.65f);
            // 판의 첫 경계에서 멈춰 대각선으로 친 폭탄이 벽을 따라 꺾이지 않게 한다.
            float Room(float p, float axis) => axis == 0 ? float.PositiveInfinity : (Sign(axis) * Court.PlayerLimit - p) / axis;
            float edge = Min(Room(origin.x, direction.x), Room(origin.z, direction.z));
            destination = origin + direction * Clamp(edge, 0, ReturnSpeed * Remaining);
            destination.y = Size;
            shadow.gameObject.SetActive(false);
            return;
        }

        Vector3 start = FuseTime - Remaining < Flight ? landing : Center;
        Vector3 back = boss - start;
        var aim = Vector3.RotateTowards(direction, back.normalized, 42 * Deg2Rad, 0);
        destination = start + aim * 45;
    }

    /// <summary>받아친 폭탄과 움직이는 기물의 상대 이동을 검사해 처음 닿은 위치에서 터뜨린다.</summary>
    bool Strike(ref Vector3 delta)
    {
        float first = float.PositiveInfinity;
        Vector3 next = Center + delta;
        foreach (var piece in pieces)
        {
            // 파괴된 포신은 리그에서 크기가 0이 된다.
            if (piece.bone.localScale == Vector3.zero) continue;
            Vector3 start = piece.previous;
            Vector3 end = piece.previous = piece.bone.InverseTransformPoint(next);
            var path = new Bounds(start, Vector3.zero);
            path.Encapsulate(end);
            path.Expand(HitRadius * 2);
            if (!path.Intersects(piece.bounds)) continue;

            // 폭탄 외피보다 23cm 넉넉하게 잡아 기물의 면과 면 사이를 스치는 경우도 받는다.
            Vector3 travel = end - start;
            float lengthSq = travel.sqrMagnitude;
            foreach (var point in piece.surface)
            {
                Vector3 offset = point - start;
                float gap = offset.sqrMagnitude - HitRadius * HitRadius;
                if (gap <= 0)
                {
                    delta = Vector3.zero;
                    return true;
                }
                float along = Vector3.Dot(offset, travel);
                if (along <= 0) continue;
                float discriminant = along * along - lengthSq * gap;
                if (discriminant < 0) continue;
                first = Min(first, gap / (along + Sqrt(discriminant)));
            }
        }
        if (first > 1) return false;
        delta *= first;
        return true;
    }

    /// <summary>이번 이동 선분이 오메가의 발밑을 가로지르면 처음 닿은 지점까지만 굴린다.</summary>
    bool Contact(ref Vector3 delta)
    {
        Vector3 back = boss - Center;
        if (back.sqrMagnitude < ContactRadius * ContactRadius)
        {
            delta = Vector3.zero;
            return true;
        }

        Vector3 axis = delta.normalized;
        float along = Vector3.Dot(back, axis);
        float chord = ContactRadius * ContactRadius - (back - axis * along).sqrMagnitude;
        // 원에 접하기만 하거나 멀어지는 포탄은 신관이 다 탈 때까지 유지한다.
        if (along <= 0 || chord <= 0) return false;
        float distance = along - Sqrt(chord);
        if (distance > delta.magnitude) return false;
        delta = axis * Max(0, distance);
        return true;
    }

    public bool Tick(float dt, Vector3 bossPosition)
    {
        if (!Active) return false;
        boss = bossPosition + Vector3.up * Size;
        bool airborne = FuseTime - Remaining < Flight;
        dt = Min(dt, Remaining);
        Remaining -= dt;
        float age = FuseTime - Remaining;
        bool returning = thrown && Pushed;
        if (returning)
        {
            float elapsed = returnAt - Remaining;
            float t = Clamp01(elapsed / returnDuration);
            Vector3 next = Vector3.MoveTowards(Court.ClampPlayer(origin), Court.ClampPlayer(destination), ReturnSpeed * elapsed);
            next.y = Lerp(origin.y, Size, t) + 7 * t * (1 - t);
            Vector3 delta = next - Center;
            DirectHit = Strike(ref delta);
            if (DirectHit) Remaining = 0;
            Target.position += delta;
            if (delta.sqrMagnitude > 0)
                shell.Rotate(Vector3.Cross(Vector3.up, delta.normalized), delta.magnitude / Size * Rad2Deg, Space.World);
            if (t >= 1) shadow.gameObject.SetActive(true);
        }
        else if (airborne)
        {
            float t = Clamp01(age / Flight);
            Target.position = Vector3.Lerp(origin, landing, t) + Vector3.up * ((thrown ? 9 : 30) * t * (1 - t));
            if (age >= Flight)
            {
                shadow.gameObject.SetActive(true);
                effects.Sparks(landing - Vector3.up * Size, true);
                sound.Play("land", .64f);
            }
        }
        if (!returning && age >= Flight)
        {
            float step = (Pushed ? 14 : 2.85f) * Min(dt, age - Flight);
            Vector3 next = Vector3.MoveTowards(Center, destination, step);
            Vector3 delta = Court.ClampPlayer(next) + Vector3.up * Size - Center;
            if (Pushed && Contact(ref delta)) Remaining = 0;
            Target.position += delta;
            if (delta.sqrMagnitude > 0)
                shell.Rotate(Vector3.Cross(Vector3.up, delta.normalized), delta.magnitude / Size * Rad2Deg, Space.World);
        }
        if (!Active)
        {
            Target.gameObject.SetActive(false);
            return true;
        }
        beat -= dt;
        if (beat <= 0)
        {
            beat = Lerp(.13f, .53f, Remaining / FuseTime);
            sound.Play("chip", .34f);
        }
        Fuse();
        if (thrown && (!Pushed || returnAt - Remaining >= returnDuration || Remaining <= 1))
            effects.Circle(BlastPoint, Radius, age / FuseTime, Remaining > 1);
        else if (!thrown)
            effects.Circle(age < Flight ? landing : Center, Radius, age / FuseTime);
        return false;
    }

    void Fuse()
    {
        int count = CeilToInt(Remaining);
        for (int i = 0; i < fuse.Length; i++)
            fuse[i].gameObject.SetActive(i < count);
        spark.localPosition = Vector3.up * (1.24f + count * .14f);
        spark.localScale = Vector3.one * Lerp(.37f, .17f, beat / Lerp(.13f, .53f, Remaining / FuseTime));
    }

    public void Clear()
    {
        Remaining = 0;
        Pushed = false;
        DirectHit = false;
        Target.gameObject.SetActive(false);
    }
}
