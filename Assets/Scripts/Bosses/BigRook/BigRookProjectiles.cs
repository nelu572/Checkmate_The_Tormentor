using UnityEngine;
using static UnityEngine.Mathf;
using static BigRookRig.Motion;

// 분리된 기물과 포탄의 궤적, 반사, 착탄을 처리한다.
public sealed partial class BigRook
{
    /// <summary>원본에서 알이 놓인 자리와 구른 거리를 읽고, 벽 쪽에도 룩이 들어설 자리를 남긴다.</summary>
    void SetRack()
    {
        rack = root.rotation;
        var min = Vector3.positiveInfinity;
        var max = Vector3.negativeInfinity;
        for (int i = 0; i < Balls.Length; i++)
        {
            var (part, strike, stop) = Balls[i];
            rig.Sample(Billiards, strike);
            var ball = rig.Part(part);
            ballStart[i] = ball.localPosition * Size;
            ballRadius[i] = ball.lossyScale.x;
            rig.Sample(Billiards, stop);
            ballRoll[i] = Ground(ball.localPosition * Size - ballStart[i]);
            path[i] = origin + rack * ballStart[i];
            if (i >= 3) continue;
            min = Vector3.Min(min, path[i]);
            max = Vector3.Max(max, path[i]);
        }
        // 알끼리 겹치지 않도록 세 알의 간격을 유지한 채 한 줄 전체를 옮긴다.
        const float limit = 18 - CueReach;
        var offset = new Vector3(Clamp(0, -limit - min.x, limit - max.x), 0, Clamp(0, -limit - min.z, limit - max.z));
        for (int i = 0; i < Balls.Length; i++) path[i] += offset;
    }

    /// <summary>조준 순간의 플레이어와 알을 잇는 직선 뒤에 몸통과 굽을 함께 정렬한다.</summary>
    void LineUp(int i)
    {
        var delta = Ground(player - path[i]);
        var dir = delta.sqrMagnitude < .01f ? root.forward : delta.normalized;
        stepFrom = root.position;
        stanceFrom = root.rotation;
        stepTo = Ground(path[i]) - dir * CueReach;
        stanceTo = Quaternion.LookRotation(dir);
        aim[i] = path[i] + dir * Max(ballRoll[i].magnitude, delta.magnitude + 2);
        if (i != 0) return;

        // 양옆의 알은 가운데 알이 부딪힐 자리에서 원본과 같은 각도로 갈라진다.
        for (int j = 3; j < Balls.Length; j++)
        {
            path[j] = path[0] + stanceTo * (ballStart[j] - ballStart[0]);
            aim[j] = path[j] + stanceTo * ballRoll[j];
        }
    }

