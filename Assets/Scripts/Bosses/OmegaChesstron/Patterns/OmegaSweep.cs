using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>점프로 넘는 저공 공격이다. 1페이즈에는 룩과 폰이 전진하고 분리 후에는 롤러가 굴러온다.</summary>
internal sealed class OmegaSweep
{
    const float Drop = .32f, Launch = .86f, Approach = .84f;
    const float HalfWidth = 8.5f, Radius = .38f, Height = .4f;
    const float RankHalfWidth = 18.5f, RookDrop = .42f;
    readonly Transform root, leftBall, rightBall, leftRook, rightRook;
    readonly Transform[] pawns = new Transform[48];
    readonly Transform[] drums = new Transform[10];
    readonly CombatEffects effects;
    readonly CombatAudio sound;
    Transform leftShot, rightShot;
    Vector3 start, forward, side, leftFrom, rightFrom, previousFeet;
    float elapsed, speed, distance;
    bool hit, firstPhase;
    public bool Active { get; private set; }
    public float DangerSeconds { get; private set; }

    public OmegaSweep(Transform parent, CombatEffects effects, CombatAudio sound)
    {
        this.effects = effects;
        this.sound = sound;
        root = Forge.Group(parent, "Low sweep", Vector3.zero);
        var maple = ChessWood.Material("D99553");
        var ivory = ChessWood.Material("FFDBA2");
        var walnut = ChessWood.Material("422622", .35f);
        var brass = Forge.Mat("D6A350", .66f, .5f);
        var iron = Forge.Mat("271E1B", .54f, .36f);

        // 룩의 받침 끝과 폰의 머리를 각각 판정 반경과 점프 기준 높이에 맞춘다.
        Transform Rook(Material wood)
        {
            var pivot = Forge.Group(root, "Sweep rook", Vector3.zero);
            var rook = ChessWood.Make(pivot, "rook", .95f, wood);
            rook.localPosition = Vector3.down * Height;
            rook.localScale = new Vector3(1.24f, .95f, 1.24f);
            Forge.Ring(rook, Vector3.up * .67f, .04f, .2f, .2f, brass, 18);
            return pivot;
        }
        leftRook = Rook(ivory);
        rightRook = Rook(walnut);
        for (int i = 0; i < pawns.Length; i++)
        {
            pawns[i] = ChessWood.Make(root, "pawn", Height + Radius, i % 2 == 0 ? walnut : ivory, sides: 24);
            pawns[i].localScale = new Vector3(1.18f, Height + Radius, 1.18f);
        }

        leftBall = Forge.Orb(root, Vector3.zero, Vector3.one * (Radius / 1.05f), walnut);
        Forge.Ring(leftBall, Vector3.zero, .42f, 1.02f, 1.02f, iron, 16);
        Forge.Ring(leftBall, Vector3.zero, .16f, 1.05f, 1.05f, brass, 16);
        rightBall = Object.Instantiate(leftBall, root);

        // 각 마디는 양쪽에 쇠테를 두르고, 굴러가는 방향이 보이도록 목재 표면에 걸쇠를 박는다.
        var drum = drums[0] = Forge.Group(root, "Maple drum", Vector3.zero);
        Forge.Ring(drum, Vector3.zero, 1, .324f, .324f, maple, 16);
        for (int sign = -1; sign <= 1; sign += 2)
        {
            var end = Vector3.up * (.45f * sign);
            Forge.Ring(drum, end, .095f, Radius, Radius, iron, 16);
            Forge.Ring(drum, end - Vector3.up * (.064f * sign), .035f, .356f, .356f, brass, 16);
            var face = Vector3.forward * sign;
            Forge.Box(drum, face * .329f, new Vector3(.158f, .75f, .055f), sign == 1 ? walnut : ivory);
            Forge.Box(drum, face * .358f, new Vector3(.12f, .11f, .026f), brass);
        }
        for (int i = 1; i < drums.Length; i++) drums[i] = Object.Instantiate(drum, root);
        Clear();
    }

