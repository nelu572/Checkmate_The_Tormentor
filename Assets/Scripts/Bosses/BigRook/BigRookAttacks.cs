using UnityEngine;
using static UnityEngine.Mathf;
using static BigRookRig.Motion;
using Motion = BigRookRig.Motion;

// 페이즈별 공격 선택과 예고, 몸통과 다리의 타격 판정을 맡는다.
public sealed partial class BigRook
{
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
}
