using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

/// <summary>체스판 광역기의 예고와 판정을 동일한 칸 좌표와 발동 시각으로 관리한다.</summary>
internal sealed class DodgeBoard : System.IDisposable
{
    // DrillBoard 셰이더의 무늬 번호와 일치한다.
    public enum Pattern { Check, Files, Ranks, Grid, Smash, Large, Refuge, March }
    static readonly int Drill = Shader.PropertyToID("_Drill");
    static readonly int Refuge = Shader.PropertyToID("_Refuge");
    static readonly int Route = Shader.PropertyToID("_Route");
    const float HalfSide = 3;
    const float DropRadius = 3.6f, WaveDelay = .24f, JumpCue = .45f;
    readonly Material overlay;
    readonly Mesh plane;
    readonly MeshRenderer floor;
    readonly Transform king;
    readonly CombatEffects effects;
    readonly CombatAudio sound;
    Pattern pattern;
    int parity;
    float lead, time;
    Vector3 landing, kingStart, lastStart;
    float lockLead, waveSpeed, arrival, waveEnd;
    Vector3 start, corner, destination;
    float turnTime, duration;
    public float Tremor { get; private set; }
    public bool BlocksNext => floor.enabled && pattern is Pattern.Smash or Pattern.March;
    public bool Marching => floor.enabled && pattern == Pattern.March;
    public bool Seeking => Marching || (floor.enabled && pattern == Pattern.Refuge && time < 0);
    public bool Dropping => floor.enabled && pattern == Pattern.Smash && time < 0;
    public bool Jumpable => floor.enabled && pattern == Pattern.Smash && arrival > 0 && arrival <= JumpCue;
    public bool Warning => Jumpable || (floor.enabled && time < 0 && !Seeking);
    public Vector3 RefugeCenter { get; private set; }
    public Vector3 GuidePoint => PositionOnRoute(Max(0, time) + .25f);
    public float DistanceToSafety { get; private set; }
    public float Remaining => Jumpable ? arrival / JumpCue :
        Marching && time >= 0 ? Clamp01(1 - time / duration) : Clamp01(-time / lead);

    public DodgeBoard(Transform root, Material wood, CombatEffects effects, CombatAudio sound)
    {
        this.effects = effects;
        this.sound = sound;
        overlay = new Material(Resources.Load<Shader>("Shaders/DrillBoard"));
        Vector3[] corners = { new(-24, 0, -24), new(-24, 0, 24), new(24, 0, 24), new(24, 0, -24) };
        var surface = Forge.MeshPart(root, "Board strike", corners, new[] { 0, 1, 2, 0, 2, 3 }, overlay);
        surface.localPosition = Vector3.up * .047f;
        plane = surface.GetComponent<MeshFilter>().sharedMesh;
        floor = surface.GetComponent<MeshRenderer>();
        floor.shadowCastingMode = ShadowCastingMode.Off;
        king = ChessWood.Make(root, "king", 7.6f, wood, 40);
        Reset();
    }

    public void Reset()
    {
        floor.enabled = false;
        king.gameObject.SetActive(false);
        Tremor = 0;
    }

    public float Begin(Pattern shape, Vector3 target, Vector3 direction, float warning, bool flip)
    {
        pattern = shape;
        // 두 번째 공격은 첫 예고 때 지정한 칸의 반대색으로 고정한다.
        parity = flip ? 1 - parity : ColorAt(target);
        lead = warning;
        if (shape is not (Pattern.Smash or Pattern.Refuge or Pattern.March) && Dangerous(target))
            lead = Max(lead, .39f + NearestOpening(target) / PlayerMotor.MoveSpeed);
        time = -lead;
        floor.enabled = true;
        if (shape == Pattern.Smash)
        {
            landing = target;
            kingStart = target + direction * 10;
            lockLead = Clamp(lead * .57f, .63f, .82f);
            waveSpeed = Lerp(23, 17, InverseLerp(1.05f, 1.74f, lead));
            arrival = waveEnd = float.PositiveInfinity;
            king.gameObject.SetActive(true);
        }
        return lead;
    }

    // 판 끝에서는 가장 가까운 빈칸까지도 한 칸 너비를 전부 달려야 할 수 있다.
    float NearestOpening(Vector3 player)
    {
        float best = float.PositiveInfinity;
        for (int x = -21; x <= 21; x += 6)
        for (int z = -21; z <= 21; z += 6)
        {
            if (Dangerous(new Vector3(x, 0, z))) continue;
            float dx = Max(0, Abs(x - player.x) - 2.7f);
            float dz = Max(0, Abs(z - player.z) - 2.7f);
            best = Min(best, dx * dx + dz * dz);
        }
        return Sqrt(best);
    }

