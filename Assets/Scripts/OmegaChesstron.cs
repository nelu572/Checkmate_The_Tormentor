using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>포를 파괴해 그로기를 열고 분리된 두 기체와도 싸우는 오메가체스트론 전투이다.</summary>
internal sealed partial class OmegaChesstron : IDuelBoss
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
    public Vector3 PhasePlayer => player;
    public int PawnDurability { get; }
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
    public int LegGun(int side) => integrity[side] > 0 ? side : side + 2;
    public Vector3 LegPoint(int side) => body.rig.Bone(side == 0 ? "Foot.L" : "Foot.R")
        .TransformPoint(Vector3.up * 4.1134f) + Vector3.up * 1.5f;
    Transform Head => split ? pair.Head : body.head;
    public Vector3 CrownPoint => Head == pair.Head ? pair.Crown : Head.position + Head.up * .665f + Vector3.ProjectOnPlane(Vector3.up, Head.up).normalized * 1.46f;
    public Vector3 KingPoint => CrownPoint;

    public void Intro(float time) => body.rig.Sample("Idle", time * Fps % body.length, true);

    void Restore()
    {
        Broken = 0;
        if (Enraged)
        {
            for (int i = 0; i < 4; i++) body.rig.Wear(i, 0, 0);
            RepairParts(0);
            RepairParts(2);
            return;
        }
        for (int i = 0; i < 4; i++)
        {
            integrity[i] = PawnDurability;
            flashes[i] = 0;
            UpdateWear(i);
        }
    }

    void UpdateWear(int i)
    {
        if (Enraged) pair.WearPart(i, 1 - PartIntegrity(i), flashes[i]);
        else body.rig.Wear(i, 1 - Integrity(i), flashes[i]);
    }

    /// <summary>합체 중에는 무기 종류와 관계없이 맞은 기물에서 결합부로 충격을 전달한다.</summary>
    void FusionTargets(System.Action<int, Vector3, float, Transform> test)
    {
        var chest = body.rig.Bone("Thorax");
        var hip = body.rig.Bone("Pelvis");
        test(Coupling, chest.position, 3.55f, chest);
        test(Coupling, hip.position, 2.24f, hip);
        test(Coupling, CrownPoint, 1.72f, Head);
        for (int i = 0; i < 2; i++)
        {
            var foot = body.rig.Bone(i == 0 ? "Foot.L" : "Foot.R");
            var leg = foot.TransformPoint(Vector3.up * 4.1134f) + Vector3.up * 1.5f;
            test(Coupling, leg, 1.45f, foot);
            test(Coupling, Vector3.Lerp(leg, hip.position, .48f), 1.27f, foot);
            if (integrity[i + 2] > 0) test(Coupling, bishops[i].position, 1.76f, bishops[i]);
        }
    }

    // 장전한 화살은 움직이는 포의 표면을 따라가며, 도착했을 때만 파손을 반영한다.
    public void Shoot(Vector3 eye, Vector3 direction, Vector3 tip, float pull)
    {
        float distance = direction.y < 0 ? Min(65, -eye.y / direction.y) : 65;
        arrow = -1;
        void Test(int index, Vector3 center, float radius, Transform bone)
        {
            Vector3 delta = center - eye;
            float depth = Vector3.Dot(delta, direction);
            float square = radius * radius - delta.sqrMagnitude + depth * depth;
            if (depth < 0 || square < 0) return;
            float near = Max(.05f, depth - Sqrt(square));
            if (near >= distance) return;
            distance = near;
            arrow = index;
            arrowBone = bone;
        }
        if (split && Ready)
        {
            if (drillHP > 0) DrillTargets(Test);
            for (int i = 0; i < 2; i++)
                if (PartLive(i)) Test(7 + i, PartPoint(i), 1.24f, pair.Jet(i));
        }
        if (Fused) FusionTargets(Test);
        if (Fused || !Enraged && Ready && !Fallen)
        {
            for (int i = 0; i < 4; i++)
            {
                if (!Fused && integrity[i] <= 0) continue;
                var gun = Gun(i);
                for (int k = 1; k <= 3; k++)
                    Test(Fused ? Coupling : Braced ? 6 : i, Vector3.Lerp(gun.position, Tip(i).position, .3f * k), i < 2 ? 1 : 1.86f, gun);
            }
        }
        if (CrownOpen || Fallen)
        {
            shotAtFallen = Fallen;
            Test(4, CrownPoint, split ? 1.84f : 1.48f, Head);
            if (!split) Test(4, Head.position + Head.up * 1.22f, 1.1f, Head);
        }
        if (Bomb.Active && (Enraged || !Bomb.Pushed)) Test(5, Bomb.Center, OmegaBomb.HitRadius, Bomb.Target);
        arrowDirection = direction;
        var point = eye + direction * distance;
        arrowPower = Lerp(.18f, 1, pull * pull);
        arrowTime = Clamp(distance / Lerp(78, 120, pull), .04f, .24f);
        if (arrow >= 0) arrowLocal = arrowBone.InverseTransformPoint(point);
        effects.Arrow(tip, point, arrowTime, arrow >= 0 ? arrowBone : null);
        sound.Play("arrow");
    }

    void Impact(float dt)
    {
        BowImpact = 0;
        for (int i = 0; i < 4; i++)
        {
            if (flashes[i] <= 0) continue;
            flashes[i] = MoveTowards(flashes[i], 0, dt * (integrity[i] > 0 ? 5 : 1.6f));
            UpdateWear(i);
        }
        if (arrow < 0) return;
        arrowTime -= dt;
        if (arrowTime > 0) return;
        int hit = arrow;
        arrow = -1;
        if (hit == 5)
        {
            if (Bomb.Active && (Enraged || !Bomb.Pushed))
            {
                BatBomb(arrowDirection);
                BowImpact = .7f;
            }
            return;
        }
        Vector3 point = arrowBone.TransformPoint(arrowLocal);
        if (hit == Coupling)
        {
            if (Fused) BowImpact = BreakCoupling(arrowPower, point) ? 1 : .55f;
            return;
        }
        if (hit is DrillBody or DrillCrown)
        {
            if (!DrillExposed) return;
            bool critical = hit == DrillCrown;
            DamageUnit(false, Ceil((critical ? 53 : 35) * armor) * arrowPower, point, critical);
            BowImpact = critical || drillHP <= 0 ? 1 : .55f;
            return;
        }
        if (hit is >= 7 and <= 10)
        {
            if (PartLive(hit - 7))
                BowImpact = HitPart(hit - 7, arrowPower, point) ? 1 : .55f;
            return;
        }
        if (hit == 6)
        {
            // 활시위를 놓을 때 보였던 포의 상태로 판정한다. 비행 중 닫힌 팔은 이미 쏜 화살을 막지 않는다.
            effects.Sparks(point, false);
            sound.Play("chip", .65f);
            return;
        }
        if (hit == 4)
        {
            if (!Enraged)
            {
                // 일어선 뒤에 도착한 그로기 화살은 다음 포격을 막는 화살로 바뀌지 않는다.
                if (shotAtFallen != Fallen) return;
                if (Fallen) DamageBody(20 * arrowPower);
                else
                {
                    ShotBlocked = true;
                    exposure = 0;
                    sound.Play("stagger", .65f);
                }
                effects.Clash(point);
                BowImpact = 1;
                sound.Play("heavy");
                return;
            }
            if (!KnightExposed) return;
            DamageUnit(true, (easy ? 48 - 12 * scale : 39 - 9 * scale) * arrowPower, point, true);
            BowImpact = 1;
            return;
        }
        if (Enraged || integrity[hit] <= 0 || Fallen || wake > 0) return;
        BowImpact = DamageGun(hit, arrowPower, point) ? 1 : .42f;
    }

    /// <summary>화살이나 다리 베기가 맞은 포 한 문에 피해를 준다.</summary>
    bool DamageGun(int hit, float power, Vector3 point)
    {
        bool broken = ApplyGunDamage(hit, power, point);
        FinishGunDamage(broken);
        return broken;
    }

    /// <summary>받아친 폭탄은 남은 포마다 화살 한 발분의 피해를 준 뒤 그로기를 한 번만 판정한다.</summary>
    void BlastGuns()
    {
        int before = Broken;
        CounterGuns = integrity.Length - before;
        for (int i = 0; i < integrity.Length; i++)
        {
            if (integrity[i] <= 0) continue;
            ApplyGunDamage(i, 1, PawnPoint(i), CounterGuns);
        }
        FinishGunDamage(Broken > before);
    }

    void FinishGunDamage(bool broken)
    {
        sound.Play(broken ? "break" : "chip");
        if (Broken >= 2) KnockDown();
    }

    bool ApplyGunDamage(int hit, float power, Vector3 point, int targets = 1)
    {
        integrity[hit] = Max(0, integrity[hit] - power);
        flashes[hit] = 1;
        UpdateWear(hit);
        if (integrity[hit] > 0)
        {
            effects.Sparks(point, false, targets);
            return false;
        }
        embers[hit].localScale = Vector3.zero;
        effects.BreakPawn(PawnPoint(hit), hit < 2 ? 1.3f : 2.15f, targets);
        shake = Max(shake, hit < 2 ? .38f : .6f);
        Broken++;
        return true;
    }

    void KnockDown()
    {
        ClearEmbers();
        Bomb.Clear();
        rank.Clear();
        sweep.Clear();
        shells.Clear();
        effects.ClearWarnings();
        stagger = DownTime;
        downHP = hp;
        exposure = CrownStun = 0;
        sound.Play("stagger");
        body.Play("Idle");
    }

    public bool Strike(Vector3 eye, Vector3 forward, bool finisher, out bool heavy)
    {
        heavy = false;
        if (!Ready && !Fused) return false;
        float nearest = 5.15f;
        Vector3 contact = default;
        bool found = false;
        int side = 0;
        void TryPart(Vector3 center, float radius, int part)
        {
            Vector3 delta = center - eye;
            float reach = delta.magnitude - radius;
            if (reach > nearest || reach > 1 && Vector3.Dot(forward, delta.normalized) < .48f) return;
            contact = Vector3.MoveTowards(center, eye, radius);
            nearest = reach;
            side = part;
            found = true;
        }
        if (Fused)
        {
            FusionTargets((index, center, radius, bone) => TryPart(center, radius, index));
            if (!found) return false;
            heavy = BreakCoupling(finisher ? 1.5f : .75f, contact) || finisher;
            return true;
        }
        if (Enraged)
        {
            if (!split) return false;
            if (KnightExposed)
            {
                TryPart(CrownPoint, 1.84f, -1);
                TryPart(pair.BeltPoint, 1.94f, -1);
            }
            if (drillHP > 0)
                DrillTargets((index, center, radius, bone) => TryPart(center, radius, index));
            if (!found) return false;
            if (side is 9 or 10)
            {
                heavy = HitPart(side - 7, finisher ? 1 : .5f, contact) || finisher;
                return true;
            }
            bool air = side == -1;
            heavy = finisher || air || side == DrillCrown;
            float power = air ? (finisher ? 39 : 25) * (1.24f - scale * .4f)
                : (finisher ? 39 : 23) * armor * (side == DrillCrown ? 1.5f : 1);
            DamageUnit(air, power, contact, heavy);
            return true;
        }
        // 투척물을 검으로 받아치는 순간에는 뒤에 있는 다리까지 함께 맞지 않는다.
        if (Bomb.Active && !Bomb.Pushed)
        {
            Vector3 toBomb = Bomb.Center - eye;
            if (toBomb.magnitude <= nearest + OmegaBomb.HitRadius && Vector3.Dot(forward, toBomb.normalized) >= .48f)
            {
                BatBomb(forward);
                heavy = true;
                return true;
            }
        }
        if (Fallen)
        {
            TryPart(KingPoint, 1.28f, -1);
            if (!found) return false;
            heavy = true;
            DamageBody((finisher ? 39 : 25) * (1.24f - scale * .4f));
            effects.Clash(contact);
            sound.Play("heavy");
            return true;
        }
        for (int i = 0; i < 2; i++) TryPart(LegPoint(i), 1.45f, i);
        if (!found) return false;
        int gun = LegGun(side);
        heavy = DamageGun(gun, finisher ? 1 : .5f, contact) || finisher;
        return true;
    }

    /// <summary>그로기 피해 한도에 닿으면 추가타를 닫고 반격한다. 반피 전환이 반격보다 우선한다.</summary>
    void DamageBody(float amount)
    {
        if (!Fallen) return;
        float limit = downHP - MaxHealth * downLimit;
        hp = Max(MaxHealth / 2, Max(limit, hp - amount));
        if (hp <= MaxHealth / 2)
        {
            BeginPhase();
            return;
        }
        if (hp <= limit) StartWake();
    }

    public void StartSecondPhase(Vector3 feet)
    {
        player = feet;
        hp = MaxHealth * .5f;
        BeginPhase();
    }

    /// <summary>반피에 공격과 그로기를 끊고 분리 연출의 시작 위치를 맞춘다.</summary>
    void BeginPhase()
    {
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
            var stride = Vector3.ClampMagnitude((point - player) / dt, Duel.MoveSpeed);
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

    void Stagger(float dt)
    {
        stagger = Max(0, stagger - dt);
        PoseFallen(SmoothStep(0, 1, (DownTime - stagger) / .53f));
        if (stagger <= 0) StartWake();
    }

    void PoseFallen(float t)
    {
        var u = body;
        // 포격이나 비숍 돌진 중 끊겨도 자세 전환을 끝내고 기물을 회수한다.
        u.rig.Sample("Idle", Min(10, (DownTime - stagger) * Fps));
        // 나이트가 받침에서 빠져나와 플레이어 쪽으로 쓰러진다. 두 발의 접지는 유지한다.
        var facing = u.root.forward;
        var pos = u.root.position + facing * KnightLanding;
        pos.y = 1.22f;
        var head = u.head;
        head.position = Vector3.Lerp(head.position, pos, t) + Vector3.up * (3 * Sin(t * PI));
        head.rotation = Quaternion.AngleAxis(35 * t, u.root.right) * head.rotation;
        var baseJoint = u.rig.Bone("Thorax");
        Vector3 hold = head.position;
        Quaternion angle = head.rotation;
        baseJoint.rotation = Quaternion.AngleAxis(12 * t, u.root.right) * baseJoint.rotation;
        head.SetPositionAndRotation(hold, angle);
    }

    void StartWake()
    {
        stagger = 0;
        wake = WakeWindup + WakeTravel;
        wakeOrigin = anchor.position + anchor.forward * KnightLanding;
        closeWake = Broken == integrity.Length || Vector3.Distance(player, wakeOrigin) <= 10;
        pulseSpent = false;
        wakeTarget = player;
        sound.Play("charge");
    }

    /// <summary>근접 시 나이트가 떨어졌던 자리를 폭발시키고, 멀리 있으면 남은 포로 조준 사격한다.</summary>
    int WakeCounter(float dt, bool evading)
    {
        const float radius = 12;
        float before = wake - WakeTravel;
        wake = Max(0, wake - dt);
        float left = wake - WakeTravel;
        float load = Clamp01(1 - left / WakeWindup);
        PoseFallen(SmoothStep(0, 1, left / .68f));
        for (int i = 0; i < 2; i++)
            LiftArm(i, Sin(PI * load) * .88f, closeWake ? 6.6f : 3.8f, closeWake ? 11.6f : 8.5f, 3.5f);

        int damage = 0;
        if (closeWake)
        {
            float distance = Vector3.Distance(player, wakeOrigin);
            float front = Lerp(2, radius, -left / WakeTravel);
            effects.WakePulse(wakeOrigin, radius, left > 0 ? load : 1, left > 0 ? 0 : front);
            float arrival = left + InverseLerp(2, radius, distance) * WakeTravel;
            if (!pulseSpent && distance <= radius && arrival > 0) Warn(arrival);
            if (before > 0 && left <= 0)
            {
                var center = wakeOrigin + Vector3.up * .65f;
                blast.Burst(center, false);
                shrapnel.Burst(center, false, skipBombWaves: true);
                sound.Play("detonate", .88f);
                shake = 1;
            }
            if (left <= 0) shrapnel.WakeFront(front, 1 - wake / WakeTravel);
            if (!pulseSpent && left <= 0 && distance <= front)
            {
                pulseSpent = true;
                if (!evading) damage = 38;
            }
        }
        else
        {
            int gun = integrity[2] > 0 ? 2 : integrity[3] > 0 ? 3 : integrity[0] > 0 ? 0 : 1;
            float lockTime = easy ? .45f : .3f;
            if (before > lockTime) wakeTarget = player;
            if (before > lockTime && left <= lockTime) sound.Play("rammer");
            var tip = body.tips[gun];
            TrainBarrel(gun, wakeTarget, SmoothStep(0, 1, load * 2) * Clamp01(wake / WakeTravel));
            float range = easy ? 5.1f : scale < 1 ? 5.85f : 6.2f;
            if (left > 0 && !ShotBlocked)
            {
                Heat(gun, load, 1.16f);
                effects.Circle(wakeTarget, range, .38f * load, left > lockTime);
                if (Vector3.Distance(player, wakeTarget) <= range) Warn(left + WakeTravel);
            }
            if (before > 0 && left <= 0)
            {
                ClearEmbers();
                if (ShotBlocked) BlockShot(tip.position);
                else shells.Fire(tip.position, wakeTarget, WakeTravel, range, 36, 0, blast, before);
            }
        }
        if (wake <= 0)
        {
            Restore();
            rest = Recovery;
        }
        return damage;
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

    float Recovery => easy ? .36f : scale < 1 ? .21f : .13f;

    void Combined(float dt)
    {
        if (body.action == "Idle")
        {
            Face(anchor, player, 85 * dt);
            body.Advance(dt);
            // 폰과 저공탄이 지나가는 동안 한 번 더 옮긴다. 이미 발사한 탄의 경로는 고정한다.
            bool reloadStep = body.previous == 0 && (rank.Active || sweep.Active || Bomb.Active && !Bomb.Pushed);
            if (reloadStep) body.length = 51;
            if (reloadStep || body.stride != Vector3.zero)
                StepAcross(2, body.length);
            Watch(body);
            if (body.frame >= body.length) body.Play("Idle");
            rest -= dt;
            if (rest <= 0 && body.stride == Vector3.zero && !Bomb.Active && !sweep.Active &&
                !rank.Active)
            {
                string move = NextMove();
                body.Play(move);
                sound.Play(move == "WingBurst" ? "rammer" : "windup");
            }
            return;
        }
        body.Advance(dt);
        FirstPhase(dt);
    }

    /// <summary>한 순환에서 각 패턴을 한 번씩 쓰고 직전 두 패턴은 다음 순환 첫 두 칸에서 피한다.</summary>
    string NextMove()
    {
        var bag = openingMoves;
        int index = attack % bag.Length;
        if (index == 0)
        {
            for (int i = 0; i < bag.Length - 1; i++)
            {
                int end = attack > 0 && i < 2 ? bag.Length - 2 : bag.Length;
                int next = Random.Range(i, end);
                (bag[i], bag[next]) = (bag[next], bag[i]);
            }
        }
        attack++;
        return bag[index];
    }

    void TrainBarrel(int index, Vector3 target, float weight)
    {
        var gun = body.guns[index];
        var aim = Quaternion.FromToRotation(body.tips[index].position - gun.position, target - gun.position);
        gun.rotation = Quaternion.Slerp(Quaternion.identity, aim, weight) * gun.rotation;
    }

    void BatBomb(Vector3 direction)
    {
        Bomb.Push(direction);
        effects.Clash(Bomb.Center, Enraged ? 1.35f : 1.8f, 16);
        sound.Play(Enraged ? "hit" : "heavy");
    }

    int TickBomb(float dt, bool evading)
    {
        bool exploded = Bomb.Tick(dt, anchor.position);
        Vector3 ground = exploded ? Bomb.Center : Bomb.BlastPoint;
        ground.y = 0;
        bool danger = Vector3.Distance(player, ground) <= OmegaBomb.Radius;
        if (!exploded)
        {
            // 1페이즈에서 받아친 폭탄은 바닥 원과 함께 발밑 경고도 거둔다.
            if (danger && (Enraged || !Bomb.Pushed)) Warn(Bomb.Remaining);
            return 0;
        }
        bool counter = Bomb.Pushed && (Bomb.DirectHit || Vector3.Distance(anchor.position, ground) <= OmegaBomb.Radius);
        blast.Burst(Bomb.Center, counter);
        shrapnel.Burst(Bomb.Center, counter, skipBombWaves: Bomb.Center.y > 2);
        sound.Play("detonate", .9f);
        shake = Max(shake, counter ? 1.15f : .78f);
        if (counter)
        {
            if (Enraged)
            {
                float before = hp;
                DamageBody(88);
                CounterDamage = RoundToInt(before - hp);
            }
            else
            {
                CounterDamage = 0;
                BlastGuns();
            }
            if (!Transitioning) CounterFlash = 1;
            BowImpact = 1;
        }
        rest = Enraged ? (easy ? 1.48f : .85f) : Recovery;
        // 근접해서 받아친 폭탄이 보스에 닿았을 때는 반격한 플레이어를 보호한다.
        return danger && !evading && (Enraged || !counter) ? 30 : 0;
    }

    void ClearEmbers()
    {
        foreach (var ember in embers) ember.localScale = Vector3.zero;
    }

    /// <summary>1페이즈의 장전, 발사와 폰 낙하를 상체와 양팔의 동작에 맞춘다.</summary>
    void FirstPhase(float dt)
    {
        float f = body.frame;
        Face(anchor, player, dt * (f < 28 ? 105 : 52));
        StepAcross(2, body.action == "Throw" ? 65 : 56);
        if (body.action is not ("Throw" or "Fork"))
        {
            float next = body.action == "Fan" ? 95 : body.action == "DropRank" ? 116 : 75;
            StepAcross(next, next + 65, true);
        }

        float pose = SmoothStep(0, 1, InverseLerp(0, 30, f)) * SmoothStep(0, 1, InverseLerp(body.length, body.length - 27, f));
        var chest = body.rig.Bone("Thorax");
        float twist = body.action switch
        {
            "SiegePair" => 19 * (1 - 2 * SmoothStep(0, 1, InverseLerp(63, 89, f))),
            "Fan" => 12 - 35 * SmoothStep(0, 1, InverseLerp(59, 98, f))
                + 28 * SmoothStep(0, 1, InverseLerp(147, 160, f)),
            "WingBurst" => 8 * Sin(f * PI / 36),
            "File" => -20 * Ease(60, 82, f) + 32 * Ease(90, 119, f),
            _ => 0
        };
        chest.rotation = Quaternion.AngleAxis(twist * pose, Vector3.up) * chest.rotation;
        switch (body.action)
        {
            case "SiegePair":
                // 먼저 후방을 넓게 막고, 파고든 플레이어 앞에 두 번째 포격 선을 놓는다.
                ShoulderShot(2, 60, false);
                ShoulderShot(3, easy ? 135 : 109, false);
                break;
            case "Fan":
                ShoulderShot(2, 58, true);
                DelayedShot();
                break;
            case "Castle":
                RookMarch(36);
                ShoulderShot(2, 162, true);
                break;
            case "File":
                FileBarrage(pose);
                break;
            case "WingBurst":
                WingBurst(pose);
                break;
            case "DropRank":
                for (int i = 0; i < 2; i++)
                {
                    var gun = body.guns[i + 2];
                    gun.rotation = Quaternion.AngleAxis(-32 * pose * SmoothStep(1, 0, InverseLerp(70, 90, f)), anchor.right) * gun.rotation;
                    float raise = pose * SmoothStep(1, 0, InverseLerp(46, 67, f));
                    LiftArm(i, raise, 6.3f, 11);
                }
                if (body.previous < 28 && f >= 28) rank.Fire(anchor.position, player, !easy, true);
                if (body.previous < 66 && f >= 66) shake = Max(shake, .48f);
                RookMarch(116);
                break;
            case "Throw":
                ThrowBomb(pose);
                break;
            case "Fork":
                BombFork(pose);
                break;
        }

        Watch(body);
        if (f < body.length) return;
        if (body.action == "Throw" && !easy && Bomb.Active && !Bomb.Pushed)
        {
            body.Play("Fork");
            return;
        }
        if (!ShotBlocked && (body.action is "SiegePair" or "DropRank" or "Fan" or "Castle" or "File"))
            exposure = exposureDuration = easy ? 2 : 1.55f;
        ClearEmbers();
        body.Play("Idle");
        rest = Recovery;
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

    /// <summary>주포를 벌려 양쪽 세로줄을 먼저 치고, 비워 둔 통로를 한 박자 뒤에 닫는다.</summary>
    void FileBarrage(float pose)
    {
        const int first = 67;
        float f = body.frame;
        int latch = easy ? 37 : 46;
        int second = easy ? 125 : scale < 1 ? 114 : 109;
        float flight = easy ? .64f : .54f;
        if (body.previous < latch)
        {
            body.salvoCenter = player;
            body.salvoAxis = (player - anchor.position).normalized * 17;
        }
        if (body.previous < latch && f >= latch) sound.Play("rammer");
        if (body.previous < second - 20 && f >= second - 20) sound.Play("charge");

        float spreadArms = pose * (1 - Ease(first + 5, second - 5, f));
        for (int i = 0; i < 2; i++)
            LiftArm(i, spreadArms, 8.2f, 9.2f, 2.3f);

        bool middle = body.previous >= first;
        int fire = middle ? second : first;
        int centerGun = integrity[2] > 0 ? 2 : 3;
        float halfWidth = middle ? (easy ? 4.15f : 5.1f) : (easy ? 6.1f : 6.85f);
        var wing = body.salvoAxis;
        var side = Vector3.Cross(Vector3.up, wing.normalized);
        bool blocked = ShotBlocked;
        for (int gun = 2; gun < 4; gun++)
        {
            if (integrity[gun] <= 0) continue;
            var outside = body.salvoCenter + side * (gun == 2 ? -8.5f : 8.5f);
            if (middle && gun != centerGun)
            {
                TrainBarrel(gun, outside + Vector3.up * 9, 1 - Ease(first, first + 19, f));
                continue;
            }
            var mark = middle ? body.salvoCenter : outside;
            float load = Ease(middle ? first : 0, fire - 18, f);
            var aim = Vector3.Lerp(outside, mark, load) + Vector3.up * 9;
            TrainBarrel(gun, aim, (middle ? 1 : load) * (1 - Ease(fire, fire + 18, f)));
            if (body.previous >= fire) continue;
            var tip = body.tips[gun].position;
            Heat(gun, f < fire && !blocked ? load : 0, 1.12f, line: true);
            if (blocked)
            {
                if (f >= fire && gun == centerGun) BlockShot(tip);
                continue;
            }
            if (f >= fire)
            {
                shells.FireLine(tip, mark, wing, flight, halfWidth, 2.25f, gun == 2 ? blast : sideBlast,
                    (fire - body.previous) / Fps);
                shake = Max(shake, .65f);
            }
            else if (load > .1f)
            {
                effects.Lane(mark - wing, mark + wing, halfWidth, .38f * load, f < latch);
                if (f >= latch && OmegaShells.ImpactDistance(player - mark, wing) <= halfWidth)
                    Warn((fire - f) / Fps + flight);
            }
        }
    }

    /// <summary>양 주포를 아래로 꺾어 폰 전열 뒤에 점프로 넘는 낮은 룩 대열을 쏜다.</summary>
    void RookMarch(int fire)
    {
        float f = body.frame;
        if (f < fire - 40 || body.previous >= fire + 22) return;
        var ground = Vector3.Lerp(anchor.position, player, .36f);
        float load = SmoothStep(0, 1, InverseLerp(fire - 40, fire - 8, f));
        float recoil = SmoothStep(1, 0, InverseLerp(fire + 3, fire + 22, f));
        if (body.previous < fire - 22 && f >= fire - 22) sound.Play("rammer");
        for (int i = 2; i < 4; i++)
        {
            if (integrity[i] <= 0) continue;
            TrainBarrel(i, ground, load * recoil);
            Heat(i, f < fire && !ShotBlocked ? load : 0, .89f);
        }
        if (f < fire || body.previous >= fire) return;
        var left = body.tips[integrity[2] > 0 ? 2 : 3].position;
        var right = body.tips[integrity[3] > 0 ? 3 : 2].position;
        if (ShotBlocked) BlockShot(left);
        else sweep.Fire(left, right, player, true);
    }

    /// <summary>어깨의 축을 중심으로 조준하고, 발사한 포의 반동을 상체로 받아낸다.</summary>
    void ShoulderShot(int gun, int fire, bool fan)
    {
        float f = body.frame;
        bool follow = !fan && gun == 3 && !easy;
        int start = fire - (fan ? 56 : follow ? 44 : 52);
        if (f < start || body.previous >= fire + 17) return;
        if (integrity[gun] <= 0)
        {
            embers[gun].localScale = Vector3.zero;
            return;
        }

        // 첫 폭발을 보고 방향을 바꿀 수 있도록 두 번째 조준은 첫 착탄 직후에 고정한다.
        int latch = fire - (fan ? (easy ? 21 : 15) : follow ? 16 : easy ? 30 : scale < 1 ? 24 : 21);
        float radius = easy ? 5.1f : scale < 1 ? 5.95f : 6.2f;
        if (body.previous < latch)
        {
            var toPlayer = player - anchor.position;
            if (fan)
                body.marks[gun] = anchor.position + toPlayer.normalized * Max(9, toPlayer.magnitude) + Vector3.up * 1.35f;
            else
            {
                var away = toPlayer.normalized;
                // 가까이 붙으면 밖으로, 벽에 몰리면 안으로 피할 공간을 먼저 확보한다.
                var retreat = player + away * 5.8f;
                bool wall = Court.ClampPlayer(retreat) != retreat;
                bool far = toPlayer.magnitude >= 10.5f && (gun == 2 || wall);
                float bias = far ? 1.8f : wall ? -3.1f : -1.8f;
                body.marks[gun] = player + away * bias;
                body.salvoAxis = Vector3.Cross(Vector3.up, away) * 14;
                body.salvoCenter = player;
            }
        }
        Vector3 target = body.marks[gun];
        float arc = !fan && Vector3.Dot(target - body.salvoCenter, target - anchor.position) > 0 ? 3.4f : 0;
        float ready = SmoothStep(0, 1, InverseLerp(start, latch - 5, f));
        float recover = SmoothStep(0, 1, InverseLerp(fire + 3, fire + 17, f));
        var barrel = body.guns[gun];
        var tip = body.tips[gun];
        float kick = body.firing && f >= fire ? SmoothStep(0, 1, InverseLerp(fire, fire + 3, f)) - recover : 0;
        float brace = ready * (1 - recover);
        var chest = body.rig.Bone("Thorax");
        chest.rotation = Quaternion.AngleAxis((fan ? 4.8f : 2.4f) * brace - 8 * kick, anchor.right) * chest.rotation;
        TrainBarrel(gun, target + Vector3.up * (4 * arc), brace);
        barrel.position -= (tip.position - barrel.position).normalized * (.16f * brace + .72f * kick);
        if (body.previous >= fire) return;
        if (ShotBlocked)
        {
            body.firing = false;
            embers[gun].localScale = Vector3.zero;
            if (f >= fire) BlockShot(tip.position);
            return;
        }

        float flight = fan ? (easy ? .59f : scale < 1 ? .5f : .43f)
            : follow ? (scale < 1 ? .43f : .4f) : easy ? .66f : scale < 1 ? .55f : .51f;
        if (body.previous < latch && f >= latch) sound.Play("rammer", .85f);
        if (f < fire)
        {
            float t = InverseLerp(start, fire, f);
            Heat(gun, SmoothStep(0, 1, t * 1.65f), fan ? 1.12f : .98f, line: !fan, fan: fan);
            if (!fan) effects.Glint(tip.position, t);
            if (fan && t >= .2f)
            {
                float contact = shells.Scatter(tip.position, target, flight, !easy, f >= latch, false, 0);
                if (f >= latch && contact > 0) Warn((fire - f) / Fps + contact);
            }
            else if (!fan && t >= .2f)
            {
                effects.Lane(target - body.salvoAxis, target + body.salvoAxis, radius, .38f * InverseLerp(latch, fire, f), f < latch);
                if (f >= latch && OmegaShells.ImpactDistance(player - target, body.salvoAxis) <= radius)
                    Warn((fire - f) / Fps + flight);
            }
            return;
        }
        embers[gun].localScale = Vector3.zero;
        body.firing = true;
        float delay = (fire - body.previous) / Fps;
        if (fan) shells.Scatter(tip.position, target, flight, !easy, true, true, delay);
        else shells.FireLine(tip.position, target, body.salvoAxis, flight, radius, arc, blast, delay);
        shake = Max(shake, fan ? .48f : .56f);
    }

    /// <summary>산탄 뒤에 주포를 뒤로 당긴 채 버티다가 양팔을 열며 마지막으로 겨눈 한 곳을 폭파한다.</summary>
    void DelayedShot()
    {
        const int fire = 160;
        float f = body.frame;
        if (f < 68 || body.previous >= 187 || integrity[3] <= 0) return;
        int latch = easy ? 143 : 151;
        float flight = easy ? .48f : scale < 1 ? .34f : .3f;
        float radius = easy ? 4.35f : scale < 1 ? 5.15f : 5.45f;
        float load = SmoothStep(0, 1, InverseLerp(68, 98, f));
        float hold = load * SmoothStep(1, 0, InverseLerp(147, fire, f));
        float kick = body.firing ? SmoothStep(0, 1, InverseLerp(fire, 164, f)) * SmoothStep(1, 0, InverseLerp(164, 187, f)) : 0;
        for (int i = 0; i < 2; i++) LiftArm(i, hold, 2.8f, 11.6f, 4.5f);
        if (body.previous < latch) body.marks[3] = player;
        Vector3 target = body.marks[3];
        var chest = body.rig.Bone("Thorax");
        chest.rotation = Quaternion.AngleAxis(-12 * hold - 15 * kick, anchor.right) * chest.rotation;
        var barrel = body.guns[3];
        var tip = body.tips[3];
        barrel.position -= anchor.forward * (1.8f * hold + 1.1f * kick);
        TrainBarrel(3, target, load * SmoothStep(1, 0, InverseLerp(163, 187, f)));
        if (body.previous >= fire) return;
        if (ShotBlocked)
        {
            body.firing = false;
            embers[3].localScale = Vector3.zero;
            if (f >= fire) BlockShot(tip.position);
            return;
        }
        if (body.previous < 94 && f >= 94) sound.Play("charge");
        if (body.previous < 147 && f >= 147) sound.Play("rammer");
        Heat(3, f < fire ? SmoothStep(0, 1, InverseLerp(84, 145, f)) : 0, 1.24f);
        if (f >= 108 && f < fire)
            effects.Circle(target, radius, .38f * InverseLerp(latch, fire, f), f < latch);
        if (f < latch) return;
        if (f < fire)
        {
            effects.Glint(tip.position, InverseLerp(latch, fire, f));
            if (Vector3.Distance(target, player) <= radius) Warn((fire - f) / Fps + flight);
            return;
        }
        body.firing = true;
        shells.Fire(tip.position, target, flight, radius, 34, 0, blast, (fire - body.previous) / Fps);
        shake = Max(shake, .8f);
    }

    /// <summary>허리포를 견착해 연사한 뒤 한 박자 쉬고, 마지막 두 발은 달리던 길을 앞질러 막는다.</summary>
    void WingBurst(float pose)
    {
        float f = body.frame;
        bool blocked = ShotBlocked;
        float raise = SmoothStep(0, 1, InverseLerp(62, 86, f)) * SmoothStep(1, 0, InverseLerp(175, 195, f));
        float close = SmoothStep(0, 1, InverseLerp(134, 157, f)) * SmoothStep(1, 0, InverseLerp(174, 193, f));
        if (body.previous < 86 && f >= 86) sound.Play("rammer", .85f);
        if (body.previous < 159 && f >= 159) sound.Play("rammer");
        for (int gun = 0; gun < 2; gun++)
        {
            // 막판에 양팔을 벌려 가운데로 모이는 두 포구가 가려지지 않게 한다.
            LiftArm(gun, raise, 5.9f + .8f * close, 8.2f - .7f * close, 3.6f);
            var barrel = body.guns[gun];
            float side = gun == 0 ? -1 : 1;
            float swing = Sin(PI * pose);
            var socket = Vector3.Lerp(body.guns[gun + 2].position, body.tips[gun + 2].position, .51f) - Vector3.up * 1.55f;
            var shoulder = body.guns[gun + 2];
            shoulder.rotation = Quaternion.AngleAxis(-54 * raise, anchor.right) * shoulder.rotation;
            barrel.position = Vector3.Lerp(barrel.position, socket, pose)
                + (anchor.forward * 1.12f + anchor.right * side * .48f) * swing
                + (Vector3.up * .9f - anchor.right * side * 1.85f) * close;
            TrainBarrel(gun, player + Vector3.up * 1.35f, pose);
            if (integrity[gun] <= 0)
            {
                embers[gun].localScale = Vector3.zero;
                continue;
            }

            for (int shot = gun; shot < 8; shot += 2)
            {
                bool finish = shot >= 6;
                int at = finish ? 174 : shot < 2 ? 55 + shot * 13 : 96 + (shot - 2) * 12;
                if (f < at - 39 || body.previous >= at + 10) continue;
                int latch = finish ? 159 : at - (easy ? 16 : 9);
                if (body.previous < latch)
                {
                    // 두 포가 모일 때의 이동 속도만 쓴다. 장전음 뒤에는 궤도를 고치지 않는다.
                    float ahead = finish ? (easy ? .62f : .65f)
                        : shot < 2 ? 0 : shot < 4 ? (easy ? .26f : .33f) : (easy ? .47f : .49f);
                    Vector3 lead = velocity * ahead;
                    body.marks[shot] = Court.ClampPlayer(player + lead) + Vector3.up * 1.35f;
                }
                Vector3 target = body.marks[shot];
                float kick = SmoothStep(0, 1, InverseLerp(at, at + 2, f)) - SmoothStep(0, 1, InverseLerp(at + 2, at + 10, f));
                barrel.position -= anchor.forward * (.8f * kick);
                if (body.previous >= at) continue;
                TrainBarrel(gun, target, 1);
                Heat(gun, f >= at || blocked ? 0 : InverseLerp(at - 30, at - 5, f), finish ? .86f : .52f);
                float diameter = finish ? 3.1f : shot < 2 || easy ? 1.42f : scale < 1 ? 2.04f : 2.2f;
                float flight = easy ? .6f : .38f;
                if (f < at)
                {
                    if (!blocked && f >= at - 22)
                    {
                        float contact = shells.PreviewBolt(body.tips[gun].position, target, diameter, flight, f >= latch);
                        if (f >= latch && contact > 0) Warn((at - f) / Fps + contact);
                    }
                    break;
                }
                if (blocked)
                {
                    if (ShotBlocked) BlockShot(body.tips[gun].position);
                }
                else
                {
                    shells.FireBolt(body.tips[gun].position, target, flight, diameter, finish ? 24 : 14, (at - body.previous) / Fps);
                    shake = Max(shake, finish ? .44f : .19f);
                }
                break;
            }
        }
    }

    /// <summary>폭탄을 두고 옆으로 달아나는 길을 두 주포로 막는다. 발사 전에 받아치면 양쪽 모두 장전을 푼다.</summary>
    void BombFork(float pose)
    {
        const int latch = 119, fire = 144;
        const float flight = .57f;
        float f = body.frame;
        if (body.previous < fire && (Bomb.Pushed || !Bomb.Active))
        {
            ClearEmbers();
            body.Play("Idle");
            rest = Recovery;
            return;
        }
        if (ShotBlocked && body.previous < fire)
        {
            ClearEmbers();
            if (f >= fire) BlockShot(body.tips[integrity[2] > 0 ? 2 : 3].position);
            return;
        }

        float radius = scale < 1 ? 6.1f : 6.55f;
        float load = SmoothStep(0, 1, InverseLerp(62, latch, f));
        if (body.previous < 62 && f >= 62) sound.Play("charge");
        if (body.previous < latch && f >= latch) sound.Play("rammer");
        for (int gun = 2; gun < 4; gun++)
        {
            LiftArm(gun - 2, pose, 7.3f, 7.8f, 1.7f);
            if (integrity[gun] <= 0) continue;
            float side = gun == 2 ? -1 : 1;
            if (body.previous < latch)
            {
                var right = Vector3.Cross(Vector3.up, player - anchor.position).normalized;
                body.marks[gun] = player + right * (side * 8.5f);
            }
            var target = body.marks[gun];
            var barrel = body.guns[gun];
            var tip = body.tips[gun];
            barrel.rotation = Quaternion.AngleAxis(34 * side * pose, Vector3.up) * barrel.rotation;
            TrainBarrel(gun, target, load * pose);
            if (body.previous >= fire) continue;
            Heat(gun, f < fire ? load : 0, 1.05f);
            if (f >= 85 && f < fire)
                effects.Circle(target, radius, .38f * InverseLerp(latch, fire, f), f < latch);
            if (f >= fire)
            {
                shells.Fire(tip.position, target, flight, radius, 32, 0, gun == 2 ? blast : sideBlast, (fire - body.previous) / Fps);
                shake = Max(shake, .68f);
            }
            else if (f >= latch)
            {
                if (Vector3.Distance(player, target) <= radius) Warn((fire - f) / Fps + flight);
            }
        }
    }

    /// <summary>비숍 팔을 뒤로 젖혔다가 앞으로 뻗으며 손에서 시한폭탄을 놓는다.</summary>
    void ThrowBomb(float pose)
    {
        const int release = 65;
        float f = body.frame;
        if (body.previous == 0) bombGun = integrity[2] > 0 ? 2 : 3;
        int hand = bombGun - 2;
        float swing = SmoothStep(0, 1, InverseLerp(46, 72, f));
        var gun = body.guns[bombGun];
        gun.rotation = Quaternion.AngleAxis(-44 * pose, anchor.right) * gun.rotation;
        LiftArm(hand, pose, Lerp(5.6f, 4.25f, swing), Lerp(11.2f, 8.7f, swing), Lerp(-1.8f, 5.5f, swing));
        LiftArm(1 - hand, pose, 5.6f, 7.8f);
        if (f < 9 || body.previous >= release) return;
        if (integrity[bombGun] <= 0)
        {
            Bomb.Clear();
            return;
        }

        var elbow = bishops[hand];
        Vector3 point = elbow.position + elbow.up * .68f + anchor.forward * 1.94f;
        if (body.previous < 9) sound.Play("charge");
        if (body.previous < 46 && f >= 46) sound.Play("rammer");
        if (f < release)
        {
            Bomb.Hold(point, InverseLerp(9, 26, f));
            return;
        }
        if (ShotBlocked)
        {
            Bomb.Clear();
            BlockShot(point);
        }
        else Bomb.Launch(point, anchor.position, player, thrown: true);
    }

    void BlockShot(Vector3 muzzle)
    {
        ShotBlocked = false;
        effects.Clash(muzzle, 1.65f, 16);
        sound.Play("break", .65f);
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