    public void Fire(Vector3 left, Vector3 right, Vector3 player, bool firstPhase)
    {
        Vector3 delta = player - (left + right) * .5f;
        delta.y = 0;
        forward = delta == Vector3.zero ? Vector3.Cross(right - left, Vector3.up).normalized : delta.normalized;
        side = Vector3.Cross(Vector3.up, forward);
        if (Vector3.Dot(right - left, side) < 0) side = -side;

        // 사거리와 관계없이 발사 후 약 1.7초에 처음 조준한 위치를 통과한다.
        distance = Max(6.5f, delta.magnitude * .84f);
        speed = distance / Approach;
        start = player - forward * distance;
        start.y = Height;
        previousFeet = player;
        leftFrom = left;
        rightFrom = right;
        this.firstPhase = firstPhase;
        leftRook.gameObject.SetActive(firstPhase);
        rightRook.gameObject.SetActive(firstPhase);
        leftBall.gameObject.SetActive(!firstPhase);
        rightBall.gameObject.SetActive(!firstPhase);
        leftShot = firstPhase ? leftRook : leftBall;
        rightShot = firstPhase ? rightRook : rightBall;
        leftShot.position = left;
        rightShot.position = right;
        leftShot.rotation = rightShot.rotation = Quaternion.LookRotation(forward, firstPhase ? Vector3.up : side);
        foreach (var pawn in pawns) pawn.gameObject.SetActive(false);
        foreach (var drum in drums) drum.gameObject.SetActive(false);
        root.gameObject.SetActive(true);
        elapsed = 0;
        hit = false;
        Active = true;
        DangerSeconds = Launch + (distance - Radius) / speed;
        effects.Clash(left, .8f, 8);
        effects.Clash(right, .8f, 8);
        sound.Play("charge");
    }

    /// <summary>룩이 양쪽으로 벌어진 자리에 폰을 세우고 판 끝에 닿은 폰부터 가라앉힌다.</summary>
    void March(Vector3 center, float low, float high)
    {
        float spacing = RankHalfWidth * 2 / (pawns.Length + 1);
        for (int i = 0; i < pawns.Length; i++)
        {
            float x = (i + 1) * spacing - RankHalfWidth;
            float room = Min(x - low, high - x);
            // 양쪽 룩에서 중앙을 향해 일어서고, 직진이 시작되기 전에 모두 드러난다.
            float begin = RookDrop + .22f * Clamp01(room / RankHalfWidth);
            float rise = SmoothStep(0, 1, Min((elapsed - begin) / .14f, InverseLerp(.32f, spacing, room)));
            var pawn = pawns[i];
            bool visible = rise > 0;
            if (pawn.gameObject.activeSelf != visible) pawn.gameObject.SetActive(visible);
            if (visible) pawn.position = center + side * x - Vector3.up * (Height + (1 - rise) * (Height + Radius));
        }
    }

    /// <summary>양끝 포탄이 벌어진 구간에 마디를 펼치고 판 경계를 지나는 마디만 줄인다.</summary>
    void Roll(Vector3 center, float low, float high, float travel)
    {
        var axle = Vector3.Cross(Vector3.up, forward);
        float angle = travel / Radius * Rad2Deg;
        var rotation = Quaternion.AngleAxis(angle, axle) * Quaternion.LookRotation(forward, side);
        leftShot.rotation = rightShot.rotation = rotation;
        float span = HalfWidth * 2 / drums.Length;
        for (int i = 0; i < drums.Length; i++)
        {
            var drum = drums[i];
            float edge = i * span - HalfWidth;
            float a = Max(edge, low + .18f), b = Min(edge + span, high - .18f);
            bool visible = b - a > .01f;
            if (drum.gameObject.activeSelf != visible) drum.gameObject.SetActive(visible);
            if (!visible) continue;

            var roll = rotation * Quaternion.Euler(0, i * 29, 0);
            drum.SetPositionAndRotation(center + side * ((a + b) * .5f), roll);
            drum.localScale = new Vector3(1, b - a, 1);
        }
    }

