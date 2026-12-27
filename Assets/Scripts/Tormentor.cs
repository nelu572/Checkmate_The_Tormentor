using UnityEngine;
using static UnityEngine.Mathf;
using static TormentorRig.Motion;
using Motion = TormentorRig.Motion;

/// <summary>거신병의 두 전투 페이즈와 클립 프레임에 맞춘 공격 판정을 관리한다.</summary>
public sealed class Tormentor : MonoBehaviour
{
    const int MaxHealth = 900;
    const float BoardLimit = 17.5f; // 돌진 때 대각선으로 뻗는 앞발과 받침의 폭까지 남긴다.
    const float WaveSpeed = 17;
    const float WaveDuration = 1.12f;
    const float WaveHeight = .4f;
    const float DashWidth = 3.35f;
    const float RingDuration = .48f; // 바깥 원이 기준 원까지 줄어드는 시간
    const float BladeReach = 1.76f; // 폰의 두께를 포함해 검날에서 멈추는 거리

    static readonly Motion[] First = { Slam, Sweep, Stomp, Jump, Dash, Stagger };
    static readonly Motion[] Second = { Combo, ArmClub, PawnOrbit, KingDrop, StompBarrage, Stagger };
    static readonly (int frame, int foot)[] Stamps =
    {
        (44, 0), (70, 3), (94, 2), (116, 1), (137, 2), (157, 1), (176, 0), (194, 3),
        (238, 0), (238, 1)
    };

    TormentorRig rig;
    CombatEffects effects;
    CombatAudio audioFx;
    Motion motion;
    int health, next;
    float frame, last, recovery, wave, dashLength;
    bool connected, wavePassed, chargeLanded, recoiling;
    Vector3 start, end, waveCenter, strikeTarget;
    Vector3 slamPoint, stompPoint, comboPoint, dropPoint;
    readonly Vector3[] steps = new Vector3[Stamps.Length];

    public float Health => (float)health / MaxHealth;
    public float Tremor { get; private set; }
    public bool Parryable { get; private set; }
    public float ContactIn { get; private set; } // 기물이 닿기까지 남은 초. 타격 프레임에는 초과 시간을 포함한다.
    public bool Enraged { get; private set; }
    public bool Transitioning => motion == PhaseRoar;
    public float RoarProgress => frame / rig.Frames(PhaseRoar);
    public bool Counter => motion == Stagger && frame >= 48 || motion == StaggerRecover && frame < 24
        || motion == KingDrop && frame >= 106 && frame < 144;
    public bool Passing => motion == Jump && frame >= 52 && frame < 134
        || (motion is Dash or DashBrake) && frame >= 48 && frame < 82;

    static Vector3 Ground(Vector3 p) => new(p.x, 0, p.z);
    static Vector3 InsideBoard(Vector3 p) =>
        new(Clamp(p.x, -BoardLimit, BoardLimit), 0, Clamp(p.z, -BoardLimit, BoardLimit));
    Vector3 World(Vector3 point) => transform.TransformPoint(point);
    Vector3 Local(Vector3 point) => Ground(transform.InverseTransformPoint(point));

    public void Setup(TormentorRig model, CombatEffects impacts, CombatAudio sound)
    {
        rig = model;
        effects = impacts;
        audioFx = sound;
        rig.Build();

        // 실제 착지 자세에서 판 위의 예고 지점을 한 번만 구한다.
        Vector3 Mark(Motion clip, int at, Transform part, float along)
        {
            rig.Sample(clip, at, true);
            return Local(part.TransformPoint(Vector3.up * along));
        }
        slamPoint = Mark(Slam, 76, rig.RightHand, 3.45f);
        stompPoint = Mark(Stomp, 82, rig.Feet[0], 3.06f);
        comboPoint = Mark(Combo, 54, rig.RightHand, 3.45f);
        dropPoint = Mark(KingDrop, 106, rig.Head, .34f);
        for (int i = 0; i < steps.Length; i++)
            steps[i] = Mark(StompBarrage, Stamps[i].frame, rig.Feet[Stamps[i].foot], 3.06f);
        dashLength = rig.Sample(Dash, rig.Frames(Dash), true);
    }

