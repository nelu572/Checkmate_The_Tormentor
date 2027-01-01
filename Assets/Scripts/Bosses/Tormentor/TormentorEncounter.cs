using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>거신병의 등장과 포효, 왕관과 잔상 연출을 전투에 연결한다.</summary>
internal sealed class TormentorEncounter : BossEncounter
{
    readonly Tormentor giant;
    readonly TormentorRig rig;
    readonly CombatEffects effects;
    readonly CombatAudio sound;
    readonly RageSmoke smoke;
    readonly AttackEcho echo;

    public TormentorEncounter(BossContext context) : base(context)
    {
        rig = root.gameObject.AddComponent<TormentorRig>();
        effects = context.Effects;
        sound = context.Sound;
        giant = root.gameObject.AddComponent<Tormentor>();
        giant.Setup(rig, effects, sound);
        smoke = new RageSmoke(rig);
        echo = new AttackEcho(rig);
    }

    public override IDuelBoss Boss => giant;
    public override float PhaseProgress => giant.RoarProgress;
    public override Vector3 VictoryOrigin => rig.LandingCenter;
    public override Vector3 DefeatFocus => rig.Head.parent.position;

    public override (Vector3 position, float pitch, bool bow) Start(bool phaseTwo)
    {
        // 포효부터 시작하면 충격파가 닿기 전의 근거리에서 출발한다.
        var position = new Vector3(0, 0, phaseTwo ? -2 : -14);
        giant.ResetBoss(position, phaseTwo);
        smoke.Clear();
        return (position, -11, true);
    }

    public override void Intro(float previous, float elapsed, Vector3 player)
    {
        float t = elapsed / IntroDuration;
        if (t < .19f)
            rig.Sample(TormentorRig.Motion.Walk, Lerp(37, 60, t / .19f), elapsed == 0);
        else
        {
            if (previous / IntroDuration < .19f)
            {
                rig.Sample(TormentorRig.Motion.Walk, 60);
                effects.Sparks(rig.Feet[0].TransformPoint(Vector3.up * 3.06f), true);
                sound.Play("land");
            }
            float frame = (t - .19f) * IntroDuration * TormentorRig.Fps;
            rig.Sample(TormentorRig.Motion.Idle, frame % rig.Frames(TormentorRig.Motion.Idle));
        }
        Opening(t);
    }

    public override void EndIntro() => rig.Sample(TormentorRig.Motion.Idle, 0, true);

    public override Vector3 BeginPhase(Vector3 player, bool fromHit)
    {
        if (fromHit) giant.BeginRoar(player);
        Roar(giant);
        return player;
    }

    public override Vector3 AdvancePhase(float dt, Vector3 player, bool skip)
    {
        if (skip) giant.FinishRoar();
        else giant.Tick(dt, player, false);
        smoke.Tick(dt, giant.Transitioning ? SmoothStep(0, 1, InverseLerp(.33f, .46f, PhaseProgress)) : 1);
        if (giant.Transitioning) Roar(giant);
        return giant.PhasePlayer;
    }

    public override void OnStateChanged(Duel.State state)
    {
        if (state is Duel.State.Phase or Duel.State.Ending) rig.LightCrown(false);
        if (state is Duel.State.PhaseHit or Duel.State.Ending) echo.Clear();
        if (state == Duel.State.Ending) smoke.Clear();
    }

    public override void TickEffects(float dt)
    {
        echo.Tick(dt, giant);
        if (giant.Enraged) smoke.Tick(dt, 1);
    }

    public override void ShowAim(bool bow) => rig.LightCrown(bow && giant.CrownOpen);

#if UNITY_EDITOR
    public override void Preview(UnityEngine.InputSystem.Keyboard keys, Vector3 player)
    {
        // 실제 폰 파괴 경로로 정면, 측면, 대각선 그로기를 각각 재생한다.
        if (keys.f2Key.wasPressedThisFrame) giant.PreviewWake(player, 0, 1);
        else if (keys.f3Key.wasPressedThisFrame) giant.PreviewWake(player, 1, 3);
        else if (keys.f4Key.wasPressedThisFrame) giant.PreviewWake(player, 1, 2);
    }
#endif

    public override void Dispose()
    {
        smoke.Dispose();
        echo.Dispose();
    }

    void Opening(float t)
    {
        if (t < .30f)
        {
            // 착지 직전 발밑의 빈 칸부터 보여 준다.
            var eye = root.TransformPoint(5.4f - t * 4, .34f, 7.3f);
            var target = root.TransformPoint(3.14f, 1.25f, 2.7f);
            float shock = t < .19f ? 0 : Exp(-29 * (t - .19f));
            shots.Shot(eye, target, 56 - 13 * t, shock, -2);
        }
        else if (t < .54f)
        {
            float p = InverseLerp(.30f, .54f, t);
            var king = rig.Head.TransformPoint(Vector3.up * 2.6f);
            shots.Shot(king + root.rotation * new Vector3(-4 + p * 3, -2.4f, 9.2f), king, 46 - p * 3, 0);
        }
        else
        {
            float p = SmoothStep(0, 1, InverseLerp(.54f, 1, t));
            var eye = root.TransformPoint(7 * (1 - p), 1.15f + .57f * p, 16 + 4 * p);
            float match = SmoothStep(0, 1, InverseLerp(.78f, 1, t));
            shots.Shot(eye, root.TransformPoint(0, Lerp(6.25f, 5.61f, match), 0), Lerp(59 - 5 * p, GameSettings.Fov, match), 0);
        }
    }

    void Roar(Tormentor boss)
    {
        float t = boss.RoarProgress;
        float shake = boss.Tremor;
        if (t < .135f)
        {
            var eye = root.TransformPoint(-13, 3.5f - 9 * t, 11);
            shots.Shot(eye, root.TransformPoint(0, 6.5f - 13 * t, 2), 50, 0);
        }
        else if (t < .18f)
        {
            var eye = root.TransformPoint(6 - 5 * t, .52f, 10);
            shots.Shot(eye, root.TransformPoint(2, 1.38f, 5.6f), 51, shake, 2);
        }
        else if (t < .37f)
        {
            // 주먹이 판을 친 뒤에는 밀려나는 플레이어의 눈높이에서 충격파를 보여 준다.
            float push = boss.PushProgress;
            float lift = Sin(PI * push);
            var eye = boss.PhasePlayer + Vector3.up * (1.72f + lift * .7f);
            var target = root.TransformPoint(0, Lerp(1.3f, 6.4f, push), 1);
            shots.Shot(eye, target, 72 + 14 * lift, shake, -2.4f * lift);
        }
        else if (t < .49f)
        {
            var king = rig.Head.TransformPoint(Vector3.up * 1.86f);
            var delta = root.rotation * new Vector3(3.5f, -2.3f, 8);
            shots.Shot(king + delta, king, 41 + shake * 8 * GameSettings.Shake, shake);
        }
        else
        {
            float p = SmoothStep(0, 1, InverseLerp(.49f, .86f, t));
            float back = SmoothStep(0, 1, InverseLerp(.82f, 1, t));
            var eye = Vector3.Lerp(root.TransformPoint(-4 + 5 * p, .75f + p, 13 + 5 * p),
                boss.PhasePlayer + Vector3.up * 1.72f, back);
            shots.Shot(eye, root.TransformPoint(0, 5.7f, 0), Lerp(61 - 10 * p, GameSettings.Fov, back), shake);
        }
    }
}
