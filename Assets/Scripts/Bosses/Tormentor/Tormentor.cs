using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using static TormentorRig.Motion;
using Motion = TormentorRig.Motion;

/// <summary>거신병의 두 전투 페이즈와 클립 프레임에 맞춘 공격 판정을 관리한다.</summary>
public sealed class Tormentor : MonoBehaviour, ICrownBoss
{
    const int MaxHealth = 900;
    const float BoardLimit = 17.5f; // 돌진 때 대각선으로 뻗는 앞발과 받침의 폭까지 남긴다.
    const float WaveSpeed = 19;
    const float WaveDuration = 1.12f;
    const float WaveHeight = .4f;
    const float DashWidth = 3.35f;
    const float DashReach = 21;
    const float OpeningIdle = .9f; // 조작이 시작된 뒤 첫 공격 전에 제자리에서 쉬는 시간
    const float MeleeRange = 15.5f;
    const float BowRange = 17.5f;
    const float ShockContact = 78; // 포효 모션에서 충격파가 플레이어에게 닿는 프레임
    const float SwordReach = 5.15f;
    const int KingImpact = 106, KingRecall = 144;
    const float KingExposure = 1f; // 킹이 착지한 뒤 회수되기까지의 초
    const float WakeRadius = 12.25f;
    const float PulseHitHeight = 1.25f;
    const float PulseTravel = .32f;
    const int Crown = 4, ExposedKing = 5; // 화살 표적 0~3은 각 발의 폰이다.
    public const int PawnGoal = 2;

    static readonly Motion[] First = { Stomp, Dash, Jump, Sweep, Slam };
    static readonly Motion[] Second = { PawnOrbit, Dash, StompBarrage, Jump, KingDrop, ArmClub, Combo };
    internal static readonly (int frame, int foot)[] Stamps =
    {
        (44, 0), (70, 3), (94, 2), (116, 1), (137, 2), (157, 1), (176, 0), (194, 3),
        (238, 0), (238, 1)
    };

    TormentorRig rig;
    CombatEffects effects;
    CombatAudio audioFx;
    Motion motion, previousAttack;
    int health;
    public int PawnDurability { get; private set; } // 폰 하나에 필요한 완충 화살 수
    float damageScale, recoveryDelay;
    float staggerBonus; // 난이도에 따라 추가로 확보하는 그로기 시간(초)
    float frame, last, recovery, wave, dashClipDistance;
    bool connected, wavePassed, chargeLanded, crownHit;
    Vector3 start, end, waveCenter, strikeTarget;
    Vector3 pushFrom, pushTo;
    Vector3 lastPlayer, playerVelocity; // 판 위에서 관찰한 플레이어의 위치와 이동 속도
    Vector3 stompPoint, comboPoint, dropPoint, crownLanding, pulseAnchor;
    readonly Dictionary<Motion, (Motion fall, int hit, Vector3 landing, Vector3 pulse, Vector3 sweep)> wakes = new();
    Motion wakeMotion;
    int wakeImpact;
    float pulseTime, pulseFloorRadius, swingDistance;
    // 팔꿈치에서 주먹까지 FBX의 로컬 단면을 따라 놓은 구의 중심과 반지름이다.
    static readonly (float along, float radius)[] ArmShape =
    {
        (.35f, .94f), (1.05f, .56f), (1.65f, .39f), (2.32f, .55f), (3.06f, .73f)
    };
    readonly Vector3[] armPath = new Vector3[ArmShape.Length];
    readonly Vector3[] steps = new Vector3[Stamps.Length];
    readonly float[] pawns = new float[4], flashes = new float[4];
    Vector3 arrowPoint, dropShift;
    int arrowTarget = -1;
    float arrowTime, arrowDamage, holdFrames;
    Quaternion fallFacing, roarFrom, roarFacing;

    public float Health => (float)health / MaxHealth;
    public Motion Action => motion;
    public float MotionFrame => frame;
    public int Broken { get; private set; }
    public float BowImpact { get; private set; }
    public (Vector3 point, float progress) ArmCue { get; private set; }
    public float Integrity(int index) => pawns[index] / PawnDurability;
    public float PawnFlash(int index) => flashes[index];
    public Vector3 PawnPoint(int index) => rig.Feet[index].TransformPoint(Vector3.up * 1.5f);
    public Vector3 CrownPoint => rig.Head.TransformPoint(Vector3.up * 4.05f);
    public Vector3 KingPoint => Fallen ? CrownPoint : rig.Head.TransformPoint(Vector3.up * 1.2f);
    public bool Fallen => motion == Stagger || motion == StaggerRecover && frame < wakeImpact;
    bool PhaseOver => health <= (Enraged ? 0 : MaxHealth / 2);
    Vector3 WakeCenter => end + fallFacing * crownLanding;
    float WakeFrames => motion == StaggerRecover ? wakeImpact - frame : rig.Frames(Stagger) + holdFrames + wakeImpact - frame;
    public float WakeWarning => Fallen && !PhaseOver ? Clamp01(1 - WakeFrames / TormentorRig.Fps) : 0;
    public Vector3 SweepDirection => motion == StaggerRecover
        ? transform.TransformDirection(wakes[wakeMotion].sweep) : Vector3.zero;

