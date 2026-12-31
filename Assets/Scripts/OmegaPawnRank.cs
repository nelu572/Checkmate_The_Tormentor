using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

/// <summary>한 칸을 비운 목재 폰 대열이 처음 겨눈 지점을 향해 전진하는 공격이다.</summary>
internal sealed class OmegaPawnRank
{
    const float Height = 4.1f, Spacing = 3.1f, Radius = Spacing * .5f;
    const float Rise = .63f, Sink = .34f;
    const float Shoulder = 8.6f;
    readonly Transform root;
    readonly Transform[] pawns = new Transform[8], arrows = new Transform[4];
    readonly float[] ends = new float[8];
    readonly CombatEffects effects;
    readonly CombatAudio sound;
    Vector3 previousFeet;
    float elapsed, launch, speed;
    int gap = -1;
    bool passed, firstPhase;
    public bool Active { get; private set; }
    public bool Passed => passed;
    public float DangerSeconds { get; private set; }

    public OmegaPawnRank(Transform parent, CombatEffects effects, CombatAudio sound)
    {
        this.effects = effects;
        this.sound = sound;
        root = Forge.Group(parent, "Pawn rank", Vector3.zero);
        var maple = ChessWood.Material("D99553");
        for (int i = 0; i < pawns.Length; i++)
            pawns[i] = ChessWood.Make(root, "pawn", Height, maple);

        // 폰 사이를 지나갈 방향으로 금색 화살표의 꼭짓점을 향하게 한다.
        Vector3[] corners = {
            new(-.88f, 0, .16f), new(0, 0, -.54f), new(.88f, 0, .16f),
            new(.88f, 0, .5f), new(0, 0, -.2f), new(-.88f, 0, .5f)
        };
        arrows[0] = Forge.MeshPart(root, "Opening", corners, new[] { 0, 5, 4, 0, 4, 1, 1, 4, 3, 1, 3, 2 },
            Forge.Mat("FFBD22", 0, .32f, 2.3f));
        arrows[0].GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        for (int i = 1; i < arrows.Length; i++) arrows[i] = Object.Instantiate(arrows[0], root);
        Clear();
    }

    public void Fire(Vector3 boss, Vector3 player, bool wide, bool firstPhase)
    {
        this.firstPhase = firstPhase;
        int count = firstPhase ? 8 : 6;
        float halfWidth = count / 2 * Spacing;
        player = Court.ClampPlayer(player);
        Vector3 line = player - Court.ClampPlayer(boss);
        float distance = firstPhase ? Max(line.magnitude - 4.5f, 3.25f) : Clamp(line.magnitude - 3, 3.25f, 15.2f);
        if (firstPhase)
        {
            // 어깨 앞에서 떨어질 여덟 폰의 착지점을 모두 체스판 안에 둔다.
            float inset = Court.PlayerLimit - halfWidth;
            var start = player - line.normalized * distance;
            line = player - new Vector3(Clamp(start.x, -inset, inset), 0, Clamp(start.z, -inset, inset));
            distance = Max(3.25f, line.magnitude);
        }
        else if (Min(Abs(player.x), Abs(player.z)) > Court.PlayerLimit - Spacing)
        {
            // 2페이즈의 짧은 대열은 꼭짓점에서 옆걸음이 막히지 않도록 한쪽 통로를 판 안으로 튼다.
            if (Abs(line.x) >= Abs(line.z)) line.x = Sign(line.x) * Max(Abs(line.x), 1.5f * Abs(line.z));
            else line.z = Sign(line.z) * Max(Abs(line.z), 1.5f * Abs(line.x));
        }
        Vector3 forward = line == Vector3.zero ? Vector3.forward : line.normalized;
        // 폰 대열의 양끝까지 판 안에 두되 처음 겨눈 자리를 지나는 시각은 고정한다.
        float Retreat(float p, float axis, float wing) =>
            Max(0, Abs(p) + halfWidth * Abs(wing) - Court.PlayerLimit) / Max(.001f, Abs(axis));
        distance = Max(distance, Max(Retreat(player.x, forward.x, forward.z), Retreat(player.z, forward.z, forward.x)));
        float arrival = firstPhase ? 2.1f : 2.45f;
        launch = firstPhase ? 1.05f : Max(.85f, arrival - distance / 9.5f);
        speed = distance / (arrival - launch);
        root.SetPositionAndRotation(player - forward * distance, Quaternion.LookRotation(forward));

        // 모서리에서는 같은 거리만큼 옆으로 걸었을 때 판 안에 더 많이 남는 쪽을 연다.
        float Edge(Vector3 point) => Max(Abs(point.x), Abs(point.z));
        int steps = wide ? 2 : 1;
        float left = Edge(player - root.right * (Spacing * steps));
        float right = Edge(player + root.right * (Spacing * steps));
        // 모서리에서 두 칸 모두 판 밖이면 한 칸 안쪽에 통로를 둔다.
        if (Min(left, right) > Court.PlayerLimit) steps = 1;
        int side = Abs(left - right) < .01f ? (gap < 0 ? 1 : -1) : left < right ? -1 : 1;
        gap = steps * side;

        // 양쪽 끝 기물을 벽에 몰아넣지 않고 각 기물이 경계에 닿은 자리에서 가라앉힌다.
        float extra = firstPhase ? Min(7.6f, speed * .55f) : 7.6f;
        float Room(float p, float axis) => Abs(axis) < .0001f
            ? float.PositiveInfinity : (Sign(axis) * (Court.PlayerLimit + .5f) - p) / axis;
        float Limit(float x)
        {
            Vector3 start = root.position + root.right * x;
            return Min(distance + extra, Min(Room(start.x, forward.x), Room(start.z, forward.z)));
        }

        for (int i = 0; i < pawns.Length; i++)
        {
            if (i >= count)
            {
                pawns[i].gameObject.SetActive(false);
                continue;
            }
            int slot = i - count / 2;
            if (slot >= gap) slot++;
            float x = slot * Spacing;
            ends[i] = Limit(x);
            pawns[i].localPosition = new Vector3(x, firstPhase ? Shoulder : -Height, 0);
            pawns[i].gameObject.SetActive(ends[i] > 0);
        }
        float length = firstPhase ? 0 : Min(distance, Limit(gap * Spacing));
        for (int i = 0; i < arrows.Length; i++)
        {
            arrows[i].gameObject.SetActive(!firstPhase);
            if (!firstPhase)
                arrows[i].localPosition = new Vector3(gap * Spacing, .05f, Lerp(.6f, length - .6f, i / 3f));
        }

        previousFeet = root.InverseTransformPoint(player);
        elapsed = 0;
        passed = false;
        Active = true;
        DangerSeconds = arrival - Radius / speed;
        root.gameObject.SetActive(true);
        sound.Play("charge", .75f);
    }

