using UnityEngine;
using static UnityEngine.Mathf;

// 2페이즈 분리 연출과 두 기체의 협공 순서를 관리한다.
internal sealed partial class OmegaChesstron
{
    enum PairMove { Pass, Intercept, Lance, Pincer, Relay, Fusion }
    enum Salvo { Cross, March, Scatter, Files, Rank, Broadside, Mortar, DoubleFan, Fork }

    const float KnightMax = 400, DrillMax = 600;
    const int DrillBody = 11, DrillCrown = 12;
    float knightHP, drillHP, drillFlash, drillDown;
    bool waitingDrill;
    public float KnightHealth => knightHP / KnightMax;
    public float DrillHealth => drillHP / DrillMax;
    public int PartDurability(int i) => (easy ? 3 : scale < 1 ? 4 : 5) + (i < 2 ? 0 : 1);
    public float PartIntegrity(int i) => integrity[i] / PartDurability(i);
    public float PartFlash(int i) => flashes[i];
    public Vector3 DrillPoint => pair.CoronetPoint;
    const float KneelTime = .43f, StandTime = .58f;
    float DrillRecovery => easy ? 5.4f : scale < 1 ? 4.35f : 3.9f;
    public bool DrillExposed => drillDown > StandTime && drillDown <= DrillRecovery - KneelTime;
    public float DrillOpening => Clamp01((drillDown - StandTime) / (DrillRecovery - StandTime - KneelTime));
    public Vector3 PartPoint(int i) => i < 2 ? pair.JetPoint(i)
        : Vector3.Lerp(pair.Drills[i - 2].position, pair.Points[i - 2].position, .54f);
    public bool PartVisible(int i) => split && Ready && (i < 2 ? knightHP > 0 : drillHP > 0)
        && (flashes[i] > 0 || PartLive(i));
    bool PartLive(int i) => split && Ready && integrity[i] > 0 &&
        (i < 2 ? knightHP > 0 && !RookDown : drillHP > 0 && drillDown <= 0 &&
            !(move == PairMove.Relay && i - 2 == loan && exchange > .05f));

    PairMove move;
    readonly PairMove[] strikes = { PairMove.Lance, PairMove.Pincer, PairMove.Relay };
    readonly Vector3[] targets = new Vector3[4], wings = new Vector3[4];
    float moveTime, previousTime, flightTime, rejoinLaunch, rejoinFire;
    float limpTime, initialRoll, initialPitch, exchange, collisionLift;
    float rookDown, takeoff;
    bool crashPassed, bracingDrill;
    bool volleyCancelled, soloVolley;
    public bool RookDown => rookDown > 0;
    const float CrashSettle = .22f, Restart = .55f, BraceRelease = .75f;
    float KnightOpening => DownTime - OmegaPair.LandingTime - CrashSettle;
    bool KnightExposed => rookDown <= KnightOpening && rookDown > Restart;
    Vector3 drillFrom, rookFrom, drillTo, rookTo, chargeEnd, chargeAxis, mergePoint, sweepCenter;
    Quaternion chargeFacing;
    Quaternion rookYaw;
    Quaternion drillFacing;
    int fusionCount, splitRound = 1;
    int sequence, wingSign = 1, loan, lead;
    bool drillHit, jointHit;
    bool JointImpact => move switch
    {
        PairMove.Pincer => soloVolley ? !easy : moveTime < 2.05f,
        PairMove.Relay => moveTime < Launch + .6f,
        _ => false
    };
    bool Charging => !waitingDrill && !bracingDrill && drillDown <= 0 && move != PairMove.Fusion && integrity[2 + lead] > 0 &&
        moveTime >= Launch && moveTime < Launch + .69f;
    float Launch => rejoinLaunch > 0 ? rejoinLaunch : move switch
    {
        PairMove.Intercept => easy ? 2.36f : 2.1f,
        PairMove.Relay => easy ? 1.9f : 1.54f,
        PairMove.Pincer => 1.32f,
        PairMove.Pass when easy => 1.3f,
        _ => 1.1f
    };
    float ChargeLock => Launch - (easy ? .68f : .49f);
    float Tempo => easy ? .88f : scale < 1 ? 1.13f : 1.22f;
    float AssemblyStart => easy ? 1.29f : 1.16f;
    const float DockDuration = 2.6f, UndockDuration = 2.13f;
    float DockTime => AssemblyStart + DockDuration;
    const float ReleaseTime = UndockDuration + .57f;
    // 분리를 유도할 때까지 사격은 반복하지만 결합부에 쌓인 충격은 유지한다.
    const float SalvoPeriod = 4.45f;
    int SalvoCount => easy ? 7 : scale < 1 ? 8 : 9;
    int SalvoIndex => Max(0, FloorToInt((moveTime - DockTime) / SalvoPeriod));
    float SalvoStart => DockTime + SalvoIndex * SalvoPeriod;
    Salvo JointAttack => (Salvo)((SalvoIndex % SalvoCount + (fusionCount - 1) * 4) % 9);
    float FusionFire => SalvoStart + (easy ? 1.48f : 1.24f);
    const int Coupling = 13;
    const float BreakRecoil = .36f;
    float undockStart, breakPower, breakFlash;
    int BreakLimit => easy ? 8 : scale < 1 ? 12 : 16;
    bool Releasing => breakPower >= BreakLimit;
    public bool ShowBreakGauge => move == PairMove.Fusion && !split;
    public bool Fused => ShowBreakGauge && !Releasing;
    public float BreakProgress => breakPower / BreakLimit;
    public float BreakFlash => breakFlash;
    float Duration => move switch
    {
        PairMove.Pass => easy ? 3.61f : 3.24f,
        PairMove.Intercept => easy ? 3.84f : 3.43f,
        PairMove.Lance => easy ? 3.63f : 3.46f,
        PairMove.Pincer => easy ? 3.08f : 2.89f,
        PairMove.Relay => easy ? 3.76f : 3.19f,
        _ => undockStart + ReleaseTime
    };
    static Vector3 Floor(Vector3 p) => new(p.x, 0, p.z);
    static float Ease(float from, float to, float t) => SmoothStep(0, 1, InverseLerp(from, to, t));
    bool Crossed(float t) => previousTime < t && moveTime >= t;