    int PlayBilliards(bool evading)
    {
        // 구슬을 낳은 뒤 매 타격 46프레임 전에만 조준한다. 걷는 도중에는 목표를 바꾸지 않는다.
        int turn = frame >= Balls[2].strike - 46 ? 2 : frame >= Balls[1].strike - 46 ? 1 : 0;
        int lockAt = Balls[turn].strike - 46;
        if (Cross(lockAt)) LineUp(turn);
        if (frame >= lockAt)
        {
            float u = InverseLerp(lockAt, lockAt + 34, frame);
            float t = SmoothStep(0, 1, u);
            root.SetPositionAndRotation(Vector3.Lerp(stepFrom, stepTo, t), Quaternion.Slerp(stanceFrom, stanceTo, t));
            // 원본의 횡이동만 빼고 피스톤과 굽의 타격, 상하 반동을 살린다.
            model.localPosition = -Ground(rig.Part("Hub").localPosition) * Size;
            rig.StepBehind(stepFrom, stanceFrom, stepTo, stanceTo, u);
        }

        int damage = 0;
        for (int i = 0; i < Balls.Length; i++)
        {
            var (part, at, stop) = Balls[i];
            var ball = rig.Part(part);
            var local = ball.localPosition * Size;
            if (frame < at)
            {
                // 알은 원래 자세에서 굴러 나와 한 번 멈춘 뒤에는 룩의 몸에 따라 움직이지 않는다.
                float settle = SmoothStep(0, 1, InverseLerp(22, 41, frame));
                ball.position = origin + rack * local + (path[i] - (origin + rack * ballStart[i])) * settle;
                ball.rotation = rack * ball.localRotation;
                Warn(i, at - 46, at, ballRadius[i] + .33f);
                continue;
            }
            var lane = aim[i] - path[i];
            float rolled = Ground(local - ballStart[i]).magnitude;
            // 중앙 알이 양옆을 치기 전까지는 원본의 충돌 시각을 유지한다.
            float contact = i == 0 ? 3.88f : 0;
            float extra = Max(0, lane.magnitude - ballRoll[i].magnitude);
            rolled += extra * InverseLerp(contact, ballRoll[i].magnitude, rolled);
            ball.position = path[i] + lane.normalized * rolled;
            ball.rotation = Quaternion.LookRotation(lane) * Quaternion.Euler(rolled * Rad2Deg / ballRadius[i], 0, 0);
            if (last >= stop) continue;
            if (Cross(at))
            {
                previous[i] = path[i];
                var hit = path[i] - lane.normalized * ballRadius[i] + Vector3.up * .48f;
                effects.Clash(hit);
                if (i != 4) Impact(hit, "heavy", .82f);
            }
            damage = Max(damage, Contact(i, at, stop, ball.position, ballRadius[i], 24, evading));
        }
        return damage;
    }

    void Wheel(int i, int start, int end)
    {
        var source = Ground(landing[i] - path[i]);
        TrackLane(i, start - 19, source.magnitude, .14f);
        if (frame < start) return;
        var target = Ground(aim[i] - path[i]);
        var turn = Quaternion.AngleAxis(Vector3.SignedAngle(source, target, Vector3.up), Vector3.up);
        float u = InverseLerp(start, end, frame);
        for (int j = i * 2; j < i * 2 + 2; j++)
        {
            var part = rig.Part(Wheels[j]);
            var point = path[i] + target * u;
            point.y = part.position.y;
            part.SetPositionAndRotation(point, turn * part.rotation);
        }
    }

    void Throw(int i, Transform part, int start, int hit)
    {
        if (last < start - 10) aim[i] = Ground(Lead(.14f));
        if (frame < start) return;
        // 원본의 높이와 회전은 유지하고 착지 뒤 미끄러지는 거리까지 발사 방향에 맞춘다.
        var point = Vector3.Lerp(path[i], aim[i], InverseLerp(start, hit, frame));
        if (frame > hit)
            point += Ground(aim[i] - path[i]).normalized * Ground(part.position - landing[i]).magnitude;
        point.y = part.position.y;
        part.position = point;
    }

    Vector3 Piece(int i) => i == 0 ? Heel : i == 1 ? WaistPoint : Head;

    Transform RollMarker(int i) => rig.Part(i == 0 ? "Base" : i == 1 ? "Crown" : "Visor");

    // 한 번 튕기기 전까지의 직선 구간을 예고와 실제 이동이 공유한다.
    struct RollStep
    {
        public Vector3 from, to, wall;
        public float start, end;
        public Quaternion rotation;

        public Vector3 Point(float time) => Vector3.Lerp(from, to, InverseLerp(start, end, time));

        public Quaternion Turn(float time, float radius)
        {
            var axis = Vector3.Cross(Vector3.up, to - from).normalized;
            if (axis == Vector3.zero) return rotation;
            var up = rotation * Vector3.up;
            var tilt = Quaternion.FromToRotation(up, Vector3.Dot(up, axis) < 0 ? -axis : axis);
            float degrees = (Point(time) - from).magnitude / radius * Rad2Deg;
            return Quaternion.AngleAxis(degrees, axis) *
                Quaternion.Slerp(Quaternion.identity, tilt, SmoothStep(0, 1, (time - start) / 7)) * rotation;
        }
    }

