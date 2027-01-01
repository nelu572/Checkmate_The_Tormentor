using UnityEngine;
using static UnityEngine.Mathf;
using static BigRookRig.Motion;
using Motion = BigRookRig.Motion;

// 검과 화살이 맞은 부위를 판정하고 부위 파괴부터 기상까지 처리한다.
public sealed partial class BigRook
{
    enum Part { Body, Base, Waist, Head, FrontRight, FrontLeft, BackRight, BackLeft }

    /// <summary>검과 화살이 닿은 부위에서 허리 균열과 개별 다리의 유효타를 구분한다.</summary>
    bool Target(Vector3 eye, Vector3 direction, bool melee, out Vector3 point, out Part contact)
    {
        float extra = melee ? .89f : 0;
        float reach = melee ? PlayerWeapons.SwordReach : direction.y < 0 ? Min(55, -eye.y / direction.y) : 55;
        float nearest = reach;
        bool found = false;
        var part = Part.Body;
        void Sphere(Vector3 center, float radius, Part zone = Part.Body)
        {
            Vector3 delta = center - eye;
            float depth = Vector3.Dot(direction, delta);
            float sq = (radius + extra) * (radius + extra) - delta.sqrMagnitude + depth * depth;
            if (depth < 0 || sq < 0) return;
            float d = Max(.02f, depth - Sqrt(sq));
            if (d >= nearest) return;
            found = true;
            nearest = d;
            part = zone;
        }

        void Cylinder(Vector3 center, Vector3 up, float radius, float half, Part zone, Vector3 side = default)
        {
            var ray = Vector3.ProjectOnPlane(direction, up);
            var delta = Vector3.ProjectOnPlane(center - eye, up);
            float depth = Vector3.Dot(delta, ray);
            radius += extra;
            float sq = depth * depth - ray.sqrMagnitude * (delta.sqrMagnitude - radius * radius);
            if (sq >= 0)
            {
                float near = ray.sqrMagnitude < .0001f ? 0 : (depth - Sqrt(sq)) / ray.sqrMagnitude;
                float height = Vector3.Dot(center - eye, up);
                float slope = Vector3.Dot(direction, up);
                half += extra * .45f;
                if (Abs(slope) > .001f) near = Max(near, (height - Sign(slope) * half) / slope);
                if (side != Vector3.zero)
                {
                    // 반쪽 원통의 절단면을 통과하는 광선은 목재 쪽 구간만 검사한다.
                    float offset = Vector3.Dot(center - eye, side) - extra;
                    float across = Vector3.Dot(direction, side);
                    if (across > .001f) near = Max(near, offset / across);
                    if (Max(.02f, near) * across < offset - .001f) return;
                }
                near = Max(.02f, near);
                // 머리 중심까지 올려 벤 경우 넓게 잡은 검의 판정이 바로 앞 허리에 먼저 닿아도 머리를 친다.
                bool overhead = melee && zone == Part.Head && part == Part.Waist &&
                    motion is not (Motion.Scatter or SplitCannon or AirBurst) &&
                    slope >= Vector3.Dot((center - eye).normalized, up) - .025f;
                if (near < (overhead ? reach : nearest) && Abs(height - near * slope) <= half + .001f &&
                    (delta - ray * near).sqrMagnitude <= radius * radius + .001f)
                {
                    found = true;
                    part = zone;
                    nearest = near;
                }
            }
        }

        if (ShowWaist && motion is SplitCannon or AirBurst)
        {
            var left = rig.Part("Crown.L");
            var right = rig.Part("Crown.R");
            Cylinder(left.position + left.up * (1.58f * Size), left.up, 1.85f, 1.34f, Part.Waist, left.right);
            Cylinder(right.position + right.up * (1.58f * Size), right.up, 1.85f, 1.34f, Part.Waist, -right.right);
        }
        else if (ShowWaist)
        {
            // 1인칭 근접 시 아래쪽 굽이 검의 궤적을 먼저 가리지 않도록 허리 전체를 받는다.
            Cylinder(WaistPoint, rig.Part("Crown").up, 1.85f, 1.34f, Part.Waist);
        }
        if (part != Part.Waist || motion == Motion.Scatter)
        {
            if (ShowWaist) Cylinder(Heel, rig.Part("Base").up, RollRadii[0], 1.25f, Part.Base);
            else Cylinder(Heel, rig.Part(Detached ? "HeelL" : "Base").up, 2.77f, 1.25f, Part.Base);
            if (!ShowWaist) Sphere(Detached ? Point("Hub") : (Heel + Head) * .5f, 1.94f);
        }
        if (motion is SplitCannon or AirBurst)
        {
            // 양쪽 외피 사이로 나온 포신도 반동으로 물러난 위치까지 맞힐 수 있다.
            Vector3 mount = Point("Siege"), muzzle = Point("Bore");
            for (int i = 0; i <= 4; i++) Sphere(Vector3.Lerp(mount, muzzle, i * .25f), 1.55f);
            foreach (string visor in Visors)
            {
                var half = rig.Part(visor);
                Cylinder(half.position + half.up * (2 * Size), half.up, 2.61f, 1.65f, Part.Head,
                    visor == "Visor.L" ? half.right : -half.right);
            }
        }
        else
        {
            if (ShowWaist)
            {
                var cap = rig.Part("Visor");
                Cylinder(cap.TransformPoint(Vector3.up * 2), cap.up, 2.61f, 1.65f, Part.Head);
            }
            else Sphere(Head, 2.43f);
            if (motion == CannonShot)
            {
                Sphere(Point("Turret"), 1.54f);
                Sphere(Point("Muzzle"), 1.06f);
            }
        }
        if (ShowLegs)
        {
            for (int i = 0; i < 4; i++)
            {
                if (!LegExposed(i)) continue;
                var foot = Point(Detached ? Legs[i] : Feet[i]);
                var ankle = Point(Detached ? Ankles[i] : Joints[i]);
                var knee = Point(Detached ? Knees[i] : KneeJoints[i]);
                var zone = (Part)((int)Part.FrontRight + i);
                for (int j = 0; j <= 5; j++) Sphere(Vector3.Lerp(foot, ankle, j / 5f), .88f, zone);
                for (int j = 1; j <= 7; j++) Sphere(Vector3.Lerp(ankle, knee, j / 7f), .74f, zone);
            }
        }
        point = eye + direction * (melee && Fallen ? nearest + .64f : nearest);
        contact = part;
        return found;
    }