    void SetSplit(bool show)
    {
        split = show;
        body.root.gameObject.SetActive(!show);
        pair.Show(show);
        ClearEmbers();
        pair.ClearHeat();
    }

    /// <summary>비숍 드릴은 착지시키고 나이트가 탄 룩은 뒤로 선회시킨다.</summary>
    public void AdvancePhase(float dt, bool skip)
    {
        const float Release = 2.2f, Detached = 5.93f;
        float before = PhaseTime;
        float t = PhaseTime = skip ? PhaseDuration : Min(PhaseDuration, before + dt);
        float rise = Ease(0, .48f, t);
        if (before < .48f)
            anchor.SetPositionAndRotation(Vector3.Lerp(splitFrom.position, splitTo.position, rise),
                Quaternion.Slerp(splitFrom.rotation, splitTo.rotation, rise));
        bool At(float time) => !skip && before < time && t >= time;
        float ReleaseAt(float key) => Lerp(Detached, Release, key / OmegaPair.AssemblyLength);
        shake = 0;

        // 포를 들어 걸쇠를 풀고, 분리 중에도 같은 본에서 부품별 이탈 위치를 읽는다.
        float assembly = InverseLerp(Detached, Release, t);
        if (assembly > 0)
        {
            body.rig.Sample("Idle", t * Fps % body.length, true);
            var chest = body.rig.Bone("Thorax");
            float bow = Ease(.48f, 1.28f, t) - Ease(1.34f, Release, t);
            float clock = assembly * OmegaPair.AssemblyLength;
            float draw = Ease(.48f, 1.02f, clock) - Ease(1.58f, 2.29f, clock);
            chest.rotation = Quaternion.AngleAxis(11 * bow, anchor.right) * chest.rotation;
            for (int i = 0; i < 2; i++)
            {
                float latch = 1.37f + i * .24f;
                float lift = Ease(latch, latch + .57f, t) - Ease(2.95f, 3.57f, t);
                var gun = body.guns[i + 2];
                gun.rotation = Quaternion.AngleAxis(-24 * lift, anchor.right) * gun.rotation;
                if (draw > 0) LiftArm(i, .86f * draw, 7.58f, 8.24f, -.63f);
                if (At(latch)) sound.Play("latch");
            }
            Watch(body);
            if (rise < 1 && !SceneCut.StartInPhaseTwo) body.rig.BlendPose(rise);
            if (At(.69f)) sound.Play("roar", .82f);
            if (t < Release) return;
            if (At(ReleaseAt(OmegaPair.Helm))) sound.Play("clunk");
            for (int i = 0; i < 2; i++)
            {
                float delay = i * OmegaPair.Interval;
                if (At(ReleaseAt(OmegaPair.Battery + delay)))
                {
                    effects.Clash(body.guns[i + 2].position, .78f, 9);
                    sound.Play("clunk", .87f);
                }
                if (At(ReleaseAt(OmegaPair.Elbow + delay))) sound.Play("latch", .72f);
                if (At(ReleaseAt(OmegaPair.Waist + delay))) sound.Play("clunk", .65f);
            }
            if (At(ReleaseAt(OmegaPair.Thorax)))
            {
                effects.Clash(chest.position, 1.35f, 16);
                sound.Play("heavy");
            }
        }
        if (!split) SetSplit(true);
        pair.Rest();

        // 양팔 사이로 왕관이 내려오고 두 발이 차례로 바닥을 짚는다.
        float leave = Ease(5.19f, 6.08f, t);
        float fall = InverseLerp(5.68f, 6.08f, t);
        float height = 1.48f * Ease(5.12f, 5.68f, t) * (1 - fall * fall);
        float sink = Ease(6.08f, 6.31f, t) - Ease(6.31f, 6.98f, t);
        var ground = anchor.TransformPoint(-5.7f * leave, height, 4.1f * leave);
        pair.DrillRoot.SetPositionAndRotation(ground, anchor.rotation * Quaternion.Euler(0, 18 * leave, 0));
        pair.Step(.5f * PI, 1 - Ease(6.08f, 6.31f, t));
        float ready = 1 - Ease(6.36f, 7.65f, t);
        pair.Twist(-17 * ready, 8 * ready + 13 * sink, .52f * sink);
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1 : 1;
            var wrist = pair.DrillRoot.TransformPoint(3.36f * side, 2.42f - sink * .66f, .5f);
            var axis = pair.DrillRoot.TransformDirection(side * .7f, .09f - sink * .32f, 1);
            pair.Drill(i, wrist, axis, ready, side * 4 * Ease(5.64f, 7.56f, t));
        }