    /// <summary>세 조각의 출발 방향과 반사각을 따로 뽑고 원래 합체 시각에 맞춰 복귀시킨다.</summary>
    void PlanRoll(int i)
    {
        var steps = rolls[i];
        steps.Clear();
        float radius = RollRadii[i], limit = 25 - radius;
        var p = Piece(i);
        p = new Vector3(Clamp(p.x, -limit, limit), 0, Clamp(p.z, -limit, limit));
        var rotation = RollMarker(i).rotation;
        float yaw = i == 0 ? Random.Range(-9f, 9f) : (i == 1 ? -1 : 1) * Random.Range(34f, 72f);
        var direction = Quaternion.Euler(0, yaw, 0) * root.forward;
        float at = Launch;
        int join = 326 + 17 * i;
        while (at < join)
        {
            bool returning = at >= join - 56;
            float until = returning ? join : join - 56;
            var nextPoint = origin;
            var wall = Vector3.zero;
            if (!returning)
            {
                // 모서리에 닿으면 양쪽 벽에서 모두 멀어지게 한다.
                if (Abs(p.x) >= limit - .1f) direction.x = -Sign(p.x) * Abs(direction.x);
                if (Abs(p.z) >= limit - .1f) direction.z = -Sign(p.z) * Abs(direction.z);
                float dx = (limit - Sign(direction.x) * p.x) / Max(.00001f, Abs(direction.x));
                float dz = (limit - Sign(direction.z) * p.z) / Max(.00001f, Abs(direction.z));
                float speed = Random.Range(.42f, .56f) + (i == 1 ? .05f : 0);
                float distance = Min(dx, dz);
                if (distance < (until - at) * speed)
                {
                    until = at + distance / speed;
                    wall = dx < dz ? Vector3.right * Sign(direction.x) : Vector3.forward * Sign(direction.z);
                }
                nextPoint = p + direction * ((until - at) * speed);
            }
            var step = new RollStep { from = p, to = nextPoint, start = at, end = until, rotation = rotation, wall = wall };
            steps.Add(step);
            if (wall != Vector3.zero)
                direction = Quaternion.Euler(0, Random.Range(-18f, 18f), 0) * Vector3.Reflect(direction, wall);
            p = nextPoint;
            rotation = step.Turn(until, radius);
            at = until;
        }
    }

    /// <summary>벽에 부딪히는 순간과 그 직후의 궤적을 보여 주고, 충분히 멀어졌다가 돌아올 때 다시 타격한다.</summary>
    int RollPiece(int i, bool evading)
    {
        float radius = RollRadii[i];
        int join = 326 + 17 * i;
        int stop = join - 23;
        var steps = rolls[i];
        var center = Piece(i);
        int shown = 0;
        foreach (var step in steps)
        {
            if (step.wall != Vector3.zero && last < step.end && frame >= step.end)
            {
                var point = step.to + step.wall * radius + Vector3.up * radius;
                Impact(point, "heavy", .55f);
                effects.Clash(point, 1.25f, 12);
            }
            if (frame >= step.end) continue;
            float ahead = Min(stop, Max(Launch, frame) + 29);
            if (frame >= 9 && frame < stop && step.start < ahead && shown < 3)
            {
                effects.RollPath(step.Point(frame), step.Point(ahead), radius + .33f, shown == 0 ? 1 : .65f);
                shown++;
            }
            if (frame < step.start) continue;
            float upright = SmoothStep(0, 1, InverseLerp(join - 30, join, frame));
            var turn = Quaternion.Slerp(step.Turn(Min(frame, join - 30), radius), root.rotation, upright);
            float height = rig.RollHeight(i, turn);
            // 분리 착지와 복귀 도약의 높이만 원본에서 가져온다.
            if (frame < 60 || frame >= join - 42) height = Max(height, center.y);
            else if (step.start > Launch && step.start < join - 56)
            {
                float t = Clamp01((frame - step.start) / 12);
                height += 1.9f * t * (1 - t);
            }
            center = step.Point(frame) + Vector3.up * height;
            rig.SetRollPose(i, center, turn);
        }
        if (frame > 38 && frame < Launch)
        {
            center += (steps[0].from - Ground(center)) * SmoothStep(0, 1, InverseLerp(38, Launch, frame));
            rig.SetRollPose(i, center, RollMarker(i).rotation);
        }
        if (Cross(join)) Impact(Ground(center), "land", .66f);
        int hit = Contact(i, Launch, stop, center, radius, 24, evading);
        if (Ground(player - center).sqrMagnitude > (radius + 1.6f) * (radius + 1.6f)) passed &= ~(1 << i);
        return hit;
    }