    public void ResetBoss()
    {
        transform.SetPositionAndRotation(new Vector3(0, 0, 6), Quaternion.Euler(0, 180, 0));
        health = MaxHealth;
        frame = last = Tremor = 0;
        Enraged = connected = wavePassed = recoiling = Parryable = false;
        ContactIn = float.PositiveInfinity;
        motion = Idle;
        next = 0;
        recovery = .35f;
        wave = -1;
        rig.Sample(Idle, 0, true);
    }

    public void Finish(float elapsed)
    {
        if (health == 0) rig.Scatter(elapsed);
    }

    /// <summary>분리된 기물까지 포함해 실제 본을 따라 뻗은 피격 구간에서 검에 닿는 한 지점을 고른다.</summary>
    public bool Strike(Vector3 eye, Vector3 forward, bool finisher, out bool heavy)
    {
        heavy = false;
        if (Transitioning) return false;
        Vector3 nearest = default;
        float reach = 5.15f;
        int damage = 0;
        void Test(Transform bone, float from, float to, int value)
        {
            float y = Clamp(bone.InverseTransformPoint(eye).y, from, to);
            Vector3 point = bone.TransformPoint(Vector3.up * y);
            Vector3 delta = point - eye;
            float dist = delta.magnitude;
            if (dist > reach || Vector3.Dot(forward, delta) < dist * .44f) return;
            reach = dist;
            nearest = point;
            damage = value;
        }

        int kingDamage = Counter ? 36 : 22;
        Test(rig.Head, .65f, 4.25f, kingDamage);
        if (!Counter || damage == 0)
        {
            foreach (var foot in rig.Feet) Test(foot, 0, 2.65f, 10);
            Test(rig.LeftHand, .55f, 3.45f, 16);
            Test(rig.RightHand, .55f, 3.45f, 16);
        }
        if (damage == 0) return false;

        heavy = finisher || damage == kingDamage;
        health = Max(0, health - (finisher ? RoundToInt(damage * 1.4f) : damage));
        var point = Vector3.MoveTowards(nearest, eye, Min(.72f, reach * .42f));
        if (heavy) effects.Clash(point);
        else effects.Sparks(point, false);
        audioFx.Play(heavy ? "heavy" : "hit");
        return true;
    }

    public void Deflect()
    {
        bool knockDown = motion == ArmClub;
        Parryable = false;
        ContactIn = float.PositiveInfinity;
        effects.ClearWarnings();
        audioFx.Play("parry");
        Begin(Stagger, true);
        recoiling = !knockDown;
    }

    public void FinishRoar()
    {
        Tremor = 0;
        recovery = .95f;
        Begin(RageIdle);
        rig.Sample(RageIdle, 0, true);
    }

    public int Tick(float dt, Vector3 player, bool evading, float parryWindow)
    {
        float footHeight = player.y;
        player.y = 0;
        Tremor = MoveTowards(Tremor, 0, dt * 3.8f);
        Parryable = false;
        ContactIn = float.PositiveInfinity;
        effects.ClearWarnings();
        if (!Enraged && health <= MaxHealth / 2)
        {
            Enraged = true;
            next = 0;
            wave = -1;
            Begin(PhaseRoar);
        }

        int damage = 0;
        if (motion is Idle or Walk or RageIdle) Chase(dt, player);
        else
        {
            last = frame;
            frame += dt * TormentorRig.Fps;
            float length = rig.Frames(motion);
            float distance = rig.Sample(motion, Min(frame, length));
            damage = Attack(player, distance, evading, parryWindow);
            // 일반 패링은 휘청이는 구간까지만 쓰고, 곤봉을 받아쳤을 때는 킹이 드러날 때까지 쓰러진다.
            if (recoiling && frame >= 17)
            {
                recovery = .5f;
                Begin(Enraged ? RageIdle : Idle);
            }
            else if (frame >= length + (motion == Stagger ? 36 : 0))
            {
                if (motion == Stagger) Begin(StaggerRecover);
                else if (Transitioning) FinishRoar();
                else
                {
                    recovery = Enraged ? .36f : .55f;
                    Begin(Enraged ? RageIdle : Idle);
                }
            }
        }

        if (wave >= 0)
        {
            wave += dt;
            if (wave > WaveDuration) wave = -1;
            else
            {
                float radius = wave * WaveSpeed;
                effects.Wave(waveCenter, radius, wave / WaveDuration);
                float gap = Vector3.Distance(player, waveCenter) - radius;
                if (!wavePassed && gap <= .6f)
                {
                    wavePassed = true;
                    if (footHeight < WaveHeight) damage = Max(damage, 24);
                }
            }
        }
        return damage;
    }