        // 뒤로 빠진 룩이 추진력을 얻어 크게 선회한 뒤 첫 포격의 출발점에서 제동한다.
        float pull = Ease(4.35f, 6.57f, t);
        float climb = Ease(6.34f, 7.98f, t);
        float turn = Ease(7.31f, 8.57f, t);
        float dive = Ease(8.07f, 9.47f, t);
        float brake = Ease(9.38f, PhaseDuration, t);
        var p = anchor.TransformPoint(3.3f * pull + 9.4f * climb - 7.6f * dive + .8f * brake,
            2.3f - 1.06f * pull + 3.7f * climb - 4.18f * dive + 1.04f * brake,
            -3.7f * pull - 4.5f * climb + 2.6f * turn + 7.6f * dive - 3 * brake);
        float bank = -14 * pull - 9 * climb + 44 * turn - 38 * dive + 17 * brake;
        float yaw = 26 * climb - 40 * turn;
        float power = .46f * Ease(5.63f, 5.93f, t) + .54f * Ease(6.48f, 6.67f, t);
        power += .93f * (Ease(6.48f, 6.73f, t) - Ease(6.79f, 7.79f, t)) + .64f * (dive - brake);
        pair.Fly(p, anchor.rotation * Quaternion.Euler(0, yaw, 0), bank, 16 * (turn - dive), power);
        pair.Look(player);
        for (int i = 0; i < 4; i++)
            pair.Aim(i, player + Vector3.up * 1.2f, .56f * Ease(8.31f, 9.48f, t), 0, 0);
        if (assembly > 0) pair.Assemble(anchor, body.rig, body.guns, body.tips, assembly);