    static float WallOffset(float time)
    {
        float t = InverseLerp(Slide, Crush, time);
        return Lerp(9.5f, .51f, t * t * (1.65f - .65f * t));
    }

    /// <summary>착지 순간에 두 벽의 위치를 고정하고, 맞물릴 때까지 쓸고 지나간 구간에서 한 번만 피해를 준다.</summary>
    int Pinch(bool evading)
    {
        const float depth = 5.6f;
        const int locked = 58;
        if (last < locked) pincerCenter = Lead(.26f);
        float x = WallOffset(frame);
        DeployBattlements(x);
        if (Cross(34) || Cross(Slide) || Cross(135)) sound.Play("sweep");
        if (Cross(locked)) sound.Play("lock");
        if (Cross(Plant))
        {
            sound.Play("step", .78f);
            Tremor = Max(Tremor, .34f);
        }
        if (frame >= locked && frame < Crush)
        {
            // 성벽이 날아오는 동안부터 양쪽 탈출 경계를 보이고, 착지부터 화살표를 모은다.
            effects.Pincer(pincerCenter, root.rotation, 10.2f, depth, InverseLerp(Plant, Crush, frame));
        }
        if (Cross(Crush))
        {
            sound.Play("heavy");
            Tremor = Max(Tremor, .82f);
            for (int row = -1; row <= 1; row++)
                effects.Clash(pincerCenter + root.forward * (RowSpacing * row) + Vector3.up * .74f, 1.7f, 14);
        }
        if (Cross(174)) sound.Play("step", .62f);

        if (frame < Slide || last >= Crush || passed != 0) return 0;
        var delta = player - pincerCenter;
        float side = Abs(Vector3.Dot(delta, root.right));
        if (Abs(Vector3.Dot(delta, root.forward)) > depth || side < x - .7f || side > WallOffset(last) + .7f)
            return 0;
        passed = 1;
        return evading ? 0 : RoundToInt(30 * power);
    }

    /// <summary>성가퀴 여섯 개를 두 줄로 날려 보내고 충돌 반동 뒤에 다시 머리 위로 회수한다.</summary>
    void DeployBattlements(float x)
    {
        float Ease(float start, float end) => SmoothStep(0, 1, InverseLerp(start, end, frame));
        float turn = Ease(6, 32) - Ease(161, 184);
        float lift = Ease(14, 33) - Ease(33, 47);
        var cap = rig.Part("Cap");
        var center = cap.position;
        var yaw = Quaternion.Euler(0, 30 * turn + 10 * lift, 0);
        cap.SetPositionAndRotation(center + Vector3.up * (.22f * lift), yaw * root.rotation);

        x += .46f * (Ease(Crush, 115) - Ease(115, 125));
        x = Lerp(x, 6.25f, Ease(124, 142));
        var right = root.right;
        var forward = root.forward;
        for (int i = 0; i < Teeth.Length; i++)
        {
            var tooth = rig.Part(Teeth[i]);
            int side = i is 0 or 4 or 5 ? 1 : -1;
            int row = i < 2 ? 1 : i is 2 or 5 ? 0 : -1;
            float offset = 1.32f * (1 - row);
            var radial = yaw * (tooth.position - center);
            float raised = Ease(20 + offset, 39 + offset) - Ease(160 - offset, 179 - offset);
            var home = cap.position + radial + (Ground(radial).normalized * .67f + Vector3.up * 1.38f) * raised;
            var target = pincerCenter + right * (side * x) + forward * (row * RowSpacing) + Vector3.up * .625f;

            float launch = InverseLerp(34 + offset, Plant, frame);
            float back = InverseLerp(135 - offset, 173 - offset, frame);
            float travel = launch * (1.52f - .52f * launch) * (1 - SmoothStep(0, 1, back));
            float flight = launch * (1 - back);
            float arc = 4 * flight * (1 - flight);
            var position = Vector3.Lerp(home, target, travel) + right * (side * (1.85f - row * .44f) * arc);
            position.y = Lerp(home.y, target.y, flight) + (frame < Crush ? 3.85f : 5.7f) * arc;
            var facing = root.rotation * Quaternion.Euler(0, side * 90 + 60 * i, 0);
            tooth.SetPositionAndRotation(position, Quaternion.Slerp(cap.rotation, facing, travel));
        }

        float span = Ease(Plant, Plant + 7) - Ease(124, 132);
        for (int i = 0; i < rails.Length; i++)
        {
            var rail = rails[i];
            rail.gameObject.SetActive(span > 0);
            rail.position = pincerCenter + right * ((2 * i - 1) * (x + .31f)) + Vector3.up * .57f;
            rail.localScale = Vector3.one * span;
        }
    }

