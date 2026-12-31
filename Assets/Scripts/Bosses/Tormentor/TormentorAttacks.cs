using UnityEngine;
using static UnityEngine.Mathf;
using static TormentorRig.Motion;
using Motion = TormentorRig.Motion;

// 거리에 따라 공격과 후속타를 고르고 모션에 맞춰 추격, 예고와 타격을 처리한다.
public sealed partial class Tormentor
{
    /// <summary>직전 연계와 겹치지 않고 현재 거리에서 닿는 공격 중 하나를 고른다.</summary>
    Motion ChooseAttack(Vector3 player, float distance)
    {
        Motion choice = Idle;
        int count = 0;
        foreach (var action in Enraged ? Second : First)
        {
            if (action == previousAttack || previousAttack == Jump && action is Slam or Combo
                || previousAttack == Dash && action is Sweep or ArmClub) continue;
            bool available = action switch
            {
                Stomp => pawns[0] > 0 && distance <= 16.6f,
                PawnOrbit => pawns[0] > 0 && distance <= BowRange + .6f,
                Dash => distance >= 8.5f && distance <= DashReach + 2 &&
                    SegmentDistance(player, transform.position, InsideBoard(transform.position + transform.forward * DashReach)) <= DashWidth,
                Jump => distance >= 7 && distance <= 30,
                KingDrop => distance >= 7 && distance <= 27,
                StompBarrage => distance <= 12,
                _ => distance <= MeleeRange
            };
            if (available && Random.Range(0, ++count) == 0) choice = action;
        }
        return choice;
    }

    void Chase(float dt, Vector3 player)
    {
        Vector3 delta = player - transform.position;
        Vector3 dir = delta.normalized;
        FacePlayer(delta, dt);
        recovery -= dt;
        float distance = delta.magnitude;
        float gap = distance - (BowRange - 1.5f);
        float travel = 0;
        if (wave < 0)
        {
            // 계속 물러나는 플레이어에게는 돌진 거리까지 기다리지 않고 장거리 공격을 허용한다.
            if (recovery <= 0 && (gap <= .5f || recovery <= -.28f) && Vector3.Dot(transform.forward, dir) > .97f)
            {
                transform.forward = dir;
                Motion action = ChooseAttack(player, distance);
                if (action != Idle)
                {
                    previousAttack = action;
                    if (action is Sweep or Slam or ArmClub or Combo or Stomp or StompBarrage) BeginMelee(action, distance);
                    else
                    {
                        if (action == Jump) start = transform.position;
                        Begin(action);
                    }
                    return;
                }
                // 판 끝에서 돌진이나 점프가 모두 막혀도 근접 사거리까지 추격한다.
                gap = distance - 12;
            }
            if (gap > 0 && (previousAttack != Idle || recovery <= 0))
            {
                float speed = distance > 22 ? 10.8f : Enraged ? 9 : 7.6f;
                Vector3 p = InsideBoard(transform.position + dir * Min(gap, speed * dt));
                travel = Vector3.Distance(transform.position, p);
                transform.position = p;
            }
        }

        var pose = travel > 0 ? Walk : Enraged ? RageIdle : Idle;
        if (motion != pose) Begin(pose);
        float prev = frame;
        frame += (pose == Walk ? Min(travel / 3.45f, dt * 2.5f) : dt) * TormentorRig.Fps;
        if (pose == Walk && FloorToInt(prev / 30) != FloorToInt(frame / 30))
        {
            audioFx.Play("step");
            Tremor = .25f;
        }
        frame %= rig.Frames(motion);
        rig.Sample(motion, frame);
    }