        if (At(6.08f) || At(6.31f))
        {
            sound.Play(At(6.08f) ? "land" : "slam");
            effects.Sparks(pair.Feet[At(6.08f) ? 1 : 0].position, true);
        }
        if (At(6.49f)) sound.Play("surge");
        if (At(8.1f)) sound.Play("charge");
        if (At(9.48f))
        {
            sound.Play("rammer");
            foreach (var tip in pair.Tips) effects.Clash(tip.position, .73f, 8);
        }
        Transitioning = t < PhaseDuration;
        if (!Transitioning) StartMove(PairMove.Pass);
    }

    void StartMove(PairMove next)
    {
        move = next;
        waitingDrill = drillDown > 0;
        soloVolley = waitingDrill || drillHP <= 0;
        previousTime = moveTime = takeoff = exchange = rejoinLaunch = rejoinFire = 0;
        volleyCancelled = RookDown || knightHP <= 0;
        drillHit = jointHit = false;
        drillFrom = pair.DrillRoot.position;
        CaptureFlight();
        Vector3 away = (Floor(rookFrom) - player).normalized;
        if (away.sqrMagnitude < .01f) away = -anchor.forward;
        Vector3 side = Vector3.Cross(Vector3.up, away) * wingSign;
        var left = Bound(player + away * 20 + side * 12, 17.5f);
        var right = Bound(player + away * 20 - side * 12, 17.5f);
        rookTo = (left - rookFrom).sqrMagnitude > (right - rookFrom).sqrMagnitude ? left : right;
        if (DamagedJet) rookTo = Vector3.Lerp(Floor(rookFrom), rookTo, .56f);
        if ((rookTo - player).sqrMagnitude < 144)
            rookTo = Bound(-player * .55f + side * 9, 17);
        wingSign *= -1;
        loan = wingSign > 0 ? 0 : 1;
        lead = next == PairMove.Relay ? 1 - loan : wingSign > 0 ? 1 : 0;
        if (integrity[lead + 2] <= 0) lead = 1 - lead;
        if (move == PairMove.Fusion)
        {
            undockStart = float.PositiveInfinity;
            breakPower = breakFlash = 0;
            mergePoint = Bound(player + away * 18, 13);
            if (Vector3.Distance(mergePoint, player) < 12) mergePoint = Bound(player - away * 18, 13);
            if (Vector3.Distance(mergePoint, player) < 12) mergePoint = -player.normalized * 11;
            fusionCount++;
            // 루트 피벗과 선회 중심은 서로 다르므로 실제 루트 위치를 보존한다.
            drillFacing = pair.DrillRoot.rotation;
            var oldRook = pair.Rook.position;
            var r = pair.Rook.rotation;
            anchor.position = mergePoint;
            Face(anchor, player, 180);
            pair.DrillRoot.SetPositionAndRotation(drillFrom, drillFacing);
            pair.Rook.SetPositionAndRotation(oldRook, r);
            sound.Play("roar");
        }
        else if (drillHP > 0 || !RookDown) sound.Play(move == PairMove.Pass ? "surge" : "windup", .78f);
    }

    int Pair(float dt, Vector3 feet, bool evading)
    {
        if (bracingDrill)
        {
            float age = DownTime - rookDown;
            pair.Brace(Ease(0, .37f, age), Ease(0, .58f, age) - Ease(OmegaPair.LandingTime + .19f, OmegaPair.LandingTime + BraceRelease, age));
            exchange = MoveTowards(exchange, 0, dt * 2.5f);
            if (exchange > 0) pair.Exchange(loan, loan, exchange);
            pair.Look(player);
            return 0;
        }
        if (drillDown > 0)
            pair.Kneel(Ease(0, KneelTime, DrillRecovery - drillDown), Ease(0, StandTime, drillDown));
        if (drillFlash > 0 && drillHP > 0)
        {
            drillFlash = Max(0, drillFlash - dt);
            pair.FlashDrill(.55f * drillFlash / .16f);
        }
        if ((drillHP <= 0 || waitingDrill) && (RookDown || knightHP <= 0))
        {
            pair.Look(player);
            return 0;
        }
        previousTime = moveTime;
        moveTime += dt * Tempo;
        flightTime += dt;
        float t = moveTime;
        float duration = Duration;
        if (waitingDrill || volleyCancelled || integrity[2 + loan] <= 0)
            exchange = MoveTowards(exchange, 0, dt * 2.5f);
        int damage = 0;
        if (move == PairMove.Fusion) Fusion();
        else
        {
            if (knightHP > 0 && !RookDown) FlyPast(duration);
            if (drillHP > 0 && !waitingDrill) damage = Assault(feet, evading);
            if (!volleyCancelled) CoverFire();
            if (knightHP > 0) pair.Look(player);
            if (exchange > 0) pair.Exchange(loan, loan, exchange);
        }
        if (t >= duration) NextPairMove();
        return damage;
    }

    // 룩이 착지해 있는 동안에는 합체나 부품 교환 차례를 소비하지 않는다.
    void NextPairMove()
    {
        if (drillHP <= 0 || drillDown > 0) StartMove(move == PairMove.Pass ? PairMove.Pincer : PairMove.Pass);
        else if (RookDown || knightHP <= 0)
        {
            // 직전이 회전 베기라면 단발 찌르기로 바꾼다. 미리 쓴 회전 베기는 이륙 직후 반복하지 않는다.
            var solo = move == PairMove.Lance ? PairMove.Pass : PairMove.Lance;
            if (solo == PairMove.Lance && sequence < strikes.Length && strikes[sequence] == solo) sequence++;
            StartMove(solo);
        }
        else if (move == PairMove.Fusion || sequence == strikes.Length && splitRound < (fusionCount == 0 ? 2 : 3))
        {
            // 첫 합체 전에는 두 번, 직접 분리한 뒤에는 세 번 협공을 돌린다.
            splitRound = move == PairMove.Fusion ? 1 : splitRound + 1;
            sequence = 0;
            for (int i = 0; i < strikes.Length - 1; i++)
            {
                int j = Random.Range(i, strikes.Length);
                (strikes[i], strikes[j]) = (strikes[j], strikes[i]);
            }
            StartMove(splitRound == 2 ? PairMove.Intercept : PairMove.Pass);
        }
        else if (sequence == strikes.Length && (soloVolley || volleyCancelled || rejoinFire > 0))
            StartMove(PairMove.Intercept);
        else StartMove(sequence < strikes.Length ? strikes[sequence++] : PairMove.Fusion);
    }
}
