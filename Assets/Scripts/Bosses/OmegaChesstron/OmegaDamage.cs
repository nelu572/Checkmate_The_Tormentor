using UnityEngine;
using static UnityEngine.Mathf;

// 무기별 피격 판정과 기체별 부위 파괴, 그로기와 기상 반격을 처리한다.
internal sealed partial class OmegaChesstron
{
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
        bool broken = ApplyGunDamage(hit, arrowPower, point);
        FinishGunDamage(broken);
        BowImpact = broken ? 1 : .42f;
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
        if (Broken >= PawnGoal) KnockDown();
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
        float nearest = PlayerWeapons.SwordReach;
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
        // 1페이즈에서 검은 폭탄을 받아치거나 그로기 중인 나이트를 공격할 때만 유효하다.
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
        if (!Fallen) return false;
        TryPart(KingPoint, 1.28f, -1);
        if (!found) return false;
        heavy = true;
        DamageBody((finisher ? 39 : 25) * (1.24f - scale * .4f));
        effects.Clash(contact);
        sound.Play("heavy");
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
            Transitioning = true;
            return;
        }
        if (hp <= limit) StartWake();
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
}
