using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>빅룩의 검 시작, 기상 연출과 그로기 타격감을 담당한다.</summary>
internal sealed class BigRookEncounter : BossEncounter
{
    readonly BigRook rook;

    public BigRookEncounter(BossContext context) : base(context)
    {
        rook = new BigRook(root, context.Effects, context.Sound);
    }

    public override IDuelBoss Boss => rook;
    public override float PhaseProgress => rook.RoarProgress;
    public override bool AmplifyStrike => rook.Fallen;
    public override Vector3 ResultOrigin(bool won) => won ? rook.LandingCenter : root.position;

    public override (Vector3 position, float pitch, bool bow) Start(bool phaseTwo)
    {
        var position = new Vector3(0, 0, -14);
        rook.ResetBoss(position, phaseTwo);
        return (position, -11, false);
    }

    public override void Intro(float previous, float elapsed, Vector3 player, bool bow)
        => Rook(elapsed / IntroDuration, false, player, 0, bow);

    public override Vector3 BeginPhase(Vector3 player, bool bow, bool fromHit)
    {
        Rook(PhaseProgress, true, rook.PhasePlayer, rook.Tremor, bow);
        return player;
    }

    public override Vector3 AdvancePhase(float dt, Vector3 player, bool bow, bool skip)
    {
        if (skip) rook.FinishRoar();
        else rook.Tick(dt, player, false);
        if (rook.Transitioning) Rook(PhaseProgress, true, rook.PhasePlayer, rook.Tremor, bow);
        return rook.PhasePlayer;
    }

    public override void Dispose() => rook.Dispose();

    void Rook(float t, bool unveiling, Vector3 player, float shake, bool bow)
    {
        float p = SmoothStep(0, 1, InverseLerp(.04f, .79f, t));
        float back = SmoothStep(0, 1, InverseLerp(.78f, 1, t));
        var eye = unveiling ? new Vector3(-10 + 14 * p, 3 - p, 13 + 5 * p)
            : new Vector3(8 - 13 * p, 1.1f + 2 * p, 9 + 5 * p);
        float height = unveiling ? Lerp(3.4f, 5.7f, p) : Lerp(4, 5.61f, back);
        shots.Shot(Vector3.Lerp(root.TransformPoint(eye), player + 1.72f * Vector3.up, back),
            root.position + height * Vector3.up, Lerp(unveiling ? 56 : 49, bow ? 79 : 74, back), shake);
    }
}