    int Fire(bool evading)
    {
        bool big = motion == SplitCannon;
        int fire = CannonFire;
        int lockFrame = CannonLock;
        float radius = big ? 1.85f : 1.15f;
        var muzzle = rig.Part(big ? "Bore" : "Muzzle");
        if (last < lockFrame)
        {
            var target = Lead(big ? .42f : .38f) - origin;
            if (target.sqrMagnitude > .1f)
                root.rotation = Quaternion.RotateTowards(root.rotation, Quaternion.LookRotation(target), (frame - last) * (followUp ? 5.5f : 2.35f));
            cannonEnd = origin + root.forward * 58;
        }
        if (Cross(lockFrame)) sound.Play("lock");
        if (frame < fire)
        {
            bool locked = frame >= lockFrame;
            float u = locked ? InverseLerp(lockFrame, fire, frame) : InverseLerp(followUp ? 40 : 0, lockFrame, frame);
            effects.CannonLane(origin, cannonEnd, radius + .33f, u, locked);
            if (locked) effects.Glint(muzzle.position, .65f + .35f * u);
        }
        if (Cross(fire))
        {
            cannonStart = muzzle.position;
            cannonEnd.y = radius;
            shell.localScale = Vector3.one * radius;
            shell.gameObject.SetActive(true);
            previous[0] = cannonStart;
            Impact(cannonStart, "slam");
            effects.Clash(cannonStart, big ? 2.4f : 1.4f);
        }
        // 첫 탄이 판을 벗어나면 포신을 접지 않고 같은 높이에서 다시 조준한다.
        if (!big && !followUp && frame >= 132 && !shell.gameObject.activeSelf)
        {
            followUp = true;
            frame = 40;
            passed = 0;
        }
        if (!shell.gameObject.activeSelf) return 0;
        float uShot = Clamp01((frame - fire) / 40);
        var point = Vector3.Lerp(cannonStart, cannonEnd, uShot);
        point.y = Lerp(cannonStart.y, radius, Clamp01(uShot * 8));
        shell.position = point;
        int hit = Contact(0, fire, fire + 40, point, radius, big ? 36 : 27, evading);
        if (uShot >= 1 || Abs(point.x) > 24 || Abs(point.z) > 24 || hit > 0)
        {
            shell.gameObject.SetActive(false);
            Impact(point, "heavy", .73f);
        }
        return hit;
    }