    /// <summary>현재 위치에서 두 칸 이상 달려야 하는 왕관 칸을 정하고, 시선을 돌릴 시간까지 예고에 반영한다.</summary>
    public float BeginRefuge(Vector3 player, float yaw, int index, float extraTime)
    {
        player.y = 0;
        float turn = Random.Range(24f, 78f) * (Random.value < .5f ? 1 : -1);
        Vector3 forward = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
        Vector3 preferred = Quaternion.Euler(0, turn, 0) * forward;
        float best = float.NegativeInfinity;
        // 48m 판 내부의 36칸 중 중심까지 16.5~22.5m인 칸을 고른다. 모서리까지도 최소 12.25m다.
        for (int x = -15; x <= 15; x += 6)
        for (int z = -15; z <= 15; z += 6)
        {
            var center = new Vector3(x, 0, z);
            Vector3 delta = center - player;
            float distance = delta.magnitude;
            if (distance < 16.5f || distance > 22.5f) continue;
            float score = Vector3.Dot(preferred, delta / distance) * 8 - Abs(distance - 19);
            if (index > 0 && (center - lastStart).sqrMagnitude < 64) score -= 12;
            // 뒤쪽 벽에 붙었을 때 시계를 가로지르는 경로를 피한다.
            if (player.z < -21 && player.x * x < 0) score -= 20;
            if (score <= best) continue;
            best = score;
            RefugeCenter = center;
        }

        lastStart = player;
        Vector3 path = RefugeCenter - player;
        float turnTime = .2f * (1 - Vector3.Dot(forward, path.normalized));
        float warning = path.magnitude / PlayerMotor.MoveSpeed + .1f + turnTime + extraTime;
        Begin(Pattern.Refuge, RefugeCenter, Vector3.zero, warning, false);
        DistanceToSafety = path.magnitude;
        sound.Play("windup", .55f);
        return warning;
    }

    /// <summary>벽 안쪽에서 출발해 직각으로 한 번 꺾이는 경로를 정한다. 두 구간의 속도는 같다.</summary>
    public float BeginMarch(Vector3 player, Vector3 axis, float warning, float speed)
    {
        Vector3 Inside(Vector3 p) => new(Clamp(p.x, -20, 20), 0, Clamp(p.z, -20, 20));
        RefugeCenter = start = Inside(player + axis * 3.8f);
        corner = Inside(start + axis * 10);
        Vector3 side = Vector3.Cross(Vector3.up, axis) * (Random.value < .5f ? 10 : -10);
        destination = Inside(corner + side) == corner + side ? corner + side : corner - side;
        float metersPerSecond = Lerp(5.2f, 7.3f, InverseLerp(.58f, 1.08f, speed));
        turnTime = Vector3.Distance(start, corner) / metersPerSecond;
        duration = turnTime + 10 / metersPerSecond;
        DistanceToSafety = 0;
        return Begin(Pattern.March, start, axis, warning, false);
    }

    Vector3 PositionOnRoute(float t) => t < turnTime
        ? Vector3.Lerp(start, corner, t / turnTime)
        : Vector3.Lerp(corner, destination, InverseLerp(turnTime, duration, t));

    void UpdateRefuge(Vector3 player)
    {
        Vector3 delta = player - RefugeCenter;
        float dx = Max(0, Abs(delta.x) - HalfSide);
        float dz = Max(0, Abs(delta.z) - HalfSide);
        bool outside = DistanceToSafety > 0;
        DistanceToSafety = Sqrt(dx * dx + dz * dz);
        bool inside = DistanceToSafety == 0;
        if (inside && outside && time < 0) sound.Play("confirm", .5f);
        overlay.SetVector(Refuge, new Vector4(RefugeCenter.x, RefugeCenter.z, HalfSide, inside ? 1 : 0));
    }

    DodgeResult TickMarch(float before, Vector3 player)
    {
        RefugeCenter = PositionOnRoute(time);
        UpdateRefuge(player);
        Vector3 next = time < turnTime ? corner : RefugeCenter;
        overlay.SetVector(Route, new Vector4(next.x, next.z, destination.x, destination.z));
        overlay.SetVector(Drill, new Vector4((int)pattern, 0, Clamp01(1 + time / lead), 0));
        if (before < -.24f && time >= -.24f) sound.Play("select", .68f);
        if (time < 0) return DodgeResult.None;
        if (before < 0) sound.Play("lock", .72f);

        // 발동 이후에는 점프와 대시 중에도 매 프레임 발밑을 검사한다. 한 번 이탈하면 해당 공격은 끝난다.
        if (DistanceToSafety == 0 && time < duration) return DodgeResult.None;
        Reset();
        return DistanceToSafety > 0 ? DodgeResult.Hit : DodgeResult.Clear;
    }

