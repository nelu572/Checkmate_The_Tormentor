using UnityEngine;
using static UnityEngine.Mathf;
using static TormentorRig.Motion;

// 검과 화살의 피격 부위를 판정하고 폰 파괴부터 그로기와 기상 반격까지 처리한다.
public sealed partial class Tormentor
{
    void RestorePawns()
    {
        Broken = 0;
        for (int i = 0; i < pawns.Length; i++)
        {
            pawns[i] = PawnDurability;
            flashes[i] = 0;
            rig.PawnState(i, 1, 0);
        }
    }

    /// <summary>조준선과 가장 먼저 만나는 기물에 화살을 붙인다. 노출된 킹은 몸통도 조준할 수 있다.</summary>
    public void Shoot(Vector3 eye, Vector3 direction, Vector3 tip, float pull)
    {
        if (PhaseOver || Transitioning) return;
        float distance = direction.y < 0 ? Min(55, -eye.y / direction.y) : 55;
        arrowTarget = -1;
        void Sphere(int index, Vector3 center, float radius)
        {
            Vector3 offset = center - eye;
            float depth = Vector3.Dot(offset, direction);
            float square = radius * radius - (offset.sqrMagnitude - depth * depth);
            if (depth < 0 || square < 0) return;
            float near = Max(.05f, depth - Sqrt(square));
            if (near >= distance) return;
            distance = near;
            arrowTarget = index;
        }
        if (!Fallen)
        {
            for (int i = 0; i < pawns.Length; i++)
            {
                if (pawns[i] <= 0) continue;
                var foot = rig.Feet[i];
                Sphere(i, foot.TransformPoint(Vector3.up * .46f), .82f);
                Sphere(i, foot.TransformPoint(Vector3.up * 1.43f), .67f);
                Sphere(i, foot.TransformPoint(Vector3.up * 2.45f), 1.02f);
            }
            if (CrownOpen) Sphere(Crown, CrownPoint, .86f);
        }
        if (Fallen || Counter)
        {
            Sphere(ExposedKing, rig.Head.TransformPoint(Vector3.up * .6f), 1.16f);
            Sphere(ExposedKing, rig.Head.TransformPoint(Vector3.up * 1.8f), .83f);
            Sphere(ExposedKing, rig.Head.TransformPoint(Vector3.up * 2.9f), .82f);
            Sphere(ExposedKing, CrownPoint, .92f);
        }
        var point = eye + direction * distance;
        arrowTime = Clamp(distance / Lerp(78, 120, pull), .04f, .24f);
        arrowDamage = Lerp(.18f, 1, pull * pull);
        // 화살이 날아가는 동안 그로기가 풀려도 발사 시점의 피해를 유지한다.
        if (arrowTarget == ExposedKing && Fallen) arrowDamage *= .5f;
        if (arrowTarget == Crown) crownHit = true;
        Transform target = arrowTarget >= Crown ? rig.Head : arrowTarget >= 0 ? rig.Feet[arrowTarget] : null;
        if (target) arrowPoint = target.InverseTransformPoint(point);
        effects.Arrow(tip, point, arrowTime, target);
        audioFx.Play("arrow");
    }

    /// <summary>화살이 도착할 때 피해를 반영한다. 발사 뒤 노출 시간이 끝나도 먼저 맞힌 왕관은 유효하다.</summary>
    void TickArrows(float dt, Vector3 player)
    {
        BowImpact = 0;
        for (int i = 0; i < flashes.Length; i++)
        {
            if (flashes[i] <= 0) continue;
            flashes[i] = MoveTowards(flashes[i], 0, dt * (pawns[i] > 0 ? 5 : 1.45f));
            rig.PawnState(i, Integrity(i), flashes[i]);
        }
        if (arrowTarget < 0) return;
        arrowTime -= dt;
        if (arrowTime > 0) return;
        int index = arrowTarget;
        arrowTarget = -1;
        if (index == ExposedKing || index == Crown)
        {
            BowImpact = 1;
            effects.Clash(rig.Head.TransformPoint(arrowPoint));
            audioFx.Play("heavy");
            DamageBody((index == Crown ? 54 : 40) * arrowDamage);
            // 시위를 80% 이상 당겼고 지지대 하나가 무너졌다면 반격 기회를 연다.
            if (index == Crown && !PhaseOver && Broken > 0 && arrowDamage >= .7f) Fall(player, .8f);
            return;
        }

        // 화살이 날아가는 사이에 검으로 먼저 부순 폰은 다시 집계하지 않는다.
        if (pawns[index] <= 0 || Fallen) return;
        bool broken = DamagePawn(index, arrowDamage, rig.Feet[index].TransformPoint(arrowPoint), player);
        BowImpact = broken ? .92f : .38f;
    }

