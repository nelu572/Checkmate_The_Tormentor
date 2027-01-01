using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using static BigRookRig.Motion;
using Motion = BigRookRig.Motion;

/// <summary>공격과 부위 파괴, 페이즈 전환을 모션에 맞춰 진행하는 빅룩 보스이다.</summary>
public sealed partial class BigRook : IDuelBoss, System.IDisposable
{
    enum Posture { Standing, Falling, Down, Rising }

    const float Size = .82f;
    const int MaxHealth = 640;
    const float Fps = 60;
    const float LeapFps = 48;
    const float SpinRadius = 10.8f;
    static readonly int[] Landings = { 30, 58, 84, 108, 132, 162 };
    internal static readonly (string part, int strike, int stop)[] Balls =
    {
        ("Shot0", 68, 134), ("Shot1", 132, 175), ("Shot2", 192, 235),
        ("Shot3", 81, 133), ("Shot4", 81, 133)
    };
    static readonly string[] Teeth = { "Tooth0", "Tooth1", "Tooth2", "Tooth3", "Tooth4", "Tooth5" };
    static readonly string[] Wheels = { "HeelL", "HeelR", "HeadL", "HeadR" };
    static readonly string[] Legs = { "FootFR", "FootFL", "FootBR", "FootBL" };
    static readonly string[] Feet = { "Foot.FR", "Foot.FL", "Foot.BR", "Foot.BL" };

    readonly Transform root, model, shell;
    readonly Transform[] pellets = new Transform[7];
    readonly Transform[] rails = new Transform[2];
    readonly BigRookRig rig;
    readonly BigRookEffects trails;
    readonly RookBalance balance = new();
    readonly CombatEffects effects;
    readonly CombatAudio sound;
    readonly float power, delay;
    readonly Vector3[] path = new Vector3[7], aim = new Vector3[7], previous = new Vector3[7];
    readonly float[] ballRadius = new float[Balls.Length];
    readonly Vector3[] landing = new Vector3[7];
    Vector3 velocity, chaseHeading;
    Motion motion, previousAttack;
    float choice; // 대기 중 거리를 다시 재더라도 매 프레임 새로 뽑지 않는다.
    int health, passed;
    int attacksInRow;
    float frame, last, rest, recall, arrowTime;
    Posture posture;
    float postureTime, downTime;
    bool walked, followUp;
    float flash, flashPower;
    int flashPart;
    Vector3 recoil;
    bool stumble;
    const float StumbleRest = 1.18f;
    Vector3 fallStart, fallEnd, fallDirection;
    Quaternion fallFacing;
    Part arrowPart;
    float waistDamage;
    Vector3 origin, player, push, phaseStart, phaseEnd;
    Quaternion unfoldFrom, unfoldFacing;
    float turnStart;
    Transform arrowAnchor;
    Vector3 arrowPoint, cannonStart, cannonEnd, pincerCenter;
    int arrowDamage;

    // 굽이 알을 때릴 때 몸통 중심에서 알 중심까지의 거리다.
    const float CueReach = 5.6252f;
    Quaternion rack, stanceFrom, stanceTo;
    Vector3 stepFrom, stepTo;
    readonly Vector3[] ballStart = new Vector3[Balls.Length], ballRoll = new Vector3[Balls.Length];

    const int Launch = 53;
    static readonly float[] RollRadii = { 3.10f, 1.86f, 2.61f };
    readonly List<RollStep>[] rolls = { new(8), new(8), new(8) };

    const int Plant = 78, Slide = 97, Crush = 112;
    const float RowSpacing = 3.54f;

    static readonly string[] Visors = { "Visor.L", "Visor.R" };
    static readonly string[] Joints = { "Ankle.FR", "Ankle.FL", "Ankle.BR", "Ankle.BL" };
    static readonly string[] Ankles = { "AnkleFR", "AnkleFL", "AnkleBR", "AnkleBL" };