    /// <summary>킹의 낙하 지점을 고정하고, 착지 후에는 금빛 고리의 앞선이 발밑에 닿을 때만 점프를 판정한다.</summary>
    DodgeResult TickSmash(float before, Vector3 player, Vector3 velocity, bool evading)
    {
        if (time >= waveEnd)
        {
            Reset();
            return DodgeResult.None;
        }
        if (before < -lockLead)
        {
            landing = Court.ClampPlayer(player);
            if (time >= -lockLead) sound.Play("lock", .72f);
        }
        float fall = Clamp01(1 + time / lockLead);
        float sink = InverseLerp(.12f, .48f, time);
        king.position = Vector3.Lerp(kingStart, landing, fall) + Vector3.up * (8 * (1 - fall * fall) - 8 * sink * sink);
        if (before < .48f && time >= .48f) king.gameObject.SetActive(false);
        float radius = (time - WaveDelay) * waveSpeed;
        overlay.SetVector(Drill, new Vector4((int)pattern, landing.x, landing.z, radius));
        if (time < 0)
        {
            if (time < -lockLead) effects.Circle(landing, DropRadius, 1 + time / lead, true);
            else effects.DangerCircle(landing, DropRadius, fall);
            return DodgeResult.None;
        }

        Tremor = .76f * Clamp01(1 - time / .22f);
        if (waveEnd < float.PositiveInfinity) return DodgeResult.None;
        Vector3 offset = player - landing;
        offset.y = 0;
        float distance = offset.magnitude;
        if (before < 0)
        {
            sound.Play("slam", .75f);
            effects.Sparks(landing, true);
            effects.WakeBurst(landing + Vector3.up * .4f);
            if (distance <= DropRadius && !evading)
            {
                waveEnd = .68f;
                return DodgeResult.Hit;
            }
        }

        // 벽까지 계속 달릴 때도 점프 안내가 너무 일찍 뜨지 않도록 고리와의 상대 속도를 쓴다.
        Vector3 future = Court.ClampPlayer(player + velocity * JumpCue);
        float radialSpeed = (Vector3.Distance(future, landing) - distance) / JumpCue;
        float remaining = (distance - radius) / (waveSpeed - radialSpeed);
        if (arrival > .24f && remaining <= .24f) sound.Play("select", .68f);
        arrival = remaining;
        if (arrival > 0) return DodgeResult.None;
        waveEnd = Max(.55f, time + .22f);
        return player.y >= .62f ? DodgeResult.Clear : DodgeResult.Hit;
    }

    int ColorAt(Vector3 position)
    {
        float size = pattern == Pattern.Large ? 12 : 6;
        int x = FloorToInt(position.x / size);
        int z = FloorToInt(position.z / size);
        return pattern switch
        {
            Pattern.Files or Pattern.Grid => x & 1,
            Pattern.Ranks => z & 1,
            _ => (x + z) & 1
        };
    }

    bool Dangerous(Vector3 position)
    {
        if (pattern == Pattern.Grid && (FloorToInt(position.z / 6) & 1) == parity) return true;
        return ColorAt(position) == parity;
    }

    public DodgeResult Tick(float dt, Vector3 player, Vector3 velocity, bool evading)
    {
        if (!floor.enabled) return DodgeResult.None;
        float before = time;
        time += dt;
        if (pattern == Pattern.Smash) return TickSmash(before, player, velocity, evading);
        if (pattern == Pattern.March) return TickMarch(before, player);
        bool refuge = pattern == Pattern.Refuge;
        float flash = time < 0 ? 0 : Clamp01(1 - time / .22f);
        Tremor = flash * (refuge ? .76f : .29f);
        if (time >= .22f && before >= 0)
        {
            Reset();
            return DodgeResult.None;
        }

        float progress = Clamp01(1 + time / lead);
        overlay.SetVector(Drill, new Vector4((int)pattern, parity, progress, flash));
        if (refuge && before < 0) UpdateRefuge(player);
        if (before < -.24f && time >= -.24f) sound.Play("select", .68f);
        if (before >= 0 || time < 0) return DodgeResult.None;

        sound.Play(refuge ? "slam" : "step", refuge ? .64f : .58f);
        // 왕관 칸은 발동 순간의 수평 위치만 본다. 점프나 대시로 판정을 넘길 수 없다.
        if (refuge) return DistanceToSafety == 0 ? DodgeResult.Clear : DodgeResult.Hit;
        return Dangerous(player) ? DodgeResult.Hit : DodgeResult.Clear;
    }

    public void Dispose()
    {
        Object.Destroy(overlay);
        Object.Destroy(plane);
    }
}