    /// <summary>1페이즈는 균열에, 2페이즈는 맞은 다리에 내구도 피해를 누적한다.</summary>
    bool Stagger(Part part, float strength, Vector3 point)
    {
        if (Enraged ? (int)part < (int)Part.FrontRight || !balance.Exposed((int)part - (int)Part.FrontRight)
                    : part is not (Part.Base or Part.Waist or Part.Head))
        {
            Block(point);
            return false;
        }

        if (!Enraged)
        {
            bool weak = part == Part.Waist;
            if (!weak) strength *= .5f;
            waistDamage = Min(WaistHits, waistDamage + strength);
            WaistFlash = flash = 1;
            flashPart = part == Part.Base ? 0 : weak ? 1 : 2;
            flashPower = Broken ? .58f : .32f;
            rig.Flash(flashPart, flashPower);
            effects.Clash(point, Broken ? 1.65f : weak ? .75f : .59f, Broken ? 32 : 14);
            sound.Play(Broken ? "rookSnap" : weak ? "rookCrack" : "hit");
            Tremor = Max(Tremor, Broken ? .76f : .27f * strength);
            return true;
        }

        int index = (int)part - (int)Part.FrontRight;
        balance.Hit(index, strength);
        rig.FlashLegs(balance.Flashes);
        bool cracked = balance.Integrity(index) <= 0;
        if (cracked) effects.BreakPawn(rig.SnapFoot(index));
        else effects.Clash(point, .62f, 12);
        sound.Play(cracked ? "rookSnap" : "rookCrack", cracked ? 1 : .76f);
        Tremor = Max(Tremor, cracked ? .65f : .23f);
        if (cracked && !balance.Tipping)
        {
            LandingWarning = 0;
            // 첫 파손은 공격을 끊되 이미 회수 중인 동작은 되감지 않는다.
            stumble = true;
            if (recall == 0) Interrupt();
        }
        return true;
    }

    void Block(Vector3 point)
    {
        effects.Clash(point, .32f, 4);
        sound.Play("chip", .32f);
    }