    public int Tick(float dt, Vector3 feet, bool evading)
    {
        if (!Active) return 0;
        float before = elapsed;
        elapsed += dt;
        bool landed = before < Rise && elapsed >= Rise;
        if (landed) sound.Play(firstPhase ? "slam" : "land", .75f);
        if (before < launch && elapsed >= launch) sound.Play("sweep", .85f);

        Vector3 local = root.InverseTransformPoint(feet);
        local.y = 0;
        float travel = Max(0, elapsed - launch) * speed;
        float previous = Max(0, before - launch) * speed;
        // 1페이즈는 허공에서 잠깐 형태를 보인 뒤 수직으로 가속해 떨어진다.
        float fall = InverseLerp(.1f, Rise, elapsed);
        float lift = firstPhase ? Shoulder * (1 - fall * fall) : SmoothStep(-Height, 0, elapsed / Rise);
        bool visible = false;
        int damage = 0;
        DangerSeconds = 0;
        for (int i = 0; i < pawns.Length; i++)
        {
            var pawn = pawns[i];
            if (!pawn.gameObject.activeSelf) continue;
            float end = launch + ends[i] / speed;
            float x = pawn.localPosition.x;
            float y = lift - Height * SmoothStep(0, 1, (elapsed - end) / Sink);
            pawn.localPosition = new Vector3(x, y, Min(travel, ends[i]));
            if (firstPhase && landed) effects.Clash(root.TransformPoint(x, 0, 0), .72f, 8);
            if (elapsed >= end + Sink) pawn.gameObject.SetActive(false);
            else visible = true;
            if (elapsed < end && (!firstPhase || !passed))
                effects.Circle(pawn.position, Radius, Clamp01(elapsed / launch));
            if (passed || before >= end) continue;

            float width = local.x - x;
            if (Abs(width) <= Radius)
            {
                float first = local.z - Sqrt(Max(0, Radius * Radius - width * width));
                float time = launch + Max(0, first) / speed - elapsed;
                if (first <= ends[i] && local.z >= travel && time > 0 && (DangerSeconds == 0 || time < DangerSeconds))
                    DangerSeconds = time;
            }
            if (firstPhase ? travel <= 0 : elapsed < launch) continue;

            // 대시 중에도 두 위치 사이의 상대 이동을 검사하고 통과한 열은 다시 맞지 않는다.
            var a = Vector3.Lerp(previousFeet, local, InverseLerp(before, elapsed, launch)) - new Vector3(x, 0, previous);
            var b = Vector3.Lerp(previousFeet, local, InverseLerp(before, elapsed, end)) - new Vector3(x, 0, Min(travel, ends[i]));
            var delta = b - a;
            float t = Clamp01(-Vector3.Dot(a, delta) / Max(.00001f, delta.sqrMagnitude));
            if ((a + delta * t).sqrMagnitude > Radius * Radius) continue;
            passed = true;
            DangerSeconds = 0;
            if (!evading) damage = firstPhase ? 28 : 22;
        }
        // 빈칸으로 열을 통과한 뒤에는 옆 기물의 뒷면에 닿아도 안전하다.
        if (elapsed >= launch && local.z <= travel) passed = true;
        previousFeet = local;
        if (!visible) Clear();
        return damage;
    }

    public void Clear()
    {
        Active = false;
        DangerSeconds = 0;
        root.gameObject.SetActive(false);
    }
}
