using UnityEngine;
using static UnityEngine.Mathf;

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

    /// <summary>활과 검이 움직이는 지상 기체의 동일한 부위를 판정하도록 한다.</summary>
    void DrillTargets(System.Action<int, Vector3, float, Transform> test)
    {
        if (DrillExposed)
        {
            test(DrillCrown, DrillPoint, 1.27f, pair.Coronet);
            test(DrillBody, pair.ChestPoint, 1.46f, pair.Chest);
        }
        for (int i = 0; i < 2; i++)
        {
            var foot = pair.Feet[i];
            if (DrillExposed) test(DrillBody, foot.position + Vector3.up, 1.17f, foot);
            if (!PartLive(i + 2)) continue;
            var arm = pair.Drills[i];
            var tip = pair.Points[i].position;
            test(9 + i, Vector3.Lerp(arm.position, tip, .18f), 1.14f, arm);
            test(9 + i, PartPoint(2 + i), 1.13f, arm);
            test(9 + i, Vector3.Lerp(arm.position, tip, .86f), .69f, arm);
        }
    }

    // 한 기체의 재시동이 반대 기체의 파손 상태를 복구하지 않도록 한다.
    void RepairParts(int first)
    {
        for (int i = first; i < first + 2; i++)
        {
            integrity[i] = PartDurability(i);
            flashes[i] = 0;
            if (i < 2) pair.SetJet(i, true);
            else pair.SetDrill(i - 2, true);
            UpdateWear(i);
        }
    }

    bool HitPart(int i, float power, Vector3 point)
    {
        integrity[i] = Max(0, integrity[i] - power);
        flashes[i] = 1;
        UpdateWear(i);
        if (integrity[i] > 0)
        {
            effects.Sparks(point, false);
            sound.Play("chip");
            return false;
        }

        effects.BreakPawn(PartPoint(i), 1.22f);
        effects.Clash(point, 1.46f);
        sound.Play("break");
        shake = Max(.53f, shake);
        if (i < 2)
        {
            pair.SetJet(i, false);
            limpTime = 0;
            if (integrity[1 - i] <= 0) DropRook();
            else
            {
                CaptureFlight();
                rookTo = Vector3.Lerp(Floor(rookFrom), rookTo, .42f);
            }
        }
        else
        {
            pair.SetDrill(i - 2, false);
            if (integrity[i ^ 1] <= 0)
            {
                bracingDrill = false;
                pair.BeginKneel();
                drillDown = DrillRecovery;
                waitingDrill = true;
                sound.Play("stagger");
            }
        }
        return true;
    }

    void UpdateDrillFall(float dt)
    {
        float before = drillDown;
        drillDown = Max(0, drillDown - dt);
        if (before > DrillRecovery - KneelTime && drillDown <= DrillRecovery - KneelTime)
        {
            effects.Sparks(Floor(DrillPoint), true);
            sound.Play("land");
            shake = .62f;
        }
        if (drillDown > 0) return;
        RepairParts(2);
        if (RookDown && DownTime - rookDown < OmegaPair.LandingTime + BraceRelease)
        {
            // 추락 도중 드릴이 먼저 복구돼도 충격파와 돌진을 겹치지 않는다.
            waitingDrill = false;
            bracingDrill = true;
            pair.BeginKneel();
        }
        else if (knightHP <= 0 || RookDown) StartMove(PairMove.Lance);
        else if (Duration - moveTime >= 2.32f)
        {
            // 단독 포격에 합류할 때도 새 조준과 돌진, 착지까지 전부 보여 준다.
            waitingDrill = false;
            drillFrom = pair.DrillRoot.position;
            rejoinLaunch = moveTime + 1.1f;
        }
    }

    /// <summary>맞은 기체의 체력만 줄이고 먼저 파괴된 기체를 전투에서 제외한다.</summary>
    void DamageUnit(bool air, float amount, Vector3 contact, bool heavy)
    {
        if (air)
        {
            CrownDamage = RoundToInt(Min(amount, knightHP));
            CrownStun = CrownStunDuration;
            knightHP = Max(0, knightHP - amount);
        }
        else
        {
            drillHP = Max(0, drillHP - amount);
            drillFlash = .16f;
            pair.FlashDrill(.55f);
        }
        if (heavy) effects.Clash(contact);
        else effects.Sparks(contact, false);
        if ((air ? knightHP : drillHP) > 0)
        {
            sound.Play(heavy ? "heavy" : "hit");
            return;
        }

        sound.Play("break");
        shake = 1;
        var center = air ? pair.BeltPoint : pair.ChestPoint;
        effects.BreakPawn(center, air ? 2.7f : 1.9f);
        shrapnel.Burst(center, false, true);
        bool interrupted = bracingDrill;
        if (air)
        {
            rookDown = 0;
            bracingDrill = false;
            volleyCancelled = true;
            pair.ClearHeat();
        }
        else
        {
            drillDown = 0;
            pair.FlashDrill(0);
        }

        // 마지막 기체는 승리 카메라에서 기물별로 흩어진다.
        if (Health <= 0) return;
        pair.BreakApart(air);
        if (!air && move is not (PairMove.Pass or PairMove.Pincer)) StartMove(PairMove.Pass);
        if (air && (interrupted || waitingDrill || move is PairMove.Relay or PairMove.Pincer)) StartMove(PairMove.Lance);
    }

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

    /// <summary>마지막 추진기가 꺼지면 포격을 끊고 드릴 기체가 착지 충격에 대비한다.</summary>
    void DropRook()
    {
        volleyCancelled = true;
        rookDown = DownTime;
        crashPassed = false;
        bracingDrill = drillHP > 0 && !waitingDrill;
        if (bracingDrill) pair.BeginKneel();
        pair.ClearHeat();
        pair.BeginFall(drillHP > 0 ? pair.DrillRoot.position : null);
        sound.Play("stagger");
    }

    /// <summary>추락 지점을 미리 고정하고 착지 후 충격파가 플레이어를 지나는 순간 한 번만 판정한다.</summary>
    int UpdateRookFall(float dt, Vector3 feet, bool evading)
    {
        const float inner = 4.5f, reach = 37, travel = 1.15f;
        float previous = DownTime - rookDown - OmegaPair.LandingTime;
        rookDown = Max(0, rookDown - dt);
        pair.Fall(DownTime - rookDown, rookDown);
        float after = DownTime - rookDown - OmegaPair.LandingTime;
        Vector3 center = pair.CrashPoint;
        float distance = Vector3.Distance(center, player);
        if (after < 0)
        {
            float load = 1 + after / OmegaPair.LandingTime;
            effects.Circle(center, inner, load);
            ArmCue = (pair.BeltPoint, load);
            if (previous < -.36f && after >= -.36f) sound.Play("sweep");
        }
        if (previous < 0 && after >= 0)
        {
            shake = 1.26f;
            sound.Play("slam");
            effects.WakeBurst(center + Vector3.up * .65f);
            shrapnel.Land(center, inner, reach, travel, after);
        }
        int damage = 0;
        if (after >= 0 && previous < travel)
        {
            float front = Lerp(inner, reach, after / travel);
            effects.Surge(center, front, InverseLerp(travel - .21f, travel, after));
            if (!crashPassed && distance <= front)
            {
                crashPassed = true;
                if (!evading && (distance <= inner || feet.y < .62f)) damage = 34;
            }
        }
        float arrival = travel * InverseLerp(inner, reach, distance) - after;
        if (!crashPassed && distance <= reach && arrival > 0) Warn(arrival);
        if (bracingDrill && after >= BraceRelease)
        {
            bracingDrill = false;
            StartMove(PairMove.Lance);
        }
        if (RookDown) return damage;
        RepairParts(0);

        // 지상 기체가 없으면 이륙 직후부터 새 포격을 준비한다.
        if (drillHP <= 0 || waitingDrill)
        {
            StartMove(PairMove.Pass);
            return damage;
        }
        CaptureFlight();
        if (Duration - moveTime >= 1.54f)
        {
            volleyCancelled = false;
            rejoinFire = moveTime + .9f;
        }
        return damage;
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

    bool DamagedJet => !pair.JetActive(0) || !pair.JetActive(1);

    void CaptureFlight()
    {
        takeoff = moveTime;
        rookFrom = pair.FlightPoint;
        rookYaw = Quaternion.LookRotation(Vector3.Cross(pair.Rook.right, Vector3.up));
        initialRoll = Asin(Clamp(pair.Rook.right.y, -1, 1)) * Rad2Deg;
        initialPitch = Atan2(-pair.Rook.forward.y, pair.Rook.up.y) * Rad2Deg;
        collisionLift = 0;
    }

    /// <summary>출발과 제동에 맞춰 추력 방향을 바꾸고 추진기 하나를 잃으면 고장 난 쪽으로 기체가 떨어진다.</summary>
    void FlyPast(float duration)
    {
        float t = moveTime - takeoff;
        float dt = (moveTime - previousTime) / Tempo;
        float u = Clamp01(t / Max(.98f, duration - takeoff));
        float coast = Ease(.04f, .94f, u);
        float lift = Ease(0, .21f, u) - Ease(.57f, .97f, u);
        float accel = Ease(0, .12f, u) - Ease(.24f, .5f, u) - Ease(.53f, .78f, u) + Ease(.81f, 1, u);
        var end = rookTo + Vector3.up * (DamagedJet ? 1.1f : 2.05f);
        Vector3 p = Vector3.Lerp(rookFrom, end, coast);
        float bank = Ease(0, .34f, t);
        p.y += (move == PairMove.Pass ? 2.28f : 1.26f) * lift + .13f * Sin(flightTime * 6) * bank;
        var toward = player - Floor(p);
        var look = toward.sqrMagnitude > .01f ? Quaternion.LookRotation(toward) : anchor.rotation;
        rookYaw = Quaternion.RotateTowards(rookYaw, look, (DamagedJet ? 82 : 138) * dt);
        var thrust = Quaternion.Inverse(rookYaw) * (rookTo - Floor(rookFrom)).normalized * accel;
        float roll = -23 * thrust.x;
        float pitch = 6 * lift + 15 * thrust.z;
        float power = 1 + .58f * Max(accel, 0) + .36f * Abs(thrust.x) - .38f * Ease(.49f, .72f, u) + .52f * Ease(.76f, .9f, u);

        if (DamagedJet)
        {
            limpTime += dt;
            float side = pair.JetActive(0) ? -1 : 1;
            float slam = Ease(0, .23f, limpTime) - Ease(.35f, .85f, limpTime);
            // 남은 한쪽이 재점화할 때마다 치솟았다가 추력을 잃고 가라앉는다.
            float beat = Repeat(limpTime - .36f, 1.18f);
            float kick = Ease(0, .12f, beat) - Ease(.19f, .39f, beat);
            float hop = Ease(0, .44f, beat) - Pow(InverseLerp(.44f, 1.18f, beat), 2);
            float active = Ease(.34f, .64f, limpTime);
            p.y -= 1.83f * slam;
            p.y += active * bank * (1.38f * hop - .53f);
            p += rookYaw * Vector3.left * side * (1.34f * slam + .79f * active * bank * (1 - hop));
            roll = side * (19 + 19 * slam + active * (10 - 21 * hop + 4 * Sin(beat * 16))) + roll * .22f;
            pitch = 14 * slam + active * (9 - 16 * hop);
            power = .82f + .43f * slam + active * (1.05f * kick - .28f * hop);
            thrust.x = -side * .82f;
        }
        // 지상 왕관 바로 위로 가로지를 때는 낮은 쪽 노즐도 머리 위를 통과한다.
        float gap = Vector3.Distance(Floor(p), pair.DrillRoot.position);
        float reserve = drillHP > 0 ? Ease(11, 5, gap) * Max(0, 5.75f - p.y) : 0;
        collisionLift = MoveTowards(collisionLift, reserve, dt * (reserve > collisionLift ? 11 : 4));
        p.y = Max(.76f, p.y + collisionLift);
        pair.Fly(p, rookYaw, Lerp(initialRoll, roll, bank), Lerp(initialPitch, pitch, bank), power, thrust.x);
        for (int i = 0; i < 4; i++) pair.Aim(i, player + Vector3.up * 1.2f, .56f, 0, 0);
    }

    /// <summary>지상 기체가 도중에 쓰러져도 이미 준비한 포격은 끝까지 이어 간다.</summary>
    void CoverFire()
    {
        if (rejoinFire > 0)
        {
            RoundShot(loan, rejoinFire, easy ? 2.8f : 3.3f, 0, .56f);
            return;
        }
        switch (move)
        {
            case PairMove.Pass:
                Battery();
                break;
            case PairMove.Intercept:
                // 첫 가로 포격이 떨어진 뒤에 돌진 방향을 고정하고 착지 뒤 퇴로를 다시 겨눈다.
                RoundShot(2, .87f, easy ? 3.1f : 3.64f, 0, .59f, true);
                RoundShot(loan, easy ? 3.06f : 2.73f, easy ? 3.1f : 3.56f, 0, .56f);
                break;
            case PairMove.Lance:
                RoundShot(loan, 1.43f, easy ? 2.75f : 3.32f, 0, .57f);
                break;
            case PairMove.Relay:
                // 한쪽 포를 빌려주고 남은 포로 찌르기와 동시에 맞춘다.
                RoundShot(1 - loan, Launch - .22f, easy ? 2.75f : 3.24f, 0, .56f);
                RoundShot(2, easy ? 2.98f : 2.43f, easy ? 3.8f : 4.9f, 0, .64f);
                break;
            case PairMove.Pincer when soloVolley:
                SoloSalvo();
                break;
            case PairMove.Pincer:
                // 돌진 양옆을 막은 뒤 비워 둔 중앙까지 다시 조준한다.
                RoundShot(2, 1.23f, easy ? 4.05f : 4.36f, -6.68f, .68f, !easy);
                RoundShot(3, 1.23f, easy ? 4.05f : 4.36f, 6.68f, .68f, !easy);
                RoundShot(loan, easy ? 2.38f : 2.16f, easy ? 2.84f : 3.3f, 0, .56f);
                break;
        }
    }

    // 단독 비행 중에는 양옆을 봉쇄한 뒤 열린 가운데를 보조포로 노린다.
    void SoloSalvo()
    {
        RoundShot(2, .94f, easy ? 3.45f : 4.24f, -6.4f, .63f, true);
        RoundShot(3, .94f, easy ? 3.45f : 4.24f, 6.4f, .63f, true);
        RoundShot(0, easy ? 2.12f : 1.96f, easy ? 3.12f : 4.02f, 0, .56f);
        if (!easy) RoundShot(1, 2.26f, 3.27f, 0, .58f);
    }

    // 첫 보조포와 드릴은 같은 타이밍을 겨냥하므로 한 번의 회피로 벗어날 수 있다.
    void Battery()
    {
        RoundShot(0, easy ? 1.04f : .84f, easy ? 2.75f : 3.25f, 0, .56f);
        RoundShot(1, easy ? 1.41f : 1.18f, easy ? 2.75f : 3.25f, 0, .56f);
        RoundShot(2, easy ? 2.05f : 1.77f, easy ? 3.6f : 4.4f, 0, .68f, true);
        RoundShot(3, easy ? 2.78f : 2.47f, easy ? 3.6f : 4.4f, 0, .68f, true);
    }

    /// <summary>발사 직전에 고정한 위치와 폭을 바닥 표시와 탄착 판정이 공유한다.</summary>
    void RoundShot(int i, float fire, float radius, float side, float flight, bool row = false)
    {
        float t = moveTime;
        if (volleyCancelled || t < fire - .85f || previousTime > fire + .35f) return;
        bool sync = move == PairMove.Pincer && !soloVolley && i >= 2 || move == PairMove.Relay && i < 2;
        float latch = sync ? ChargeLock : fire - (easy ? .42f : .29f);
        if (previousTime < latch)
        {
            Vector3 forward = (player - (Fused ? anchor.position : Floor(pair.Rook.position))).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            if (move == PairMove.Pincer && !soloVolley) right = Vector3.Cross(Vector3.up, chargeAxis);
            Vector3 aim = player + right * side;
            Vector3 line = right;
            if (!easy)
            {
                // 위치가 고정되기 전까지 앞선 발에 반응한 진행 방향을 읽는다.
                if ((move == PairMove.Pass && i == 1) || (move == PairMove.Relay && i == 2))
                    aim = Court.ClampPlayer(player + velocity * (.54f / Tempo));
                if (move == PairMove.Pass && i == 3) line = forward;
                if (move == PairMove.Pincer) line = soloVolley ? forward : chargeAxis;
            }
            targets[i] = aim;
            wings[i] = row ? line * 13 : Vector3.zero;
        }
        var mark = targets[i];
        var wing = wings[i];
        float heat = Ease(fire - .85f, latch, t);
        float recover = Ease(fire, fire + .35f, t);
        float arc = i >= 2 ? 2.15f : .35f;
        if (Fused) JointAim(i, mark + Vector3.up * (4 * arc), fire, line: row);
        else pair.Aim(i, mark + Vector3.up * (4 * arc), heat * (1 - recover),
            t < fire ? heat : 0, Ease(fire, fire + .06f, t) * (1 - recover));
        if (previousTime >= fire) return;
        // 협공 중 동시에 잠기는 두 주포의 장전음은 한 번만 낸다.
        if (Crossed(latch) && !(move == PairMove.Pincer && i == 3)) sound.Play("rammer", .62f);
        var tip = Fused ? body.tips[i].position : pair.Tips[i].position;
        float travel = flight / Tempo;
        if (t < fire)
        {
            float progress = .38f * InverseLerp(latch, fire, t);
            if (row) effects.Lane(mark - wing, mark + wing, radius, progress, t < latch);
            else effects.Circle(mark, radius, progress, t < latch);
            if (!Fused) WarnMuzzle(tip, fire, .85f);
            if (t >= latch && OmegaShells.ImpactDistance(player - mark, wing) <= radius) Warn((fire - t) / Tempo + travel);
            return;
        }
        float delay = (fire - previousTime) / Tempo;
        var impact = i % 2 == 0 ? blast : sideBlast;
        if (row) shells.FireLine(tip, mark, wing, travel, radius, arc, impact, delay);
        else shells.Fire(tip, mark, travel, radius, i < 2 ? 18 : 28, arc, i >= 2 ? impact : null, delay);
    }

    /// <summary>드릴의 직선 찌르기와 회전 베기, 룩이 퇴로를 막는 협공과 반동 돌진을 구동한다.</summary>
    int Assault(Vector3 feet, bool evading)
    {
        float t = moveTime;
        bool relay = move == PairMove.Relay;
        float launch = Launch;
        float latch = ChargeLock;
        float finish = launch + (relay ? .38f : .49f);
        float ready = Ease(launch - .97f, launch - .2f, t);
        float drive = Ease(launch, finish, t);
        float relax = Ease(finish + .08f, finish + .6f, t);
        float stance = ready - relax;
        var ground = pair.DrillRoot;
        if (previousTime < latch)
        {
            Vector3 to = player - drillFrom;
            chargeAxis = to.sqrMagnitude > .01f ? to.normalized : ground.forward;
            chargeFacing = Quaternion.LookRotation(chargeAxis);
            chargeEnd = Bound(drillFrom + chargeAxis * Clamp(to.magnitude - 4.1f, 0, relay ? 33 : 27), 20);
        }
        if (t < launch) Face(ground, drillFrom + chargeAxis, 210 * (t - previousTime));
        else if (t < finish) ground.rotation = chargeFacing;
        else Face(ground, player, 115 * (t - previousTime));
        var start = Bound(drillFrom - chargeAxis * (1.28f * ready), 20);
        var position = Vector3.Lerp(start, chargeEnd, drive);
        float chase = 0;
        if (!easy && move == PairMove.Lance && t >= finish)
        {
            // 돌진을 피한 쪽으로 한 발 더 디딘다. 비숍이 낮아지기 전에 회전 중심을 확정한다.
            if (previousTime < finish)
            {
                float distance = Max(0, Vector3.Distance(player, chargeEnd) - 3.2f);
                sweepCenter = Bound(Vector3.MoveTowards(chargeEnd, player, Min(4.75f, distance)), 20);
            }
            chase = Ease(finish, 2.1f, t);
            position = Vector3.Lerp(chargeEnd, sweepCenter, chase);
        }
        float recoverAt = move == PairMove.Lance ? 3.09f : finish + (easy ? .5f : .17f);
        // 플레이어 옆으로 짧게 딛고 다음 찌르기를 준비한다.
        if (previousTime < recoverAt)
        {
            var away = (position - player).normalized;
            if (away.sqrMagnitude < .01f) away = -chargeAxis;
            drillTo = Bound(player + away * 5.6f + Vector3.Cross(Vector3.up, away) * (wingSign * 2.2f), 20);
        }
        float retreat = Ease(recoverAt, Duration - .04f, t);
        ground.position = Vector3.Lerp(position, drillTo, retreat);
        pair.Step((drive + retreat) * 4 * PI + chase * 2 * PI,
            Sin(PI * drive) + Sin(PI * retreat) + Sin(PI * chase));
        int damage = 0;
        float side = lead == 0 ? -1 : 1;
        float thrust = Ease(launch - .14f, launch + .09f, t);
        float low = move == PairMove.Lance ? Ease(1.86f, 2.48f, t) - Ease(3.12f, Duration - .02f, t) : 0;
        float spin = move == PairMove.Lance ? Ease(2.58f, 3.14f, t) : 0;
        pair.Twist(360 * spin + side * (29 - thrust * 49) * stance, stance * (thrust * 28 - 8), .46f * stance + .64f * low);
        var elbow = ground.TransformPoint(side * (2.84f - thrust * 1.72f), 2.45f - thrust * .93f, -.84f + 2.95f * thrust);
        var direction = chargeAxis - ground.right * (side * .2f * thrust);
        pair.Drill(lead, elbow, direction, stance, side * 8 * Ease(launch - .88f, finish + .34f, t));
        var tip = pair.Points[lead].position;
        if (relay && !volleyCancelled && lead != loan && integrity[2 + loan] > 0)
        {
            float returnAt = easy ? 3.51f : 2.99f;
            exchange = Ease(.08f, .87f, t) - Ease(returnAt - .77f, returnAt, t);
            if (Crossed(.87f) || Crossed(returnAt))
            {
                effects.Clash(pair.Guns[loan].position, 1.15f);
                sound.Play("rammer");
            }
            if (Crossed(launch))
            {
                var muzzle = pair.Drills[loan].position - ground.forward * 2.8f;
                effects.Clash(muzzle, 2.4f, 18);
                sound.Play("heavy");
                shake = .56f;
            }
        }
        bool armed = integrity[lead + 2] > 0;
        float width = (relay ? 2.05f : 1.77f) + (easy ? .1f : .36f);
        var a = start + chargeAxis * 1.3f;
        var b = chargeEnd + chargeAxis * 6;
        if (armed && t < launch)
        {
            if (Crossed(latch)) sound.Play("charge");
            float warn = InverseLerp(launch - .93f, launch, t);
            if (warn > 0)
            {
                effects.Lane(a, b, width, warn, t < latch);
                effects.Glint(tip, warn);
                ArmCue = (tip, warn);
                if (SegmentDistance(player, a, b) < width)
                    Warn((launch - t + .28f) / Tempo);
            }
        }
        if (armed && Crossed(launch)) sound.Play("surge");
        if (armed && t >= launch && previousTime < finish && !drillHit)
        {
            float old = Ease(launch, finish, previousTime);
            Vector3 from = Vector3.Lerp(start, chargeEnd, old) + chargeAxis * 1.3f;
            if (SegmentDistance(player, from, Floor(tip)) <= width)
            {
                drillHit = true;
                if (!evading) damage = relay ? 38 : 30;
            }
        }
        if (armed && Crossed(finish))
        {
            effects.Sparks(Floor(tip), true);
            sound.Play("land");
            shake = .44f;
        }
        if (move == PairMove.Lance && t > finish)
        {
            var axis = Quaternion.AngleAxis(360 * spin, Vector3.up) * ground.right;
            for (int i = 0; i < 2; i++)
            {
                var d = i == 0 ? -axis : axis;
                pair.Drill(i, ground.position + d * 2.78f + Vector3.up * 1.03f,
                    d - Vector3.up * .10f, low, 5 * spin);
            }
            const float radius = 7.55f;
            if (t >= 2.05f && t < 2.85f)
            {
                effects.Circle(ground.position, radius, InverseLerp(2.05f, 2.85f, t));
                if (Vector3.Distance(ground.position, player) <= radius) Warn((2.85f - t) / Tempo);
            }
            if (Crossed(2.58f)) sound.Play("dash");
            if (Crossed(2.85f))
            {
                for (int i = 0; i < 2; i++)
                    if (integrity[2 + i] > 0) effects.Sparks(Floor(pair.Points[i].position), true);
                sound.Play("slam");
                shake = .55f;
                if (!evading && feet.y < .68f && Vector3.Distance(ground.position, player) <= radius) damage = 27;
            }
        }
        return damage;
    }

    static float SegmentDistance(Vector3 p, Vector3 from, Vector3 to)
    {
        Vector3 d = to - from;
        return Vector3.Distance(p, from + d * Clamp01(Vector3.Dot(p - from, d) / Max(.001f, d.sqrMagnitude)));
    }

    /// <summary>활과 검으로 전달한 충격을 합산하고, 결합이 풀리면 현재 공격까지 끊는다.</summary>
    bool BreakCoupling(float power, Vector3 point)
    {
        int before = FloorToInt(BreakProgress * 4);
        breakPower = Min(BreakLimit, breakPower + power);
        breakFlash = 1;
        int stage = FloorToInt(BreakProgress * 4);
        if (stage == before)
        {
            effects.Sparks(point, false);
            sound.Play("chip");
            return false;
        }

        effects.Clash(point, 1.23f);
        effects.Clash(body.guns[stage - 1].position, 1.45f);
        sound.Play("break");
        shake = Max(shake, .51f);
        if (!Releasing) return true;

        // 이동과 조준 도중에 깨져도 마지막으로 보인 자세에서 분리 동작을 잇는다.
        body.rig.CapturePose();
        undockStart = moveTime + BreakRecoil;
        body.stride = Vector3.zero;
        ClearEmbers();
        shells.Clear();
        sweep.Clear();
        rank.Clear();
        effects.ClearWarnings();
        ArmCue = default;
        DangerSeconds = 0;
        shake = 1;
        sound.Play("stagger");
        return true;
    }

    // 집결과 이탈 사이에 원래 기물의 위치를 공유하므로 전환 양쪽 끝에서 같은 자세가 된다.
    float Assembly => moveTime < DockTime ? InverseLerp(AssemblyStart, DockTime, moveTime)
        : 1 - InverseLerp(undockStart, undockStart + UndockDuration, moveTime);

    /// <summary>지상 기체가 발을 고정하면 뒤에서 포대가 들어오고, 허리와 양어깨에 포를 걸어 원형을 복원한다.</summary>
    void Reassemble()
    {
        float t = moveTime;
        float detached = undockStart + UndockDuration;
        float end = undockStart + ReleaseTime;
        float stride = Ease(0, AssemblyStart, t);
        float release = Ease(detached - .23f, end, t);
        float assembly = Assembly;
        float clock = assembly * OmegaPair.AssemblyLength;
        var exit = Bound(anchor.TransformPoint(-wingSign * 5.3f, 0, 5.1f), 18);
        var place = Vector3.Lerp(drillFrom, mergePoint, stride);
        pair.DrillRoot.SetPositionAndRotation(Vector3.Lerp(place, exit, release),
            Quaternion.Slerp(drillFacing, anchor.rotation, stride));
        pair.Step((stride * 6 + release * 4) * PI, Max(Sin(PI * stride), Sin(PI * release)));

        // 드릴 간격을 먼저 벌려 왕관이 지나갈 길을 만든다.
        float spreadArms = Ease(.06f, .96f, t) * (1 - Ease(detached - .37f, end - .1f, t));
        float crouch = spreadArms * (1 - Ease(.02f, .61f, clock));
        pair.Twist(-23 * crouch, 18 * crouch, .58f * crouch);
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1 : 1;
            var pivot = pair.DrillRoot.TransformPoint(3.36f * side, 2.28f, .5f);
            var dir = pair.DrillRoot.TransformDirection(.7f * side, .09f - .35f * crouch, 1);
            pair.Drill(i, pivot, dir, spreadArms, side * (2 * stride + 3 * release));
        }

        float approach = Ease(0, AssemblyStart + .24f, t);
        float pullAway = Ease(detached - .53f, end, t);
        float arc = Sin(PI * approach);
        float boost = Sin(PI * pullAway);
        var high = anchor.TransformPoint(0, 3.16f, -3.95f);
        var rear = Bound(anchor.TransformPoint(wingSign * 7.8f, 0, -4.6f), 18) + Vector3.up * 2.3f;
        var air = Vector3.Lerp(rookFrom, high, approach) + Vector3.up * (arc * 3.18f);
        air = Vector3.Lerp(air, rear, pullAway) + Vector3.up * (boost * 2.46f);
        // 공중에서 선회하던 기울기를 착지까지 가져가고, 추진기가 접힐 때 앞쪽으로 숙인다.
        float bank = stride * (1 - Ease(.23f, .93f, clock)) * (1 - release);
        var yaw = Quaternion.AngleAxis(wingSign * 21 * bank, anchor.up) * Quaternion.Slerp(rookYaw, anchor.rotation, approach);
        float roll = initialRoll * (1 - approach) - wingSign * (arc * 16 + boost * 20 + 14 * bank);
        float pitch = initialPitch * (1 - approach) - 14 * (arc + boost) + 13 * bank;
        pair.Fly(air, yaw, roll, pitch, 1 + .76f * arc + 1.04f * boost, -wingSign * boost);
        pair.Look(player);
        for (int i = 0; i < 4; i++) pair.Aim(i, player + Vector3.up * 1.3f, .56f, 0, 0);
        pair.Assemble(anchor, body.rig, body.guns, body.tips, assembly);
    }

    /// <summary>결합 중에는 원본 리그로 조준하고, 누적 타격으로 결합이 풀리면 두 기체로 분리한다.</summary>
    void Fusion()
    {
        float t = moveTime;
        bool joined = t >= DockTime && t < undockStart;
        if (joined && split) SetSplit(false);
        else if (!joined && !split)
        {
            for (int i = 0; i < 4; i++) body.rig.Wear(i, 0, 0);
            SetSplit(true);
        }

        // 전환 도중에도 양쪽 리그가 같은 자세를 참조한다. 파손된 드릴은 합체로 수리되지 않는다.
        body.rig.Sample("Idle", t * Fps % body.length, true);
        for (int i = 0; i < 2; i++)
            bishops[i].localScale = integrity[2 + i] > 0 ? Vector3.one : Vector3.zero;
        float settle = Ease(DockTime - .14f, DockTime - .045f, t) - Ease(DockTime - .045f, DockTime + .26f, t);
        float brace = Fused ? Ease(SalvoStart, FusionFire - .34f, t) * (1 - Ease(SalvoStart + 3.36f, SalvoStart + 4.28f, t)) : 0;
        if (joined)
        {
            breakFlash = MoveTowards(breakFlash, 0, (t - previousTime) * 6 / Tempo);
            float release = Releasing ? Ease(undockStart - BreakRecoil, undockStart, t) : 0;
            for (int i = 0; i < 4; i++)
                body.rig.Wear(i, .86f * Clamp01(BreakProgress * 4 - i) * (1 - release), .48f * breakFlash);
            if (Releasing)
            {
                Watch(body);
                body.rig.BlendPose(release);
                var torso = body.rig.Bone("Thorax");
                torso.rotation = Quaternion.AngleAxis(-13 * Sin(PI * release), anchor.right) * torso.rotation;
                return;
            }
            ClearEmbers();
            Face(anchor, player, 78 * (t - previousTime) / Tempo);
            // 각 일제사격의 첫 조준 동안 두 걸음을 옮긴다. 분리는 마지막 발을 디딘 위치에서 시작한다.
            body.previous = previousTime * Fps;
            body.frame = t * Fps;
            if (Crossed(SalvoStart)) body.flank = SalvoIndex % 2 == 0 ? wingSign : -wingSign;
            StepAcross(SalvoStart * Fps, (SalvoStart + 1.14f) * Fps, true);
            mergePoint = anchor.position;
        }
        var chest = body.rig.Bone("Thorax");
        // 주포를 하나씩 받아 내며 흉곽이 반대편으로 잠깐 기운다.
        float Impact(float at) => Ease(at, at + .05f, t) - Ease(at + .05f, at + .22f, t);
        // 원본 조립 키를 전투 시각으로 변환해 반동과 잠금음을 접촉 프레임에 맞춘다.
        float DockAt(float key) => AssemblyStart + key * (DockDuration / OmegaPair.AssemblyLength);
        float first = DockAt(OmegaPair.Battery);
        float sway = Impact(DockAt(OmegaPair.Battery + OmegaPair.Interval)) - Impact(first);
        float load = Impact(DockAt(OmegaPair.Thorax));
        float twist = Ease(first - .93f, first - .38f, t) - Ease(first - .38f, first + .33f, t);
        chest.rotation = Quaternion.AngleAxis(4.5f * sway, anchor.forward)
            * Quaternion.AngleAxis(-10 * twist + body.flank * 8 * brace, anchor.up)
            * Quaternion.AngleAxis(7 * load + 8 * settle + 3 * brace, anchor.right) * chest.rotation;
        // 허리포가 몸 안쪽으로 돌아오는 동안 팔꿈치를 뒤로 당겨 포신이 지나갈 길을 연다.
        float clock = Assembly * OmegaPair.AssemblyLength;
        float draw = Ease(.48f, 1.02f, clock) - Ease(1.58f, 2.29f, clock);
        for (int i = 0; i < 2; i++)
        {
            if (integrity[2 + i] <= 0) continue;
            if (draw > 0) LiftArm(i, .86f * draw, 7.58f, 8.24f, -.63f);
            else LiftArm(i, (joined && JointAttack == Salvo.Rank ? .92f : .24f) * brace, 7.15f, 5.82f);
        }
        Watch(body);
        if (!joined) Reassemble();

        // 기물이 맞닿는 한 프레임에만 소리와 짧은 반동을 준다.
        void Catch(float at, Vector3 point, string cue, float weight)
        {
            if (!Crossed(DockAt(at))) return;
            effects.Clash(point, .39f + weight * .44f, 6 + (int)(weight * 6));
            sound.Play(cue, weight);
            shake = Max(shake, .33f * weight);
        }
        for (int i = 0; i < 2; i++)
        {
            float offset = OmegaPair.Interval * i;
            Catch(OmegaPair.Plant + offset, pair.Feet[i].position, "land", .55f);
            Catch(OmegaPair.Waist + offset, body.guns[i].position, "latch", .74f);
            if (integrity[i + 2] > 0)
                Catch(OmegaPair.Elbow + offset, bishops[i].position, "clunk", .73f);
            Catch(OmegaPair.Battery + offset, body.guns[i + 2].position, "clunk", .97f);
        }
        Catch(OmegaPair.Pelvis, body.rig.Bone("Pelvis").position, "clunk", .82f);
        Catch(OmegaPair.Thorax, chest.position, "heavy", .71f);
        Catch(OmegaPair.Collar, body.rig.Bone("Coronet").position, "latch", .81f);
        if (Crossed(DockAt(OmegaPair.Helm)))
        {
            effects.Clash(body.head.position, 1.14f, 16);
            sound.Play("clunk");
            sound.Play("heavy", .79f);
            shake = .56f;
        }
        if (Crossed(undockStart))
        {
            effects.Clash(chest.position, 1.3f);
            sound.Play("surge");
        }
        if (!joined) return;
        if (Crossed(SalvoStart + .16f)) sound.Play("charge");
        float fire = FusionFire;
        float width = easy ? 3.25f : scale < 1 ? 4.35f : 4.78f;
        switch (JointAttack)
        {
            case Salvo.Cross:
                JointLane(2, fire, width, true);
                JointLane(3, fire, width, false);
                break;
            case Salvo.March:
                // 발밑을 지나는 폰을 넘고, 착지에 맞춰 날아오는 세로 포격을 옆으로 피한다.
                JointMarch();
                break;
            case Salvo.Scatter:
                // 허리포를 비껴간 뒤 주포 산탄이 퍼지기 전에 안쪽으로 파고들 수 있다.
                JointBolt(0, fire, false);
                JointBolt(1, fire + .51f, false);
                JointBolt(2, fire + 1.76f, true);
                break;
            case Salvo.Files:
                // 첫 사격에서 남겨 둔 중앙 통로를 허리포가 뒤늦게 훑는다.
                JointLane(2, fire, width, true, -6.8f);
                JointLane(3, fire, width, true, 6.8f);
                JointBolt(0, fire + 1.23f, false);
                JointBolt(1, fire + 1.79f, false);
                break;
            case Salvo.Rank:
                if (Crossed(fire - .32f)) rank.Fire(anchor.position, player, !easy, true);
                break;
            case Salvo.Broadside:
                // 한쪽 가로줄에서 벗어난 뒤 반대쪽에서 따라오는 포격을 넘긴다.
                JointLane(3, fire, width, false, -2.35f);
                JointLane(2, fire + 1.38f, width, false, 2.35f);
                break;
            case Salvo.Mortar:
                RoundShot(2, fire, width + .65f, 0, .93f);
                RoundShot(3, fire + .66f, width + .65f, 0, .93f);
                RoundShot(0, fire + 1.54f, width, 0, .65f, true);
                break;
            case Salvo.DoubleFan:
                JointBolt(2, fire, true);
                JointBolt(2, fire + 1.68f, true);
                break;
            case Salvo.Fork:
                JointLane(3, fire, width, true);
                JointBolt(2, fire + 1.44f, true);
                break;
        }
    }

    void JointLane(int i, float fire, float radius, bool longitudinal, float offset = 0)
    {
        if (moveTime < fire - 1.22f || previousTime > fire + .36f) return;
        float latch = fire - (easy ? .65f : .42f);
        if (previousTime < latch)
        {
            var away = (player - anchor.position).normalized;
            if (away == Vector3.zero) away = anchor.forward;
            Vector3 across = Vector3.Cross(Vector3.up, away);
            targets[i] = player + (longitudinal ? across : away) * offset;
            wings[i] = (longitudinal ? away : across) * 15;
        }
        if (Crossed(latch) && (i == 2 || JointAttack == Salvo.Broadside || JointAttack == Salvo.Fork))
            sound.Play("rammer");
        var mark = targets[i];
        var half = wings[i];
        float flight = (easy ? .72f : .58f) / Tempo;
        if (moveTime < fire)
        {
            effects.Lane(mark - half, mark + half, radius, .38f * InverseLerp(latch, fire, moveTime), moveTime < latch);
            if (OmegaShells.ImpactDistance(player - mark, half) <= radius) Warn((fire - moveTime) / Tempo + flight);
        }
        JointAim(i, mark + Vector3.up * 10, fire);
        if (longitudinal) slits[i - 2].localRotation = Quaternion.Euler(0, 0, 90);
        if (Crossed(fire))
            shells.FireLine(body.tips[i].position, mark, half, flight, radius, 2.5f,
                i == 2 ? blast : sideBlast, (fire - previousTime) / Tempo);
    }

    void JointMarch()
    {
        float fire = FusionFire;
        float follow = fire + 1.48f;
        if (previousTime < fire - .42f) targets[0] = player;
        var aim = Vector3.Lerp(mergePoint, targets[0], .42f);
        for (int i = 0; i < 2; i++) JointAim(i, aim, fire);
        if (Crossed(fire)) sweep.Fire(body.tips[0].position, body.tips[1].position, targets[0], true);
        // 전열의 도달 시간은 항상 1.7초이므로 난이도에 따라 후속 포탄의 비행 시간을 보정한다.
        if (previousTime < follow - .36f)
        {
            targets[2] = player;
            var axis = (player - mergePoint).normalized;
            wings[2] = axis == Vector3.zero ? anchor.forward * 13 : axis * 13;
        }
        float flight = 2.48f - 1.48f / Tempo;
        float radius = easy ? 2.64f : 3.56f;
        if (moveTime >= follow - .98f && moveTime < follow)
        {
            effects.Lane(targets[2] - wings[2], targets[2] + wings[2], radius,
                .38f * InverseLerp(follow - .36f, follow, moveTime), moveTime < follow - .36f);
            if (OmegaShells.ImpactDistance(player - targets[2], wings[2]) <= radius) Warn((follow - moveTime) / Tempo + flight);
        }
        JointAim(2, targets[2] + Vector3.up * 7, follow);
        slits[0].localRotation = Quaternion.Euler(0, 0, 90);
        if (Crossed(follow))
            shells.FireLine(body.tips[2].position, targets[2], wings[2], flight, radius, 1.75f, blast, (follow - previousTime) / Tempo);
    }

    // 포구의 열기는 조준 고정 때 최대가 되지만 경고는 발사 직전까지 유지한다.
    void WarnMuzzle(Vector3 tip, float fire, float windup)
    {
        if (moveTime >= fire) return;
        float progress = InverseLerp(fire - windup, fire, moveTime);
        if (progress > ArmCue.progress) ArmCue = (tip, progress);
    }

    void JointAim(int gun, Vector3 target, float fire, bool line = true, bool fan = false)
    {
        float heat = Ease(fire - 1, fire - .29f, moveTime);
        float brace = heat * (1 - Ease(fire + .1f, fire + .35f, moveTime));
        TrainBarrel(gun, target, brace);
        var barrel = body.guns[gun];
        var axis = (body.tips[gun].position - barrel.position).normalized;
        barrel.position -= axis * (brace * Ease(fire, fire + .06f, moveTime) * (gun < 2 ? .43f : .88f));
        Heat(gun, moveTime < fire ? heat : 0, gun < 2 ? .57f : 1.19f,
            line: gun >= 2 && line, fan: fan);
        WarnMuzzle(body.tips[gun].position, fire, 1);
        if (Crossed(fire)) shake = gun < 2 ? .42f : .8f;
    }

    void JointBolt(int gun, float fire, bool fan)
    {
        if (moveTime < fire - (fan ? 1.12f : .84f) || previousTime > fire + .36f) return;
        float latch = fire - (easy ? .46f : .32f);
        if (previousTime < latch) targets[gun] = player + Vector3.up * 1.35f;
        var target = targets[gun];
        JointAim(gun, target, fire, line: false, fan: fan);
        var tip = body.tips[gun].position;
        float flight = (fan ? .8f : .58f) / Tempo;
        float diameter = easy ? 1.9f : 2.45f;
        if (moveTime < fire)
        {
            bool locked = moveTime >= latch;
            float contact = fan ? shells.Scatter(tip, target, flight, !easy, locked, false, 0)
                : shells.PreviewBolt(tip, target, diameter, flight, locked);
            if (locked && contact > 0) Warn((fire - moveTime) / Tempo + contact);
            if (Crossed(latch)) sound.Play("rammer", .68f);
        }
        if (!Crossed(fire)) return;
        float delay = (fire - previousTime) / Tempo;
        if (fan) shells.Scatter(tip, target, flight, !easy, true, true, delay);
        else shells.FireBolt(tip, target, flight, diameter, 21, delay);
    }
}
