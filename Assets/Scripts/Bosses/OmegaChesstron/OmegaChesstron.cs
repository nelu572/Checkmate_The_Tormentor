using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>포를 파괴해 그로기를 열고 분리된 두 기체와도 싸우는 오메가체스트론 전투이다.</summary>
internal sealed partial class OmegaChesstron : ICrownBoss
{
    const float MaxHealth = 980;
    float DownTime => Enraged ? OmegaPair.LandingTime + CrashSettle + Restart + (easy ? 4.05f : scale < 1 ? 2.7f : 2.3f)
        : easy ? 4.8f : scale < 1 ? 4.45f : 4.15f;
    const float Fps = 60;
    const float KnightLanding = 6.3f;
    public const float BodyRadius = 4.65f;
    public const float PhaseDuration = 10.6f;
    const float Exposure = 2.6f;

    sealed class Unit
    {
        public readonly Transform root, head;
        public readonly OmegaRig rig;
        public readonly Transform[] guns, tips;
        public readonly Vector3[] marks = new Vector3[8];
        public string action;
        string Clip => action switch
        {
            "SiegePair" or "WingBurst" or "Throw" or "Fork" or "DropRank" or "Fan" or "Castle" or "File" => "Idle",
            _ => action
        };
        public float previous, frame, length;
        public Vector3 stride, from;
        public Vector3 salvoCenter, salvoAxis;
        public bool firing;
        public Quaternion turnFrom;
        public int flank = 1;

        public Unit(Transform anchor)
        {
            root = Forge.Group(anchor, "OmegaChesstron", Vector3.zero);
            rig = new OmegaRig(root, "OmegaChesstron");
            head = rig.Bone("Knight");
            guns = new Transform[4];
            tips = new Transform[guns.Length];
            for (int i = 0; i < guns.Length; i++)
            {
                string part = i < 2 ? "Culverin" : "Bombard";
                string side = i % 2 == 0 ? ".L" : ".R";
                guns[i] = rig.Bone(part + side);
                tips[i] = rig.Bone(part + "Muzzle" + side);
            }
            Play("Idle");
            rig.Sample(action, 0, true);
        }

        public void Play(string clip)
        {
            action = clip;
            length = clip switch
            {
                "SiegePair" => 157,
                "WingBurst" => 195,
                "Throw" => 106,
                "Fork" => 186,
                "DropRank" => 198,
                "Castle" => 182,
                "Fan" => 185,
                "File" => 162,
                _ => rig.Frames(Clip)
            };
            frame = previous = 0;
            stride = Vector3.zero;
        }

        public void Advance(float dt)
        {
            previous = frame;
            frame = Min(length, frame + dt * Fps);
            rig.Sample(Clip, Clip == "Idle" && action != "Idle" ? frame % rig.Frames("Idle") : frame);
        }
    }

    readonly Transform anchor;
    readonly Unit body;
    readonly OmegaPair pair;
    readonly CombatEffects effects;
    readonly CombatAudio sound;
    readonly OmegaShells shells;
    readonly OmegaBlast blast, sideBlast;
    readonly OmegaShrapnel shrapnel;
    readonly OmegaSweep sweep;
    readonly OmegaPawnRank rank;
    readonly string[] openingMoves = { "SiegePair", "WingBurst", "Throw", "DropRank", "Fan", "Castle", "File" };
    public OmegaBomb Bomb { get; }
    public float CounterFlash { get; private set; }
    public int CounterDamage { get; private set; }
    public int CounterGuns { get; private set; }
    public bool LowVolley => sweep.Active && sweep.DangerSeconds > 0 && sweep.DangerSeconds == DangerSeconds;
    public bool ShotBlocked { get; private set; }
    // 산탄 후 두 비숍 팔로 포를 감싼 동안에만 화살을 막는다.
    public bool Braced => !Enraged && body.action == "Fan" && integrity[3] > 0 && body.frame >= 94 && body.frame < 147;
    readonly bool easy = SceneCut.Level == Difficulty.Easy;
    readonly float scale, armor, downLimit;
    readonly float[] integrity = new float[4], flashes = new float[4];
    readonly Transform[] bishops = new Transform[2];
    readonly Transform[] embers = new Transform[4], slits = new Transform[2];
    readonly Transform spread;
    Vector3 player, velocity, arrowLocal, arrowDirection;
    Transform arrowBone;
    float hp = MaxHealth, rest = 1.05f, stagger, shake;
    Pose splitFrom, splitTo;
    float arrowTime, arrowPower, downHP, exposure, exposureDuration = Exposure;
    float wake;
    bool closeWake, pulseSpent;
    Vector3 wakeOrigin, wakeTarget;
    float WakeWindup => easy ? 1.18f : scale < 1 ? .97f : .86f;
    const float WakeTravel = .4f;
    int arrow = -1, attack, bombGun;
    bool shotAtFallen;
    bool split;
    bool Ready => !Transitioning && move != PairMove.Fusion && wake <= 0;
    public string Transition => move == PairMove.Fusion
        ? moveTime < DockTime ? "합체" : Releasing ? "분리" : null
        : null;

