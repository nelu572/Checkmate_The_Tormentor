using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using static BigRookRig.Motion;
using Motion = BigRookRig.Motion;

/// <summary>룩의 전진과 부품 분리, 포격과 피격을 같은 모션 시각으로 처리한다.</summary>
public sealed class BigRook : IDuelBoss, System.IDisposable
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
    public bool ShowWaist => !Enraged && !Transitioning && posture == Posture.Standing && waistDamage < WaistHits;
    public Vector3 WaistPoint => rig.Part("Crown").TransformPoint(Vector3.up * 1.58f);
    public float WaistIntegrity => (WaistHits - waistDamage) / WaistHits;
    public float WaistFlash { get; private set; }
    Vector3 origin, player, push, phaseStart, phaseEnd;
    Quaternion unfoldFrom, unfoldFacing;
    float turnStart;
    Transform arrowAnchor;
    Vector3 arrowPoint, cannonStart, cannonEnd, pincerCenter;
    int arrowDamage;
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

    /// <summary>1페이즈는 균열에, 2페이즈는 맞은 다리에 내구도 피해를 누적한다.</summary>
    bool Stagger(Part part, float strength, Vector3 point)
    {
        if (Enraged ? (int)part < (int)Part.FrontRight || !balance.Exposed((int)part - (int)Part.FrontRight)
                    : part is not (Part.Base or Part.Waist or Part.Head))
        {
            Block(point);
            return false;
        }

        if (!Enraged)
        {
            bool weak = part == Part.Waist;
            if (!weak) strength *= .5f;
            waistDamage = Min(WaistHits, waistDamage + strength);
            WaistFlash = flash = 1;
            flashPart = part == Part.Base ? 0 : weak ? 1 : 2;
            flashPower = Broken ? .58f : .32f;
            rig.Flash(flashPart, flashPower);
            effects.Clash(point, Broken ? 1.65f : weak ? .75f : .59f, Broken ? 32 : 14);
            sound.Play(Broken ? "rookSnap" : weak ? "rookCrack" : "hit");
            Tremor = Max(Tremor, Broken ? .76f : .27f * strength);
            return true;
        }

        int index = (int)part - (int)Part.FrontRight;
        balance.Hit(index, strength);
        rig.FlashLegs(balance.Flashes);
        bool cracked = balance.Integrity(index) <= 0;
        if (cracked) effects.BreakPawn(rig.SnapFoot(index));
        else effects.Clash(point, .62f, 12);
        sound.Play(cracked ? "rookSnap" : "rookCrack", cracked ? 1 : .76f);
        Tremor = Max(Tremor, cracked ? .65f : .23f);
        if (cracked && !balance.Tipping)
        {
            LandingWarning = 0;
            // 첫 파손은 공격을 끊되 이미 회수 중인 동작은 되감지 않는다.
            stumble = true;
            if (recall == 0) Interrupt();
        }
        return true;
    }

    void Interrupt()
    {
        HideWeapons();
        trails.Clear();
        if (Resting) IdleAtEnd();
        else recall = .0001f;
    }

    /// <summary>1페이즈에서 접근 속도와 실제 사거리에 맞춰 직전과 다른 공격을 고른다.</summary>
    Motion FirstMove(Vector3 delta)
    {
        float distance = delta.magnitude;
        bool approaching = Vector3.Dot(velocity, delta.normalized) < -2.5f;
        // 다가간 직후에는 성가퀴 끝까지 닿는 거리, 평소에는 몸통으로 덮을 수 있는 거리를 쓴다.
        float reach = walked ? 12 : approaching ? 11 : 9.5f;
        if (distance >= 14 && previousAttack != Rampage && choice < .18f) return Rampage;
        if (distance >= 7 && distance <= 25 && previousAttack != Motion.Scatter && choice >= .18f && choice < .31f)
            return Motion.Scatter;
        if (distance <= reach)
        {
            if (previousAttack == BodyCheck) return SideRoll;
            if (walked || approaching || distance < 7 || previousAttack == SideRoll || choice < .7f)
                return BodyCheck;
            return SideRoll;
        }

        // 한 번의 보행으로 약 11m를 좁힌다. 걸은 뒤에는 도착한 위치에서 다시 판단한다.
        if (!walked && (distance > 31 || distance <= 21 && choice < .42f)) return Waddle;
        if (previousAttack != SideRoll && distance <= 31 && choice > .68f) return SideRoll;
        if (previousAttack != AirBurst && choice >= .42f && choice < .57f) return AirBurst;
        if (previousAttack != Pincer && choice >= .57f && choice <= .68f) return Pincer;
        if (previousAttack == SplitCannon) return CannonShot;
        if (previousAttack == CannonShot) return SplitCannon;
        return choice < .5f ? CannonShot : SplitCannon;
    }

    /// <summary>걷고 난 뒤에도 플레이어가 실제로 들어와 있는 사거리를 다시 잰다.</summary>
    Motion SecondMove(float distance)
    {
        bool front = balance.Exposed(0) && balance.Exposed(1);
        if (front && distance >= 6.5f && distance <= 13 && previousAttack != Pierce && choice < .49f)
            return Pierce;
        if (front && distance >= 3 && distance <= 9 && previousAttack != Claws && choice < .78f)
            return Claws;
        if (front && distance < 13 && previousAttack != Hinge && (distance < 8 || choice < .71f))
            return Hinge;
        if (distance < 8) return previousAttack == Vault ? Toss : Vault;
        if (!walked && (distance > 31 || distance > 15 && choice < .16f)) return Stride;

        if (distance <= 23 && previousAttack != Vault && choice < .34f) return Vault;
        if (distance >= 13 && distance <= 23 && previousAttack != Brake && choice < .51f) return Brake;
        if (distance >= 12 && previousAttack != Rollers && choice >= .51f && choice < .66f) return Rollers;
        if (distance >= 11 && distance <= 30 && previousAttack != Billiards && choice < .84f) return Billiards;
        if (previousAttack != Toss) return Toss;
        return distance <= 23 ? Vault : Rollers;
    }

    void Choose(float dt)
    {
        rest -= dt;
        // 쉬는 동안에는 직전 공격 방향을 유지하고 끝부분에만 다음 공격을 조준한다.
        Vector3 delta = Ground(player - root.position);
        if (OneLegBroken && rest <= delay + StumbleRest - .285f && rest + dt > delay + StumbleRest - .285f)
            Impact(Ground(Heel), "step", .65f);
        if (rest > .24f) return;
        Motion attack = Enraged ? SecondMove(delta.magnitude) : FirstMove(delta);
        // 몸으로 덮칠 때에는 현재 이동을 조금 앞질러 조준하고 빨간 선을 그린 뒤에는 고정한다.
        Vector3 target = attack switch
        {
            SideRoll or Rampage => Lead(.46f) - root.position,
            BodyCheck => Lead(.29f) - root.position,
            _ => delta
        };
        var heading = target.sqrMagnitude > .01f ? Quaternion.LookRotation(target) : root.rotation;
        // 옆몸치기는 왼쪽으로 쓰러지고, 구르기는 그 상태에서 정면으로 나아간다.
        if (attack == BodyCheck) heading *= Quaternion.Euler(0, 90, 0);
        else if (attack == SideRoll)
            heading *= Quaternion.Euler(0, Asin(6.96f / Max(target.magnitude, 6.96f)) * Rad2Deg, 0);
        root.rotation = Quaternion.RotateTowards(root.rotation, heading, (Enraged ? 420 : 640) * dt);
        if (rest > 0 || Quaternion.Angle(root.rotation, heading) > 6 && rest > -.42f) return;
        if (attack is Stride or Waddle)
        {
            walked = true;
            Begin(Enraged ? Stride : Waddle);
            return;
        }
        walked = false;
        previousAttack = attack;
        Begin(attack);
    }

    int CannonFire => motion == SplitCannon ? 111 : 90;
    int CannonLock => CannonFire - 36;

    // 공격 직전의 예고는 유지하고 전개와 회수 동작을 빠르게 잇는다.
    float Tempo => motion switch
    {
        Waddle => 3.2f,
        Rampage when frame < 161 => 2.55f,
        Rampage when frame < 299 => 1.85f,
        Rampage when frame < 347 => 1.15f,
        Rampage when frame < 475 => 2.2f,
        Rampage when frame < 516 => 1.12f,
        Rampage => 1.62f,
        Motion.Scatter => frame < Launch ? 1.24f : frame < 360 ? 1.05f : 2.1f,
        BodyCheck => frame < 36 ? 1.18f : frame < 67 ? 1.69f : 2.15f,
        SideRoll => frame < 54 ? 1.52f : frame < 126 ? 1.65f : 3.3f,
        Brake => frame < 42 ? .94f : 1.55f,
        AirBurst => frame < 135 ? 2.05f : frame < 186 ? 1 : 2.4f,
        Pincer => frame < Plant ? 1.7f : frame < Crush ? 1 : 2.1f,
        CannonShot or SplitCannon => frame < CannonLock ? 2.1f : frame < CannonFire ? 1.25f : 2.05f,
        Rollers => frame < 58 ? 1.13f : frame > 190 ? 2.6f : 1.5f,
        Billiards => 1.3f,
        Hinge => frame < 35 || frame is >= 95 and < 128 ? 1 : frame < 106 ? 1.6f : 1.78f,
        Toss => frame < 213 ? 1.08f : 1.45f,
        Pierce => frame > 73 ? 2.2f : 1,
        _ => 1
    };

    // 벽에 닿을 때 두 축을 함께 멈춰 대각선 구르기가 벽을 타고 휘지 않게 한다.
    static Vector3 Run(Vector3 start, Vector3 move)
    {
        float t = 1;
        if (Abs(move.x) > .001f) t = Min(t, (18 * Sign(move.x) - start.x) / move.x);
        if (Abs(move.z) > .001f) t = Min(t, (18 * Sign(move.z) - start.z) / move.z);
        return start + Clamp01(t) * move;
    }

    // 뒤집혀 달리는 순간과 다시 굴러 일어나는 순간마다 플레이어가 이동한 쪽을 새로 겨눈다.
    Vector3 Chase(int index, int turn, int locked, int start, int end, float reach)
    {
        if (Cross(turn))
            turnStart = index == 1 ? 0 : Vector3.SignedAngle(root.forward, chaseHeading, Vector3.up);
        var pivot = aim[index - 1];
        if (last < locked)
        {
            var from = Inside(pivot);
            var direction = Lead(.43f) - from;
            float distance = Clamp(direction.magnitude + 6, 11, reach);
            var goal = from + direction.normalized * distance;
            // 벽 앞에서도 제자리걸음을 하지 않도록 머리로 짚고 물러선 뒤 판 끝까지 달려든다.
            if (index == 1)
            {
                goal = new Vector3(Clamp(goal.x, -21, 21), 0, Clamp(goal.z, -21, 21));
                var approach = goal - from;
                if (approach.sqrMagnitude < 100)
                    from = Inside(goal - (approach.sqrMagnitude > .01f ? approach.normalized : -root.forward) * 10);
            }
            else goal = Inside(goal);
            path[index] = from;
            aim[index] = goal;
            var travel = goal - from;
            chaseHeading = travel.sqrMagnitude > .01f ? travel.normalized :
                direction.sqrMagnitude > .01f ? direction.normalized : -root.forward;
        }
        if (Cross(locked)) sound.Play("lock");
        if (frame < start)
        {
            float u = InverseLerp(locked, start, frame);
            // 벽에 막혀 거의 제자리에서 굴러도 굽과 머리가 앞뒤로 뻗는다.
            var from = path[index];
            float pad = index == 2 ? Max(0, 3.2f - (aim[index] - from).magnitude * .5f) : 0;
            effects.CannonLane(from - chaseHeading * pad, aim[index] + chaseHeading * pad, 3.8f, u, frame >= locked);
            return Vector3.Lerp(pivot, from, SmoothStep(0, 1, InverseLerp(turn, start, frame)));
        }
        if (Cross(start))
        {
            passed = 0;
            sound.Play("charge");
        }
        return Vector3.Lerp(path[index], aim[index], InverseLerp(start, end, frame));
    }

    // 예고와 실동작에서 같은 기준으로 이동 거리를 늘린다.
    void Place(float time)
    {
        model.SetPositionAndRotation(origin, root.rotation);
        Vector3 center = Ground(Point(Detached ? "Hub" : "Root"));
        var target = Inside(center);
        var delta = center - origin;
        if (motion == Rampage)
        {
            if (time < 299)
            {
                float progress = Vector3.Dot(delta, root.forward) / 72.73f;
                target = Inside(Vector3.LerpUnclamped(origin, aim[0], progress)
                    + root.right * Vector3.Dot(delta, root.right) * (1 - InverseLerp(132, 161, time)));
            }
            else target = time < 475 ? Chase(1, 299, 311, 347, 475, 28) : Chase(2, 475, 483, 516, 549, 13);
        }
        else if (motion == Waddle)
            target = Inside(center + root.forward * (Vector3.Dot(delta, root.forward) * 1.28f));
        else if (motion == SideRoll)
        {
            float distance = Vector3.Dot(delta, root.forward);
            var offset = Inside(center - root.forward * distance);
            target = Run(offset, root.forward * (distance * 2));
            if (time > 78 && time < 126)
                model.RotateAround(Point("Base"), rig.Part("Base").up, -360 * distance / 17.487f);
        }
        else if (motion == Brake)
        {
            var stop = Run(origin, root.forward * (Vector3.Dot(delta, root.forward) * 1.5f));
            target = Run(stop, root.right * (Vector3.Dot(delta, root.right) * 1.45f));
        }
        var anchor = model.position + target - center;
        root.position = target;
        model.position = anchor;
        if (motion == Rampage && time >= 299)
        {
            // 머리를 짚은 채로 돌고 예고한 직선에서 벗어나지 않도록 회전축을 몸통 중심에 둔다.
            float heading = Vector3.SignedAngle(root.forward, chaseHeading, Vector3.up);
            float progress = time < 475 ? InverseLerp(299, 347, time) : InverseLerp(475, 516, time);
            float angle = LerpAngle(turnStart, heading, SmoothStep(0, 1, progress));
            model.RotateAround(Point("Root"), Vector3.up, angle);
        }
    }

    public int Tick(float dt, Vector3 target, bool evading)
    {
        if (dt > 0)
        {
            var travel = Vector3.ClampMagnitude(Ground(target - player) / dt, Duel.MoveSpeed);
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

    /// <summary>예고선과 실제 판정에서 동일한 클립의 출발점과 착지점을 사용한다.</summary>
    void Plan()
    {
        Vector3 At(int time, string part)
        {
            rig.Sample(motion, time);
            Place(time);
            return Point(part);
        }
        void Lane(int i, string part, int from, int to, Vector3 offset = default)
        {
            path[i] = At(from, part) + offset;
            aim[i] = At(to, part) + offset;
        }

        switch (motion)
        {
            case Rampage:
                path[0] = origin;
                aim[0] = Run(origin, root.forward * Min(35, Ground(player - origin).magnitude + 9));
                break;
            case Motion.Scatter:
                rig.Sample(motion, Launch);
                for (int i = 0; i < 3; i++) PlanRoll(i);
                break;
            case BodyCheck:
                rig.Sample(BodyCheck, 62);
                path[0] = Heel;
                aim[0] = Head;
                break;
            case SideRoll:
                // 눕힌 룩의 굽과 성가퀴는 반지름이 달라 피해 폭의 중심이 목에서 굽 쪽으로 치우친다.
                Lane(0, "Visor", 63, 127, root.right * 1.32f);
                break;
            case Rollers:
                Lane(0, "HeelL", 51, 161);
                Lane(1, "HeadL", 58, 182);
                landing[0] = aim[0];
                landing[1] = aim[1];
                Lane(2, "FootFR", 116, 190);
                Lane(3, "FootFL", 116, 190);
                break;
            case Billiards:
                SetRack();
                break;
            case Hinge:
                aim[0] = At(38, "FootFR");
                aim[1] = At(127, "FootFL");
                path[1] = At(146, "HeelL");
                break;
            case Toss:
                for (int i = 0; i < Teeth.Length; i++)
                {
                    path[i] = At(62 + i * 18, Teeth[i]);
                    landing[i] = At(99 + i * 18, Teeth[i]);
                }
                path[6] = At(176, "Cap");
                landing[6] = At(214, "Cap");
                break;
            case Brake:
                Lane(0, "Hub", 39, 93, root.right * .9f);
                Lane(1, "Hub", 156, 216, root.forward * .9f);
                break;
        }
    }

    // 발사하는 순간까지 다음 탄마다 다시 조준한다. 이미 날아간 탄은 방향을 바꾸지 않는다.
    Vector3 Lead(float seconds) => Court.ClampPlayer(player + velocity * seconds);

    void TrackLane(int i, int fire, float range, float lead)
    {
        if (last >= fire) return;
        var delta = Lead(lead) - Ground(path[i]);
        if (delta.sqrMagnitude < .01f) delta = root.forward;
        aim[i] = path[i] + delta.normalized * Max(range, delta.magnitude + 3);
    }

    // 굽이 알을 때릴 때 몸통 중심에서 알 중심까지의 거리다.
    const float CueReach = 5.6252f;
    Quaternion rack, stanceFrom, stanceTo;
    Vector3 stepFrom, stepTo;
    readonly Vector3[] ballStart = new Vector3[Balls.Length], ballRoll = new Vector3[Balls.Length];

    /// <summary>원본에서 알이 놓인 자리와 구른 거리를 읽고, 벽 쪽에도 룩이 들어설 자리를 남긴다.</summary>
    void SetRack()
    {
        rack = root.rotation;
        var min = Vector3.positiveInfinity;
        var max = Vector3.negativeInfinity;
        for (int i = 0; i < Balls.Length; i++)
        {
            var (part, strike, stop) = Balls[i];
            rig.Sample(Billiards, strike);
            var ball = rig.Part(part);
            ballStart[i] = ball.localPosition * Size;
            ballRadius[i] = ball.lossyScale.x;
            rig.Sample(Billiards, stop);
            ballRoll[i] = Ground(ball.localPosition * Size - ballStart[i]);
            path[i] = origin + rack * ballStart[i];
            if (i >= 3) continue;
            min = Vector3.Min(min, path[i]);
            max = Vector3.Max(max, path[i]);
        }
        // 알끼리 겹치지 않도록 세 알의 간격을 유지한 채 한 줄 전체를 옮긴다.
        const float limit = 18 - CueReach;
        var offset = new Vector3(Clamp(0, -limit - min.x, limit - max.x), 0, Clamp(0, -limit - min.z, limit - max.z));
        for (int i = 0; i < Balls.Length; i++) path[i] += offset;
    }

    /// <summary>조준 순간의 플레이어와 알을 잇는 직선 뒤에 몸통과 굽을 함께 정렬한다.</summary>
    void LineUp(int i)
    {
        var delta = Ground(player - path[i]);
        var dir = delta.sqrMagnitude < .01f ? root.forward : delta.normalized;
        stepFrom = root.position;
        stanceFrom = root.rotation;
        stepTo = Ground(path[i]) - dir * CueReach;
        stanceTo = Quaternion.LookRotation(dir);
        aim[i] = path[i] + dir * Max(ballRoll[i].magnitude, delta.magnitude + 2);
        if (i != 0) return;

        // 양옆의 알은 가운데 알이 부딪힐 자리에서 원본과 같은 각도로 갈라진다.
        for (int j = 3; j < Balls.Length; j++)
        {
            path[j] = path[0] + stanceTo * (ballStart[j] - ballStart[0]);
            aim[j] = path[j] + stanceTo * ballRoll[j];
        }
    }

    int PlayBilliards(bool evading)
    {
        // 구슬을 낳은 뒤 매 타격 46프레임 전에만 조준한다. 걷는 도중에는 목표를 바꾸지 않는다.
        int turn = frame >= Balls[2].strike - 46 ? 2 : frame >= Balls[1].strike - 46 ? 1 : 0;
        int lockAt = Balls[turn].strike - 46;
        if (Cross(lockAt)) LineUp(turn);
        if (frame >= lockAt)
        {
            float u = InverseLerp(lockAt, lockAt + 34, frame);
            float t = SmoothStep(0, 1, u);
            root.SetPositionAndRotation(Vector3.Lerp(stepFrom, stepTo, t), Quaternion.Slerp(stanceFrom, stanceTo, t));
            // 원본의 횡이동만 빼고 피스톤과 굽의 타격, 상하 반동을 살린다.
            model.localPosition = -Ground(rig.Part("Hub").localPosition) * Size;
            rig.StepBehind(stepFrom, stanceFrom, stepTo, stanceTo, u);
        }

        int damage = 0;
        for (int i = 0; i < Balls.Length; i++)
        {
            var (part, at, stop) = Balls[i];
            var ball = rig.Part(part);
            var local = ball.localPosition * Size;
            if (frame < at)
            {
                // 알은 원래 자세에서 굴러 나와 한 번 멈춘 뒤에는 룩의 몸에 따라 움직이지 않는다.
                float settle = SmoothStep(0, 1, InverseLerp(22, 41, frame));
                ball.position = origin + rack * local + (path[i] - (origin + rack * ballStart[i])) * settle;
                ball.rotation = rack * ball.localRotation;
                Warn(i, at - 46, at, ballRadius[i] + .33f);
                continue;
            }
            var lane = aim[i] - path[i];
            float rolled = Ground(local - ballStart[i]).magnitude;
            // 중앙 알이 양옆을 치기 전까지는 원본의 충돌 시각을 유지한다.
            float contact = i == 0 ? 3.88f : 0;
            float extra = Max(0, lane.magnitude - ballRoll[i].magnitude);
            rolled += extra * InverseLerp(contact, ballRoll[i].magnitude, rolled);
            ball.position = path[i] + lane.normalized * rolled;
            ball.rotation = Quaternion.LookRotation(lane) * Quaternion.Euler(rolled * Rad2Deg / ballRadius[i], 0, 0);
            if (last >= stop) continue;
            if (Cross(at))
            {
                previous[i] = path[i];
                var hit = path[i] - lane.normalized * ballRadius[i] + Vector3.up * .48f;
                effects.Clash(hit);
                if (i != 4) Impact(hit, "heavy", .82f);
            }
            damage = Max(damage, Contact(i, at, stop, ball.position, ballRadius[i], 24, evading));
        }
        return damage;
    }

    void Wheel(int i, int start, int end)
    {
        var source = Ground(landing[i] - path[i]);
        TrackLane(i, start - 19, source.magnitude, .14f);
        if (frame < start) return;
        var target = Ground(aim[i] - path[i]);
        var turn = Quaternion.AngleAxis(Vector3.SignedAngle(source, target, Vector3.up), Vector3.up);
        float u = InverseLerp(start, end, frame);
        for (int j = i * 2; j < i * 2 + 2; j++)
        {
            var part = rig.Part(Wheels[j]);
            var point = path[i] + target * u;
            point.y = part.position.y;
            part.SetPositionAndRotation(point, turn * part.rotation);
        }
    }

    void Throw(int i, Transform part, int start, int hit)
    {
        if (last < start - 10) aim[i] = Ground(Lead(.14f));
        if (frame < start) return;
        // 원본의 높이와 회전은 유지하고 착지 뒤 미끄러지는 거리까지 발사 방향에 맞춘다.
        var point = Vector3.Lerp(path[i], aim[i], InverseLerp(start, hit, frame));
        if (frame > hit)
            point += Ground(aim[i] - path[i]).normalized * Ground(part.position - landing[i]).magnitude;
        point.y = part.position.y;
        part.position = point;
    }

    void Impact(Vector3 point, string cue, float force = 1)
    {
        effects.Sparks(point, force > .65f);
        sound.Play(cue, force);
        Tremor = Max(Tremor, force * Clamp01(1.28f - Vector3.Distance(point, player) / 30));
    }

    void Warn(int i, int from, int to, float width)
    {
        if (frame >= from && frame < to)
            effects.Lane(path[i], aim[i], width, InverseLerp(from, to, frame));
    }

    // 프레임 간 발사체가 플레이어를 지나친 경우도 직전 위치와 현재 위치 사이에서 판정한다.
    int Contact(int id, int start, int end, Vector3 point, float radius, int amount, bool evading)
    {
        var a = previous[id];
        previous[id] = point;
        // 한 번의 구르기와 휘두르기에 쓰는 여러 충돌 구는 같은 공격으로 센다.
        int mask = motion switch
        {
            SideRoll or Brake or BodyCheck or Rampage or Fracture => 7 << (id / 3 * 3),
            Hinge => 3 << (id / 2 * 2),
            Claws => 3,
            _ => 1 << id
        };
        if (frame < start || last >= end || (passed & mask) != 0) return 0;
        if (last <= 0) a = point;
        var v = point - a;
        var chest = player + Vector3.up * .86f;
        var closest = a + v * Clamp01(Vector3.Dot(chest - a, v) / Max(.0001f, v.sqrMagnitude));
        var gap = closest - player;
        gap.y -= Clamp(gap.y, .28f, 1.5f);
        if (gap.sqrMagnitude > (radius + .33f) * (radius + .33f)) return 0;
        passed |= mask;
        if (evading) return 0;
        if (motion is Hinge or Motion.Scatter or Claws or Billiards) push = Ground(v).normalized;
        effects.Clash(closest, .65f, 12);
        return RoundToInt(amount * power);
    }

    int Roll(int index, int start, int end, bool evading)
    {
        var bottom = Heel;
        var top = Head;
        int hit = Contact(index, start, end, bottom, 2.98f, 32, evading);
        hit = Max(hit, Contact(index + 1, start, end, (bottom + top) * .5f, 1.9f, 30, evading));
        return Max(hit, Contact(index + 2, start, end, top, 2.58f, 32, evading));
    }

    Vector3 Piece(int i) => i == 0 ? Heel : i == 1 ? WaistPoint : Head;

    Transform RollMarker(int i) => rig.Part(i == 0 ? "Base" : i == 1 ? "Crown" : "Visor");

    const int Launch = 53;
    static readonly float[] RollRadii = { 3.10f, 1.86f, 2.61f };
    readonly List<RollStep>[] rolls = { new(8), new(8), new(8) };

    // 한 번 튕기기 전까지의 직선 구간을 예고와 실제 이동이 공유한다.
    struct RollStep
    {
        public Vector3 from, to, wall;
        public float start, end;
        public Quaternion rotation;

        public Vector3 Point(float time) => Vector3.Lerp(from, to, InverseLerp(start, end, time));

        public Quaternion Turn(float time, float radius)
        {
            var axis = Vector3.Cross(Vector3.up, to - from).normalized;
            if (axis == Vector3.zero) return rotation;
            var up = rotation * Vector3.up;
            var tilt = Quaternion.FromToRotation(up, Vector3.Dot(up, axis) < 0 ? -axis : axis);
            float degrees = (Point(time) - from).magnitude / radius * Rad2Deg;
            return Quaternion.AngleAxis(degrees, axis) *
                Quaternion.Slerp(Quaternion.identity, tilt, SmoothStep(0, 1, (time - start) / 7)) * rotation;
        }
    }

    /// <summary>세 조각의 출발 방향과 반사각을 따로 뽑고 원래 합체 시각에 맞춰 복귀시킨다.</summary>
    void PlanRoll(int i)
    {
        var steps = rolls[i];
        steps.Clear();
        float radius = RollRadii[i], limit = 25 - radius;
        var p = Piece(i);
        p = new Vector3(Clamp(p.x, -limit, limit), 0, Clamp(p.z, -limit, limit));
        var rotation = RollMarker(i).rotation;
        float yaw = i == 0 ? Random.Range(-9f, 9f) : (i == 1 ? -1 : 1) * Random.Range(34f, 72f);
        var direction = Quaternion.Euler(0, yaw, 0) * root.forward;
        float at = Launch;
        int join = 326 + 17 * i;
        while (at < join)
        {
            bool returning = at >= join - 56;
            float until = returning ? join : join - 56;
            var nextPoint = origin;
            var wall = Vector3.zero;
            if (!returning)
            {
                // 모서리에 닿으면 양쪽 벽에서 모두 멀어지게 한다.
                if (Abs(p.x) >= limit - .1f) direction.x = -Sign(p.x) * Abs(direction.x);
                if (Abs(p.z) >= limit - .1f) direction.z = -Sign(p.z) * Abs(direction.z);
                float dx = (limit - Sign(direction.x) * p.x) / Max(.00001f, Abs(direction.x));
                float dz = (limit - Sign(direction.z) * p.z) / Max(.00001f, Abs(direction.z));
                float speed = Random.Range(.42f, .56f) + (i == 1 ? .05f : 0);
                float distance = Min(dx, dz);
                if (distance < (until - at) * speed)
                {
                    until = at + distance / speed;
                    wall = dx < dz ? Vector3.right * Sign(direction.x) : Vector3.forward * Sign(direction.z);
                }
                nextPoint = p + direction * ((until - at) * speed);
            }
            var step = new RollStep { from = p, to = nextPoint, start = at, end = until, rotation = rotation, wall = wall };
            steps.Add(step);
            if (wall != Vector3.zero)
                direction = Quaternion.Euler(0, Random.Range(-18f, 18f), 0) * Vector3.Reflect(direction, wall);
            p = nextPoint;
            rotation = step.Turn(until, radius);
            at = until;
        }
    }

    /// <summary>벽에 부딪히는 순간과 그 직후의 궤적을 보여 주고, 충분히 멀어졌다가 돌아올 때 다시 타격한다.</summary>
    int RollPiece(int i, bool evading)
    {
        float radius = RollRadii[i];
        int join = 326 + 17 * i;
        int stop = join - 23;
        var steps = rolls[i];
        var center = Piece(i);
        int shown = 0;
        foreach (var step in steps)
        {
            if (step.wall != Vector3.zero && last < step.end && frame >= step.end)
            {
                var point = step.to + step.wall * radius + Vector3.up * radius;
                Impact(point, "heavy", .55f);
                effects.Clash(point, 1.25f, 12);
            }
            if (frame >= step.end) continue;
            float ahead = Min(stop, Max(Launch, frame) + 29);
            if (frame >= 9 && frame < stop && step.start < ahead && shown < 3)
            {
                effects.RollPath(step.Point(frame), step.Point(ahead), radius + .33f, shown == 0 ? 1 : .65f);
                shown++;
            }
            if (frame < step.start) continue;
            float upright = SmoothStep(0, 1, InverseLerp(join - 30, join, frame));
            var turn = Quaternion.Slerp(step.Turn(Min(frame, join - 30), radius), root.rotation, upright);
            float height = rig.RollHeight(i, turn);
            // 분리 착지와 복귀 도약의 높이만 원본에서 가져온다.
            if (frame < 60 || frame >= join - 42) height = Max(height, center.y);
            else if (step.start > Launch && step.start < join - 56)
            {
                float t = Clamp01((frame - step.start) / 12);
                height += 1.9f * t * (1 - t);
            }
            center = step.Point(frame) + Vector3.up * height;
            rig.SetRollPose(i, center, turn);
        }
        if (frame > 38 && frame < Launch)
        {
            center += (steps[0].from - Ground(center)) * SmoothStep(0, 1, InverseLerp(38, Launch, frame));
            rig.SetRollPose(i, center, RollMarker(i).rotation);
        }
        if (Cross(join)) Impact(Ground(center), "land", .66f);
        int hit = Contact(i, Launch, stop, center, radius, 24, evading);
        if (Ground(player - center).sqrMagnitude > (radius + 1.6f) * (radius + 1.6f)) passed &= ~(1 << i);
        return hit;
    }

    bool StepLanded => Cross(24) || Cross(62) || Cross(98) || Cross(136);

    int Attack(bool evading)
    {
        int damage = 0;
        switch (motion)
        {
            case Rampage:
                Warn(0, 4, 161, 3.8f);
                if (Cross(61) || Cross(104) || Cross(133) || Cross(154) || Cross(171) || Cross(184)
                    || Cross(364) || Cross(390) || Cross(409) || Cross(427) || Cross(445) || Cross(464))
                    Impact(root.position, "step", .49f);
                if (Cross(161)) sound.Play("charge");
                if (Cross(232) || Cross(265) || Cross(299) || Cross(549)) Impact(root.position, "land", .86f);
                if (frame < 347) return Roll(0, 161, 299, evading);
                return frame < 516 ? Roll(0, 347, 475, evading) : Roll(0, 516, 549, evading);
            case Motion.Scatter:
                if (Cross(Launch)) sound.Play("charge");
                for (int i = 0; i < 3; i++) damage = Max(damage, RollPiece(i, evading));
                break;
            case Waddle:
                if (StepLanded) Impact(root.position, "step", .42f);
                break;
            case BodyCheck:
                Warn(0, 1, 62, 3.1f);
                if (Cross(62)) Impact(Ground(Head), "slam");
                return Roll(0, 60, 67, evading);
            case SplitCannon:
            case CannonShot:
                return Fire(evading);
            case AirBurst:
                return AirScatter(evading);
            case Pincer:
                return Pinch(evading);
            case SideRoll:
                Warn(0, 1, 79, 5.6f);
                if (Cross(62)) Impact(Ground(Heel), "land");
                if (Cross(78)) sound.Play("charge");
                if (Cross(127)) Impact(Ground(Head), "slam");
                return Roll(0, 54, 154, evading);
            case Vault:
                return Pounce(evading);
            case Claws:
                return SweepClaws(evading);
            case Pierce:
                return PierceTwice(evading);
            case Rollers:
                Wheel(0, 51, 161);
                Wheel(1, 58, 182);
                Warn(0, 2, 51, 2.57f);
                Warn(1, 10, 58, 2.57f);
                if (Cross(51)) Impact(Ground(Heel), "land");
                if (Cross(58)) Impact(Ground(Head), "heavy");
                if (Cross(116)) sound.Play("charge");
                damage = Contact(0, 50, 164, Heel, 2.24f, 28, evading);
                damage = Max(damage, Contact(1, 57, 185, Head, 2.24f, 28, evading));
                // 본체가 빠르게 따라붙는 동안에는 보행하는 앞발까지 판정한다.
                for (int i = 0; i < 2; i++)
                {
                    if (!balance.Exposed(i)) continue;
                    Warn(2 + i, 67, 116, 1.63f);
                    damage = Max(damage, Contact(2 + i, 116, 190, Point(Legs[i]), 1.3f, 17, evading));
                }
                break;
            case Billiards:
                return PlayBilliards(evading);
            case Hinge:
                return PivotSweep(evading);
            case Toss:
                for (int i = 0; i < 6; i++)
                {
                    int at = 99 + i * 18;
                    Throw(i, rig.Part(Teeth[i]), at - 37, at);
                    if (frame >= at - 70 && frame < at)
                        WarnLanding(aim[i], 1.79f, InverseLerp(at - 70, at - 3, frame));
                    if (frame >= at - 55 && frame < at - 37)
                        effects.Glint(Point(Teeth[i]), InverseLerp(at - 55, at - 37, frame));
                    if (Cross(at - 37)) sound.Play("sweep", .54f);
                    if (Cross(at)) Impact(aim[i], "land", .63f);
                    damage = Max(damage, Contact(i, at - 3, at + 5, Point(Teeth[i]), 1.46f, 18, evading));
                }
                Throw(6, rig.Part("Cap"), 176, 214);
                if (frame >= 143 && frame < 214)
                {
                    float warning = InverseLerp(143, 214, frame);
                    var roll = Ground(aim[6] - path[6]).normalized * 7.64f;
                    WarnLanding(aim[6], 2.88f, warning);
                    effects.RollPath(aim[6], aim[6] + roll, 2.88f, 1);
                    if (frame >= 166 && frame < 176) effects.Glint(Head, warning);
                }
                if (Cross(176)) sound.Play("charge");
                if (Cross(214)) Impact(Ground(Head), "slam");
                damage = Max(damage, Contact(6, 211, 239, Head, 2.55f, 30, evading));
                break;
            case Brake:
                Warn(0, 1, 43, 5.5f);
                Warn(1, 94, 157, 5.5f);
                if (Cross(41) || Cross(161)) Impact(Ground(Heel), "land");
                if (Cross(92))
                {
                    sound.Play("stagger");
                    for (int i = 0; i < Legs.Length; i++)
                        if (balance.Exposed(i)) effects.Sparks(Ground(Point(Legs[i])), true);
                    Tremor = .76f;
                }
                if (Cross(135)) sound.Play("dash");
                damage = Roll(0, 33, 101, evading);
                damage = Max(damage, Roll(3, 151, 220, evading));
                break;
        }
        return damage;
    }

    /// <summary>첫발을 버팀점으로 남겨 두고, 두 번째 앞발은 그 뒤의 플레이어 위치를 새로 겨눈다.</summary>
    int PierceTwice(bool evading)
    {
        // 판 끝에서 몸통 중심을 보정해도 이미 디딘 발은 원래 좌표에 고정한다.
        model.position = origin;
        float Press(int hit) => SmoothStep(0, 1, InverseLerp(hit - 9, hit + 2, frame))
            - SmoothStep(0, 1, InverseLerp(hit + 3, hit + 17, frame));
        float thrust = Press(38) + 1.25f * Press(68);
        if (thrust > 0) rig.Crouch(.71f * thrust, advance: .56f * thrust);

        int damage = 0;
        for (int i = 0; i < 2; i++)
        {
            int start = i == 0 ? 0 : 38;
            int hit = i == 0 ? 38 : 68;
            int locked = hit - 17;
            if (frame < start) continue;
            float radius = i == 0 ? 3.04f : 3.42f;
            if (last < locked)
            {
                // 너무 가까이 찍으면 무릎이 뒤집힌다. 발은 전방 8m 근처부터 어깨가 닿는 범위 안에 놓는다.
                float side = i == 0 ? -1 : 1;
                var goal = Ground(Lead(.10f)) + root.right * (.68f * side);
                if (i == 1 && (goal - aim[0]).sqrMagnitude < 1) goal = aim[0] + root.right * 1.2f;
                var shoulder = origin + root.right * (1.5f * side) + root.forward * 3.52f;
                var delta = goal - shoulder;
                delta += root.forward * Max(0, 4.48f - Vector3.Dot(delta, root.forward));
                aim[i] = shoulder + Vector3.ClampMagnitude(delta, 9.28f);
            }

            if (frame < hit) WarnLanding(aim[i], radius, InverseLerp(start, hit, frame));
            if (Cross(locked)) sound.Play("charge", .56f);
            float lift = i == 0 ? InverseLerp(72, 95, frame) : InverseLerp(96, 120, frame);
            float plant = SmoothStep(0, 1, InverseLerp(hit - 13, hit - 2, frame)) - SmoothStep(0, 1, lift);
            if (plant > 0) rig.PlantFoot(i, aim[i], plant);

            // 피해는 예고 원에 발이 꽂히는 순간만 준다. 낙하 중 옆을 스치는 발에는 맞지 않는다.
            if (!Cross(hit)) continue;
            Impact(aim[i], i == 0 ? "heavy" : "slam", i == 0 ? .85f : 1.08f);
            effects.Clash(aim[i], 1.35f, 13);
            var away = Ground(player - aim[i]);
            if (evading || away.sqrMagnitude > radius * radius) continue;
            push = away.normalized;
            damage = Max(damage, RoundToInt((i == 0 ? 24 : 29) * power));
        }
        return damage;
    }

    void WarnLanding(Vector3 center, float radius, float progress)
    {
        effects.DangerCircle(center, radius, progress);
        // 여러 착지가 겹칠 때는 가장 먼저 닿는 조각의 박자를 보여 준다.
        if (Ground(player - center).sqrMagnitude <= radius * radius)
            LandingWarning = Max(LandingWarning, Min(.92f, progress));
    }

    /// <summary>웅크린 네 다리로 뛰어올라, 도약 전에 고정한 원 안을 몸으로 덮친다.</summary>
    int Pounce(bool evading)
    {
        const int lockAt = 25, takeoff = 36, hit = 80;
        const float radius = 6.9f;
        if (last < lockAt)
            aim[0] = Inside(origin + Vector3.ClampMagnitude(Ground(Lead(.18f)) - origin, 21));
        float u = InverseLerp(takeoff, hit, frame);
        float air = 4 * u * (1 - u);
        root.position = Vector3.Lerp(origin, aim[0], u);
        model.localPosition = Vector3.up * (air * 6.4f);
        float tuck = SmoothStep(0, 1, InverseLerp(0, 27, frame)) - SmoothStep(0, 1, InverseLerp(27, 42, frame));
        float land = SmoothStep(0, 1, InverseLerp(72, hit, frame)) - SmoothStep(0, 1, InverseLerp(hit + 3, 110, frame));
        rig.Crouch(1.8f * tuck + 3.28f * land);
        if (frame < hit) WarnLanding(aim[0], radius, InverseLerp(0, hit, frame));
        if (Cross(lockAt)) sound.Play("charge", .66f);
        if (Cross(takeoff)) Impact(origin, "step", .62f);
        if (!Cross(hit)) return 0;
        Impact(aim[0], "slam");
        for (int i = 0; i < 4; i++)
            if (balance.Exposed(i)) effects.Clash(Ground(Point(Feet[i])), 1.12f, 10);
        if (evading || Ground(player - aim[0]).sqrMagnitude > radius * radius) return 0;
        push = Ground(player - aim[0]).normalized;
        return RoundToInt(27 * power);
    }

    /// <summary>안쪽으로 걷어 모은 뒤 플레이어가 빠진 쪽을 다시 겨누고 양발을 벌리며 덮친다.</summary>
    int SweepClaws(bool evading)
    {
        const int turn = 58;
        bool second = frame >= turn;
        int start = second ? 78 : 32;
        int end = second ? 96 : 49;
        if (last == 0 || Cross(turn))
        {
            passed = 0;
            path[0] = root.position;
            var reach = root.forward * (second ? 4.75f : 4.3f);
            var move = Ground(Lead(.12f) - root.position) - reach;
            aim[0] = Inside(root.position + Vector3.ClampMagnitude(move, second ? 6.6f : 4.2f));
        }

        float swipe = SmoothStep(0, 1, InverseLerp(start, end, frame));
        float open = SmoothStep(0, 1, InverseLerp(0, 27, frame));
        float reset = SmoothStep(0, 1, InverseLerp(98, 119, frame));
        float from = second ? 90 : -22 * open, to = second ? -22 : 90;
        float lift = 5 * open * (1 - swipe) * (second ? InverseLerp(turn, 71, frame) : 1) + 14 * Sin(reset * PI);
        root.position = Vector3.Lerp(path[0], aim[0], swipe);
        model.localPosition = Vector3.up * (.46f * Sin(PI * swipe));
        float recoil = second ? 1 - InverseLerp(turn, 74, frame) : 0;
        rig.Crouch((1.15f + .56f * (swipe + recoil)) * open * (1 - reset));

        int damage = 0;
        for (int i = 0; i < 2; i++)
        {
            int sign = i == 0 ? 1 : -1;
            if (frame < end)
            {
                // 예고는 몸의 도약과 어깨의 회전을 함께 반영한 발끝의 궤적이다.
                Vector3 Tip(float u)
                {
                    float angle = Lerp(second ? 90 : -22, to, u) * sign;
                    return rig.ClawPoint(i, angle) + Vector3.Lerp(path[0], aim[0], u) - root.position;
                }
                var a = Tip(0);
                var b = Tip(.5f);
                var c = Tip(1);
                effects.RollPath(a, b, 2.19f, 1);
                effects.RollPath(b, c, 2.19f, 1);
            }
            rig.SwingClaw(i, sign * Lerp(from, to, swipe) * (1 - reset), lift);
            var tip = Point(Feet[i]);
            damage = Max(damage, Contact(i, start, end + 1, tip, 1.83f, second ? 30 : 25, evading));
            if (Cross(end)) effects.Clash(Ground(tip), 1.25f, 14);
        }
        if (Cross(start)) sound.Play("sweep");
        if (Cross(end)) Impact(Ground(Point(Feet[0])), second ? "slam" : "heavy", .85f);
        return damage;
    }

    /// <summary>첫 회전을 피한 곳으로 축발을 옮기고 반대 방향으로 다시 쓸어낸다.</summary>
    int PivotSweep(bool evading)
    {
        if (Cross(95))
        {
            // 첫 회전이 끝나기 전에 두 번째 회전축을 고정한다.
            var correction = Vector3.ClampMagnitude(Ground(Lead(.16f) - path[1]), 7.8f);
            aim[2] = Inside(origin + correction) - origin;
            aim[1] += aim[2];
        }
        if (frame >= 105)
        {
            float travel = SmoothStep(0, 1, InverseLerp(105, 126, frame));
            root.position = Inside(root.position + aim[2] * travel);
            model.position += Vector3.up * (Sin(PI * travel) * .9f);
        }

        int damage = 0;
        for (int i = 0; i < 2; i++)
        {
            int start = i == 0 ? 34 : 127;
            int end = i == 0 ? 106 : 207;
            if (frame >= start - 32 && frame < start)
                effects.Ring(aim[i], 7, 5.75f, InverseLerp(start - 32, start, frame));
            if (Cross(start))
            {
                Impact(aim[i], "step", .84f);
                sound.Play("sweep");
            }
            // 굽이 바닥을 긁는 높이까지 내려오고 축발은 원 중심에 남는다.
            float low = SmoothStep(0, 1, InverseLerp(start - 6, start + 6, frame))
                - SmoothStep(0, 1, InverseLerp(end - 10, end, frame));
            if (low > 0)
            {
                float drop = Min(1.85f, Max(0, Heel.y - 3.12f)) * low;
                model.position -= Vector3.up * drop;
                rig.BracePivot(i, drop);
            }
            if (frame >= start && frame < end)
            {
                effects.Circle(Heel, 3.39f, 1);
                effects.Circle(Head, 2.97f, 1);
            }
            int amount = i == 0 ? 29 : 33;
            damage = Max(damage, Contact(i * 2, start, end, Ground(Heel), 3.06f, amount, evading));
            damage = Max(damage, Contact(i * 2 + 1, start, end, Ground(Head), 2.64f, amount, evading));
        }
        return damage;
    }

    const int Plant = 78, Slide = 97, Crush = 112;
    const float RowSpacing = 3.54f;

    static float WallOffset(float time)
    {
        float t = InverseLerp(Slide, Crush, time);
        return Lerp(9.5f, .51f, t * t * (1.65f - .65f * t));
    }

    /// <summary>착지 순간에 두 벽의 위치를 고정하고, 맞물릴 때까지 쓸고 지나간 구간에서 한 번만 피해를 준다.</summary>
    int Pinch(bool evading)
    {
        const float depth = 5.6f;
        const int locked = 58;
        if (last < locked) pincerCenter = Lead(.26f);
        float x = WallOffset(frame);
        DeployBattlements(x);
        if (Cross(34) || Cross(Slide) || Cross(135)) sound.Play("sweep");
        if (Cross(locked)) sound.Play("lock");
        if (Cross(Plant))
        {
            sound.Play("step", .78f);
            Tremor = Max(Tremor, .34f);
        }
        if (frame >= locked && frame < Crush)
        {
            // 성벽이 날아오는 동안부터 양쪽 탈출 경계를 보이고, 착지부터 화살표를 모은다.
            effects.Pincer(pincerCenter, root.rotation, 10.2f, depth, InverseLerp(Plant, Crush, frame));
        }
        if (Cross(Crush))
        {
            sound.Play("heavy");
            Tremor = Max(Tremor, .82f);
            for (int row = -1; row <= 1; row++)
                effects.Clash(pincerCenter + root.forward * (RowSpacing * row) + Vector3.up * .74f, 1.7f, 14);
        }
        if (Cross(174)) sound.Play("step", .62f);

        if (frame < Slide || last >= Crush || passed != 0) return 0;
        var delta = player - pincerCenter;
        float side = Abs(Vector3.Dot(delta, root.right));
        if (Abs(Vector3.Dot(delta, root.forward)) > depth || side < x - .7f || side > WallOffset(last) + .7f)
            return 0;
        passed = 1;
        return evading ? 0 : RoundToInt(30 * power);
    }

    /// <summary>성가퀴 여섯 개를 두 줄로 날려 보내고 충돌 반동 뒤에 다시 머리 위로 회수한다.</summary>
    void DeployBattlements(float x)
    {
        float Ease(float start, float end) => SmoothStep(0, 1, InverseLerp(start, end, frame));
        float turn = Ease(6, 32) - Ease(161, 184);
        float lift = Ease(14, 33) - Ease(33, 47);
        var cap = rig.Part("Cap");
        var center = cap.position;
        var yaw = Quaternion.Euler(0, 30 * turn + 10 * lift, 0);
        cap.SetPositionAndRotation(center + Vector3.up * (.22f * lift), yaw * root.rotation);

        x += .46f * (Ease(Crush, 115) - Ease(115, 125));
        x = Lerp(x, 6.25f, Ease(124, 142));
        var right = root.right;
        var forward = root.forward;
        for (int i = 0; i < Teeth.Length; i++)
        {
            var tooth = rig.Part(Teeth[i]);
            int side = i is 0 or 4 or 5 ? 1 : -1;
            int row = i < 2 ? 1 : i is 2 or 5 ? 0 : -1;
            float offset = 1.32f * (1 - row);
            var radial = yaw * (tooth.position - center);
            float raised = Ease(20 + offset, 39 + offset) - Ease(160 - offset, 179 - offset);
            var home = cap.position + radial + (Ground(radial).normalized * .67f + Vector3.up * 1.38f) * raised;
            var target = pincerCenter + right * (side * x) + forward * (row * RowSpacing) + Vector3.up * .625f;

            float launch = InverseLerp(34 + offset, Plant, frame);
            float back = InverseLerp(135 - offset, 173 - offset, frame);
            float travel = launch * (1.52f - .52f * launch) * (1 - SmoothStep(0, 1, back));
            float flight = launch * (1 - back);
            float arc = 4 * flight * (1 - flight);
            var position = Vector3.Lerp(home, target, travel) + right * (side * (1.85f - row * .44f) * arc);
            position.y = Lerp(home.y, target.y, flight) + (frame < Crush ? 3.85f : 5.7f) * arc;
            var facing = root.rotation * Quaternion.Euler(0, side * 90 + 60 * i, 0);
            tooth.SetPositionAndRotation(position, Quaternion.Slerp(cap.rotation, facing, travel));
        }

        float span = Ease(Plant, Plant + 7) - Ease(124, 132);
        for (int i = 0; i < rails.Length; i++)
        {
            var rail = rails[i];
            rail.gameObject.SetActive(span > 0);
            rail.position = pincerCenter + right * ((2 * i - 1) * (x + .31f)) + Vector3.up * .57f;
            rail.localScale = Vector3.one * span;
        }
    }

    int Fire(bool evading)
    {
        bool big = motion == SplitCannon;
        int fire = CannonFire;
        int lockFrame = CannonLock;
        float radius = big ? 1.85f : 1.15f;
        var muzzle = rig.Part(big ? "Bore" : "Muzzle");
        if (last < lockFrame)
        {
            var target = Lead(big ? .42f : .38f) - origin;
            if (target.sqrMagnitude > .1f)
                root.rotation = Quaternion.RotateTowards(root.rotation, Quaternion.LookRotation(target), (frame - last) * (followUp ? 5.5f : 2.35f));
            cannonEnd = origin + root.forward * 58;
        }
        if (Cross(lockFrame)) sound.Play("lock");
        if (frame < fire)
        {
            bool locked = frame >= lockFrame;
            float u = locked ? InverseLerp(lockFrame, fire, frame) : InverseLerp(followUp ? 40 : 0, lockFrame, frame);
            effects.CannonLane(origin, cannonEnd, radius + .33f, u, locked);
            if (locked) effects.Glint(muzzle.position, .65f + .35f * u);
        }
        if (Cross(fire))
        {
            cannonStart = muzzle.position;
            cannonEnd.y = radius;
            shell.localScale = Vector3.one * radius;
            shell.gameObject.SetActive(true);
            previous[0] = cannonStart;
            Impact(cannonStart, "slam");
            effects.Clash(cannonStart, big ? 2.4f : 1.4f);
        }
        // 첫 탄이 판을 벗어나면 포신을 접지 않고 같은 높이에서 다시 조준한다.
        if (!big && !followUp && frame >= 132 && !shell.gameObject.activeSelf)
        {
            followUp = true;
            frame = 40;
            passed = 0;
        }
        if (!shell.gameObject.activeSelf) return 0;
        float uShot = Clamp01((frame - fire) / 40);
        var point = Vector3.Lerp(cannonStart, cannonEnd, uShot);
        point.y = Lerp(cannonStart.y, radius, Clamp01(uShot * 8));
        shell.position = point;
        int hit = Contact(0, fire, fire + 40, point, radius, big ? 36 : 27, evading);
        if (uShot >= 1 || Abs(point.x) > 24 || Abs(point.z) > 24 || hit > 0)
        {
            shell.gameObject.SetActive(false);
            Impact(point, "heavy", .73f);
        }
        return hit;
    }

    /// <summary>한 발은 예상 이동 지점 근처에 두고 나머지는 서로 너무 겹치지 않게 흩뿌린다.</summary>
    void ScatterTargets()
    {
        var center = Lead(.36f);
        Vector3 Pick(float radius)
        {
            var offset = Random.insideUnitCircle * radius;
            return center + new Vector3(offset.x, 0, offset.y);
        }

        aim[0] = Court.ClampPlayer(Pick(.95f));
        for (int i = 1; i < pellets.Length; i++)
        {
            // 빈자리가 좁아지면 뽑은 후보 중 다른 탄과 가장 멀리 떨어진 곳을 쓴다.
            float best = -1;
            for (int attempt = 0; attempt < 24; attempt++)
            {
                var point = Pick(7.75f);
                float gap = Vector3.Distance(point, aim[0]) - .5f; // 첫 탄의 반경이 0.5m 더 크다.
                for (int j = 1; j < i; j++)
                    gap = Min(gap, Vector3.Distance(point, aim[j]));
                if (gap <= best) continue;
                aim[i] = point;
                best = gap;
                if (gap >= 3.75f) break;
            }
        }
    }

    /// <summary>포탄이 정점에서 갈라질 때 착탄 위치를 고정하고 예고한 원 안에만 한 번 피해를 준다.</summary>
    int AirScatter(bool evading)
    {
        const int fire = 111, split = 135, hit = 177;
        if (last >= hit + 9) return 0;
        if (last < fire)
        {
            var target = Ground(player - origin);
            if (target.sqrMagnitude > .1f)
                root.rotation = Quaternion.RotateTowards(root.rotation, Quaternion.LookRotation(target), (frame - last) * 2.35f);
            var muzzle = rig.Part("Bore");
            if (frame >= 70 && frame < fire) effects.Glint(muzzle.position, InverseLerp(70, fire, frame));
            if (frame < fire) return 0;

            cannonStart = muzzle.position;
            // 포구 방향으로 출발해 속도의 수직 성분이 0이 되는 곳에서 갈라진다.
            var launch = muzzle.up * Clamp(Ground(player - cannonStart).magnitude * .2f, 2, 5);
            cannonEnd = cannonStart + launch - Vector3.up * (.5f * launch.y);
            shell.localScale = Vector3.one * 1.12f;
            shell.gameObject.SetActive(true);
            Impact(cannonStart, "slam");
            effects.Clash(cannonStart, 2.4f);
        }
        if (frame < split)
        {
            float rise = InverseLerp(fire, split, frame);
            var point = Vector3.Lerp(cannonStart, cannonEnd, rise);
            point.y += (cannonEnd.y - cannonStart.y) * rise * (1 - rise);
            shell.position = point;
            return 0;
        }

        if (Cross(split))
        {
            shell.gameObject.SetActive(false);
            sound.Play("lock");
            effects.Clash(cannonEnd, 2.15f);
            ScatterTargets();
        }

        float fall = InverseLerp(split, hit, frame);
        bool caught = false;
        for (int i = 0; i < pellets.Length; i++)
        {
            // 가장자리에서 판 밖의 탄을 벽에 몰아넣으면 피할 틈이 사라진다.
            if (Abs(aim[i].x) > 24 || Abs(aim[i].z) > 24) continue;
            var pellet = pellets[i];
            if (Cross(split)) pellet.gameObject.SetActive(true);
            float radius = i == 0 ? 2.65f : 2.15f;
            if (frame >= hit)
            {
                effects.WakePulse(aim[i], radius, 1 - InverseLerp(hit, hit + 9, frame), radius);
                if (!Cross(hit)) continue;
                pellet.gameObject.SetActive(false);
                effects.Clash(aim[i] + Vector3.up * .28f, 2.2f, 6);
                caught |= Ground(player - aim[i]).sqrMagnitude <= radius * radius;
                continue;
            }

            WarnLanding(aim[i], radius, fall);
            var travel = Ground(aim[i] - cannonEnd);
            float drop = cannonEnd.y - .5f;
            var position = cannonEnd + travel * fall - Vector3.up * (drop * fall * fall);
            var direction = travel - Vector3.up * (2 * drop * fall);
            pellet.SetPositionAndRotation(position, Quaternion.FromToRotation(Vector3.up, -direction));
        }
        if (Cross(hit))
        {
            sound.Play("heavy");
            Tremor = Max(Tremor, .72f);
        }
        return caught && !evading ? RoundToInt(30 * power) : 0;
    }

    // 매번 발을 떼는 순간에만 다음 착지점을 확정한다. 마지막 회전은 체스판 안쪽에서 한다.
    void SetLanding(int i)
    {
        var from = i == 0 ? origin : landing[i - 1];
        var offset = Ground(player) - from;
        var side = Vector3.Cross(Vector3.up, offset.normalized);
        var target = from + Vector3.ClampMagnitude(offset + side * (i % 2 == 0 ? 1.2f : -1.2f), 9);
        landing[i] = i == Landings.Length - 1 ?
            new Vector3(Clamp(target.x, -14, 14), 0, Clamp(target.z, -14, 14)) : Inside(target);
    }

    /// <summary>여섯 번의 착지와 먼저 퍼진 충격파를 동시에 판정하되 한 착지당 한 번만 맞는다.</summary>
    int Leap(bool evading)
    {
        int damage = 0;
        for (int i = 0; i < Landings.Length; i++)
        {
            int at = Landings[i];
            bool final = i == Landings.Length - 1;
            float radius = final ? 3.7f : 3.15f;
            if (frame < at)
            {
                float u = InverseLerp(i == 0 ? 0 : Landings[i - 1], at, frame);
                root.position = Vector3.Lerp(i == 0 ? origin : landing[i - 1], landing[i], u);
                WarnLanding(landing[i], radius, u);
                break;
            }
            if (Cross(at))
            {
                root.position = landing[i];
                Impact(root.position, final ? "slam" : "land", final ? 1 : .78f);
                effects.Clash(root.position, final ? 2.25f : 1.4f, 12);
                if (final) origin = root.position;
                else SetLanding(i + 1);
            }
            // 마지막 착지에서 모션 재생 속도가 바뀌어도 전투 시간 기준으로 파면을 이동시킨다.
            float age = (Min(frame, 162) - at) / LeapFps + Max(0, frame - 162) / Fps;
            if (age < .13f) effects.WakePulse(landing[i], radius, 1 - age / .13f, radius);
            float wave = (age - .15f) * 14;
            float farX = 25 + Abs(landing[i].x), farZ = 25 + Abs(landing[i].z);
            float range = Sqrt(farX * farX + farZ * farZ);
            bool pulse = !final && i % 2 == 1 && wave >= 0 && wave <= range;
            if (pulse) effects.Wave(landing[i], wave, wave / range);
            int mask = 1 << (i + 3);
            if ((passed & mask) != 0) continue;
            float distance = Ground(player - landing[i]).magnitude;
            bool direct = Cross(at) && distance <= radius;
            if (!direct && (!pulse || distance > wave + .5f)) continue;
            passed |= mask;
            if (!evading && (direct || player.y < .4f))
                damage = Max(damage, RoundToInt(power * (direct ? final ? 23 : 16 : 10)));
        }
        return damage;
    }

    /// <summary>허리가 꺾인 채로 도약과 회전을 마친 뒤 완전히 멈춘 동안만 체력 피해를 받는다.</summary>
    int Collapse(float dt, bool evading)
    {
        last = frame;
        frame += dt * (frame < 162 ? LeapFps : Fps);
        if (posture == Posture.Down)
        {
            postureTime += dt;
            frame = Min(frame, 506);
            if (Transitioning || postureTime >= downTime)
            {
                posture = Posture.Rising;
                frame = 507;
                sound.Play("charge", .58f);
            }
        }
        rig.Sample(Fracture, frame);
        // 회전 중에도 앞서 시작한 충격파가 판 모서리까지 지나간다.
        int damage = posture == Posture.Falling ? Leap(evading) : 0;
        if (frame < 162) return damage;

        Place(frame);
        if (posture == Posture.Rising)
        {
            if (Cross(519)) sound.Play("rookLock");
            if (Cross(542)) Impact(root.position, "step", .56f);
            if (frame >= 565)
            {
                posture = Posture.Standing;
                waistDamage = 0;
                WaistFlash = .5f;
                if (Transitioning) Unfold();
                else
                {
                    Begin(Idle);
                    PoseBalance();
                    rest = delay + .5f;
                }
            }
            return 0;
        }
        if (posture == Posture.Down)
        {
            model.localPosition += recoil * (Sin(PI * flash) * flash);
            return 0;
        }

        // 마지막 착지점을 기준으로 성가퀴 끝까지 닿는 범위를 회전이 끝날 때까지 표시한다.
        if (frame < 379) effects.DangerCircle(origin, SpinRadius, InverseLerp(162, 217, frame));
        if (Cross(187)) sound.Play("charge");
        // 느리게 기울어지는 구간을 지나 성가퀴가 바닥을 쓸 때부터 회전마다 한 번씩 밀쳐 낸다.
        if (Cross(217) || Cross(253) || Cross(289) || Cross(321) || Cross(353))
        {
            passed &= ~7;
            sound.Play("sweep", .74f);
        }
        int spin = Roll(0, 217, 379, evading);
        if (spin > 0)
        {
            push = Vector3.Cross(Ground(player - root.position), Vector3.up).normalized;
            damage = Max(damage, spin);
        }
        if (Cross(379))
        {
            Impact(Ground(Head), "slam");
            effects.Clash(Ground(Heel), 1.7f);
            sound.Play("skid", .65f);
        }
        if (frame >= 401) OpenGuard();
        return damage;
    }

    void OpenGuard()
    {
        posture = Posture.Down;
        postureTime = 0;
        recoil = Vector3.zero;
        downTime = 3.8f + Max(0, Ground(player - LandingCenter).magnitude - 9) / Duel.MoveSpeed;
    }

    // 나란히 꺾인 두 발 쪽으로 넘어지고 대각선이면 마지막으로 지지를 잃은 쪽으로 꼬인다.
    void PlanFall()
    {
        Vector3 Corner(int i) => new(i % 2 == 0 ? -1 : 1, 0, i < 2 ? 1 : -1);
        var pair = Corner(balance.First) + Corner(balance.Second);
        fallDirection = (pair == Vector3.zero ? Corner(balance.Second) : pair).normalized;
        fallFacing = root.rotation * Quaternion.AngleAxis(Vector3.SignedAngle(Vector3.left, fallDirection, Vector3.up), Vector3.up);
        // 판 끝에서는 발을 거두며 굽을 안쪽으로 밀어 성가퀴가 떨어질 자리를 확보한다.
        fallStart = root.position;
        var tip = fallStart + root.rotation * fallDirection * 11;
        var safe = new Vector3(Clamp(tip.x, -23, 23), 0, Clamp(tip.z, -23, 23));
        fallEnd = fallStart + safe - tip;
    }

    /// <summary>다리가 접히면 옆구르기의 착지 자세에서 멈춘다. 멀리 굴러간 만큼 검으로 접근할 시간을 더 준다.</summary>
    void Topple(float dt)
    {
        postureTime += dt;
        if (posture == Posture.Down)
        {
            rig.Sample(SideRoll, Min(78, 62 + postureTime * Fps));
            model.localPosition = recoil * (Sin(PI * flash) * flash);
            if (postureTime < downTime) return;
            model.localPosition = Vector3.zero;
            posture = Posture.Rising;
            balance.Reset();
            rig.ClearBrokenFeet();
            postureTime = 0;
            sound.Play("charge", .65f);
            return;
        }

        const float tipTime = .48f;
        const float fold = .52f;
        bool falling = posture == Posture.Falling;
        if (falling)
        {
            const float buckle = .62f;
            if (postureTime < buckle)
            {
                root.position = Vector3.Lerp(fallStart, fallEnd, SmoothStep(0, 1, InverseLerp(.15f, buckle, postureTime)));
                rig.Buckle(balance.First, balance.Second, fallDirection, postureTime, out float impact);
                if (postureTime >= impact && postureTime - dt < impact)
                    Impact(Ground(rig.Part("Base").position + root.rotation * fallDirection * 2.7f), "heavy", .8f);
                return;
            }
            root.SetPositionAndRotation(fallEnd, fallFacing);
            rig.Sample(SideRoll, Lerp(42, 62, InverseLerp(buckle, 1, postureTime)));
            if (postureTime < 1) return;
            OpenGuard();
            Impact(Ground(Head), "slam");
            effects.Clash(Ground(Heel), 1.4f);
            return;
        }

        float t = fold + tipTime - postureTime;
        if (t <= 0)
        {
            posture = Posture.Standing;
            Begin(SpiderIdle);
            rest = delay + .45f;
            return;
        }

        if (t < fold) rig.Sample(RearUp, 178 * (1 - t / fold));
        else rig.Sample(SideRoll, Lerp(33, 62, (t - fold) / tipTime));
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

    enum Part { Body, Base, Waist, Head, FrontRight, FrontLeft, BackRight, BackLeft }

    /// <summary>검과 화살이 닿은 부위에서 허리 균열과 개별 다리의 유효타를 구분한다.</summary>
    bool Target(Vector3 eye, Vector3 direction, bool melee, out Vector3 point, out Part contact)
    {
        float extra = melee ? .89f : 0;
        float reach = melee ? 5.15f : direction.y < 0 ? Min(55, -eye.y / direction.y) : 55;
        float nearest = reach;
        bool found = false;
        var part = Part.Body;
        void Sphere(Vector3 center, float radius, Part zone = Part.Body)
        {
            Vector3 delta = center - eye;
            float depth = Vector3.Dot(direction, delta);
            float sq = (radius + extra) * (radius + extra) - delta.sqrMagnitude + depth * depth;
            if (depth < 0 || sq < 0) return;
            float d = Max(.02f, depth - Sqrt(sq));
            if (d >= nearest) return;
            found = true;
            nearest = d;
            part = zone;
        }

        void Cylinder(Vector3 center, Vector3 up, float radius, float half, Part zone, Vector3 side = default)
        {
            var ray = Vector3.ProjectOnPlane(direction, up);
            var delta = Vector3.ProjectOnPlane(center - eye, up);
            float depth = Vector3.Dot(delta, ray);
            radius += extra;
            float sq = depth * depth - ray.sqrMagnitude * (delta.sqrMagnitude - radius * radius);
            if (sq >= 0)
            {
                float near = ray.sqrMagnitude < .0001f ? 0 : (depth - Sqrt(sq)) / ray.sqrMagnitude;
                float height = Vector3.Dot(center - eye, up);
                float slope = Vector3.Dot(direction, up);
                half += extra * .45f;
                if (Abs(slope) > .001f) near = Max(near, (height - Sign(slope) * half) / slope);
                if (side != Vector3.zero)
                {
                    // 반쪽 원통의 절단면을 통과하는 광선은 목재 쪽 구간만 검사한다.
                    float offset = Vector3.Dot(center - eye, side) - extra;
                    float across = Vector3.Dot(direction, side);
                    if (across > .001f) near = Max(near, offset / across);
                    if (Max(.02f, near) * across < offset - .001f) return;
                }
                near = Max(.02f, near);
                // 머리 중심까지 올려 벤 경우 넓게 잡은 검의 판정이 바로 앞 허리에 먼저 닿아도 머리를 친다.
                bool overhead = melee && zone == Part.Head && part == Part.Waist &&
                    motion is not (Motion.Scatter or SplitCannon or AirBurst) &&
                    slope >= Vector3.Dot((center - eye).normalized, up) - .025f;
                if (near < (overhead ? reach : nearest) && Abs(height - near * slope) <= half + .001f &&
                    (delta - ray * near).sqrMagnitude <= radius * radius + .001f)
                {
                    found = true;
                    part = zone;
                    nearest = near;
                }
            }
        }

        if (ShowWaist && motion is SplitCannon or AirBurst)
        {
            var left = rig.Part("Crown.L");
            var right = rig.Part("Crown.R");
            Cylinder(left.position + left.up * (1.58f * Size), left.up, 1.85f, 1.34f, Part.Waist, left.right);
            Cylinder(right.position + right.up * (1.58f * Size), right.up, 1.85f, 1.34f, Part.Waist, -right.right);
        }
        else if (ShowWaist)
        {
            // 1인칭 근접 시 아래쪽 굽이 검의 궤적을 먼저 가리지 않도록 허리 전체를 받는다.
            Cylinder(WaistPoint, rig.Part("Crown").up, 1.85f, 1.34f, Part.Waist);
        }
        if (part != Part.Waist || motion == Motion.Scatter)
        {
            if (ShowWaist) Cylinder(Heel, rig.Part("Base").up, RollRadii[0], 1.25f, Part.Base);
            else Cylinder(Heel, rig.Part(Detached ? "HeelL" : "Base").up, 2.77f, 1.25f, Part.Base);
            if (!ShowWaist) Sphere(Detached ? Point("Hub") : (Heel + Head) * .5f, 1.94f);
        }
        if (motion is SplitCannon or AirBurst)
        {
            // 양쪽 외피 사이로 나온 포신도 반동으로 물러난 위치까지 맞힐 수 있다.
            Vector3 mount = Point("Siege"), muzzle = Point("Bore");
            for (int i = 0; i <= 4; i++) Sphere(Vector3.Lerp(mount, muzzle, i * .25f), 1.55f);
            foreach (string visor in Visors)
            {
                var half = rig.Part(visor);
                Cylinder(half.position + half.up * (2 * Size), half.up, 2.61f, 1.65f, Part.Head,
                    visor == "Visor.L" ? half.right : -half.right);
            }
        }
        else
        {
            if (ShowWaist)
            {
                var cap = rig.Part("Visor");
                Cylinder(cap.TransformPoint(Vector3.up * 2), cap.up, 2.61f, 1.65f, Part.Head);
            }
            else Sphere(Head, 2.43f);
            if (motion == CannonShot)
            {
                Sphere(Point("Turret"), 1.54f);
                Sphere(Point("Muzzle"), 1.06f);
            }
        }
        if (ShowLegs)
        {
            for (int i = 0; i < 4; i++)
            {
                if (!LegExposed(i)) continue;
                var foot = Point(Detached ? Legs[i] : Feet[i]);
                var ankle = Point(Detached ? Ankles[i] : Joints[i]);
                var knee = Point(Detached ? Knees[i] : KneeJoints[i]);
                var zone = (Part)((int)Part.FrontRight + i);
                for (int j = 0; j <= 5; j++) Sphere(Vector3.Lerp(foot, ankle, j / 5f), .88f, zone);
                for (int j = 1; j <= 7; j++) Sphere(Vector3.Lerp(ankle, knee, j / 7f), .74f, zone);
            }
        }
        point = eye + direction * (melee && Fallen ? nearest + .64f : nearest);
        contact = part;
        return found;
    }

    static readonly string[] Visors = { "Visor.L", "Visor.R" };
    static readonly string[] Joints = { "Ankle.FR", "Ankle.FL", "Ankle.BR", "Ankle.BL" };
    static readonly string[] Ankles = { "AnkleFR", "AnkleFL", "AnkleBR", "AnkleBL" };

    static readonly string[] Knees = { "KneeFR", "KneeFL", "KneeBR", "KneeBL" };
    static readonly string[] KneeJoints = { "Knee.FR", "Knee.FL", "Knee.BR", "Knee.BL" };

    void Block(Vector3 point)
    {
        effects.Clash(point, .32f, 4);
        sound.Play("chip", .32f);
    }

    void LightHit(Vector3 point, float intensity)
    {
        var axis = Head - Heel;
        float along = Vector3.Dot(point - Heel, axis) / Max(.01f, axis.sqrMagnitude);
        flashPart = along < .25f ? 0 : along > .75f ? 2 : 1;
        flash = 1;
        flashPower = intensity;
        rig.Flash(flashPart, intensity);
    }

    void Hurt(int damage, Vector3 point, bool heavy)
    {
        health = Max(Enraged ? 0 : MaxHealth / 2, health - damage);
        LightHit(point, heavy ? .75f : .53f);
        var away = Ground(point - player).normalized;
        recoil = model.parent.InverseTransformDirection(away) * (heavy ? .33f : .19f);
        effects.Clash(point, heavy ? 1.28f : .86f, heavy ? 35 : 22);
        sound.Play(heavy ? "heavy" : "hit");
    }

    public bool Strike(Vector3 eye, Vector3 forward, bool finisher, out bool heavy)
    {
        heavy = false;
        if (Transitioning || health == 0 || !Target(eye, forward, true, out var point, out var part)) return false;
        if (ShowWaist || ShowLegs)
        {
            if (!Stagger(part, finisher ? 1.5f : 1, point)) return false;
            heavy = Broken || finisher;
            return true;
        }
        if (!Fallen)
        {
            Block(point);
            return false;
        }
        heavy = finisher;
        Hurt(heavy ? 30 : 19, point, heavy);
        return true;
    }

    // 포와 연결 기둥도 일반 외피와 같은 반 칸으로 친다.
    static Part SurfacePart(Transform surface) => surface.name switch
    {
        "Base.L" or "Base.R" or "FootShell" or "Sleeve" or "Saddle" => Part.Base,
        "Crown.L" or "Crown.R" => Part.Waist,
        var name when name.StartsWith("Waist.", System.StringComparison.Ordinal) => Part.Waist,
        _ => Part.Head
    };

    /// <summary>발사 때 겨눈 부위의 이동을 반영하고 빈 경로에 뒤늦게 들어온 기물도 맞힌다.</summary>
    void AdvanceArrow(float dt)
    {
        arrowTime -= dt;
        if (arrowDamage == 0)
        {
            if (!ShowWaist) return;
            var (start, end) = effects.ArrowStep(dt);
            var delta = end - start;
            var surface = rig.ArrowHit(start, delta.normalized, delta.magnitude, out var point);
            if (!surface) return;
            effects.StopArrow();
            arrowTime = 0;
            BowImpact = Stagger(SurfacePart(surface), 1, point) ? .86f : 0;
            return;
        }
        if (arrowTime > 0) return;
        if (arrowAnchor) arrowPoint = arrowAnchor.TransformPoint(arrowPoint);
        if (arrowDamage < 0 && (ShowWaist || ShowLegs))
            BowImpact = Stagger(arrowPart, 1, arrowPoint) ? .86f : 0;
        else if (arrowDamage > 0 && Fallen)
        {
            Hurt(arrowDamage, arrowPoint, false);
            BowImpact = .82f;
        }
        else Block(arrowPoint);
    }

    public void Shoot(Vector3 eye, Vector3 direction, Vector3 tip, float pull)
    {
        if (Transitioning || health == 0) return;
        arrowAnchor = null;
        bool hit;
        if (!Enraged)
        {
            // 판의 반대쪽 모서리까지 검사하되 바닥을 지나간 화살은 맞지 않는다.
            float reach = direction.y < 0 ? Min(72, -eye.y / direction.y) : 72;
            arrowAnchor = rig.ArrowHit(eye, direction, reach, out arrowPoint);
            hit = arrowAnchor;
            if (hit) arrowPart = SurfacePart(arrowAnchor);
        }
        else hit = Target(eye, direction, false, out arrowPoint, out arrowPart);
        arrowTime = Clamp(Vector3.Distance(arrowPoint, eye) / Lerp(78, 120, pull), .04f, .24f);
        // 그로기 전에는 시위를 당긴 시간에 관계없이 한 발에 한 칸씩 깎는다.
        arrowDamage = !hit ? 0 : Fallen ? RoundToInt(Lerp(2, 12, pull * pull)) : -1;
        effects.Arrow(tip, arrowPoint, arrowTime, arrowAnchor);
        if (arrowAnchor) arrowPoint = arrowAnchor.InverseTransformPoint(arrowPoint);
        sound.Play("arrow");
    }

    public void Finish(float elapsed)
    {
        trails.Clear();
        HideWeapons();
    }
}