    static readonly string[] Knees = { "KneeFR", "KneeFL", "KneeBR", "KneeBL" };
    static readonly string[] KneeJoints = { "Knee.FR", "Knee.FL", "Knee.BR", "Knee.BL" };

    public bool ShowWaist => !Enraged && !Transitioning && posture == Posture.Standing && waistDamage < WaistHits;
    public Vector3 WaistPoint => rig.Part("Crown").TransformPoint(Vector3.up * 1.58f);
    public float WaistIntegrity => (WaistHits - waistDamage) / WaistHits;
    public float WaistFlash { get; private set; }
    public float Health => (float)health / MaxHealth;
    public static int WaistHits => SceneCut.Level switch { Difficulty.Easy => 6, Difficulty.Normal => 9, _ => 12 };
    public static int LegHits => SceneCut.Level switch { Difficulty.Easy => 3, Difficulty.Normal => 4, _ => 5 };
    public bool ShowLegs => Enraged && !Transitioning && posture == Posture.Standing && !balance.Tipping && health > 0;
    public bool LegExposed(int i) => balance.Exposed(i) && (motion != Brake || rig.Part(Ankles[i]).localScale.x > 0);
    public bool OneLegBroken => balance.First >= 0 && !balance.Tipping;
    public float LegIntegrity(int i) => balance.Integrity(i);
    public float LegFlash(int i) => balance.Flashes[i];
    public Vector3 LegBreakPoint(int i) => rig.BreakPoint(i);
    public Vector3 LegPoint(int i) => Vector3.Lerp(Point(Detached ? Legs[i] : Feet[i]), Point(Detached ? Ankles[i] : Joints[i]), .56f);

    public bool Fallen => posture == Posture.Down && !Transitioning && health > 0;
    public float LandingWarning { get; private set; }
    public float Opening => Fallen ? Clamp01(1 - postureTime / downTime) : 0;
    public Vector3 LandingCenter => Ground((Heel + Head) * .5f);
    public Vector3 DefeatFocus => Vector3.Lerp(Heel, motion == Toss ? Point("HeadL") : Head, .68f);
    public float Tremor { get; private set; }
    public float BowImpact { get; private set; }
    public bool Enraged { get; private set; }
    public bool Transitioning => !Enraged && health <= MaxHealth / 2;
    public float RoarProgress => motion == RearUp ? frame / rig.Frames(RearUp) : 0;
    public Vector3 PhasePlayer => motion == Fracture ? player :
        Vector3.Lerp(phaseStart, phaseEnd, Transitioning ? SmoothStep(0, 1, RoarProgress) : 1);
    public Vector3 SweepDirection => push;
    bool Detached => motion is >= Rollers and <= Brake;
    bool Broken => Enraged ? balance.Tipping : waistDamage >= WaistHits;
    bool Resting => motion is Idle or SpiderIdle;

    public BigRook(Transform root, CombatEffects effects, CombatAudio sound)
    {
        this.root = root;
        this.effects = effects;
        this.sound = sound;
        model = Forge.Group(root, "Rook motion", Vector3.zero);
        model.localScale = Vector3.one * Size;
        rig = new BigRookRig(model);
        trails = new BigRookEffects(root, rig, balance);
        shell = Forge.Orb(root, Vector3.zero, Vector3.one, Forge.Mat("382F2B", .56f, .36f));
        shell.gameObject.SetActive(false);
        var pellet = Forge.Orb(root, Vector3.zero, Vector3.one * .5f, Forge.Mat("582A1B", .56f, .36f));
        var tail = Forge.Ring(pellet, Vector3.up * 2.45f, 3.7f, .46f, 0, Forge.Mat("FF9528", 0, .25f, 3), 8);
        tail.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pellet.gameObject.SetActive(false);
        pellets[0] = pellet;
        for (int i = 1; i < pellets.Length; i++)
            pellets[i] = Object.Instantiate(pellet, root);
        for (int i = 0; i < rails.Length; i++)
        {
            var rail = rails[i] = Forge.Group(root, "Battlement rail", Vector3.zero);
            Forge.Box(rail, Vector3.zero, new Vector3(.38f, .52f, 7.18f), Forge.Mat("653D24", .55f));
            Forge.Box(rail, Vector3.up * .27f, new Vector3(.34f, .07f, 7.26f), Forge.Mat("EBAB46", .24f, .62f, .65f));
            rail.gameObject.SetActive(false);
        }
        (power, delay) = SceneCut.Level switch
        {
            Difficulty.Easy => (.6f, .38f),
            Difficulty.Normal => (.8f, .21f),
            _ => (1f, .12f)
        };
    }