    public OmegaChesstron(Transform root, CombatEffects effects, CombatAudio sound)
    {
        anchor = root;
        this.effects = effects;
        this.sound = sound;
        shells = new OmegaShells(effects.transform, effects, sound);
        anchor.SetPositionAndRotation(Vector3.forward * 8, Quaternion.Euler(0, 180, 0));
        body = new Unit(anchor);
        pair = new OmegaPair(anchor);
        bishops[0] = body.rig.Bone("Forearm.L");
        bishops[1] = body.rig.Bone("Forearm.R");
        // 가로 포격은 긴 가로 홈, 산탄은 실제 탄이 퍼지는 배열로 포구 안에 표시한다.
        for (int i = 0; i < embers.Length; i++)
        {
            var ember = Forge.Orb(body.tips[i], Vector3.zero, Vector3.zero, Forge.Mat("FF5512", 0, .4f, 2.7f));
            Forge.Orb(ember, Vector3.forward * .81f, Vector3.one * .51f, Forge.Mat("FFE692", 0, .4f, 4));
            if (i >= 2)
            {
                var dark = Forge.Mat("27151B", .15f, .2f);
                slits[i - 2] = Forge.Box(ember, Vector3.forward * 1.41f, new Vector3(1.78f, .22f, .06f), dark);
                if (i == 2)
                {
                    spread = Forge.Group(ember, "Pellets", Vector3.forward * 1.41f);
                    foreach (var pellet in OmegaShells.Pellets(!easy))
                        Forge.Orb(spread, new Vector3(-pellet.x, pellet.y, 0) * .223f, new Vector3(.13f, .13f, .06f), dark);
                }
            }
            foreach (var renderer in ember.GetComponentsInChildren<MeshRenderer>())
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            embers[i] = ember;
        }
        blast = new OmegaBlast(effects.transform);
        sideBlast = new OmegaBlast(effects.transform);
        shrapnel = new OmegaShrapnel(effects.transform);
        Bomb = new OmegaBomb(effects.transform, effects, sound, body.root);
        sweep = new OmegaSweep(effects.transform, effects, sound);
        rank = new OmegaPawnRank(effects.transform, effects, sound);
        (PawnDurability, scale, armor, downLimit) = SceneCut.Level switch
        {
            Difficulty.Easy => (3, .6f, .8f, .215f),
            Difficulty.Normal => (5, .8f, .68f, .17f),
            _ => (6, 1f, .6f, .14f)
        };
        Restore();
        player = Vector3.back * 14;
    }