    /// <summary>검과 활이 폰의 내구도를 공유하며 마지막 타격으로 파괴와 그로기를 판정한다.</summary>
    bool DamagePawn(int index, float damage, Vector3 point, Vector3 player)
    {
        pawns[index] = Max(0, pawns[index] - damage);
        flashes[index] = 1;
        rig.PawnState(index, Integrity(index), 1);
        if (pawns[index] > 0)
        {
            effects.Sparks(point, false);
            audioFx.Play("chip");
            return false;
        }

        Broken++;
        effects.BreakPawn(PawnPoint(index));
        audioFx.Play("break");
        if (Broken >= PawnGoal) Fall(player, 1.35f);
        else if (index == 0 && motion is Stomp or PawnOrbit)
            Begin(Enraged ? RageIdle : Idle);
        return true;
    }

#if UNITY_EDITOR
    internal void PreviewWake(Vector3 player, int first, int second)
    {
        if (PhaseOver || Transitioning || motion is Stagger or StaggerRecover) return;
        RestorePawns();
        DamagePawn(first, PawnDurability, PawnPoint(first), player);
        DamagePawn(second, PawnDurability, PawnPoint(second), player);
    }
#endif

    /// <summary>쓰러질 때 플레이어 쪽으로 킹을 내밀고, 남은 접근 거리에 맞춰 반격 시간을 확보한다.</summary>
    void Fall(Vector3 player, float holdSeconds)
    {
        // 뒤쪽 두 폰 또는 폰 하나와 왕관을 맞힌 경우에는 킹을 붙인 채 양팔로 버틴다.
        wakeMotion = pawns[0] <= 0 && pawns[1] <= 0 ? WakeHammer
            : pawns[1] <= 0 && pawns[3] <= 0 ? WakeSweepL
            : pawns[0] <= 0 && pawns[2] <= 0 ? WakeSweepR
            : pawns[1] <= 0 && pawns[2] <= 0 ? WakeVaultL
            : pawns[0] <= 0 && pawns[3] <= 0 ? WakeVaultR
            : WakeBrace;
        var pattern = wakes[wakeMotion];
        rig.SetStagger(pattern.fall, wakeMotion);
        wakeImpact = pattern.hit;
        crownLanding = pattern.landing;
        pulseAnchor = pattern.pulse;
        pulseFloorRadius = FloorRadius(WakeRadius);

        Vector3 delta = Ground(player - transform.position);
        var towardPlayer = delta.sqrMagnitude > .01f ? Quaternion.LookRotation(delta) : transform.rotation;
        fallFacing = towardPlayer * Quaternion.Inverse(Quaternion.LookRotation(crownLanding));
        // 돌진 직후에도 왕관이 카메라 앞에 떨어지도록 넘어지는 동안 뒤로 물러난다.
        start = transform.position;
        end = InsideBoard(start - towardPlayer * Vector3.forward * Max(0, crownLanding.magnitude + 4 - delta.magnitude));
        // 넘어지는 48프레임 동안 걸어올 수 있는 거리는 보정에서 제외한다.
        float reach = Vector3.Distance(player, WakeCenter) - SwordReach;
        float travel = Clamp(reach / PlayerMotor.MoveSpeed - 48 / TormentorRig.Fps, 0, 2.4f);
        holdFrames = (holdSeconds + staggerBonus + travel) * TormentorRig.Fps;
        arrowTarget = -1;
        wave = -1;
        effects.ClearWarnings();
        Begin(Stagger);
    }

    /// <summary>쓰러진 킹 쪽으로 대시해도 왕관을 통과하지 않게 착지점 앞에서 멈춘다.</summary>
    public Vector3 KeepClear(Vector3 player)
    {
        if (Passing) return player;
        var offset = player - transform.position;
        if (offset.magnitude < 3.65f)
            player = transform.position + (offset == Vector3.zero ? transform.forward : offset.normalized) * 3.65f;
        if (!Fallen) return player;

        Vector3 away = player - WakeCenter;
        if (away.sqrMagnitude >= 16) return player;
        return WakeCenter + (away == Vector3.zero ? transform.forward : away.normalized) * 4;
    }

