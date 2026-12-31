using UnityEngine;
using static UnityEngine.Mathf;

// 1페이즈에서 공격을 선택하고 모션에 맞춰 포격과 투척을 진행한다.
internal sealed partial class OmegaChesstron
{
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
}