    // 결과 화면은 1페이즈 절반, 두 기체의 잔여 체력을 나머지 절반으로 표시한다.
    public float Health => Enraged ? .5f * (knightHP + drillHP) / (KnightMax + DrillMax) : hp / MaxHealth;
    public bool Enraged { get; private set; }
    public bool Transitioning { get; private set; }
    public float PhaseTime { get; private set; }
    public Vector3 PhaseFocus => Center + Vector3.up * 5.8f;
    public Vector3 DefeatFocus
    {
        get
        {
            if (!split) return Vector3.Lerp(PhaseFocus, CrownPoint, .35f);
            // 분리된 두 기체 사이가 비어 있으므로 살아 있는 쪽 중 가까운 상체를 본다.
            if (drillHP <= 0) return pair.BeltPoint;
            if (knightHP <= 0) return pair.ChestPoint;
            var air = pair.BeltPoint;
            var ground = pair.ChestPoint;
            return (air - player).sqrMagnitude < (ground - player).sqrMagnitude ? air : ground;
        }
    }
    public Vector3 PhasePlayer => player;
    public int PawnDurability { get; }
    public int PawnGoal => 2;
    public int Broken { get; private set; }
    public float BowImpact { get; private set; }
    public float Tremor => Max(shake, shells.Tremor);
    public Vector3 SweepDirection { get; private set; }
    public (Vector3 point, float progress) ArmCue { get; private set; }
    public bool Fallen => stagger > 0;
    public float Opening => wake > 0 ? 1 - WakeWarning : stagger / DownTime;
    public float WakeWarning => wake > 0 ? Max(.001f, 1 - Clamp01((wake - WakeTravel) / WakeWindup)) : 0;
    public float DangerSeconds { get; private set; }
    public bool Counter => false;
    public Vector3 Center => !split ? anchor.position
        : !pair.DrillRoot.gameObject.activeSelf ? pair.Rook.position
        : !pair.Rook.gameObject.activeSelf ? pair.DrillRoot.position
        : (pair.DrillRoot.position + pair.Rook.position) * .5f;
    public bool CrownOpen => Enraged ? KnightExposed : Ready && !Fallen && !Braced && exposure > 0;
    public float CrownTime => Enraged ? Clamp01((rookDown - Restart) / (KnightOpening - Restart))
        : exposure / exposureDuration;
    public int CrownDamage { get; private set; }
    public float CrownStun { get; private set; }
    public float CrownStunDuration => easy ? 1.1f : scale < 1 ? .44f : .34f;
    public float Integrity(int i) => integrity[i] / PawnDurability;
    public float PawnFlash(int i) => flashes[i];
    Transform Gun(int i) => split ? pair.Guns[i] : body.guns[i];
    Transform Tip(int i) => split ? pair.Tips[i] : body.tips[i];
    public Vector3 PawnPoint(int i) => Vector3.Lerp(Gun(i).position, Tip(i).position, .68f);
    Transform Head => split ? pair.Head : body.head;
    public Vector3 CrownPoint => Head == pair.Head ? pair.Crown : Head.position + Head.up * .665f + Vector3.ProjectOnPlane(Vector3.up, Head.up).normalized * 1.46f;
    public Vector3 KingPoint => CrownPoint;

    public void Intro(float time) => body.rig.Sample("Idle", time * Fps % body.length, true);

    public void StartSecondPhase(Vector3 feet)
    {
        player = feet;
        hp = MaxHealth * .5f;
        BeginPhase();
    }

    /// <summary>마지막 피격 자세를 보존하고 분리 연출에 필요한 간격을 계산한다.</summary>
    public void BeginPhase()
    {
        bool fromHit = Transitioning;
        splitFrom = new Pose(anchor.position, anchor.rotation);
        if (fromHit) body.rig.CapturePose();
        Enraged = Transitioning = true;
        knightHP = KnightMax;
        drillHP = DrillMax;
        ShotBlocked = false;
        stagger = wake = shake = exposure = CrownStun = DangerSeconds = PhaseTime = 0;
        ArmCue = default;
        arrow = -1;
        velocity = Vector3.zero;
        EndCombat();
        effects.ClearWarnings();
        Restore();
        Face(anchor, player, 180);
        var landing = player + anchor.forward * Max(0, 21 - Vector3.Distance(anchor.position, player));
        player = Court.ClampPlayer(landing);
        anchor.position = Bound(anchor.position + player - landing, 12);
        Face(anchor, player, 180);
        splitTo = new Pose(anchor.position, anchor.rotation);
        if (fromHit) anchor.SetPositionAndRotation(splitFrom.position, splitFrom.rotation);
        else splitFrom = splitTo;
        body.Play("Idle");
        sound.Play("windup");
    }