    public void Dispose()
    {
        trails.Dispose();
        rig.Dispose();
    }

    public void ResetBoss(Vector3 start, bool phaseTwo)
    {
        player = start;
        velocity = Vector3.zero;
        health = phaseTwo ? MaxHealth / 2 : MaxHealth;
        root.SetPositionAndRotation(new Vector3(0, 0, 6), Quaternion.Euler(0, 180, 0));
        Enraged = walked = stumble = false;
        posture = Posture.Standing;
        balance.Reset();
        rig.ClearBrokenFeet();
        waistDamage = WaistFlash = flash = 0;
        rig.Flash(0, 0);
        attacksInRow = 0;
        previousAttack = Idle;
        Tremor = BowImpact = arrowTime = 0;
        trails.Clear();
        Begin(Idle);
        PoseBalance();
        rest = .8f;
        if (phaseTwo) Unfold();
    }

    static Vector3 Ground(Vector3 p) => new(p.x, 0, p.z);
    static Vector3 Inside(Vector3 p) => new(Clamp(p.x, -18, 18), 0, Clamp(p.z, -18, 18));
    Vector3 Point(string name) => rig.Part(name).position;
    bool Cross(int time) => last < time && frame >= time;
    Vector3 Heel => Detached ? Point("HeelL") : rig.Part("Base").TransformPoint(Vector3.up * 1.5f);
    Vector3 Head => Detached ? Point(motion == Toss ? "Cap" : "HeadL") :
        rig.Part("Visor").TransformPoint(Vector3.up * 1.9f);

    void HideWeapons()
    {
        shell.gameObject.SetActive(false);
        foreach (var pellet in pellets) pellet.gameObject.SetActive(false);
        foreach (var rail in rails) rail.gameObject.SetActive(false);
    }

    void Begin(Motion move)
    {
        motion = move;
        followUp = false;
        if (move is Idle or SpiderIdle) choice = Random.value;
        frame = last = recall = LandingWarning = 0;
        origin = root.position;
        passed = 0;
        model.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        effects.ClearWarnings();
        HideWeapons();
        if (!Resting && move is not (Waddle or Stride or RearUp or Fracture))
        {
            sound.Play("windup");
            Plan();
            root.position = origin;
            model.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        }
        rig.Sample(move, 0);
    }

    void Unfold()
    {
        var offset = Ground(player - root.position);
        unfoldFrom = root.rotation;
        unfoldFacing = offset.sqrMagnitude > .01f ? Quaternion.LookRotation(offset) : unfoldFrom;
        phaseStart = Ground(player);
        phaseEnd = Court.ClampPlayer(phaseStart + unfoldFacing * Vector3.forward * Max(0, 13 - offset.magnitude));
        arrowTime = 0;
        previousAttack = Idle;
        walked = false;
        Begin(RearUp);
        trails.Clear();
        sound.Play("charge");
    }