    void LightHit(Vector3 point, float intensity)
    {
        var axis = Head - Heel;
        float along = Vector3.Dot(point - Heel, axis) / Max(.01f, axis.sqrMagnitude);
        flashPart = along < .25f ? 0 : along > .75f ? 2 : 1;
        flash = 1;
        flashPower = intensity;
        rig.Flash(flashPart, intensity);
    }

    void Hurt(int damage, Vector3 point, bool heavy)
    {
        health = Max(Enraged ? 0 : MaxHealth / 2, health - damage);
        LightHit(point, heavy ? .75f : .53f);
        var away = Ground(point - player).normalized;
        recoil = model.parent.InverseTransformDirection(away) * (heavy ? .33f : .19f);
        effects.Clash(point, heavy ? 1.28f : .86f, heavy ? 35 : 22);
        sound.Play(heavy ? "heavy" : "hit");
    }

    public bool Strike(Vector3 eye, Vector3 forward, bool finisher, out bool heavy)
    {
        heavy = false;
        if (Transitioning || health == 0 || !Target(eye, forward, true, out var point, out var part)) return false;
        if (ShowWaist || ShowLegs)
        {
            if (!Stagger(part, finisher ? 1.5f : 1, point)) return false;
            heavy = Broken || finisher;
            return true;
        }
        if (!Fallen)
        {
            Block(point);
            return false;
        }
        heavy = finisher;
        Hurt(heavy ? 30 : 19, point, heavy);
        return true;
    }

    // 포와 연결 기둥도 일반 외피와 같은 반 칸으로 친다.
    static Part SurfacePart(Transform surface) => surface.name switch
    {
        "Base.L" or "Base.R" or "FootShell" or "Sleeve" or "Saddle" => Part.Base,
        "Crown.L" or "Crown.R" => Part.Waist,
        var name when name.StartsWith("Waist.", System.StringComparison.Ordinal) => Part.Waist,
        _ => Part.Head
    };

    /// <summary>발사 때 겨눈 부위의 이동을 반영하고 빈 경로에 뒤늦게 들어온 기물도 맞힌다.</summary>
    void AdvanceArrow(float dt)
    {
        arrowTime -= dt;
        if (arrowDamage == 0)
        {
            if (!ShowWaist) return;
            var (start, end) = effects.ArrowStep(dt);
            var delta = end - start;
            var surface = rig.ArrowHit(start, delta.normalized, delta.magnitude, out var point);
            if (!surface) return;
            effects.StopArrow();
            arrowTime = 0;
            BowImpact = Stagger(SurfacePart(surface), 1, point) ? .86f : 0;
            return;
        }
        if (arrowTime > 0) return;
        if (arrowAnchor) arrowPoint = arrowAnchor.TransformPoint(arrowPoint);
        if (arrowDamage < 0 && (ShowWaist || ShowLegs))
            BowImpact = Stagger(arrowPart, 1, arrowPoint) ? .86f : 0;
        else if (arrowDamage > 0 && Fallen)
        {
            Hurt(arrowDamage, arrowPoint, false);
            BowImpact = .82f;
        }
        else Block(arrowPoint);
    }

    public void Shoot(Vector3 eye, Vector3 direction, Vector3 tip, float pull)
    {
        if (Transitioning || health == 0) return;
        arrowAnchor = null;
        bool hit;
        if (!Enraged)
        {
            // 판의 반대쪽 모서리까지 검사하되 바닥을 지나간 화살은 맞지 않는다.
            float reach = direction.y < 0 ? Min(72, -eye.y / direction.y) : 72;
            arrowAnchor = rig.ArrowHit(eye, direction, reach, out arrowPoint);
            hit = arrowAnchor;
            if (hit) arrowPart = SurfacePart(arrowAnchor);
        }
        else hit = Target(eye, direction, false, out arrowPoint, out arrowPart);
        arrowTime = Clamp(Vector3.Distance(arrowPoint, eye) / Lerp(78, 120, pull), .04f, .24f);
        // 그로기 전에는 시위를 당긴 시간에 관계없이 한 발에 한 칸씩 깎는다.
        arrowDamage = !hit ? 0 : Fallen ? RoundToInt(Lerp(2, 12, pull * pull)) : -1;
        effects.Arrow(tip, arrowPoint, arrowTime, arrowAnchor);
        if (arrowAnchor) arrowPoint = arrowAnchor.InverseTransformPoint(arrowPoint);
        sound.Play("arrow");
    }