    /// <summary>한 발은 예상 이동 지점 근처에 두고 나머지는 서로 너무 겹치지 않게 흩뿌린다.</summary>
    void ScatterTargets()
    {
        var center = Lead(.36f);
        Vector3 Pick(float radius)
        {
            var offset = Random.insideUnitCircle * radius;
            return center + new Vector3(offset.x, 0, offset.y);
        }

        aim[0] = Court.ClampPlayer(Pick(.95f));
        for (int i = 1; i < pellets.Length; i++)
        {
            // 빈자리가 좁아지면 뽑은 후보 중 다른 탄과 가장 멀리 떨어진 곳을 쓴다.
            float best = -1;
            for (int attempt = 0; attempt < 24; attempt++)
            {
                var point = Pick(7.75f);
                float gap = Vector3.Distance(point, aim[0]) - .5f; // 첫 탄의 반경이 0.5m 더 크다.
                for (int j = 1; j < i; j++)
                    gap = Min(gap, Vector3.Distance(point, aim[j]));
                if (gap <= best) continue;
                aim[i] = point;
                best = gap;
                if (gap >= 3.75f) break;
            }
        }
    }

    /// <summary>포탄이 정점에서 갈라질 때 착탄 위치를 고정하고 예고한 원 안에만 한 번 피해를 준다.</summary>
    int AirScatter(bool evading)
    {
        const int fire = 111, split = 135, hit = 177;
        if (last >= hit + 9) return 0;
        if (last < fire)
        {
            var target = Ground(player - origin);
            if (target.sqrMagnitude > .1f)
                root.rotation = Quaternion.RotateTowards(root.rotation, Quaternion.LookRotation(target), (frame - last) * 2.35f);
            var muzzle = rig.Part("Bore");
            if (frame >= 70 && frame < fire) effects.Glint(muzzle.position, InverseLerp(70, fire, frame));
            if (frame < fire) return 0;

            cannonStart = muzzle.position;
            // 포구 방향으로 출발해 속도의 수직 성분이 0이 되는 곳에서 갈라진다.
            var launch = muzzle.up * Clamp(Ground(player - cannonStart).magnitude * .2f, 2, 5);
            cannonEnd = cannonStart + launch - Vector3.up * (.5f * launch.y);
            shell.localScale = Vector3.one * 1.12f;
            shell.gameObject.SetActive(true);
            Impact(cannonStart, "slam");
            effects.Clash(cannonStart, 2.4f);
        }
        if (frame < split)
        {
            float rise = InverseLerp(fire, split, frame);
            var point = Vector3.Lerp(cannonStart, cannonEnd, rise);
            point.y += (cannonEnd.y - cannonStart.y) * rise * (1 - rise);
            shell.position = point;
            return 0;
        }

        if (Cross(split))
        {
            shell.gameObject.SetActive(false);
            sound.Play("lock");
            effects.Clash(cannonEnd, 2.15f);
            ScatterTargets();
        }

        float fall = InverseLerp(split, hit, frame);
        bool caught = false;
        for (int i = 0; i < pellets.Length; i++)
        {
            // 가장자리에서 판 밖의 탄을 벽에 몰아넣으면 피할 틈이 사라진다.
            if (Abs(aim[i].x) > 24 || Abs(aim[i].z) > 24) continue;
            var pellet = pellets[i];
            if (Cross(split)) pellet.gameObject.SetActive(true);
            float radius = i == 0 ? 2.65f : 2.15f;
            if (frame >= hit)
            {
                effects.WakePulse(aim[i], radius, 1 - InverseLerp(hit, hit + 9, frame), radius);
                if (!Cross(hit)) continue;
                pellet.gameObject.SetActive(false);
                effects.Clash(aim[i] + Vector3.up * .28f, 2.2f, 6);
                caught |= Ground(player - aim[i]).sqrMagnitude <= radius * radius;
                continue;
            }

            WarnLanding(aim[i], radius, fall);
            var travel = Ground(aim[i] - cannonEnd);
            float drop = cannonEnd.y - .5f;
            var position = cannonEnd + travel * fall - Vector3.up * (drop * fall * fall);
            var direction = travel - Vector3.up * (2 * drop * fall);
            pellet.SetPositionAndRotation(position, Quaternion.FromToRotation(Vector3.up, -direction));
        }
        if (Cross(hit))
        {
            sound.Play("heavy");
            Tremor = Max(Tremor, .72f);
        }
        return caught && !evading ? RoundToInt(30 * power) : 0;
    }
}