    void Begin(Motion action, bool deflected = false)
    {
        motion = action;
        frame = last = 0;
        connected = recoiling = false;
        rig.Sample(motion, 0);
        if (deflected || motion is Idle or Walk or RageIdle or StaggerRecover) return;
        if (motion == Stagger) audioFx.Play("stagger");
        else if (motion == Dash)
        {
            start = transform.position;
            end = InsideBoard(start + transform.forward * dashLength);
            transform.forward = end - start;
            chargeLanded = false;
            audioFx.Play("charge");
        }
        else audioFx.Play("windup");
    }

    void Chase(float dt, Vector3 player)
    {
        var cycle = Enraged ? Second : First;
        var action = cycle[next];
        Vector3 delta = player - transform.position;
        Vector3 dir = delta.normalized;
        if (delta.sqrMagnitude > .001f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), 185 * dt);
        recovery -= dt;
        // 모서리에서는 플레이어와 돌진 종점 사이에 최대 8.5m가 남는다.
        // 출발 공간을 마련한 뒤 다시 접근하지 않도록 클립의 이동 거리 전체를 사거리로 쓴다.
        float range = action switch
        {
            Dash => dashLength,
            KingDrop => 8.4f,
            ArmClub => 7.7f,
            _ => 5.3f
        };
        float travel = 0;
        if (recovery <= 0 && wave < 0)
        {
            float gap = delta.magnitude - range;
            bool backstep = action == Dash && gap < -.6f && recovery > -1.1f;
            // 모서리에서 돌진할 거리와 킹이 착지할 공간을 먼저 확보한다.
            bool cornered = action == Dash &&
                Vector3.Distance(transform.position, InsideBoard(transform.position + dir * dashLength)) < 5;
            if (action == KingDrop)
            {
                var landing = transform.position + dir * dropPoint.z;
                cornered = Max(Abs(landing.x), Abs(landing.z)) > 23.4f;
            }
            if (gap > .4f || backstep || cornered)
            {
                float speed = Enraged || Abs(gap) > 6 ? 7 : 4.8f;
                Vector3 p = cornered ? Vector3.MoveTowards(transform.position, Vector3.zero, 7 * dt)
                    : InsideBoard(transform.position + dir * Clamp(gap, -speed * dt, speed * dt));
                travel = Vector3.Distance(transform.position, p);
                transform.position = p;
            }
            if (travel < .0001f && Vector3.Dot(transform.forward, dir) > .97f)
            {
                transform.forward = dir;
                next = (next + 1) % cycle.Length;
                Begin(action);
                return;
            }
        }

