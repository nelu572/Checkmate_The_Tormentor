using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>오메가 체스트론의 분리 연출과 원거리 조준 및 반격 효과를 담당한다.</summary>
internal sealed class OmegaEncounter : BossEncounter
{
    readonly OmegaChesstron omega;

    public OmegaEncounter(BossContext context) : base(context)
    {
        omega = new OmegaChesstron(root, context.Effects, context.Sound);
    }

    public override IDuelBoss Boss => omega;
    public override float PhaseProgress => omega.PhaseTime / OmegaChesstron.PhaseDuration;
    public override Vector3 PhaseFocus => omega.PhaseFocus;
    public override (float fov, float shake) Aim => (71, .28f);
    public override float ArrowHitStop => omega.CounterFlash == 1 ? .065f : .03f;
    public override Vector3 VictoryOrigin => omega.Center;
    public override Vector3 DefeatFocus => omega.DefeatFocus;
    public override float ResultYaw => 0;

    public override (Vector3 position, float pitch, bool bow) Start(bool phaseTwo)
    {
        var position = new Vector3(0, 0, -14);
        if (phaseTwo) omega.StartSecondPhase(position);
        return (position, -16, true);
    }

    public override void Intro(float previous, float elapsed, Vector3 player)
    {
        if (elapsed > 0) omega.Intro(elapsed);
        OmegaOpening(elapsed / IntroDuration, omega.CrownPoint);
    }

    public override void EndIntro() => omega.Intro(0);

    public override Vector3 BeginPhase(Vector3 player, bool fromHit)
    {
        if (fromHit) omega.BeginPhase();
        player = omega.PhasePlayer;
        omega.AdvancePhase(0, false);
        OmegaSplit(omega, player);
        return player;
    }

    public override Vector3 AdvancePhase(float dt, Vector3 player, bool skip)
    {
        omega.AdvancePhase(dt, skip);
        if (omega.Transitioning) OmegaSplit(omega, player);
        return player;
    }

    public override void OnStateChanged(Duel.State state)
    {
        if (state == Duel.State.Ending) omega.EndCombat();
    }

    public override void Finish(float elapsed, float dt)
    {
        omega.Finish(elapsed);
        omega.TickBlast(dt);
    }

    void OmegaOpening(float t, Vector3 crown)
    {
        float pan = SmoothStep(0, 1, InverseLerp(0, .56f, t));
        float wide = SmoothStep(0, 1, InverseLerp(.34f, 1, t));
        Vector3 eye = root.TransformPoint(Lerp(-11, 0, pan), Lerp(10, 1.72f, wide), Lerp(13, 22, wide));
        Vector3 target = Vector3.Lerp(crown, root.TransformPoint(0, 8, 0), wide);
        shots.Shot(eye, target, Lerp(61, GameSettings.Fov, wide), 0);
    }

    /// <summary>나이트의 시선과 분리되는 흉곽을 따라간 뒤 두 기체가 조준할 때 1인칭 시점으로 복귀한다.</summary>
    void OmegaSplit(OmegaChesstron boss, Vector3 player)
    {
        float time = boss.PhaseTime;
        float Ease(float a, float b) => SmoothStep(0, 1, InverseLerp(a, b, time));
        float Impact(float at) => time < at ? 0 : Exp(-13 * (time - at));
        if (time < 1.32f)
        {
            float pan = Ease(0, 1.58f);
            var eye = root.TransformPoint(-4.6f + 2.5f * pan, 10.4f + pan, 9.2f - pan);
            shots.Shot(eye, boss.CrownPoint + Vector3.up * .35f, 45 - 5 * pan, 0, -4 + 3 * pan);
        }
        else if (time < 2.68f)
        {
            float pan = InverseLerp(1.32f, 2.68f, time);
            var eye = root.TransformPoint(-8.6f + 4 * pan, 5.4f + pan, 12.6f);
            var focus = root.TransformPoint(-1.7f * (1 - pan), 9.7f + 2.3f * pan, .5f);
            shots.Shot(eye, focus, 55, .26f * (Impact(1.37f) + Impact(1.61f)), 4 - 3 * pan);
        }
        else if (time < 5.52f)
        {
            // 손과 포가 양옆으로 벌어지는 동안 두 기체의 경계를 한 화면에 둔다.
            float side = InverseLerp(2.68f, 5.52f, time);
            float drop = Ease(3.6f, 5.6f);
            var eye = root.TransformPoint(5.8f - 9 * side, 5.7f - 2.7f * drop, 22.5f + 2.5f * side);
            float shock = .35f * (Impact(2.74f) + Impact(2.94f)) + .62f * Impact(4.53f);
            shots.Shot(eye, root.TransformPoint(0, 8.65f - 1.58f * drop, 0), 57 - 5 * side, shock, -2 + 3 * side);
        }
        else if (time < 6.56f)
        {
            float pan = Ease(5.52f, 6.72f);
            var eye = root.TransformPoint(-12.2f + 2.4f * pan, 1.86f - 1.15f * pan, 14.6f);
            var focus = root.TransformPoint(-3.8f - 1.9f * pan, 4.34f - 1.58f * pan, 3.7f);
            shots.Shot(eye, focus, 51 - 4 * pan, .57f * Impact(6.08f) + .91f * Impact(6.31f), 3 - 3 * pan);
        }
        else
        {
            float track = Ease(6.56f, 8.31f);
            float widen = Ease(7.88f, 9.55f);
            float back = Ease(9.26f, OmegaChesstron.PhaseDuration);
            var eye = root.TransformPoint(8.6f + 5 * track - 11 * widen, 1.32f + 3.7f * (track - widen),
                12.4f + 2.8f * track + 7 * widen);
            var target = Vector3.Lerp(boss.CrownPoint - Vector3.up * 4.45f, boss.PhaseFocus, widen);
            shots.Shot(Vector3.Lerp(eye, player + Vector3.up * 1.72f, back),
                target, Lerp(55 - 9 * track + 11 * widen, GameSettings.Fov, back),
                .38f * Impact(9.48f), -4 * (track - widen));
        }
    }
}
