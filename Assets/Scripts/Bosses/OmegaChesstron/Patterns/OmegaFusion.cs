using UnityEngine;
using static UnityEngine.Mathf;

// 두 기체의 합체 과정과 합체 중 연속 포격, 결합부 파괴에 따른 분리를 처리한다.
internal sealed partial class OmegaChesstron
{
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