    public int Tick(float dt, Vector3 feet, bool evading)
    {
        effects.ClearWarnings();
        DangerSeconds = 0;
        shells.BeginFrame(feet);
        ArmCue = default;
        SweepDirection = Vector3.zero;
        shake = MoveTowards(shake, 0, dt * 3.8f);
        Vector3 point = Court.ClampPlayer(feet);
        if (dt > 0)
        {
            var stride = Vector3.ClampMagnitude((point - player) / dt, PlayerMotor.MoveSpeed);
            velocity = Vector3.Lerp(velocity, stride, 1 - Exp(-8 * dt));
        }
        player = point;
        exposure = Max(0, exposure - dt);
        CrownStun = Max(0, CrownStun - dt);
        if (CrownStun <= 0) CrownDamage = 0;
        TickBlast(dt);
        CounterFlash = MoveTowards(CounterFlash, 0, dt / .6f);
        Impact(dt);
        if (Health <= 0 || Transitioning) return 0;
        if (Enraged) pair.Rest();
        int crashDamage = RookDown ? UpdateRookFall(dt, feet, evading) : 0;
        if (drillDown > 0) UpdateDrillFall(dt);
        int damage = 0;
        if (wake > 0) damage = WakeCounter(dt, evading);
        else if (Fallen) Stagger(dt);
        else if (Enraged) damage = Pair(dt, feet, evading);
        else Combined(dt);
        if (CounterFlash > 0 && !Fallen && CrownStun <= 0)
        {
            var chest = body.rig.Bone("Thorax");
            float recoil = SmoothStep(0, 1, (1 - CounterFlash) * 5) * CounterFlash;
            chest.rotation = Quaternion.AngleAxis(-14 * recoil, anchor.right) * chest.rotation;
        }
        body.rig.Light(!Enraged && CrownOpen);
        damage = Max(damage, shells.Tick(dt, evading));
        // 협공에 맞고 옆으로 밀려도 같은 공격의 폭발로 두 번 피해를 받지 않는다.
        if (JointImpact && damage > 0)
        {
            if (jointHit) damage = 0;
            jointHit = true;
        }
        if (shells.DangerSeconds > 0) Warn(shells.DangerSeconds);
        if (sweep.Active)
        {
            damage = Max(damage, sweep.Tick(dt, feet, evading));
            if (sweep.DangerSeconds > 0) Warn(sweep.DangerSeconds);
        }
        if (rank.Active)
        {
            damage = Max(damage, rank.Tick(dt, feet, evading));
            if (rank.DangerSeconds > 0) Warn(rank.DangerSeconds);
        }
        if (Bomb.Active) damage = Max(damage, TickBomb(dt, evading));
        return Transitioning ? 0 : RoundToInt(Max(damage, crashDamage) * scale);
    }

    void Warn(float seconds)
    {
        if (DangerSeconds == 0 || seconds < DangerSeconds) DangerSeconds = seconds;
    }

    static void Face(Transform root, Vector3 point, float degrees)
    {
        Vector3 dir = point - root.position;
        dir.y = 0;
        if (dir.sqrMagnitude > .01f)
            root.rotation = Quaternion.RotateTowards(root.rotation, Quaternion.LookRotation(dir), degrees);
    }

    void Watch(Unit u)
    {
        Vector3 toward = player + Vector3.up * 1.72f - u.head.position;
        var turn = Quaternion.FromToRotation(u.head.up, toward);
        u.head.rotation = Quaternion.RotateTowards(Quaternion.identity, turn, 47) * u.head.rotation;
    }

