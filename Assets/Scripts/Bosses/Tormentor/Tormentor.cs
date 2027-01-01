using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using static TormentorRig.Motion;
using Motion = TormentorRig.Motion;

/// <summary>거신병의 두 전투 페이즈와 클립 프레임에 맞춘 공격 판정을 관리한다.</summary>
public sealed partial class Tormentor : MonoBehaviour, ICrownBoss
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
    const float SwordReach = PlayerWeapons.SwordReach;
    const int KingImpact = 106, KingRecall = 144;
    const float KingExposure = 1f; // 킹이 착지한 뒤 회수되기까지의 초
    const float WakeRadius = 12.25f;
    const float PulseHitHeight = 1.25f;
    const float PulseTravel = .32f;
    const int Crown = 4, ExposedKing = 5; // 화살 표적 0~3은 각 발의 폰이다.
    public int PawnGoal => 2;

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

    public void Finish(float elapsed)
    {
        if (health == 0) rig.Scatter(elapsed);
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
            var stride = Vector3.ClampMagnitude((player - lastPlayer) / dt, PlayerMotor.MoveSpeed);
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
}
