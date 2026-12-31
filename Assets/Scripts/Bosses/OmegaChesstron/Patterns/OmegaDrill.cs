using UnityEngine;
using static UnityEngine.Mathf;

// 지상 드릴 기체의 기상과 재합류, 돌진과 회전 베기를 처리한다.
internal sealed partial class OmegaChesstron
{
    void UpdateDrillFall(float dt)
    {
        float before = drillDown;
        drillDown = Max(0, drillDown - dt);
        if (before > DrillRecovery - KneelTime && drillDown <= DrillRecovery - KneelTime)
        {
            effects.Sparks(Floor(DrillPoint), true);
            sound.Play("land");
            shake = .62f;
        }
        if (drillDown > 0) return;
        RepairParts(2);
        if (RookDown && DownTime - rookDown < OmegaPair.LandingTime + BraceRelease)
        {
            // 추락 도중 드릴이 먼저 복구돼도 충격파와 돌진을 겹치지 않는다.
            waitingDrill = false;
            bracingDrill = true;
            pair.BeginKneel();
        }
        else if (knightHP <= 0 || RookDown) StartMove(PairMove.Lance);
        else if (Duration - moveTime >= 2.32f)
        {
            // 단독 포격에 합류할 때도 새 조준과 돌진, 착지까지 전부 보여 준다.
            waitingDrill = false;
            drillFrom = pair.DrillRoot.position;
            rejoinLaunch = moveTime + 1.1f;
        }
    }