    /// <summary>사격 동작에 두 걸음을 겹쳐 디딘 발은 판에 남기고 상체와 포신은 함께 이동시킨다.</summary>
    void StepAcross(float begin, float end, bool follow = false)
    {
        if (body.previous >= end || follow && body.frame < begin) return;
        if (follow ? body.previous < begin : body.previous == 0)
        {
            bool reloading = body.action == "Idle";
            body.from = anchor.position;
            body.turnFrom = anchor.rotation;
            float distance = Vector3.Distance(player, body.from);
            // 첫걸음은 달리는 방향을 끊고, 두 번째 걸음은 이미 쏜 탄의 조준선을 떠난다.
            float lateral = Vector3.Dot(velocity, anchor.right);
            if (!follow && !reloading)
                body.flank = Abs(lateral) > 2 ? (lateral > 0 ? 1 : -1) : Random.value < .5f ? 1 : -1;
            float reach = body.action is "Castle" or "DropRank" ? 14 : body.action == "Fan" ? 20 : 17;
            float depth = Clamp((distance - reach) * .72f, -3.8f, 4.5f);
            float width = reloading ? 3.5f : easy ? 4.1f : scale < 1 ? 4.85f : 5.35f;
            var toward = (player - body.from).normalized;
            var center = body.from + toward * depth;
            var side = Vector3.Cross(Vector3.up, toward) * (body.flank * width);
            var target = Bound(center + side, 16);
            if (Vector3.Dot(target - body.from, side.normalized) < width * .65f)
            {
                body.flank *= -1;
                target = Bound(center - side, 16);
            }
            body.stride = target - body.from;
        }

        if (body.frame < begin) return;
        float t = InverseLerp(begin, end, body.frame);
        anchor.position = body.from + body.stride * SmoothStep(0, 1, t);
        bool leadRight = Vector3.Dot(body.stride, body.turnFrom * Vector3.right) > 0;
        float lift = Sin(2 * PI * t);
        body.rig.Bone("Pelvis").position += Vector3.up * (.32f * lift * lift);
        void Step(bool right)
        {
            var foot = body.rig.Bone(right ? "Foot.R" : "Foot.L");
            var thigh = body.rig.Bone(right ? "Thigh.R" : "Thigh.L");
            float step = Clamp01(t * 2 - (right == leadRight ? 0 : 1));
            var sole = foot.TransformPoint(Vector3.up * 4.1134f);
            var local = anchor.InverseTransformPoint(sole);
            local.y = 0;
            var start = body.from + body.turnFrom * local;
            var finish = body.from + body.stride + anchor.rotation * local;
            var offset = Vector3.Lerp(start, finish, SmoothStep(0, 1, step)) - sole;
            offset.y += 4.2f * step * (1 - step);
            var leg = foot.position - thigh.position;
            thigh.rotation = Quaternion.FromToRotation(leg, leg + offset) * thigh.rotation;
            foot.position += offset;
        }
        Step(leadRight);
        Step(!leadRight);
        float half = (begin + end) * .5f;
        if (body.previous < half && body.frame >= half || body.frame >= end)
            sound.Play("land", .54f);
        if (body.frame >= end) body.stride = Vector3.zero;
    }

    void TrainBarrel(int index, Vector3 target, float weight)
    {
        var gun = body.guns[index];
        var aim = Quaternion.FromToRotation(body.tips[index].position - gun.position, target - gun.position);
        gun.rotation = Quaternion.Slerp(Quaternion.identity, aim, weight) * gun.rotation;
    }

    void ClearEmbers()
    {
        foreach (var ember in embers) ember.localScale = Vector3.zero;
    }