    public int Tick(float dt, Vector3 feet, bool evading)
    {
        if (!Active) return 0;
        float previous = elapsed;
        elapsed += dt;
        float travel = Max(0, elapsed - Launch) * speed;
        Vector3 center = start + forward * travel;
        float drop = firstPhase ? RookDrop : Drop;
        float width = firstPhase ? RankHalfWidth : SmoothStep(1.25f, HalfWidth, InverseLerp(Drop, .7f, elapsed));
        // 비스듬히 벽을 통과할 때 판 안에 남은 선분만 표시한다.
        float low = -width, high = width;
        void Clip(float value, float axis)
        {
            const float edge = Court.PlayerLimit + .5f;
            if (Abs(axis) < .00001f)
            {
                if (Abs(value) > edge) high = low - 1;
                return;
            }
            float a = (-edge - value) / axis, b = (edge - value) / axis;
            low = Max(low, Min(a, b));
            high = Min(high, Max(a, b));
        }
        Clip(center.x, side.x);
        Clip(center.z, side.z);
        Vector3 left = center + side * low, right = center + side * high;
        float depth = Vector3.Dot(feet - start, forward);
        // 후퇴하는 플레이어에게는 기존 사거리를 보장하고, 통과한 대열만 일찍 거둔다.
        bool passed = firstPhase && travel > depth + 2;
        bool finished = travel > distance + 12 || (travel > distance && (low >= high || passed));
        if (finished)
        {
            // 판 끝을 정면으로 만나 한꺼번에 멈출 때는 마지막 접지점에 파편을 남긴다.
            effects.Sparks(leftShot.position, false);
            effects.Sparks(rightShot.position, false);
        }
        else
        {
            float t = Clamp01(elapsed / drop);
            Vector3 Fall(Vector3 from, Vector3 to)
            {
                var point = Vector3.Lerp(from, to, t);
                if (firstPhase) point.y = Lerp(from.y, to.y, t * t);
                return point;
            }
            leftShot.position = Fall(leftFrom, left);
            rightShot.position = Fall(rightFrom, right);
            if (previous < drop && elapsed >= drop)
            {
                effects.Sparks(left, false);
                effects.Sparks(right, false);
                sound.Play("step", .55f);
            }
            if (elapsed >= drop && low < high)
            {
                if (firstPhase) March(center, low, high);
                else Roll(center, low, high, travel);
                if (!firstPhase || !hit) effects.Lane(left, right, Radius, InverseLerp(drop, Launch, elapsed));
            }
            if (previous < Launch && elapsed >= Launch) sound.Play("sweep");
        }

        // 판의 표시 경계는 이동 한계보다 .5m 바깥이므로 반경 .38m 내의 접점은 항상 판 안이다.
        float lateral = Max(0, Abs(Vector3.Dot(feet - start, side)) - (firstPhase ? RankHalfWidth : HalfWidth));
        float extent = Sqrt(Max(0, Radius * Radius - lateral * lateral));
        bool danger = !hit && lateral <= Radius && depth + extent >= 0 && depth - extent <= distance + 12;
        DangerSeconds = danger ? Max(0, Launch + (depth - extent) / speed - elapsed) : 0;
        if (firstPhase)
        {
            int damage = CheckRank(previous, feet, evading);
            previousFeet = feet;
            if (finished) Clear();
            return damage;
        }
        bool crossed = elapsed >= Launch && depth - extent <= travel &&
            depth + extent >= Max(0, previous - Launch) * speed;
        if (finished) Clear();
        if (!danger || !crossed || evading || feet.y > Height + Radius) return 0;
        hit = true;
        return 24;
    }

    /// <summary>저공 전열에 처음 닿는 시점의 발 높이로 판정하고, 넘거나 대시한 뒤에는 다시 맞지 않는다.</summary>
    int CheckRank(float previous, Vector3 feet, bool evading)
    {
        if (hit || elapsed <= Launch) return 0;
        // 한 프레임에 착지 전이나 사거리 끝을 넘겨도 전진한 구간만 검사한다.
        Vector3 Relative(float time)
        {
            var p = Vector3.Lerp(previousFeet, feet, InverseLerp(previous, elapsed, time));
            return new Vector3(Vector3.Dot(p - start, side), p.y, Vector3.Dot(p - start, forward) - (time - Launch) * speed);
        }
        var a = Relative(Max(previous, Launch));
        var b = Relative(Min(elapsed, Launch + Approach + 12 / speed));
        if (a.z < -Radius || b.z <= 0) hit = true;
        if (a.z < -Radius || Min(a.z, b.z) > Radius) return 0;

        float t = a.z <= Radius ? 0 : InverseLerp(a.z, b.z, Radius);
        float x = Lerp(a.x, b.x, t);
        if (Abs(x) > RankHalfWidth)
        {
            // 양끝 룩은 받침의 둥근 바깥쪽을 처음 스치는 지점을 쓴다.
            Vector2 from = new(a.x - Sign(x) * RankHalfWidth, a.z);
            Vector2 step = new(b.x - a.x, b.z - a.z);
            float gap = from.sqrMagnitude - Radius * Radius;
            if (gap > 0)
            {
                float toward = -Vector2.Dot(from, step);
                float d = toward * toward - step.sqrMagnitude * gap;
                if (toward <= 0 || d < 0) return 0;
                t = gap / (toward + Sqrt(d));
                if (t > 1) return 0;
            }
        }
        hit = true;
        DangerSeconds = 0;
        return evading || Lerp(a.y, b.y, t) > Height + Radius ? 0 : 24;
    }

    public void Clear()
    {
        Active = false;
        DangerSeconds = 0;
        root.gameObject.SetActive(false);
    }
}