    // 매번 발을 떼는 순간에만 다음 착지점을 확정한다. 마지막 회전은 체스판 안쪽에서 한다.
    void SetLanding(int i)
    {
        var from = i == 0 ? origin : landing[i - 1];
        var offset = Ground(player) - from;
        var side = Vector3.Cross(Vector3.up, offset.normalized);
        var target = from + Vector3.ClampMagnitude(offset + side * (i % 2 == 0 ? 1.2f : -1.2f), 9);
        landing[i] = i == Landings.Length - 1 ?
            new Vector3(Clamp(target.x, -14, 14), 0, Clamp(target.z, -14, 14)) : Inside(target);
    }

    /// <summary>여섯 번의 착지와 먼저 퍼진 충격파를 동시에 판정하되 한 착지당 한 번만 맞는다.</summary>
    int Leap(bool evading)
    {
        int damage = 0;
        for (int i = 0; i < Landings.Length; i++)
        {
            int at = Landings[i];
            bool final = i == Landings.Length - 1;
            float radius = final ? 3.7f : 3.15f;
            if (frame < at)
            {
                float u = InverseLerp(i == 0 ? 0 : Landings[i - 1], at, frame);
                root.position = Vector3.Lerp(i == 0 ? origin : landing[i - 1], landing[i], u);
                WarnLanding(landing[i], radius, u);
                break;
            }
            if (Cross(at))
            {
                root.position = landing[i];
                Impact(root.position, final ? "slam" : "land", final ? 1 : .78f);
                effects.Clash(root.position, final ? 2.25f : 1.4f, 12);
                if (final) origin = root.position;
                else SetLanding(i + 1);
            }
            // 마지막 착지에서 모션 재생 속도가 바뀌어도 전투 시간 기준으로 파면을 이동시킨다.
            float age = (Min(frame, 162) - at) / LeapFps + Max(0, frame - 162) / Fps;
            if (age < .13f) effects.WakePulse(landing[i], radius, 1 - age / .13f, radius);
            float wave = (age - .15f) * 14;
            float farX = 25 + Abs(landing[i].x), farZ = 25 + Abs(landing[i].z);
            float range = Sqrt(farX * farX + farZ * farZ);
            bool pulse = !final && i % 2 == 1 && wave >= 0 && wave <= range;
            if (pulse) effects.Wave(landing[i], wave, wave / range);
            int mask = 1 << (i + 3);
            if ((passed & mask) != 0) continue;
            float distance = Ground(player - landing[i]).magnitude;
            bool direct = Cross(at) && distance <= radius;
            if (!direct && (!pulse || distance > wave + .5f)) continue;
            passed |= mask;
            if (!evading && (direct || player.y < .4f))
                damage = Max(damage, RoundToInt(power * (direct ? final ? 23 : 16 : 10)));
        }
        return damage;
    }

    /// <summary>허리가 꺾인 채로 도약과 회전을 마친 뒤 완전히 멈춘 동안만 체력 피해를 받는다.</summary>
    int Collapse(float dt, bool evading)
    {
        last = frame;
        frame += dt * (frame < 162 ? LeapFps : Fps);
        if (posture == Posture.Down)
        {
            postureTime += dt;
            frame = Min(frame, 506);
            if (Transitioning || postureTime >= downTime)
            {
                posture = Posture.Rising;
                frame = 507;
                sound.Play("charge", .58f);
            }
        }
        rig.Sample(Fracture, frame);
        // 회전 중에도 앞서 시작한 충격파가 판 모서리까지 지나간다.
        int damage = posture == Posture.Falling ? Leap(evading) : 0;
        if (frame < 162) return damage;

        Place(frame);
        if (posture == Posture.Rising)
        {
            if (Cross(519)) sound.Play("rookLock");
            if (Cross(542)) Impact(root.position, "step", .56f);
            if (frame >= 565)
            {
                posture = Posture.Standing;
                waistDamage = 0;
                WaistFlash = .5f;
                if (Transitioning) Unfold();
                else
                {
                    Begin(Idle);
                    PoseBalance();
                    rest = delay + .5f;
                }
            }
            return 0;
        }
        if (posture == Posture.Down)
        {
            model.localPosition += recoil * (Sin(PI * flash) * flash);
            return 0;
        }

        // 마지막 착지점을 기준으로 성가퀴 끝까지 닿는 범위를 회전이 끝날 때까지 표시한다.
        if (frame < 379) effects.DangerCircle(origin, SpinRadius, InverseLerp(162, 217, frame));
        if (Cross(187)) sound.Play("charge");
        // 느리게 기울어지는 구간을 지나 성가퀴가 바닥을 쓸 때부터 회전마다 한 번씩 밀쳐 낸다.
        if (Cross(217) || Cross(253) || Cross(289) || Cross(321) || Cross(353))
        {
            passed &= ~7;
            sound.Play("sweep", .74f);
        }
        int spin = Roll(0, 217, 379, evading);
        if (spin > 0)
        {
            push = Vector3.Cross(Ground(player - root.position), Vector3.up).normalized;
            damage = Max(damage, spin);
        }
        if (Cross(379))
        {
            Impact(Ground(Head), "slam");
            effects.Clash(Ground(Heel), 1.7f);
            sound.Play("skid", .65f);
        }
        if (frame >= 401) OpenGuard();
        return damage;
    }