    /// <summary>드릴의 직선 찌르기와 회전 베기, 룩이 퇴로를 막는 협공과 반동 돌진을 구동한다.</summary>
    int Assault(Vector3 feet, bool evading)
    {
        float t = moveTime;
        bool relay = move == PairMove.Relay;
        float launch = Launch;
        float latch = ChargeLock;
        float finish = launch + (relay ? .38f : .49f);
        float ready = Ease(launch - .97f, launch - .2f, t);
        float drive = Ease(launch, finish, t);
        float relax = Ease(finish + .08f, finish + .6f, t);
        float stance = ready - relax;
        var ground = pair.DrillRoot;
        if (previousTime < latch)
        {
            Vector3 to = player - drillFrom;
            chargeAxis = to.sqrMagnitude > .01f ? to.normalized : ground.forward;
            chargeFacing = Quaternion.LookRotation(chargeAxis);
            chargeEnd = Bound(drillFrom + chargeAxis * Clamp(to.magnitude - 4.1f, 0, relay ? 33 : 27), 20);
        }
        if (t < launch) Face(ground, drillFrom + chargeAxis, 210 * (t - previousTime));
        else if (t < finish) ground.rotation = chargeFacing;
        else Face(ground, player, 115 * (t - previousTime));
        var start = Bound(drillFrom - chargeAxis * (1.28f * ready), 20);
        var position = Vector3.Lerp(start, chargeEnd, drive);
        float chase = 0;
        if (!easy && move == PairMove.Lance && t >= finish)
        {
            // 돌진을 피한 쪽으로 한 발 더 디딘다. 비숍이 낮아지기 전에 회전 중심을 확정한다.
            if (previousTime < finish)
            {
                float distance = Max(0, Vector3.Distance(player, chargeEnd) - 3.2f);
                sweepCenter = Bound(Vector3.MoveTowards(chargeEnd, player, Min(4.75f, distance)), 20);
            }
            chase = Ease(finish, 2.1f, t);
            position = Vector3.Lerp(chargeEnd, sweepCenter, chase);
        }
        float recoverAt = move == PairMove.Lance ? 3.09f : finish + (easy ? .5f : .17f);
        // 플레이어 옆으로 짧게 딛고 다음 찌르기를 준비한다.
        if (previousTime < recoverAt)
        {
            var away = (position - player).normalized;
            if (away.sqrMagnitude < .01f) away = -chargeAxis;
            drillTo = Bound(player + away * 5.6f + Vector3.Cross(Vector3.up, away) * (wingSign * 2.2f), 20);
        }
        float retreat = Ease(recoverAt, Duration - .04f, t);
        ground.position = Vector3.Lerp(position, drillTo, retreat);
        pair.Step((drive + retreat) * 4 * PI + chase * 2 * PI,
            Sin(PI * drive) + Sin(PI * retreat) + Sin(PI * chase));
        int damage = 0;
        float side = lead == 0 ? -1 : 1;
        float thrust = Ease(launch - .14f, launch + .09f, t);
        float low = move == PairMove.Lance ? Ease(1.86f, 2.48f, t) - Ease(3.12f, Duration - .02f, t) : 0;
        float spin = move == PairMove.Lance ? Ease(2.58f, 3.14f, t) : 0;
        pair.Twist(360 * spin + side * (29 - thrust * 49) * stance, stance * (thrust * 28 - 8), .46f * stance + .64f * low);
        var elbow = ground.TransformPoint(side * (2.84f - thrust * 1.72f), 2.45f - thrust * .93f, -.84f + 2.95f * thrust);
        var direction = chargeAxis - ground.right * (side * .2f * thrust);
        pair.Drill(lead, elbow, direction, stance, side * 8 * Ease(launch - .88f, finish + .34f, t));
        var tip = pair.Points[lead].position;
        if (relay && !volleyCancelled && lead != loan && integrity[2 + loan] > 0)
        {
            float returnAt = easy ? 3.51f : 2.99f;
            exchange = Ease(.08f, .87f, t) - Ease(returnAt - .77f, returnAt, t);
            if (Crossed(.87f) || Crossed(returnAt))
            {
                effects.Clash(pair.Guns[loan].position, 1.15f);
                sound.Play("rammer");
            }
            if (Crossed(launch))
            {
                var muzzle = pair.Drills[loan].position - ground.forward * 2.8f;
                effects.Clash(muzzle, 2.4f, 18);
                sound.Play("heavy");
                shake = .56f;
            }
        }
        bool armed = integrity[lead + 2] > 0;
        float width = (relay ? 2.05f : 1.77f) + (easy ? .1f : .36f);
        var a = start + chargeAxis * 1.3f;
        var b = chargeEnd + chargeAxis * 6;
        if (armed && t < launch)
        {
            if (Crossed(latch)) sound.Play("charge");
            float warn = InverseLerp(launch - .93f, launch, t);
            if (warn > 0)
            {
                effects.Lane(a, b, width, warn, t < latch);
                effects.Glint(tip, warn);
                ArmCue = (tip, warn);
                if (SegmentDistance(player, a, b) < width)
                    Warn((launch - t + .28f) / Tempo);
            }
        }
        if (armed && Crossed(launch)) sound.Play("surge");
        if (armed && t >= launch && previousTime < finish && !drillHit)
        {
            float old = Ease(launch, finish, previousTime);
            Vector3 from = Vector3.Lerp(start, chargeEnd, old) + chargeAxis * 1.3f;
            if (SegmentDistance(player, from, Floor(tip)) <= width)
            {
                drillHit = true;
                if (!evading) damage = relay ? 38 : 30;
            }
        }
        if (armed && Crossed(finish))
        {
            effects.Sparks(Floor(tip), true);
            sound.Play("land");
            shake = .44f;
        }
        if (move == PairMove.Lance && t > finish)
        {
            var axis = Quaternion.AngleAxis(360 * spin, Vector3.up) * ground.right;
            for (int i = 0; i < 2; i++)
            {
                var d = i == 0 ? -axis : axis;
                pair.Drill(i, ground.position + d * 2.78f + Vector3.up * 1.03f,
                    d - Vector3.up * .10f, low, 5 * spin);
            }
            const float radius = 7.55f;
            if (t >= 2.05f && t < 2.85f)
            {
                effects.Circle(ground.position, radius, InverseLerp(2.05f, 2.85f, t));
                if (Vector3.Distance(ground.position, player) <= radius) Warn((2.85f - t) / Tempo);
            }
            if (Crossed(2.58f)) sound.Play("dash");
            if (Crossed(2.85f))
            {
                for (int i = 0; i < 2; i++)
                    if (integrity[2 + i] > 0) effects.Sparks(Floor(pair.Points[i].position), true);
                sound.Play("slam");
                shake = .55f;
                if (!evading && feet.y < .68f && Vector3.Distance(ground.position, player) <= radius) damage = 27;
            }
        }
        return damage;
    }

    static float SegmentDistance(Vector3 p, Vector3 from, Vector3 to)
    {
        Vector3 d = to - from;
        return Vector3.Distance(p, from + d * Clamp01(Vector3.Dot(p - from, d) / Max(.001f, d.sqrMagnitude)));
    }
}