    public void FinishRoar()
    {
        // 허리가 펴지기 전에 건너뛰어도 기상 마지막 자세에서 전투 간격을 계산한다.
        if (motion == Fracture)
        {
            posture = Posture.Rising;
            frame = 565;
            Collapse(0, true);
        }
        root.rotation = unfoldFacing;
        Enraged = true;
        Begin(SpiderIdle);
        balance.Reset();
        rest = .68f;
        Tremor = 0;
        trails.Tick(0, motion, frame, true);
    }

    void IdleAtEnd()
    {
        if (motion == Rampage && frame >= 299) root.rotation = model.rotation;
        if (motion == Brake) root.rotation *= Quaternion.Euler(0, -90, 0);
        if (!Enraged && Broken)
        {
            attacksInRow = 0;
            walked = false;
            posture = Posture.Falling;
            Begin(Fracture);
            SetLanding(0);
            trails.Clear();
            return;
        }
        if (!Enraged)
        {
            // 접근 뒤에는 바로 공격하고, 두세 번 몰아친 뒤에만 숨을 고른다.
            rest = delay * .36f;
            if (!walked && (++attacksInRow >= 3 || attacksInRow == 2 && Random.value < .56f))
            {
                rest = delay + .34f;
                attacksInRow = 0;
            }
        }
        else
        {
            rest = delay + (stumble ? StumbleRest : walked ? .03f : .14f);
            stumble = false;
        }
        Begin(Enraged ? SpiderIdle : Idle);
        if (!balance.Tipping) return;
        walked = false;
        posture = Posture.Falling;
        postureTime = 0;
        PlanFall();
        trails.Clear();
    }

    void PoseBalance()
    {
        if (ShowWaist) rig.Waist(WaistIntegrity, WaistFlash);
        else if (ShowLegs && OneLegBroken && motion is SpiderIdle or Stride)
            rig.Stumble(balance.First, delay + StumbleRest - rest);
    }

    // 공격과 회수 동작이 매 프레임 원본 자세를 덮어쓴 뒤 분리된 다리를 배치한다.
    void PresentMotion(float dt)
    {
        if (balance.First >= 0 && rig.DropFoot(balance.First, dt)) sound.Play("chip", .72f);
        if (balance.Second >= 0 && rig.DropFoot(balance.Second, dt)) sound.Play("chip", .72f);
        trails.Tick(dt, motion, frame, Enraged, recall > 0);
    }

    void Interrupt()
    {
        HideWeapons();
        trails.Clear();
        if (Resting) IdleAtEnd();
        else recall = .0001f;
    }