    void OpenGuard()
    {
        posture = Posture.Down;
        postureTime = 0;
        recoil = Vector3.zero;
        downTime = 3.8f + Max(0, Ground(player - LandingCenter).magnitude - 9) / PlayerMotor.MoveSpeed;
    }

    // 나란히 꺾인 두 발 쪽으로 넘어지고 대각선이면 마지막으로 지지를 잃은 쪽으로 꼬인다.
    void PlanFall()
    {
        Vector3 Corner(int i) => new(i % 2 == 0 ? -1 : 1, 0, i < 2 ? 1 : -1);
        var pair = Corner(balance.First) + Corner(balance.Second);
        fallDirection = (pair == Vector3.zero ? Corner(balance.Second) : pair).normalized;
        fallFacing = root.rotation * Quaternion.AngleAxis(Vector3.SignedAngle(Vector3.left, fallDirection, Vector3.up), Vector3.up);
        // 판 끝에서는 발을 거두며 굽을 안쪽으로 밀어 성가퀴가 떨어질 자리를 확보한다.
        fallStart = root.position;
        var tip = fallStart + root.rotation * fallDirection * 11;
        var safe = new Vector3(Clamp(tip.x, -23, 23), 0, Clamp(tip.z, -23, 23));
        fallEnd = fallStart + safe - tip;
    }

    /// <summary>다리가 접히면 옆구르기의 착지 자세에서 멈춘다. 멀리 굴러간 만큼 검으로 접근할 시간을 더 준다.</summary>
    void Topple(float dt)
    {
        postureTime += dt;
        if (posture == Posture.Down)
        {
            rig.Sample(SideRoll, Min(78, 62 + postureTime * Fps));
            model.localPosition = recoil * (Sin(PI * flash) * flash);
            if (postureTime < downTime) return;
            model.localPosition = Vector3.zero;
            posture = Posture.Rising;
            balance.Reset();
            rig.ClearBrokenFeet();
            postureTime = 0;
            sound.Play("charge", .65f);
            return;
        }

        const float tipTime = .48f;
        const float fold = .52f;
        bool falling = posture == Posture.Falling;
        if (falling)
        {
            const float buckle = .62f;
            if (postureTime < buckle)
            {
                root.position = Vector3.Lerp(fallStart, fallEnd, SmoothStep(0, 1, InverseLerp(.15f, buckle, postureTime)));
                rig.Buckle(balance.First, balance.Second, fallDirection, postureTime, out float impact);
                if (postureTime >= impact && postureTime - dt < impact)
                    Impact(Ground(rig.Part("Base").position + root.rotation * fallDirection * 2.7f), "heavy", .8f);
                return;
            }
            root.SetPositionAndRotation(fallEnd, fallFacing);
            rig.Sample(SideRoll, Lerp(42, 62, InverseLerp(buckle, 1, postureTime)));
            if (postureTime < 1) return;
            OpenGuard();
            Impact(Ground(Head), "slam");
            effects.Clash(Ground(Heel), 1.4f);
            return;
        }

        float t = fold + tipTime - postureTime;
        if (t <= 0)
        {
            posture = Posture.Standing;
            Begin(SpiderIdle);
            rest = delay + .45f;
            return;
        }

        if (t < fold) rig.Sample(RearUp, 178 * (1 - t / fold));
        else rig.Sample(SideRoll, Lerp(33, 62, (t - fold) / tipTime));
    }
}