    // 머리가 크게 움직이는 돌진과 도약 중에는 닫고, 준비나 급정지 동작에서 한 번만 노출한다.
    public bool CrownOpen => !crownHit && !PhaseOver && (motion switch
    {
        Stomp or Slam => frame < 76,
        Sweep or PawnOrbit => frame < 64,
        Jump => frame < 62,
        DashBrake => frame >= 80,
        ArmClub => frame >= 12 && frame < 102,
        Combo => frame >= 54 && frame < 122,
        StompBarrage => frame >= 96 && frame < 186,
        _ => false
    });
    public float Opening
    {
        get
        {
            if (Fallen) return Clamp01(WakeFrames / (rig.Frames(Stagger) + holdFrames + wakeImpact - 48));
            return motion == KingDrop ? InverseLerp(KingRecall, KingImpact, frame) : 0;
        }
    }
    public float Tremor { get; private set; }
    public bool Enraged { get; private set; }
    public bool Transitioning => motion == PhaseRoar || !Enraged && PhaseOver;
    public float RoarProgress => frame / rig.Frames(PhaseRoar);
    public float PushProgress => Transitioning ? InverseLerp(ShockContact, 118, frame) : 1;
    public Vector3 PhasePlayer => Vector3.Lerp(pushFrom, pushTo, PushProgress * (2 - PushProgress));
    public bool Counter => motion == Stagger && frame >= 48 || motion == StaggerRecover && frame < wakeImpact
        || motion == KingDrop && frame >= KingImpact && frame < KingRecall;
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
        stompPoint = Mark(Stomp, 82, rig.Feet[0], 3.06f);
        comboPoint = Mark(Combo, 54, rig.RightHand, 3.06f);
        dropPoint = Mark(KingDrop, KingImpact, rig.Head, .34f);
        // 예고와 파동은 타격 프레임의 주먹 또는 네 발 사이에서 시작한다.
        void AddWake(Motion fall, Motion rise, int hit, Transform hand)
        {
            Vector3 landing = Mark(fall, (int)rig.Frames(fall), rig.Head, 4.05f);
            rig.Sample(rise, hit, true);
            Vector3 origin = hand ? transform.InverseTransformPoint(hand.TransformPoint(Vector3.up * 3.06f))
                : Vector3.up * .2f;
            // 타격 직전과 직후의 주먹 위치로 양쪽 휘두르기의 진행 방향을 구한다.
            Vector3 sweep = Vector3.zero;
            if (rise is WakeSweepL or WakeSweepR)
            {
                Vector3 before = Mark(rise, hit - 2, hand, 3.06f);
                sweep = (Mark(rise, hit + 2, hand, 3.06f) - before).normalized;
            }
            wakes.Add(rise, (fall, hit, landing, origin, sweep));
        }
        AddWake(BreakFront, WakeHammer, 52, rig.LeftHand);
        AddWake(BreakLeft, WakeSweepL, 46, rig.LeftHand);
        AddWake(BreakRight, WakeSweepR, 46, rig.RightHand);
        AddWake(BreakFrontLRearR, WakeVaultL, 67, null);
        AddWake(BreakFrontRRearL, WakeVaultR, 67, null);
        AddWake(BreakBrace, WakeBrace, 52, rig.LeftHand);
        for (int i = 0; i < steps.Length; i++)
            steps[i] = Mark(StompBarrage, Stamps[i].frame, rig.Feet[Stamps[i].foot], 3.06f);
        dashClipDistance = rig.Sample(Dash, rig.Frames(Dash), true);

