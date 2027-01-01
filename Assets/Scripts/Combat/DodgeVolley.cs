using UnityEngine;
using static UnityEngine.Mathf;
using static PracticePiece.Kind;

internal enum DodgeResult { None, Hit, Clear }

/// <summary>동시에 지나가는 기물은 한 번의 회피로 판정하고 다음 예고와 겹치는 동안에도 각자 움직인다.</summary>
internal sealed class DodgeVolley
{
    const float PawnHeight = .78f;
    const float ReturnAt = .6f; // 목표점을 지난 뒤 룩이 반대 방향으로 출발하는 시각
    public const float Tail = .26f;
    struct Path
    {
        public Transform body;
        public Vector3 target, source, end;
        public float flight, width, exit;
        public PracticePiece.Kind kind;
        public bool dodged;
    }

    readonly Path[] paths = new Path[3];
    int count;
    float lead, time, speedScale;
    float lockLead; // 조준 고정부터 목표점 도달까지 남긴 시간. 0이면 처음부터 경로가 고정된다.
    float returnEnd;
    bool resolved;
    public bool Active => count > 0;
    public bool PawnWarning => Active && !resolved && time < 0 && paths[0].kind == Pawn;
    public bool PressureWarning => PawnWarning && count > 1;
    public float Remaining => Clamp01(-time / lead);

    public void Reset()
    {
        for (int i = 0; i < count; i++) paths[i].body.gameObject.SetActive(false);
        count = 0;
        returnEnd = 0;
    }

    public void Begin(float warning, float speed, bool tracking)
    {
        if (returnEnd > 0) Reset();
        lead = warning;
        speedScale = speed;
        lockLead = tracking ? Clamp(warning * .55f, .56f, .76f) : 0;
        time = -warning;
        resolved = false;
    }

    static float Room(float position, float axis) =>
        axis == 0 ? float.PositiveInfinity : (24 - Sign(axis) * position) / Abs(axis);

    /// <summary>진입로가 짧은 벽 근처에서도 정해진 시각에 목표점을 통과하도록 비행 구간을 조절한다.</summary>
    public void Add(Transform body, PracticePiece.Kind kind, Vector3 target, Vector3 from)
    {
        ref Path p = ref paths[count++];
        p.dodged = false;
        p.kind = kind;
        p.body = body;
        p.width = kind switch { Pawn => .54f, Knight => 3.45f, Rook => 1.94f, Queen => 1.72f, _ => 1.56f };

        if (kind == Knight)
            p.source = target + from;
        else
            p.source = target + from * Min(14, Min(Room(target.x, from.x), Room(target.z, from.z)));
        Aim(ref p, target);
        body.position = p.source;
        body.gameObject.SetActive(true);
    }

    /// <summary>한 개의 룩을 왕복 경로로 바꾸고, 첫 예고부터 원위치에 돌아올 때까지 걸리는 초를 반환한다.</summary>
    public float ReturnRook()
    {
        ref Path p = ref paths[0];
        returnEnd = ReturnAt + Max(.4f, Vector3.Distance(p.end, p.source) / (30 * speedScale));
        return lead + returnEnd;
    }

    /// <summary>출발점은 그대로 두고 예고와 실제 기물 이동이 공유하는 경로를 갱신한다.</summary>
    void Aim(ref Path p, Vector3 target)
    {
        p.target = target;
        Vector3 delta = target - p.source;
        float distance = delta.magnitude;
        Vector3 direction = distance > .01f ? delta / distance : p.body.forward;
        if (p.kind == Knight)
        {
            p.end = target;
            p.flight = lockLead > 0 ? lockLead : Min(.55f / speedScale, lead * .81f);
            p.exit = Tail;
            if (distance > .01f) p.body.rotation = Quaternion.LookRotation(direction) * Quaternion.Euler(0, -90, 0);
            return;
        }

        float speed = speedScale * (p.kind switch { Pawn => 24, Rook => 36, Queen => 46, _ => 41 });
        // 가까이 붙어도 선이 고정된 다음에야 돌진이 시작된다.
        float flightLimit = lockLead > 0 ? lockLead - .24f : lead * .75f;
        p.flight = Clamp(distance / speed, .01f, flightLimit);
        float beyond = Min(Tail * speed, Min(Room(target.x, direction.x), Room(target.z, direction.z)));
        p.end = target + direction * beyond;
        p.exit = beyond / speed;
        p.body.rotation = Quaternion.LookRotation(direction);
    }