    void LiftArm(int i, float pose, float width, float height, float depth = 1.45f)
    {
        var upper = body.rig.Bone(i == 0 ? "UpperArm.L" : "UpperArm.R");
        var elbow = bishops[i];
        var goal = anchor.TransformPoint(i == 0 ? -width : width, height, depth);
        var swing = Quaternion.FromToRotation(elbow.position - upper.position, goal - upper.position);
        upper.rotation = Quaternion.Slerp(Quaternion.identity, swing, pose) * upper.rotation;
        elbow.rotation = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(elbow.up, Vector3.down), pose) * elbow.rotation;
    }

    void Heat(int gun, float strength, float size, bool line = false, bool fan = false)
    {
        Transform ember = embers[gun], tip = body.tips[gun];
        var axis = (tip.position - body.guns[gun].position).normalized;
        ember.SetPositionAndRotation(tip.position - axis * (gun >= 2 ? .56f : .21f), Quaternion.LookRotation(axis));
        ember.localScale = new Vector3(size, size, size * .27f) * strength;
        if (gun >= 2)
        {
            var slit = slits[gun - 2];
            slit.gameObject.SetActive(line);
            if (line) slit.localRotation = body.action == "File" && !Enraged
                ? Quaternion.Euler(0, 0, 90) : Quaternion.identity;
        }
        if (gun == 2) spread.gameObject.SetActive(fan);
    }

    static Vector3 Bound(Vector3 point, float bound) =>
        new(Clamp(point.x, -bound, bound), 0, Clamp(point.z, -bound, bound));

    public Vector3 KeepClear(Vector3 position)
    {
        void Push(Vector3 center, float radius)
        {
            center.y = 0;
            var delta = position - center;
            if (delta.sqrMagnitude < radius * radius)
                position = center + (delta == Vector3.zero ? anchor.forward : delta.normalized) * radius;
        }
        if (split)
        {
            // 돌진 중에는 몸통 충돌로 플레이어를 밀어내면 드릴을 관통하는 대시가 막힌다.
            if (drillHP > 0 && !Charging)
                Push(pair.DrillRoot.position, move == PairMove.Fusion ? Lerp(2.55f, BodyRadius, Assembly) : 2.55f);
            if (RookDown && DownTime - rookDown >= OmegaPair.LandingTime) Push(pair.Rook.position, 3.3f);
        }
        else if ((Fallen || wake > 0) && body.head.position.y < 4.5f)
        {
            // 대시와 넉백이 겹쳐도 한 번에 나이트의 중심선을 넘지 않게 한다.
            Vector3 start = Court.ClampPlayer(player);
            Vector3 move = position - start;
            int steps = Max(1, CeilToInt(move.magnitude / 1.4f));
            position = start;
            for (int i = 0; i < steps; i++)
            {
                position += move / steps;
                Push(anchor.position, BodyRadius);
                position = KeepClearOfKnight(position);
            }
        }
        else Push(anchor.position, BodyRadius);
        return position;
    }

    /// <summary>쓰러진 목부터 주둥이까지 이어지는 캡슐의 바깥으로 밀어 검을 휘두를 공간을 남긴다.</summary>
    Vector3 KeepClearOfKnight(Vector3 position)
    {
        const float radius = 2.25f;
        Vector3 forward = anchor.forward;
        float depth = Clamp(Vector3.Dot(position - anchor.position, forward), 0, KnightLanding + 2.05f);
        Vector3 center = anchor.position + forward * depth;
        Vector3 offset = position - center;
        if (offset.sqrMagnitude >= radius * radius) return position;

        Vector3 normal = offset.sqrMagnitude < .0001f ? anchor.right : offset.normalized;
        Vector3 outside = center + normal * radius;
        Vector3 edge = Court.ClampPlayer(outside);
        if (edge == outside) return outside;

        // 판 끝에서 정면으로 물러날 공간이 없으면 경계를 따라 가까운 옆면으로 빠진다.
        Vector3 along = edge.x != outside.x ? Vector3.forward : Vector3.right;
        float side = Vector3.Dot(edge - anchor.position, anchor.right);
        return edge + along * ((Sign(side) * radius - side) / Vector3.Dot(along, anchor.right));
    }

    public void EndCombat()
    {
        ClearEmbers();
        body.rig.Light(false);
        pair.ClearHeat();
        shells.Clear();
        sweep.Clear();
        rank.Clear();
        Bomb.Clear();
        if (Transitioning)
        {
            blast.Clear();
            sideBlast.Clear();
            shrapnel.Clear();
        }
        CounterFlash = 0;
    }

    // 폭발로 승패가 갈려도 결과 화면에서 남은 파편은 끝까지 떨어진다.
    public void TickBlast(float dt)
    {
        if (Enraged) pair.TickDebris(dt);
        blast.Tick(dt);
        sideBlast.Tick(dt);
        shrapnel.Tick(dt);
    }

    public void Finish(float elapsed)
    {
        if (Health > 0) return;
        if (split) pair.Scatter(elapsed);
        else body.rig.Scatter(elapsed);
    }
}