    Vector3 NearestKingPoint(Vector3 eye)
    {
        float y = Clamp(rig.Head.InverseTransformPoint(eye).y, .65f, 4.25f);
        return rig.Head.TransformPoint(Vector3.up * y);
    }

    public bool InSwordRange(Vector3 eye) => Vector3.Distance(eye, NearestKingPoint(eye)) <= SwordReach;

    void DamageBody(float damage)
    {
        health = Enraged ? Max(0, health - RoundToInt(damage * .7f))
            : Max(MaxHealth / 2, health - RoundToInt(damage));
        if (!PhaseOver) return;
        ArmCue = default;
        arrowTarget = -1;
        effects.ClearWarnings();
    }

    /// <summary>반격 중에는 노출된 킹을 우선하고, 그 외에는 베는 방향에 가장 가까운 폰 하나를 친다.</summary>
    public bool Strike(Vector3 eye, Vector3 forward, bool finisher, out bool heavy)
    {
        heavy = false;
        if (PhaseOver || Transitioning) return false;
        if (Counter)
        {
            var nearest = NearestKingPoint(eye);
            Vector3 delta = nearest - eye;
            float reach = delta.magnitude;
            if (reach <= SwordReach && (reach <= 1.35f || Vector3.Dot(forward, delta) >= reach * .38f))
            {
                heavy = finisher || motion == KingDrop;
                DamageBody(finisher ? 53 : 36);
                var point = Vector3.MoveTowards(nearest, eye, Min(1.26f, reach * .55f));
                if (heavy) effects.Clash(point);
                else effects.Sparks(point, false);
                audioFx.Play(heavy ? "heavy" : "hit");
                return true;
            }
        }
        if (Fallen) return false;

        int target = -1;
        float best = float.PositiveInfinity;
        Vector3 contact = Vector3.zero;
        for (int i = 0; i < pawns.Length; i++)
        {
            if (pawns[i] <= 0) continue;
            var foot = rig.Feet[i];
            float y = Clamp(foot.InverseTransformPoint(eye).y, .46f, 2.45f);
            Vector3 axis = foot.TransformPoint(Vector3.up * y);
            Vector3 delta = axis - eye;
            float distance = delta.magnitude;
            float along = Vector3.Dot(forward, delta);
            if (distance > SwordReach || along < distance * .65f) continue;
            float score = distance + 2 * (distance - along);
            if (score >= best) continue;
            target = i;
            best = score;
            contact = Vector3.MoveTowards(axis, eye, .72f);
        }
        if (target < 0) return false;
        bool shattered = DamagePawn(target, finisher ? 1 : .5f, contact, Ground(eye));
        heavy = shattered || finisher;
        return true;
    }

    // 지상에 선 플레이어의 피격 높이에서 파동이 차지하는 단면을 판 위에 표시한다.
    float FloorRadius(float radius)
    {
        float height = pulseAnchor.y - PulseHitHeight;
        return Sqrt(Max(0, radius * radius - height * height));
    }

    /// <summary>기상 반격이 플레이어에게 도달할 때 한 번만 타격한다.</summary>
    int WakePulse(Vector3 feet, float dt, bool evading)
    {
        Vector3 origin = World(pulseAnchor);
        if (Crossed(wakeImpact))
        {
            if (Broken > 0) RestorePawns();
            pulseTime = 0;
            audioFx.Play("surge");
            Tremor = 1;
            effects.WakeBurst(origin);
        }

        float previous = pulseTime;
        pulseTime += dt;
        float radius = Lerp(2.6f, WakeRadius, pulseTime / PulseTravel);
        if (pulseTime < PulseTravel + .1f)
            effects.WakePulse(origin, pulseFloorRadius, 1 - InverseLerp(PulseTravel, PulseTravel + .1f, pulseTime), FloorRadius(radius));
        if (connected || previous >= PulseTravel || Vector3.Distance(feet + Vector3.up * PulseHitHeight, origin) > radius)
            return 0;
        connected = true;
        return evading ? 0 : 24;
    }
}