        (PawnDurability, damageScale, recoveryDelay, staggerBonus) = SceneCut.Level switch
        {
            Difficulty.Easy => (3, .6f, .50f, .70f),
            Difficulty.Normal => (4, .8f, .25f, .35f),
            _ => (5, 1f, 0f, 0f)
        };
    }

    public void ResetBoss(Vector3 player, bool phaseTwo)
    {
        transform.SetPositionAndRotation(new Vector3(0, 0, 6), Quaternion.Euler(0, 180, 0));
        health = phaseTwo ? MaxHealth / 2 : MaxHealth;
        frame = last = Tremor = 0;
        Enraged = connected = wavePassed = crownHit = false;
        motion = previousAttack = Idle;
        lastPlayer = player;
        playerVelocity = Vector3.zero;
        recovery = OpeningIdle;
        wave = -1;
        BowImpact = 0;
        arrowTarget = -1;
        ArmCue = default;
        rig.Sample(Idle, 0, true);
        if (phaseTwo) BeginRoar(player);
        else RestorePawns();
    }

    void RestorePawns()
    {
        Broken = 0;
        for (int i = 0; i < pawns.Length; i++)
        {
            pawns[i] = PawnDurability;
            flashes[i] = 0;
            rig.PawnState(i, 1, 0);
        }
    }

    public void Finish(float elapsed)
    {
        if (health == 0) rig.Scatter(elapsed);
    }

    /// <summary>조준선과 가장 먼저 만나는 기물에 화살을 붙인다. 노출된 킹은 몸통도 조준할 수 있다.</summary>
    public void Shoot(Vector3 eye, Vector3 direction, Vector3 tip, float pull)
    {
        if (PhaseOver || Transitioning) return;
        float distance = direction.y < 0 ? Min(55, -eye.y / direction.y) : 55;
        arrowTarget = -1;
        void Sphere(int index, Vector3 center, float radius)
        {
            Vector3 offset = center - eye;
            float depth = Vector3.Dot(offset, direction);
            float square = radius * radius - (offset.sqrMagnitude - depth * depth);
            if (depth < 0 || square < 0) return;
            float near = Max(.05f, depth - Sqrt(square));
            if (near >= distance) return;
            distance = near;
            arrowTarget = index;
        }
        if (!Fallen)
        {
            for (int i = 0; i < pawns.Length; i++)
            {
                if (pawns[i] <= 0) continue;
                var foot = rig.Feet[i];
                Sphere(i, foot.TransformPoint(Vector3.up * .46f), .82f);
                Sphere(i, foot.TransformPoint(Vector3.up * 1.43f), .67f);
                Sphere(i, foot.TransformPoint(Vector3.up * 2.45f), 1.02f);
            }
            if (CrownOpen) Sphere(Crown, CrownPoint, .86f);
        }
        if (Fallen || Counter)
        {
            Sphere(ExposedKing, rig.Head.TransformPoint(Vector3.up * .6f), 1.16f);
            Sphere(ExposedKing, rig.Head.TransformPoint(Vector3.up * 1.8f), .83f);
            Sphere(ExposedKing, rig.Head.TransformPoint(Vector3.up * 2.9f), .82f);
            Sphere(ExposedKing, CrownPoint, .92f);
        }
        var point = eye + direction * distance;
        arrowTime = Clamp(distance / Lerp(78, 120, pull), .04f, .24f);
        arrowDamage = Lerp(.18f, 1, pull * pull);
        // 화살이 날아가는 동안 그로기가 풀려도 발사 시점의 피해를 유지한다.
        if (arrowTarget == ExposedKing && Fallen) arrowDamage *= .5f;
        if (arrowTarget == Crown) crownHit = true;
        Transform target = arrowTarget >= Crown ? rig.Head : arrowTarget >= 0 ? rig.Feet[arrowTarget] : null;
        if (target) arrowPoint = target.InverseTransformPoint(point);
        effects.Arrow(tip, point, arrowTime, target);
        audioFx.Play("arrow");
    }

    /// <summary>화살이 도착할 때 피해를 반영한다. 발사 뒤 노출 시간이 끝나도 먼저 맞힌 왕관은 유효하다.</summary>
    void TickArrows(float dt, Vector3 player)
    {
        BowImpact = 0;
        for (int i = 0; i < flashes.Length; i++)
        {
            if (flashes[i] <= 0) continue;
            flashes[i] = MoveTowards(flashes[i], 0, dt * (pawns[i] > 0 ? 5 : 1.45f));
            rig.PawnState(i, Integrity(i), flashes[i]);
        }
        if (arrowTarget < 0) return;
        arrowTime -= dt;
        if (arrowTime > 0) return;
        int index = arrowTarget;
        arrowTarget = -1;
        if (index == ExposedKing || index == Crown)
        {
            BowImpact = 1;
            effects.Clash(rig.Head.TransformPoint(arrowPoint));
            audioFx.Play("heavy");
            DamageBody((index == Crown ? 54 : 40) * arrowDamage);
            // 시위를 80% 이상 당겼고 지지대 하나가 무너졌다면 반격 기회를 연다.
            if (index == Crown && !PhaseOver && Broken > 0 && arrowDamage >= .7f) Fall(player, .8f);
            return;
        }

        // 화살이 날아가는 사이에 검으로 먼저 부순 폰은 다시 집계하지 않는다.
        if (pawns[index] <= 0 || Fallen) return;
        bool broken = DamagePawn(index, arrowDamage, rig.Feet[index].TransformPoint(arrowPoint), player);
        BowImpact = broken ? .92f : .38f;
    }

    /// <summary>검과 활이 폰의 내구도를 공유하며 마지막 타격으로 파괴와 그로기를 판정한다.</summary>
    bool DamagePawn(int index, float damage, Vector3 point, Vector3 player)
    {
        pawns[index] = Max(0, pawns[index] - damage);
        flashes[index] = 1;
        rig.PawnState(index, Integrity(index), 1);
        if (pawns[index] > 0)
        {
            effects.Sparks(point, false);
            audioFx.Play("chip");
            return false;
        }

        Broken++;
        effects.BreakPawn(PawnPoint(index));
        audioFx.Play("break");
        if (Broken >= PawnGoal) Fall(player, 1.35f);
        else if (index == 0 && motion is Stomp or PawnOrbit)
            Begin(Enraged ? RageIdle : Idle);
        return true;
    }

#if UNITY_EDITOR
    internal void PreviewWake(Vector3 player, int first, int second)
    {
        if (PhaseOver || Transitioning || motion is Stagger or StaggerRecover) return;
        RestorePawns();
        DamagePawn(first, PawnDurability, PawnPoint(first), player);
        DamagePawn(second, PawnDurability, PawnPoint(second), player);
    }