        var pose = travel > 0 ? Walk : Enraged ? RageIdle : Idle;
        if (motion != pose) Begin(pose);
        float prev = frame;
        frame += (pose == Walk ? travel / 3.45f : dt) * TormentorRig.Fps;
        if (pose == Walk && FloorToInt(prev / 30) != FloorToInt(frame / 30))
        {
            audioFx.Play("step");
            Tremor = .25f;
        }
        frame %= rig.Frames(motion);
        rig.Sample(motion, frame);
    }

    bool Crossed(float impact) => last < impact && frame >= impact;

    void Impact(Vector3 point, string cue = "slam")
    {
        audioFx.Play(cue);
        Tremor = 1;
        effects.Sparks(point + Vector3.up * .14f, true);
    }

    void StartWave(Vector3 center)
    {
        waveCenter = center;
        wave = 0;
        wavePassed = false;
    }

    int Attack(Vector3 player, float distance, bool evading, float parryWindow)
    {
        switch (motion)
        {
            case Slam:
                return GroundHit(player, World(slamPoint), 3.65f, 76, 32);
            case Sweep:
                return ParryStrike(player, 66, 28, parryWindow);
            case Stomp:
                if (frame < 82)
                {
                    effects.Ring(World(stompPoint), 2, .35f, frame / 82);
                    effects.Glint(rig.Feet[0].TransformPoint(Vector3.up * 1.4f), frame / 82);
                }
                if (Crossed(82))
                {
                    Impact(World(stompPoint));
                    StartWave(World(stompPoint));
                }
                break;
            case Jump:
                if (Crossed(44)) audioFx.Play("sweep");
                return GroundHit(player, transform.position, 7.3f, 134, 36, "land");
            case Dash:
            case DashBrake:
                return Charge(player, distance, evading);
            case PhaseRoar:
                if (Crossed(56)) Impact(Ground(rig.RightHand.TransformPoint(Vector3.up * 3.45f)));
                if (Crossed(132)) audioFx.Play("roar");
                if (frame >= 148 && frame < 230) Tremor = .45f;
                break;
            case Combo:
                if (last < 54) return GroundHit(player, World(comboPoint), 3.5f, 54, 26);
                return ParryStrike(player, 108, 22, parryWindow);
            case ArmClub:
                if (Crossed(52)) audioFx.Play("stagger");
                return ParryStrike(player, 132, 34, parryWindow);
            case PawnOrbit:
                return ParryStrike(player, 70, 26, parryWindow);
            case KingDrop:
                return GroundHit(player, World(dropPoint), 3.75f, 106, 36, "land");
            case StompBarrage:
                return Barrage(player);
            case Stagger:
                if (Crossed(40)) Impact(Ground(rig.LeftHand.TransformPoint(Vector3.up * 3.45f)), "land");
                break;
        }
        return 0;
    }

    int GroundHit(Vector3 player, Vector3 center, float radius, int at, int damage, string cue = "slam")
    {
        if (frame < at)
        {
            float progress = frame / at;
            effects.Circle(center, radius, progress);
            if (frame > at - 36)
            {
                var part = motion == KingDrop ? rig.Head : motion == Jump ? rig.Feet[0] : rig.RightHand;
                effects.Glint(part.TransformPoint(Vector3.up * (motion == KingDrop ? 1.4f : 2.6f)), progress);
            }
        }
        if (!Crossed(at)) return 0;
        Impact(center, cue);
        return Vector3.Distance(player, center) <= radius ? damage : 0;
    }

    /// <summary>공격 기물을 앞으로 모은 뒤 원이 겹칠 때 목표를 고정하고, 실제로 뻗은 기물 위치에서 한 번만 판정한다.</summary>
    int ParryStrike(Vector3 player, int at, int damage, float window)
    {
        float remaining = (at - frame) / TormentorRig.Fps;
        float prepare = remaining - window;
        if (prepare > RingDuration + .24f || remaining < -.32f) return 0;

        // 예고 중에는 플레이어 쪽으로 팔을 접고, 원이 닫힌 뒤에는 옆으로 피할 수 있게 한다.
        if (last < at - window * TormentorRig.Fps)
        {
            var local = Local(player);
            float angle = Clamp(Atan2(local.x, local.z) * Rad2Deg, -62, 62);
            float reach = motion == ArmClub ? 9.6f : 6.3f;
            strikeTarget = Quaternion.Euler(0, angle, 0) * Vector3.forward * Min(reach, local.magnitude - BladeReach);
        }
        float t = Clamp01(1 - prepare / RingDuration);
        float side = motion == Combo ? -1 : 1;
        var windup = new Vector3(side * Lerp(1.62f, 1.14f, t), Lerp(2.56f, 2.14f, t), 1.85f - .36f * t);
        if (motion == ArmClub) windup += new Vector3(.3f, .6f, .32f);
        if (motion == PawnOrbit) windup.x += .36f * Sin(PI * t);
        var axis = Quaternion.LookRotation(strikeTarget);
        var origin = axis * windup;
        float thrust = InverseLerp(window, 0, remaining);
        var target = Vector3.Lerp(origin, strikeTarget + Vector3.up * 1.7f, thrust * thrust);
        float weight = SmoothStep(0, 1, InverseLerp(RingDuration + .24f, RingDuration, prepare))
            * SmoothStep(0, 1, InverseLerp(-.32f, -.04f, remaining));
        Vector3 point = rig.AimPiece(motion, transform.TransformPoint(target), weight);

        if (prepare <= RingDuration && remaining > 0)
        {
            ContactIn = remaining;
            effects.ParryRing(point, t);
        }
        if (Crossed(at - window * TormentorRig.Fps)) audioFx.Play("sweep");
        if (!Crossed(at)) return 0;
        ContactIn = remaining;
        Parryable = true;
        return Vector3.Distance(player, Ground(point)) <= BladeReach + .36f ? damage : 0;
    }

    int Charge(Vector3 player, float distance, bool evading)
    {
        // FBX에서 뺀 루트 이동량을 판 안의 돌진 경로에 한 번만 적용한다.
        var before = transform.position;
        transform.position = Vector3.Lerp(start, end, distance / dashLength);
        if (frame < 76)
        {
            float progress = Clamp01(frame / 48);
            effects.Lane(start, end, DashWidth, progress);
            if (!connected) effects.Glint(rig.Head.TransformPoint(Vector3.up * 1.5f), progress);
        }
        if (Crossed(48)) audioFx.Play("sweep");
        int damage = 0;
        if (frame >= 48 && last < 76 && !connected &&
            SegmentDistance(player, before, transform.position) <= DashWidth)
        {
            connected = true;
            chargeLanded = !evading;
            if (chargeLanded) damage = 30;
        }
        if (Crossed(76))
        {
            if (!chargeLanded) motion = DashBrake;
            else Impact(transform.position, "land");
        }
        if (motion == DashBrake && Crossed(96))
            Impact(Ground(rig.RightHand.TransformPoint(Vector3.up * 3.45f)));
        return damage;
    }

    static float SegmentDistance(Vector3 point, Vector3 a, Vector3 b)
    {
        var dir = b - a;
        float t = Clamp01(Vector3.Dot(point - a, dir) / Max(.00001f, dir.sqrMagnitude));
        return Vector3.Distance(point, a + dir * t);
    }


    int Barrage(Vector3 player)
    {
        int damage = 0;
        float nearest = 0;
        var waveOrigin = World((steps[^2] + steps[^1]) * .5f);
        if (frame >= 208 && frame < 238)
            effects.Ring(waveOrigin, 2, .35f, InverseLerp(208, 238, frame));
        for (int i = 0; i < Stamps.Length; i++)
        {
            int at = Stamps[i].frame;
            if (last >= at || frame < at - 30) continue;
            bool final = at == 238;
            float radius = final ? 3.35f : 2.9f;
            Vector3 point = World(steps[i]);
            if (frame < at)
            {
                float t = InverseLerp(at - 30, at, frame);
                effects.Circle(point, radius, t);
                if (t >= nearest) effects.Glint(rig.Feet[Stamps[i].foot].TransformPoint(Vector3.up * 1.4f), t);
                nearest = Max(nearest, t);
                continue;
            }
            effects.Sparks(point + Vector3.up * .14f, true);
            if (i == Stamps.Length - 1)
            {
                StartWave(waveOrigin);
                audioFx.Play("land");
                Tremor = 1;
            }
            else if (!final)
            {
                audioFx.Play("step");
                Tremor = .52f;
            }
            if (Vector3.Distance(player, point) <= radius) damage = final ? 24 : 14;
        }
        return damage;
    }
}
