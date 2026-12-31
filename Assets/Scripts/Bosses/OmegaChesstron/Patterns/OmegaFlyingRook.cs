using UnityEngine;
using static UnityEngine.Mathf;

// 공중 룩의 추락과 재이륙, 비행 경로와 엄호 사격을 처리한다.
internal sealed partial class OmegaChesstron
{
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
}