#endif

    /// <summary>쓰러질 때 플레이어 쪽으로 킹을 내밀고, 남은 접근 거리에 맞춰 반격 시간을 확보한다.</summary>
    void Fall(Vector3 player, float holdSeconds)
    {
        // 뒤쪽 두 폰 또는 폰 하나와 왕관을 맞힌 경우에는 킹을 붙인 채 양팔로 버틴다.
        wakeMotion = pawns[0] <= 0 && pawns[1] <= 0 ? WakeHammer
            : pawns[1] <= 0 && pawns[3] <= 0 ? WakeSweepL
            : pawns[0] <= 0 && pawns[2] <= 0 ? WakeSweepR
            : pawns[1] <= 0 && pawns[2] <= 0 ? WakeVaultL
            : pawns[0] <= 0 && pawns[3] <= 0 ? WakeVaultR
            : WakeBrace;
        var pattern = wakes[wakeMotion];
        rig.SetStagger(pattern.fall, wakeMotion);
        wakeImpact = pattern.hit;
        crownLanding = pattern.landing;
        pulseAnchor = pattern.pulse;
        pulseFloorRadius = FloorRadius(WakeRadius);

        Vector3 delta = Ground(player - transform.position);
        var towardPlayer = delta.sqrMagnitude > .01f ? Quaternion.LookRotation(delta) : transform.rotation;
        fallFacing = towardPlayer * Quaternion.Inverse(Quaternion.LookRotation(crownLanding));
        // 돌진 직후에도 왕관이 카메라 앞에 떨어지도록 넘어지는 동안 뒤로 물러난다.
        start = transform.position;
        end = InsideBoard(start - towardPlayer * Vector3.forward * Max(0, crownLanding.magnitude + 4 - delta.magnitude));
        // 넘어지는 48프레임 동안 걸어올 수 있는 거리는 보정에서 제외한다.
        float reach = Vector3.Distance(player, WakeCenter) - SwordReach;
        float travel = Clamp(reach / Duel.MoveSpeed - 48 / TormentorRig.Fps, 0, 2.4f);
        holdFrames = (holdSeconds + staggerBonus + travel) * TormentorRig.Fps;
        arrowTarget = -1;
        wave = -1;
        effects.ClearWarnings();
        Begin(Stagger);
    }

    /// <summary>쓰러진 킹 쪽으로 대시해도 왕관을 통과하지 않게 착지점 앞에서 멈춘다.</summary>
    public Vector3 KeepClear(Vector3 player)
    {
        if (Passing) return player;
        var offset = player - transform.position;
        if (offset.magnitude < 3.65f)
            player = transform.position + (offset == Vector3.zero ? transform.forward : offset.normalized) * 3.65f;
        if (!Fallen) return player;

        Vector3 away = player - WakeCenter;
        if (away.sqrMagnitude >= 16) return player;
        return WakeCenter + (away == Vector3.zero ? transform.forward : away.normalized) * 4;
    }

    Vector3 NearestKingPoint(Vector3 eye)
    {
        float y = Clamp(rig.Head.InverseTransformPoint(eye).y, .65f, 4.25f);
        return rig.Head.TransformPoint(Vector3.up * y);
    }

    public bool InSwordRange(Vector3 eye) => Vector3.Distance(eye, NearestKingPoint(eye)) <= SwordReach;

    void DamageBody(float damage)
    {
        health = Enraged ? Max(0, health - RoundToInt(damage * .7f))
            : Max(MaxHealth / 2, health - RoundToInt(damage));
        if (!PhaseOver) return;
        ArmCue = default;
        arrowTarget = -1;
        effects.ClearWarnings();
    }

    /// <summary>반격 중에는 노출된 킹을 우선하고, 그 외에는 베는 방향에 가장 가까운 폰 하나를 친다.</summary>
    public bool Strike(Vector3 eye, Vector3 forward, bool finisher, out bool heavy)
    {
        heavy = false;
        if (PhaseOver || Transitioning) return false;
        if (Counter)
        {
            var nearest = NearestKingPoint(eye);
            Vector3 delta = nearest - eye;
            float reach = delta.magnitude;
            if (reach <= SwordReach && (reach <= 1.35f || Vector3.Dot(forward, delta) >= reach * .38f))
            {
                heavy = finisher || motion == KingDrop;
                DamageBody(finisher ? 53 : 36);
                var point = Vector3.MoveTowards(nearest, eye, Min(1.26f, reach * .55f));
                if (heavy) effects.Clash(point);
                else effects.Sparks(point, false);
                audioFx.Play(heavy ? "heavy" : "hit");
                return true;
            }
        }
        if (Fallen) return false;

        int target = -1;
        float best = float.PositiveInfinity;
        Vector3 contact = Vector3.zero;
        for (int i = 0; i < pawns.Length; i++)
        {
            if (pawns[i] <= 0) continue;
            var foot = rig.Feet[i];
            float y = Clamp(foot.InverseTransformPoint(eye).y, .46f, 2.45f);
            Vector3 axis = foot.TransformPoint(Vector3.up * y);
            Vector3 delta = axis - eye;
            float distance = delta.magnitude;
            float along = Vector3.Dot(forward, delta);
            if (distance > SwordReach || along < distance * .65f) continue;
            float score = distance + 2 * (distance - along);
            if (score >= best) continue;
            target = i;
            best = score;
            contact = Vector3.MoveTowards(axis, eye, .72f);
        }
        if (target < 0) return false;
        bool shattered = DamagePawn(target, finisher ? 1 : .5f, contact, Ground(eye));
        heavy = shattered || finisher;
        return true;
    }

    /// <summary>판 끝에서 플레이어가 밀릴 공간이 부족하면 일어나는 거신병이 그만큼 물러난다.</summary>
    public void BeginRoar(Vector3 player)
    {
        Enraged = true;
        previousAttack = Idle;
        wave = -1;
        RestorePawns();

        start = transform.position;
        Vector3 offset = player - start;
        roarFrom = transform.rotation;
        roarFacing = offset.sqrMagnitude > .001f ? Quaternion.LookRotation(offset) : roarFrom;
        pushFrom = player;
        Vector3 landing = player + roarFacing * Vector3.forward * Max(0, 19.5f - offset.magnitude);
        pushTo = Court.ClampPlayer(landing);
        end = InsideBoard(start + (pushTo - landing));
        Begin(PhaseRoar);
    }

    public void FinishRoar()
    {
        transform.SetPositionAndRotation(end, roarFacing);
        Tremor = 0;
        lastPlayer = pushTo;
        playerVelocity = Vector3.zero;
        recovery = OpeningIdle;
        Begin(RageIdle);
        rig.Sample(RageIdle, 0, true);
    }

    public int Tick(float dt, Vector3 player, bool evading)
    {
        var feet = player;
        player.y = 0;
        // 대시와 피격으로 순간 이동한 거리까지 선행 조준에 반영하지 않는다.
        if (dt > 0)
        {
            var stride = Vector3.ClampMagnitude((player - lastPlayer) / dt, Duel.MoveSpeed);
            playerVelocity = Vector3.Lerp(playerVelocity, stride, 1 - Exp(-8 * dt));
        }
        Tremor = MoveTowards(Tremor, 0, dt * 3.8f);
        ArmCue = default;
        effects.ClearWarnings();
        TickArrows(dt, player);
        if (PhaseOver) return 0;

        int damage = 0;
        if (motion is Idle or Walk or RageIdle) Chase(dt, player);
        else
        {
            last = frame;
            frame += dt * TormentorRig.Fps * RecoverySpeed();
            // 기상 동작은 116프레임에서 분노 대기, 마지막 프레임에서 일반 대기와 이어진다.
            float length = Enraged && motion == StaggerRecover ? 116 : rig.Frames(motion);
            float distance = rig.Sample(motion, Min(frame, length));
            AimAttack(player, dt);
            if (Fallen)
            {
                if (motion == Stagger)
                {
                    Advance(0, 38);
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, fallFacing, dt * 300);
                    if (frame >= length + holdFrames) Begin(StaggerRecover);
                }
                if (WakeWarning > 0)
                    effects.WakePulse(World(pulseAnchor), pulseFloorRadius, WakeWarning, 0);
            }
            damage = Attack(feet, distance, evading, dt);
            // 돌진 판정과 점프 착지를 마친 뒤에만 돌아서서 다음 공격을 준비한다.
            bool closing = motion is Dash or DashBrake or Jump;
            if (closing && frame >= (motion == Jump ? 136 : 82))
                FacePlayer(player - transform.position, dt, 300);
            if (motion != Stagger && frame >= length)
            {
                if (Transitioning) FinishRoar();
                else if (!closing || !TryFollowUp(player))
                {
                    recovery = (Enraged ? .10f : .21f) + recoveryDelay;
                    Begin(Enraged ? RageIdle : Idle);
                }
            }
        }

        if (dt > 0) lastPlayer = player;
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
                    if (feet.y < WaveHeight) damage = Max(damage, 24);
                }
            }
        }
        return RoundToInt(damage * (Enraged ? 1.3f : 1) * damageScale);
    }

    /// <summary>타격이 끝나면 자세를 회복하는 구간만 빠르게 재생한다.</summary>
    float RecoverySpeed()
    {
        // 착지와 회수 모션은 그대로 두고 바닥에 놓인 구간만 늘린다.
        if (motion == KingDrop && frame >= KingImpact && frame < KingRecall)
            return (KingRecall - KingImpact) / (KingExposure * TormentorRig.Fps);

        float from = motion switch
        {
            Dash => 88,
            DashBrake => 104,
            Jump => 142,
            Slam or Stomp => 94,
            Sweep or PawnOrbit => 90,
            Combo => 128,
            ArmClub => 152,
            KingDrop => KingRecall,
            StompBarrage => 248,
            _ => float.PositiveInfinity
        };
        if (frame <= from) return 1;
        return SmoothStep(1, Enraged ? 2.65f : 2.35f, (frame - from) / 10);
    }

    void Begin(Motion action)
    {
        ArmCue = default;
        motion = action;
        frame = last = 0;
        connected = crownHit = false;
        rig.Sample(motion, 0);
        if (motion is Idle or Walk or RageIdle or Stagger or StaggerRecover) return;
        if (motion == Dash)
        {
            start = transform.position;
            end = InsideBoard(start + transform.forward * DashReach);
            chargeLanded = false;
            audioFx.Play("charge");
        }
        else audioFx.Play("windup");
    }

    /// <summary>직전 연계와 겹치지 않고 현재 거리에서 닿는 공격 중 하나를 고른다.</summary>
    Motion ChooseAttack(Vector3 player, float distance)
    {
        Motion choice = Idle;
        int count = 0;
        foreach (var action in Enraged ? Second : First)
        {
            if (action == previousAttack || previousAttack == Jump && action is Slam or Combo
                || previousAttack == Dash && action is Sweep or ArmClub) continue;
            bool available = action switch
            {
                Stomp => pawns[0] > 0 && distance <= 16.6f,
                PawnOrbit => pawns[0] > 0 && distance <= BowRange + .6f,
                Dash => distance >= 8.5f && distance <= DashReach + 2 &&
                    SegmentDistance(player, transform.position, InsideBoard(transform.position + transform.forward * DashReach)) <= DashWidth,
                Jump => distance >= 7 && distance <= 30,
                KingDrop => distance >= 7 && distance <= 27,
                StompBarrage => distance <= 12,
                _ => distance <= MeleeRange
            };
            if (available && Random.Range(0, ++count) == 0) choice = action;
        }
        return choice;
    }

    void Chase(float dt, Vector3 player)
    {
        Vector3 delta = player - transform.position;
        Vector3 dir = delta.normalized;
        FacePlayer(delta, dt);
        recovery -= dt;
        float distance = delta.magnitude;
        float gap = distance - (BowRange - 1.5f);
        float travel = 0;
        if (wave < 0)
        {
            // 계속 물러나는 플레이어에게는 돌진 거리까지 기다리지 않고 장거리 공격을 허용한다.
            if (recovery <= 0 && (gap <= .5f || recovery <= -.28f) && Vector3.Dot(transform.forward, dir) > .97f)
            {
                transform.forward = dir;
                Motion action = ChooseAttack(player, distance);
                if (action != Idle)
                {
                    previousAttack = action;
                    if (action is Sweep or Slam or ArmClub or Combo or Stomp or StompBarrage) BeginMelee(action, distance);
                    else
                    {
                        if (action == Jump) start = transform.position;
                        Begin(action);
                    }
                    return;
                }
                // 판 끝에서 돌진이나 점프가 모두 막혀도 근접 사거리까지 추격한다.
                gap = distance - 12;
            }
            if (gap > 0 && (previousAttack != Idle || recovery <= 0))
            {
                float speed = distance > 22 ? 10.8f : Enraged ? 9 : 7.6f;
                Vector3 p = InsideBoard(transform.position + dir * Min(gap, speed * dt));
                travel = Vector3.Distance(transform.position, p);
                transform.position = p;
            }
        }

        var pose = travel > 0 ? Walk : Enraged ? RageIdle : Idle;
        if (motion != pose) Begin(pose);
        float prev = frame;
        frame += (pose == Walk ? Min(travel / 3.45f, dt * 2.5f) : dt) * TormentorRig.Fps;
        if (pose == Walk && FloorToInt(prev / 30) != FloorToInt(frame / 30))
        {
            audioFx.Play("step");
            Tremor = .25f;
        }
        frame %= rig.Frames(motion);
        rig.Sample(motion, frame);
    }

    void FacePlayer(Vector3 delta, float dt, float speed = 185)
    {
        if (delta.sqrMagnitude > .001f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(delta), speed * dt);
    }

    /// <summary>준비 동작에서만 이동 경로를 앞질러 조준하고, 마지막 예고와 실제 판정은 같은 위치에 고정한다.</summary>
    void AimAttack(Vector3 player, float dt)
    {
        Vector3 Lead(float seconds) => Court.ClampPlayer(player + playerVelocity * seconds);
        switch (motion)
        {
            case Dash when last < (Enraged ? 27 : 22):
                FacePlayer(Lead(.5f) - start, dt, 130);
                var destination = InsideBoard(start + transform.forward * DashReach);
                if ((destination - start).sqrMagnitude >= .01f) end = destination;
                transform.forward = end - start;
                break;
            case Jump when last < (Enraged ? 80 : 72):
                end = InsideBoard(Lead(.38f) - transform.forward * 1.5f);
                break;
            case KingDrop when last < 62:
                dropShift = Lead(.42f) - World(dropPoint);
                break;
            case Slam when last < 36:
            case Combo when last < 20:
                var offset = Lead(.34f) - start;
                FacePlayer(offset, dt, 115);
                AimStep(offset.magnitude);
                break;
            case Sweep when last < 39:
            case ArmClub when last < 102:
            case Combo when last >= 54 && last < 84:
                FacePlayer(player - transform.position, dt, 110);
                // 앞발을 딛기 전에만 보폭을 고쳐서 회피할 때 끝까지 따라오지 않게 한다.
                if (frame < (motion == Sweep ? 28 : motion == Combo ? 76 : 84))
                    AimStep(Vector3.Distance(start, Lead(.25f)));
                break;
            case PawnOrbit when last < 42:
                FacePlayer(player - transform.position, dt, 110);
                break;
        }
    }

    /// <summary>돌진과 점프가 끝날 때의 거리에 따라 근접 공격이나 멀리 닿는 후속타를 고른다.</summary>
    bool TryFollowUp(Vector3 player)
    {
        Vector3 delta = player - transform.position;
        float distance = delta.magnitude;
        if (Vector3.Dot(transform.forward, delta.normalized) < .92f) return false;
        if (distance > BowRange || distance > MeleeRange && pawns[0] <= 0) return false;

        transform.forward = delta.normalized;
        Motion action = motion == Jump ? (Enraged ? Combo : Slam) : (Enraged ? ArmClub : Sweep);
        if (distance > MeleeRange) action = Enraged ? PawnOrbit : Stomp;
        else if (Enraged && distance < 8 && Broken == 0 && Random.value < .4f) action = StompBarrage;
        if (action == PawnOrbit) Begin(action);
        else BeginMelee(action, distance);
        return true;
    }

    void BeginMelee(Motion action, float distance)
    {
        start = transform.position;
        Begin(action);
        AimStep(distance);
    }

    void AimStep(float distance)
    {
        var (stopAt, stride) = motion switch
        {
            Sweep => (7.3f, 11f),
            ArmClub => (9.6f, 11.5f),
            Combo when frame >= 54 => (6.1f, 4.5f),
            Combo => (comboPoint.z, 10.5f),
            Slam => (5.2f, 11f),
            _ => (4.5f, 7.75f)
        };
        Vector3 step = transform.forward * Clamp(distance - stopAt, 0, stride);
        if (motion == Combo && frame < 54) step -= transform.right * comboPoint.x;
        end = InsideBoard(start + step);
    }

    void Advance(float from, float until)
    {
        float t = SmoothStep(0, 1, InverseLerp(from, until, frame));
        transform.position = Vector3.Lerp(start, end, t);
    }

    bool Crossed(float impact) => last < impact && frame >= impact;

    void Impact(Vector3 point, string cue = "slam")
    {
        audioFx.Play(cue);
        Tremor = 1;
        effects.Sparks(point + Vector3.up * .14f, true);
    }

    void StartWave(Vector3 center, bool directHit = false)
    {
        waveCenter = center;
        wave = 0;
        // 발에 직접 맞은 플레이어는 같은 발에서 퍼지는 충격파로 다시 맞지 않는다.
        wavePassed = directHit;
    }

    int Attack(Vector3 feet, float distance, bool evading, float dt)
    {
        var player = Ground(feet);
        switch (motion)
        {
            case Slam:
                Advance(10, 64);
                return Punch(feet, 76, 32);
            case Sweep:
                Advance(2, 47);
                return Swing(feet, 66, 28);
            case Stomp:
                Advance(10, 68);
                return GroundHit(player, end + transform.rotation * stompPoint, 4.5f, 82, 30);
            case Jump:
                Advance(52, 126);
                if (Crossed(44)) audioFx.Play("sweep");
                return GroundHit(player, end, 7.3f, 134, 36, "land");
            case Dash:
            case DashBrake:
                return Charge(player, distance, evading);
            case PhaseRoar:
                Advance(6, 48);
                transform.rotation = Quaternion.Slerp(roarFrom, roarFacing, SmoothStep(0, 1, frame / 42));
                if (Crossed(56))
                {
                    waveCenter = Ground(rig.RightHand.TransformPoint(Vector3.up * 3.45f));
                    Impact(waveCenter);
                }
                // 전투 중의 점프 회피용 충격파와 달리 피해 없이 시점과 위치만 밀어낸다.
                if (frame >= 56 && frame < 118)
                {
                    float contact = Vector3.Distance(pushFrom, waveCenter);
                    float radius = contact * InverseLerp(56, ShockContact, frame) + 22 * PushProgress;
                    effects.Surge(waveCenter, radius, InverseLerp(56, 118, frame));
                }
                if (Crossed(ShockContact))
                {
                    audioFx.Play("surge");
                    Tremor = 1.3f;
                }
                if (Crossed(132)) audioFx.Play("roar");
                if (frame >= 148 && frame < 230) Tremor = .45f;
                break;
            case Combo:
                if (last < 54)
                {
                    Advance(4, 48);
                    int first = Punch(feet, 54, 26);
                    if (Crossed(54))
                    {
                        start = end = transform.position;
                        connected = false;
                    }
                    return first;
                }
                Advance(60, 96);
                return Swing(feet, 108, 22);
            case ArmClub:
                Advance(55, 109);
                if (Crossed(52)) audioFx.Play("stagger");
                return Swing(feet, 132, 34);
            case PawnOrbit:
                return OrbitStrike(player);
            case KingDrop:
                float flight = InverseLerp(46, 100, frame) * InverseLerp(rig.Frames(KingDrop), KingRecall, frame);
                rig.Head.position += dropShift * SmoothStep(0, 1, flight);
                return GroundHit(player, World(dropPoint) + dropShift, 5, KingImpact, 36, "land");
            case StompBarrage:
                Advance(0, 38);
                return Barrage(player);
            case Stagger:
                if (Crossed(48)) Impact(Ground(CrownPoint), "land");
                if (wakeImpact <= TormentorRig.Fps && Crossed(rig.Frames(Stagger) + holdFrames + wakeImpact - TormentorRig.Fps))
                    audioFx.Play("windup");
                break;
            case StaggerRecover:
                if (Crossed(wakeImpact - TormentorRig.Fps)) audioFx.Play("windup");
                if ((wakeMotion is WakeVaultL or WakeVaultR) && Crossed(35)) RestorePawns();
                if (frame < wakeImpact) break;
                return WakePulse(feet, dt, evading);
        }
        return 0;
    }

    int GroundHit(Vector3 player, Vector3 center, float radius, int at, int damage, string cue = "slam")
    {
        bool pulse = motion == Stomp || motion == Jump && Enraged;
        if (frame < at)
        {
            float progress = frame / at;
            effects.Circle(center, radius, progress);
            if (pulse) effects.Ring(center, 2, .35f, progress);
            if (frame > at - 36 && motion is KingDrop or Jump)
            {
                var part = motion == KingDrop ? rig.Head : rig.Feet[0];
                effects.Glint(part.TransformPoint(Vector3.up * (motion == KingDrop ? 1.4f : 2.6f)), progress);
            }
        }
        if (!Crossed(at)) return 0;
        Impact(center, cue);
        bool direct = Vector3.Distance(player, center) <= radius;
        if (pulse) StartWave(center, direct);
        return direct ? damage : 0;
    }

    // 지상에 선 플레이어의 피격 높이에서 파동이 차지하는 단면을 판 위에 표시한다.
    float FloorRadius(float radius)
    {
        float height = pulseAnchor.y - PulseHitHeight;
        return Sqrt(Max(0, radius * radius - height * height));
    }

    /// <summary>기상 반격이 플레이어에게 도달할 때 한 번만 타격한다.</summary>
    int WakePulse(Vector3 feet, float dt, bool evading)
    {
        Vector3 origin = World(pulseAnchor);
        if (Crossed(wakeImpact))
        {
            if (Broken > 0) RestorePawns();
            pulseTime = 0;
            audioFx.Play("surge");
            Tremor = 1;
            effects.WakeBurst(origin);
        }

        float previous = pulseTime;
        pulseTime += dt;
        float radius = Lerp(2.6f, WakeRadius, pulseTime / PulseTravel);
        if (pulseTime < PulseTravel + .1f)
            effects.WakePulse(origin, pulseFloorRadius, 1 - InverseLerp(PulseTravel, PulseTravel + .1f, pulseTime), FloorRadius(radius));
        if (connected || previous >= PulseTravel || Vector3.Distance(feet + Vector3.up * PulseHitHeight, origin) > radius)
            return 0;
        connected = true;
        return evading ? 0 : 24;
    }

    int Punch(Vector3 feet, int at, int damage)
    {
        if (last >= at) return 0;
        var hand = rig.RightHand;
        bool hit = ArmContact(hand, feet, at - 8, at);
        if (Crossed(at))
        {
            var point = Ground(hand.TransformPoint(Vector3.up * 3.45f));
            Impact(point);
            if (motion == Slam) StartWave(point, connected);
        }
        return hit ? damage : 0;
    }

    /// <summary>팔의 움직임을 준비 중에 정한 거리로 유도하고, 본이 움직인 경로에서만 타격한다.</summary>
    int Swing(Vector3 feet, int at, int damage)
    {
        if (frame < at - 46 || last >= at + 19) return 0;
        var hand = motion == Sweep ? rig.RightHand : rig.LeftHand;
        if (last < at - 20)
            swingDistance = Clamp(Vector3.Distance(Ground(feet), end), 3.65f, motion == ArmClub ? 11.2f : 8.4f);

        float side = motion == Combo ? -1 : 1;
        float angle = Lerp(52, -52, InverseLerp(at - 8, at + 8, frame));
        var dir = Quaternion.Euler(0, side * angle, 0) * transform.forward;
        var target = transform.position + dir * swingDistance + Vector3.up * 1.35f;
        float weight = SmoothStep(0, 1, InverseLerp(at - 20, at - 8, frame))
            * SmoothStep(1, 0, InverseLerp(at + 8, at + 19, frame));
        rig.AimPiece(motion, target, weight);
        if (Crossed(at - 10)) audioFx.Play("sweep");
        if (Crossed(at)) Tremor = .32f;
        return ArmContact(hand, feet, at - 8, at + 8) ? damage : 0;
    }

    /// <summary>팔 각 단면의 상대 이동 선분과 플레이어의 세로 캡슐 사이 거리를 검사한다.</summary>
    bool ArmContact(Transform hand, Vector3 feet, float from, float until)
    {
        if (connected || last >= until) return false;
        // 가장 이른 접촉 시점까지 남은 시간과 실제 주먹 중심을 예고 UI에 넘긴다.
        if (frame < from)
            ArmCue = (hand.TransformPoint(Vector3.up * ArmShape[^1].along), InverseLerp(from - 44, from, frame));

        for (int i = 0; i < ArmShape.Length; i++)
        {
            var (along, radius) = ArmShape[i];
            Vector3 prev = armPath[i];
            Vector3 now = hand.TransformPoint(Vector3.up * along) - feet;
            armPath[i] = now;
            if (frame < from) continue;

            Vector3 a = Vector3.Lerp(prev, now, InverseLerp(last, frame, from));
            Vector3 b = Vector3.Lerp(prev, now, InverseLerp(last, frame, until));
            Vector3 horizontal = Ground(b - a);
            float t = Clamp01(-Vector3.Dot(a, horizontal) / Max(.00001f, horizontal.sqrMagnitude));
            float y = Clamp(Lerp(a.y, b.y, t), .26f, 1.6f);
            if (SegmentDistance(Vector3.up * y, a, b) > radius + .26f) continue;
            connected = true;
            return true;
        }
        return false;
    }

    /// <summary>회전 중인 폰이 예고한 위치를 스치고 원래 궤도로 돌아간다.</summary>
    int OrbitStrike(Vector3 player)
    {
        if (frame < 26 || frame > 90) return 0;
        const float radius = 2.75f;
        if (last < 50)
            strikeTarget = transform.position + Vector3.ClampMagnitude(player - transform.position, BowRange);
        float t = InverseLerp(26, 70, frame);
        float weight = SmoothStep(0, 1, InverseLerp(50, 70, frame))
            * SmoothStep(1, 0, InverseLerp(70, 90, frame));
        var point = rig.AimPiece(motion, strikeTarget + Vector3.up * 1.35f, weight);
        if (frame < 70)
        {
            effects.Circle(strikeTarget, radius, t);
            effects.Glint(point, t);
        }
        if (Crossed(58)) audioFx.Play("sweep");
        if (!Crossed(70)) return 0;
        Impact(strikeTarget, "heavy");
        return Vector3.Distance(player, strikeTarget) <= radius ? 26 : 0;
    }

    int Charge(Vector3 player, float distance, bool evading)
    {
        // 원본 이동 곡선의 가감속과 예고 시간을 유지하고 판 안쪽에서만 보폭을 늘린다.
        var before = transform.position;
        transform.position = Vector3.Lerp(start, end, distance / dashClipDistance);
        if (frame < 76)
        {
            float progress = Clamp01(frame / 48);
            effects.Lane(start, end, DashWidth, progress);
            if (!connected) effects.Glint(rig.Head.TransformPoint(Vector3.up * 1.5f), progress);
        }
        if (Crossed(48))
        {
            audioFx.Play("sweep");
            effects.Sparks(start, true);
            Tremor = .48f;
        }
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
        var waveOrigin = World(pawns[0] <= 0 ? steps[^1] : pawns[1] <= 0 ? steps[^2] : (steps[^2] + steps[^1]) * .5f);
        if (frame >= 208 && frame < 238)
            effects.Ring(waveOrigin, 2, .35f, InverseLerp(208, 238, frame));
        for (int i = 0; i < Stamps.Length; i++)
        {
            int at = Stamps[i].frame;
            if (pawns[Stamps[i].foot] <= 0 || last >= at || frame < at - 30) continue;
            bool final = at == 238;
            bool pulse = at is 70 or 157;
            float radius = final ? 4.1f : 3.6f;
            Vector3 point = end + transform.rotation * steps[i];
            if (frame < at)
            {
                float t = InverseLerp(at - 30, at, frame);
                effects.Circle(point, radius, t);
                if (pulse) effects.Ring(point, 2, .35f, t);
                continue;
            }
            effects.Sparks(point + Vector3.up * .14f, true);
            if (!final)
            {
                audioFx.Play("step");
                Tremor = .52f;
            }
            if (Vector3.Distance(player, point) <= radius) damage = final || pulse ? 24 : 14;
            if (pulse) StartWave(point, damage > 0);
        }
        if (Crossed(238))
        {
            StartWave(waveOrigin, damage > 0);
            audioFx.Play("land");
            Tremor = 1;
        }
        return damage;
    }
}