    public DodgeResult Tick(float dt, Vector3 previous, Vector3 player, Vector3 velocity, bool evading, CombatEffects effects, CombatAudio sound)
    {
        if (!Active) return DodgeResult.None;
        float before = time;
        time += dt;
        float charge = Clamp01(1 + time / lead);
        bool aiming = lockLead > 0 && time < -lockLead;
        if (lockLead > 0 && before < -lockLead)
        {
            // 퀸만 진행 방향을 앞질러 겨눈다. 각 발은 고정된 뒤에는 다시 조준하지 않는다.
            ref Path shot = ref paths[0];
            Aim(ref shot, Court.ClampPlayer(shot.kind == Queen ? player + velocity * .41f : player));
            if (!aiming) sound.Play("lock", .72f);
        }
        bool contact = false, launch = false, land = false;
        for (int i = 0; i < count; i++)
        {
            ref Path p = ref paths[i];
            float exit = returnEnd > 0 ? returnEnd : p.exit;
            if (before >= exit) continue;
            if (before < -p.flight && time >= -p.flight) launch = true;
            float t = Clamp01(1 + time / p.flight);
            Vector3 last = p.body.position;
            bool moving = false;
            if (p.kind == Knight)
            {
                p.body.position = Vector3.Lerp(p.source, p.target, t) + Vector3.up * (21 * t * (1 - t));
                if (aiming) effects.Circle(p.target, p.width, charge, true);
                else if (time < 0) effects.DangerCircle(p.target, p.width, lockLead > 0 ? 1 + time / lockLead : charge);
                else if (before < 0)
                {
                    land = true;
                    effects.Sparks(p.target, true, count);
                    Vector3 offset = player - p.target;
                    offset.y = 0;
                    contact |= offset.sqrMagnitude <= p.width * p.width;
                }
            }
            else if (returnEnd > 0 && time >= 0)
            {
                moving = TurnRook(ref p, before, effects, sound);
            }
            else
            {
                Vector3 pos = time < 0 ? Vector3.Lerp(p.source, p.target, t)
                    : Vector3.Lerp(p.target, p.end, time / p.exit);
                p.body.position = pos;
                if (time < p.exit)
                {
                    if (p.kind == Pawn)
                    {
                        Vector3 edge = p.body.right * 23.5f;
                        effects.Lane(pos - edge, pos + edge, p.width, charge, true);
                    }
                    else if (lockLead > 0 && t == 0)
                    {
                        float progress = aiming ? charge : InverseLerp(-lockLead, -p.flight, time);
                        effects.CannonLane(pos, p.end, p.width, progress, !aiming);
                        if (!aiming) effects.Glint(pos + Vector3.up * 4.5f, progress);
                    }
                    else
                    {
                        effects.RollPath(pos, p.end, p.width, .65f + charge * .35f);
                        if (p.kind == Queen && t == 0) effects.Glint(pos + Vector3.up * 4.5f, charge);
                    }
                }
                moving = t > 0;
            }
            if (moving && !resolved && !p.dodged && Crossed(p, previous - last, player - p.body.position))
            {
                // 한 번의 대시로 지나친 기물만 면제하고, 반대편 룩이나 뒤따르는 폰은 계속 검사한다.
                if (evading && (returnEnd > 0 || (count > 1 && paths[0].kind == Pawn))) p.dodged = true;
                else contact = true;
            }
            if (time >= exit) p.body.gameObject.SetActive(false);
        }
        if (launch) sound.Play("sweep", .48f);
        if (land) sound.Play("slam", .5f);
        if (time >= (returnEnd > 0 ? returnEnd : Tail)) count = 0;
        if (resolved || (!contact && Active)) return DodgeResult.None;
        resolved = true;
        return contact && !evading ? DodgeResult.Hit : DodgeResult.Clear;
    }

    /// <summary>목표점을 통과한 룩을 판 안에서 감속시키고 같은 길로 되돌린다. 제자리에서 멈춘 동안은 타격하지 않는다.</summary>
    bool TurnRook(ref Path p, float before, CombatEffects effects, CombatAudio sound)
    {
        if (time < ReturnAt)
        {
            // 벽까지 남은 거리가 짧으면 일찍 멈추고 복귀 예고를 더 길게 보여 준다.
            float stop = 1.5f * p.exit;
            float t = InverseLerp(0, stop, time);
            p.body.position = Vector3.Lerp(p.target, p.end, t * (1.5f - .5f * t * t));
            float cue = stop * .5f;
            if (time < cue)
                effects.RollPath(p.body.position, p.end, p.width, 1);
            else
            {
                if (before < cue) sound.Play("lock", .72f);
                float progress = InverseLerp(cue, ReturnAt, time);
                effects.Lane(p.end, p.source, p.width, progress);
                effects.Glint(p.body.position + Vector3.up * 4.8f, progress);
            }
            return before < stop;
        }

        if (before < ReturnAt)
        {
            p.dodged = false;
            sound.Play("sweep", .56f);
            effects.Sparks(p.end, false);
        }
        float travel = SmoothStep(0, 1, InverseLerp(ReturnAt, returnEnd, time));
        p.body.position = Vector3.Lerp(p.end, p.source, travel);
        if (time < returnEnd) effects.RollPath(p.body.position, p.source, p.width, 1);
        return true;
    }

    /// <summary>한 프레임 사이에 서로 지나친 경우까지 상대 이동 선분으로 판정한다.</summary>
    static bool Crossed(in Path p, Vector3 a, Vector3 b)
    {
        if (p.kind == Pawn)
        {
            float z0 = Vector3.Dot(a, p.body.forward), z1 = Vector3.Dot(b, p.body.forward);
            float at = InverseLerp(z0, z1, 0);
            return Abs(Lerp(z0, z1, at)) <= p.width && Lerp(a.y, b.y, at) < PawnHeight;
        }
        a.y = b.y = 0;
        Vector3 delta = b - a;
        float t = delta.sqrMagnitude > 0 ? Clamp01(-Vector3.Dot(a, delta) / delta.sqrMagnitude) : 0;
        return (a + delta * t).sqrMagnitude <= p.width * p.width;
    }
}