    public int Tick(float dt, Vector3 target, bool evading)
    {
        if (dt > 0)
        {
            var travel = Vector3.ClampMagnitude(Ground(target - player) / dt, PlayerMotor.MoveSpeed);
            velocity = Vector3.Lerp(velocity, travel, 1 - Exp(-18 * dt));
        }
        player = target;
        if (flash > 0)
        {
            flash = MoveTowards(flash, 0, dt / .22f);
            rig.Flash(flashPart, flashPower * flash);
        }
        if (Enraged)
        {
            balance.Advance(dt);
            rig.FlashLegs(balance.Flashes);
        }
        WaistFlash = MoveTowards(WaistFlash, 0, dt * 5);
        push = Vector3.zero;
        LandingWarning = BowImpact = 0;
        Tremor = MoveTowards(Tremor, 0, dt * 4);
        effects.ClearWarnings();
        if (arrowTime > 0)
        {
            AdvanceArrow(dt);
            if (Transitioning) return 0;
        }
        if (health <= 0) return 0;
        if (posture == Posture.Standing && Broken && recall == 0) Interrupt();
        if (motion == Fracture)
        {
            int damage = Collapse(dt, evading);
            trails.Tick(dt, motion, frame, Enraged);
            return damage;
        }
        if (posture != Posture.Standing)
        {
            Topple(dt);
            PresentMotion(dt);
            return 0;
        }

        if (recall > 0)
        {
            recall += dt / (motion switch
            {
                Motion.Scatter => .48f,
                Rollers or Toss or Pincer or SideRoll or BodyCheck or Rampage => .36f,
                _ => .16f
            });
            if (motion is Vault or Hinge or Claws)
                model.localPosition += Vector3.up * Clamp(-model.localPosition.y, -dt * 44, dt * 44);
            rig.Recover(Clamp01(recall), root.position);
            if (recall >= 1) IdleAtEnd();
            else if (!Enraged) rig.Waist(WaistIntegrity, WaistFlash);
        }
        else if (Resting)
        {
            frame = (frame + Fps * dt) % rig.Frames(motion);
            rig.Sample(motion, frame);
            Choose(dt);
        }
        else
        {
            last = frame;
            frame += dt * Fps * Tempo;
            float end = motion == Rampage ? 549 : rig.Frames(motion);
            if (motion == Stride)
            {
                const float speed = 15.5f;
                var delta = Ground(player - root.position);
                if (delta.sqrMagnitude > .01f)
                    root.rotation = Quaternion.RotateTowards(root.rotation, Quaternion.LookRotation(delta), 270 * dt);
                root.position = Inside(root.position + root.forward * (dt * speed));
                // 원본 보행의 발이 지면에 닿는 구간에서 초당 7.092만큼 뒤로 움직인다.
                rig.Sample(Stride, frame * (speed / 7.092f) % end);
                if (delta.magnitude < 10.3f || frame >= 45) IdleAtEnd();
            }
            else
            {
                frame = Min(frame, end);
                // 마지막 물구나무에서 반 바퀴 더 굴러 굽을 땅에 붙인다.
                float sample = motion == Rampage && frame > 516 ? 232 + frame - 516 : frame;
                rig.Sample(motion, sample);
                if (Transitioning)
                {
                    root.rotation = Quaternion.Slerp(unfoldFrom, unfoldFacing, SmoothStep(0, 1, frame / 48));
                    if (Cross(147)) Impact(Ground(Point("Foot.FR")), "land");
                    if (Cross(209)) sound.Play("roar");
                    if (Cross(293)) Impact(Ground(Point("Foot.FL")), "slam");
                    if (frame >= end) FinishRoar();
                }
                else
                {
                    if (motion is not (BodyCheck or Vault or Claws or Billiards)) Place(frame);
                    int damage = Attack(evading);
                    // 플레이어가 먼저 파고들면 다음 굽이 닿을 때 멈춰 지나치지 않는다.
                    bool arrived = motion == Waddle && StepLanded && Ground(player - root.position).sqrMagnitude <= 81;
                    if (frame >= end || arrived)
                    {
                        if (Detached) recall = .0001f;
                        else IdleAtEnd();
                    }
                    PoseBalance();
                    PresentMotion(dt);
                    return damage;
                }
            }
        }
        if (recall == 0) PoseBalance();
        PresentMotion(dt);
        return 0;
    }

    public Vector3 KeepClear(Vector3 position)
    {
        if (motion is SideRoll or Brake or Rollers or Hinge or Motion.Scatter or Rampage or Vault) return position;
        if (motion == Fracture && posture == Posture.Falling && (frame < 162 || frame >= 200)) return position;
        var center = root.position;
        float distance = Enraged ? 1.55f : 3.31f;
        if (posture != Posture.Standing)
        {
            // 넘어지는 동안에도 룩의 굽과 머리 사이에 카메라가 들어가지 않게 한다.
            var axis = Ground(Head - Heel);
            center = Ground(Heel) + axis * Clamp01(Vector3.Dot(position - Heel, axis) / Max(.001f, axis.sqrMagnitude));
            distance = 3.31f;
        }
        var offset = Ground(position - center);
        if (offset.sqrMagnitude >= distance * distance) return position;
        return center + (offset == Vector3.zero ? root.forward : offset.normalized) * distance;
    }

    public void Finish(float elapsed)
    {
        trails.Clear();
        HideWeapons();
    }
}