    void FacePlayer(Vector3 delta, float dt, float speed = 185)
    {
        if (delta.sqrMagnitude > .001f)
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(delta), speed * dt);
    }

    /// <summary>준비 동작에서만 이동 경로를 앞질러 조준하고, 마지막 예고와 실제 판정은 같은 위치에 고정한다.</summary>
    void AimAttack(Vector3 player, float dt)
    {
        Vector3 Lead(float seconds) => Court.ClampPlayer(player + playerVelocity * seconds);
        switch (motion)
        {
            case Dash when last < (Enraged ? 27 : 22):
                FacePlayer(Lead(.5f) - start, dt, 130);
                var destination = InsideBoard(start + transform.forward * DashReach);
                if ((destination - start).sqrMagnitude >= .01f) end = destination;
                transform.forward = end - start;
                break;
            case Jump when last < (Enraged ? 80 : 72):
                end = InsideBoard(Lead(.38f) - transform.forward * 1.5f);
                break;
            case KingDrop when last < 62:
                dropShift = Lead(.42f) - World(dropPoint);
                break;
            case Slam when last < 36:
            case Combo when last < 20:
                var offset = Lead(.34f) - start;
                FacePlayer(offset, dt, 115);
                AimStep(offset.magnitude);
                break;
            case Sweep when last < 39:
            case ArmClub when last < 102:
            case Combo when last >= 54 && last < 84:
                FacePlayer(player - transform.position, dt, 110);
                // 앞발을 딛기 전에만 보폭을 고쳐서 회피할 때 끝까지 따라오지 않게 한다.
                if (frame < (motion == Sweep ? 28 : motion == Combo ? 76 : 84))
                    AimStep(Vector3.Distance(start, Lead(.25f)));
                break;
            case PawnOrbit when last < 42:
                FacePlayer(player - transform.position, dt, 110);
                break;
        }
    }

    /// <summary>돌진과 점프가 끝날 때의 거리에 따라 근접 공격이나 멀리 닿는 후속타를 고른다.</summary>
    bool TryFollowUp(Vector3 player)
    {
        Vector3 delta = player - transform.position;
        float distance = delta.magnitude;
        if (Vector3.Dot(transform.forward, delta.normalized) < .92f) return false;
        if (distance > BowRange || distance > MeleeRange && pawns[0] <= 0) return false;

        transform.forward = delta.normalized;
        Motion action = motion == Jump ? (Enraged ? Combo : Slam) : (Enraged ? ArmClub : Sweep);
        if (distance > MeleeRange) action = Enraged ? PawnOrbit : Stomp;
        else if (Enraged && distance < 8 && Broken == 0 && Random.value < .4f) action = StompBarrage;
        if (action == PawnOrbit) Begin(action);
        else BeginMelee(action, distance);
        return true;
    }

    void BeginMelee(Motion action, float distance)
    {
        start = transform.position;
        Begin(action);
        AimStep(distance);
    }

    void AimStep(float distance)
    {
        var (stopAt, stride) = motion switch
        {
            Sweep => (7.3f, 11f),
            ArmClub => (9.6f, 11.5f),
            Combo when frame >= 54 => (6.1f, 4.5f),
            Combo => (comboPoint.z, 10.5f),
            Slam => (5.2f, 11f),
            _ => (4.5f, 7.75f)
        };
        Vector3 step = transform.forward * Clamp(distance - stopAt, 0, stride);
        if (motion == Combo && frame < 54) step -= transform.right * comboPoint.x;
        end = InsideBoard(start + step);
    }

    void Advance(float from, float until)
    {
        float t = SmoothStep(0, 1, InverseLerp(from, until, frame));
        transform.position = Vector3.Lerp(start, end, t);
    }

    bool Crossed(float impact) => last < impact && frame >= impact;

    void Impact(Vector3 point, string cue = "slam")
    {
        audioFx.Play(cue);
        Tremor = 1;
        effects.Sparks(point + Vector3.up * .14f, true);
    }

    void StartWave(Vector3 center, bool directHit = false)
    {
        waveCenter = center;
        wave = 0;
        // 발에 직접 맞은 플레이어는 같은 발에서 퍼지는 충격파로 다시 맞지 않는다.
        wavePassed = directHit;
    }

    int Attack(Vector3 feet, float distance, bool evading, float dt)
    {
        var player = Ground(feet);
        switch (motion)
        {
            case Slam:
                Advance(10, 64);
                return Punch(feet, 76, 32);
            case Sweep:
                Advance(2, 47);
                return Swing(feet, 66, 28);
            case Stomp:
                Advance(10, 68);
                return GroundHit(player, end + transform.rotation * stompPoint, 4.5f, 82, 30);
            case Jump:
                Advance(52, 126);
                if (Crossed(44)) audioFx.Play("sweep");
                return GroundHit(player, end, 7.3f, 134, 36, "land");
            case Dash:
            case DashBrake:
                return Charge(player, distance, evading);
            case PhaseRoar:
                Advance(6, 48);
                transform.rotation = Quaternion.Slerp(roarFrom, roarFacing, SmoothStep(0, 1, frame / 42));
                if (Crossed(56))
                {
                    waveCenter = Ground(rig.RightHand.TransformPoint(Vector3.up * 3.45f));
                    Impact(waveCenter);
                }
                // 전투 중의 점프 회피용 충격파와 달리 피해 없이 시점과 위치만 밀어낸다.
                if (frame >= 56 && frame < 118)
                {
                    float contact = Vector3.Distance(pushFrom, waveCenter);
                    float radius = contact * InverseLerp(56, ShockContact, frame) + 22 * PushProgress;
                    effects.Surge(waveCenter, radius, InverseLerp(56, 118, frame));
                }
                if (Crossed(ShockContact))
                {
                    audioFx.Play("surge");
                    Tremor = 1.3f;
                }
                if (Crossed(132)) audioFx.Play("roar");
                if (frame >= 148 && frame < 230) Tremor = .45f;
                break;
            case Combo:
                if (last < 54)
                {
                    Advance(4, 48);
                    int first = Punch(feet, 54, 26);
                    if (Crossed(54))
                    {
                        start = end = transform.position;
                        connected = false;
                    }
                    return first;
                }
                Advance(60, 96);
                return Swing(feet, 108, 22);
            case ArmClub:
                Advance(55, 109);
                if (Crossed(52)) audioFx.Play("stagger");
                return Swing(feet, 132, 34);
            case PawnOrbit:
                return OrbitStrike(player);
            case KingDrop:
                float flight = InverseLerp(46, 100, frame) * InverseLerp(rig.Frames(KingDrop), KingRecall, frame);
                rig.Head.position += dropShift * SmoothStep(0, 1, flight);
                return GroundHit(player, World(dropPoint) + dropShift, 5, KingImpact, 36, "land");
            case StompBarrage:
                Advance(0, 38);
                return Barrage(player);
            case Stagger:
                if (Crossed(48)) Impact(Ground(CrownPoint), "land");
                if (wakeImpact <= TormentorRig.Fps && Crossed(rig.Frames(Stagger) + holdFrames + wakeImpact - TormentorRig.Fps))
                    audioFx.Play("windup");
                break;
            case StaggerRecover:
                if (Crossed(wakeImpact - TormentorRig.Fps)) audioFx.Play("windup");
                if ((wakeMotion is WakeVaultL or WakeVaultR) && Crossed(35)) RestorePawns();
                if (frame < wakeImpact) break;
                return WakePulse(feet, dt, evading);
        }
        return 0;
    }

    int GroundHit(Vector3 player, Vector3 center, float radius, int at, int damage, string cue = "slam")
    {
        bool pulse = motion == Stomp || motion == Jump && Enraged;
        if (frame < at)
        {
            float progress = frame / at;
            effects.Circle(center, radius, progress);
            if (pulse) effects.Ring(center, 2, .35f, progress);
            if (frame > at - 36 && motion is KingDrop or Jump)
            {
                var part = motion == KingDrop ? rig.Head : rig.Feet[0];
                effects.Glint(part.TransformPoint(Vector3.up * (motion == KingDrop ? 1.4f : 2.6f)), progress);
            }
        }
        if (!Crossed(at)) return 0;
        Impact(center, cue);
        bool direct = Vector3.Distance(player, center) <= radius;
        if (pulse) StartWave(center, direct);
        return direct ? damage : 0;
    }

    int Punch(Vector3 feet, int at, int damage)
    {
        if (last >= at) return 0;
        var hand = rig.RightHand;
        bool hit = ArmContact(hand, feet, at - 8, at);
        if (Crossed(at))
        {
            var point = Ground(hand.TransformPoint(Vector3.up * 3.45f));
            Impact(point);
            if (motion == Slam) StartWave(point, connected);
        }
        return hit ? damage : 0;
    }

    /// <summary>팔의 움직임을 준비 중에 정한 거리로 유도하고, 본이 움직인 경로에서만 타격한다.</summary>
    int Swing(Vector3 feet, int at, int damage)
    {
        if (frame < at - 46 || last >= at + 19) return 0;
        var hand = motion == Sweep ? rig.RightHand : rig.LeftHand;
        if (last < at - 20)
            swingDistance = Clamp(Vector3.Distance(Ground(feet), end), 3.65f, motion == ArmClub ? 11.2f : 8.4f);

        float side = motion == Combo ? -1 : 1;
        float angle = Lerp(52, -52, InverseLerp(at - 8, at + 8, frame));
        var dir = Quaternion.Euler(0, side * angle, 0) * transform.forward;
        var target = transform.position + dir * swingDistance + Vector3.up * 1.35f;
        float weight = SmoothStep(0, 1, InverseLerp(at - 20, at - 8, frame))
            * SmoothStep(1, 0, InverseLerp(at + 8, at + 19, frame));
        rig.AimPiece(motion, target, weight);
        if (Crossed(at - 10)) audioFx.Play("sweep");
        if (Crossed(at)) Tremor = .32f;
        return ArmContact(hand, feet, at - 8, at + 8) ? damage : 0;
    }

    /// <summary>팔 각 단면의 상대 이동 선분과 플레이어의 세로 캡슐 사이 거리를 검사한다.</summary>
    bool ArmContact(Transform hand, Vector3 feet, float from, float until)
    {
        if (connected || last >= until) return false;
        // 가장 이른 접촉 시점까지 남은 시간과 실제 주먹 중심을 예고 UI에 넘긴다.
        if (frame < from)
            ArmCue = (hand.TransformPoint(Vector3.up * ArmShape[^1].along), InverseLerp(from - 44, from, frame));

        for (int i = 0; i < ArmShape.Length; i++)
        {
            var (along, radius) = ArmShape[i];
            Vector3 prev = armPath[i];
            Vector3 now = hand.TransformPoint(Vector3.up * along) - feet;
            armPath[i] = now;
            if (frame < from) continue;

            Vector3 a = Vector3.Lerp(prev, now, InverseLerp(last, frame, from));
            Vector3 b = Vector3.Lerp(prev, now, InverseLerp(last, frame, until));
            Vector3 horizontal = Ground(b - a);
            float t = Clamp01(-Vector3.Dot(a, horizontal) / Max(.00001f, horizontal.sqrMagnitude));
            float y = Clamp(Lerp(a.y, b.y, t), .26f, 1.6f);
            if (SegmentDistance(Vector3.up * y, a, b) > radius + .26f) continue;
            connected = true;
            return true;
        }
        return false;
    }

    /// <summary>회전 중인 폰이 예고한 위치를 스치고 원래 궤도로 돌아간다.</summary>
    int OrbitStrike(Vector3 player)
    {
        if (frame < 26 || frame > 90) return 0;
        const float radius = 2.75f;
        if (last < 50)
            strikeTarget = transform.position + Vector3.ClampMagnitude(player - transform.position, BowRange);
        float t = InverseLerp(26, 70, frame);
        float weight = SmoothStep(0, 1, InverseLerp(50, 70, frame))
            * SmoothStep(1, 0, InverseLerp(70, 90, frame));
        var point = rig.AimPiece(motion, strikeTarget + Vector3.up * 1.35f, weight);
        if (frame < 70)
        {
            effects.Circle(strikeTarget, radius, t);
            effects.Glint(point, t);
        }
        if (Crossed(58)) audioFx.Play("sweep");
        if (!Crossed(70)) return 0;
        Impact(strikeTarget, "heavy");
        return Vector3.Distance(player, strikeTarget) <= radius ? 26 : 0;
    }

    int Charge(Vector3 player, float distance, bool evading)
    {
        // 원본 이동 곡선의 가감속과 예고 시간을 유지하고 판 안쪽에서만 보폭을 늘린다.
        var before = transform.position;
        transform.position = Vector3.Lerp(start, end, distance / dashClipDistance);
        if (frame < 76)
        {
            float progress = Clamp01(frame / 48);
            effects.Lane(start, end, DashWidth, progress);
            if (!connected) effects.Glint(rig.Head.TransformPoint(Vector3.up * 1.5f), progress);
        }
        if (Crossed(48))
        {
            audioFx.Play("sweep");
            effects.Sparks(start, true);
            Tremor = .48f;
        }
        int damage = 0;
        if (frame >= 48 && last < 76 && !connected &&
            SegmentDistance(player, before, transform.position) <= DashWidth)
        {
            connected = true;
            chargeLanded = !evading;
            if (chargeLanded) damage = 30;
        }
        if (Crossed(76))
        {
            if (!chargeLanded) motion = DashBrake;
            else Impact(transform.position, "land");
        }
        if (motion == DashBrake && Crossed(96))
            Impact(Ground(rig.RightHand.TransformPoint(Vector3.up * 3.45f)));
        return damage;
    }

    static float SegmentDistance(Vector3 point, Vector3 a, Vector3 b)
    {
        var dir = b - a;
        float t = Clamp01(Vector3.Dot(point - a, dir) / Max(.00001f, dir.sqrMagnitude));
        return Vector3.Distance(point, a + dir * t);
    }

    int Barrage(Vector3 player)
    {
        int damage = 0;
        var waveOrigin = World(pawns[0] <= 0 ? steps[^1] : pawns[1] <= 0 ? steps[^2] : (steps[^2] + steps[^1]) * .5f);
        if (frame >= 208 && frame < 238)
            effects.Ring(waveOrigin, 2, .35f, InverseLerp(208, 238, frame));
        for (int i = 0; i < Stamps.Length; i++)
        {
            int at = Stamps[i].frame;
            if (pawns[Stamps[i].foot] <= 0 || last >= at || frame < at - 30) continue;
            bool final = at == 238;
            bool pulse = at is 70 or 157;
            float radius = final ? 4.1f : 3.6f;
            Vector3 point = end + transform.rotation * steps[i];
            if (frame < at)
            {
                float t = InverseLerp(at - 30, at, frame);
                effects.Circle(point, radius, t);
                if (pulse) effects.Ring(point, 2, .35f, t);
                continue;
            }
            effects.Sparks(point + Vector3.up * .14f, true);
            if (!final)
            {
                audioFx.Play("step");
                Tremor = .52f;
            }
            if (Vector3.Distance(player, point) <= radius) damage = final || pulse ? 24 : 14;
            if (pulse) StartWave(point, damage > 0);
        }
        if (Crossed(238))
        {
            StartWave(waveOrigin, damage > 0);
            audioFx.Play("land");
            Tremor = 1;
        }
        return damage;
    }
}
