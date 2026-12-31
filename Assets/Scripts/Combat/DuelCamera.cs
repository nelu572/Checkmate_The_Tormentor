using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static UnityEngine.Mathf;

/// <summary>거신병의 움직임에 맞춘 컷신 구도와 전투 카메라의 후처리이다.</summary>
public sealed class DuelCamera
{
    readonly Camera view;
    readonly TormentorRig rig;
    readonly Bloom bloom;
    readonly Vignette vignette;
    readonly ColorAdjustments color;
    readonly ChromaticAberration fringe;
    readonly DuelImpulse ink;
    Vector2 momentum; // 카메라 기준 좌우·전후 대시의 여운
    Pose lastHit;
    float hitFov, pullback, orbit;

    public DuelCamera(Camera view, TormentorRig rig, Volume volume, DuelImpulse ink = null)
    {
        this.view = view;
        this.rig = rig;
        this.ink = ink;
        volume.isGlobal = true;
        var profile = volume.profile;
        bloom = profile.Add<Bloom>();
        bloom.threshold.Override(.96f);
        bloom.scatter.Override(.54f);
        vignette = profile.Add<Vignette>();
        vignette.smoothness.Override(.46f);
        color = profile.Add<ColorAdjustments>();
        fringe = profile.Add<ChromaticAberration>();
        Grade();
    }

    void ClearImpulse()
    {
        momentum = Vector2.zero;
        if (ink) ink.enabled = false;
        fringe.intensity.Override(0);
    }

    public void Grade()
    {
        pullback = 0;
        ClearImpulse();
        ApplyGrade(0, 0, 0);
    }

    public void BeginPullback()
    {
        lastHit = new Pose(view.transform.position, view.transform.rotation);
        hitFov = view.fieldOfView;
        orbit = 0;
        pullback = 1;
    }

    /// <summary>조준 방향을 유지하며 이동 방향으로 카메라를 기울이고 대시가 끝날 때 짧게 반동을 준다.</summary>
    public void Combat(float kick, float hurt, float rush, Vector2 localDash)
    {
        float dt = Min(Time.unscaledDeltaTime, .06f);
        momentum = Vector2.Lerp(momentum, localDash * rush, 1 - Exp(-23 * dt));
        float speed = momentum.magnitude;
        float roll = -3.8f * momentum.x + 1.6f * hurt * hurt;
        view.transform.rotation *= Quaternion.AngleAxis(roll, Vector3.forward);
        view.fieldOfView += 2.4f * (rush - speed) + .8f * momentum.y - 2 * hurt * hurt - kick * kick;

        ApplyGrade(kick, hurt, Max(speed, rush));
        ink?.Show(kick, hurt, rush, localDash);
    }

    void ApplyGrade(float hit, float hurt, float rush)
    {
        bloom.intensity.Override(.32f + hit * .18f);
        vignette.intensity.Override(.15f + hurt * .18f + rush * .13f + hit * .06f);
        color.contrast.Override(5 + hit * 17 + hurt * 10 + rush * 7);
        color.saturation.Override(-3 - hurt * 21 - hit * 17 - rush * 7);
        fringe.intensity.Override(.13f * hurt + .1f * rush);
    }

    void Shot(Vector3 eye, Vector3 focus, float fov, float shake, float roll = 0)
    {
        ClearImpulse();
        float blend = SmoothStep(0, 1, 1 - pullback);
        if (pullback > 0)
        {
            // 몸을 관통하지 않도록 보스 둘레를 돌며 첫 컷의 거리와 높이에 맞춘다.
            Vector3 center = rig.transform.position;
            Vector3 from = Vector3.ProjectOnPlane(lastHit.position - center, Vector3.up);
            Vector3 to = Vector3.ProjectOnPlane(eye - center, Vector3.up);
            // 보스가 몸을 돌려 목표 각도가 ±180도를 지나도 같은 방향으로 이어 간다.
            orbit += DeltaAngle(orbit, Vector3.SignedAngle(from, to, Vector3.up));
            float radius = Lerp(from.magnitude, to.magnitude, blend);
            center.y = Lerp(lastHit.position.y, eye.y, blend);
            eye = center + Quaternion.AngleAxis(orbit * blend, Vector3.up) * from.normalized * radius;
            fov = Lerp(hitFov, fov, blend);
            pullback = MoveTowards(pullback, 0, Min(Time.unscaledDeltaTime, .06f) / .52f);
        }
        var angle = Quaternion.LookRotation(focus - eye);
        float pulse = Time.unscaledTime;
        angle *= Quaternion.Euler(Cos(pulse * 54) * shake, 0, roll + Sin(pulse * 39) * shake);
        if (blend < 1) angle = Quaternion.Slerp(lastHit.rotation, angle, blend);
        view.transform.SetPositionAndRotation(eye + Vector3.up * (.07f * shake * blend * Sin(pulse * 61)), angle);
        view.fieldOfView = fov;

        vignette.intensity.Override(.26f);
        color.contrast.Override(11);
        color.saturation.Override(-7);
        bloom.intensity.Override(.38f + shake * .26f);
    }

    /// <summary>발과 팔의 결합을 차례로 따라가고 킹이 붙기 직전부터 착지까지 전신을 담는다.</summary>
    public void Assemble(float time, float fall)
    {
        var root = rig.transform;
        const float Arms = .81f, Wide = 1.53f;
        const float Height = Summoning.AssemblyHeight;
        if (time < Arms)
        {
            float t = time / Arms;
            var from = root.TransformPoint(5.1f - 7.7f * t, Height + 2.5f - t, 18 - t * 3);
            float shock = time < Summoning.FeetLock ? 0 : .61f * Exp(-18 * (time - Summoning.FeetLock));
            Shot(from, root.TransformPoint(0, Height + 3.2f, 0), 47, shock, -3 + 4 * t);
            // 오프닝 대기 화면에서 첫 피격·대시에 쓰는 URP 색수차 조합도 한 번 그린다.
            if (time == 0 && Application.platform == RuntimePlatform.WebGLPlayer)
                fringe.intensity.Override(.001f);
            return;
        }
        if (time < Wide)
        {
            float t = InverseLerp(Arms, Wide, time);
            float follow = SmoothStep(0, 1, InverseLerp(.28f, .93f, t));
            var from = root.TransformPoint(-5 + t * 2, Height + 2.7f + follow * .5f, 13.5f);
            var focus = root.TransformPoint(Lerp(-.9f, .66f, follow), Height + Lerp(5.05f, 6.62f, follow), 0);
            float shock = time < Summoning.ChestLock ? 0 : .47f * Exp(-18 * (time - Summoning.ChestLock));
            Shot(from, focus, Lerp(47, 44, t), shock, 6 - t * 4);
            return;
        }

        float orbit = InverseLerp(Wide, Summoning.Impact, time);
        float settle = SmoothStep(0, 1, InverseLerp(Wide, Summoning.Crown, time));

        // 발이 닿을 때 포스터를 촬영한 구도와 화각에 도달한다.
        float drop = fall * fall;
        var eye = new Vector3(Lerp(3.5f, Summoning.Eye.x, orbit * (2 - orbit)), 4.4f, 17.6f);
        var wideFocus = Vector3.up * Lerp(10.8f, 9.4f, settle);
        Shot(root.TransformPoint(Vector3.Lerp(eye, Summoning.Eye, drop)),
            root.TransformPoint(Vector3.Lerp(wideFocus, Summoning.Focus, drop)),
            Lerp(61, Summoning.Fov, drop), 0, Lerp(-5, Summoning.Roll, orbit));
    }

    public void OmegaOpening(float t, Vector3 crown)
    {
        var root = rig.transform;
        float pan = SmoothStep(0, 1, InverseLerp(0, .56f, t));
        float wide = SmoothStep(0, 1, InverseLerp(.34f, 1, t));
        Vector3 eye = root.TransformPoint(Lerp(-11, 0, pan), Lerp(10, 1.72f, wide), Lerp(13, 22, wide));
        Vector3 target = Vector3.Lerp(crown, root.TransformPoint(0, 8, 0), wide);
        Shot(eye, target, Lerp(61, 79, wide), 0);
    }

    /// <summary>나이트의 시선과 분리되는 흉곽을 따라간 뒤 두 기체가 조준할 때 1인칭 시점으로 복귀한다.</summary>
    internal void OmegaSplit(OmegaChesstron boss, Vector3 player, bool bow)
    {
        var root = rig.transform;
        float time = boss.PhaseTime;
        float Ease(float a, float b) => SmoothStep(0, 1, InverseLerp(a, b, time));
        float Impact(float at) => time < at ? 0 : Exp(-13 * (time - at));
        if (time < 1.32f)
        {
            float pan = Ease(0, 1.58f);
            var eye = root.TransformPoint(-4.6f + 2.5f * pan, 10.4f + pan, 9.2f - pan);
            Shot(eye, boss.CrownPoint + Vector3.up * .35f, 45 - 5 * pan, 0, -4 + 3 * pan);
        }
        else if (time < 2.68f)
        {
            float pan = InverseLerp(1.32f, 2.68f, time);
            var eye = root.TransformPoint(-8.6f + 4 * pan, 5.4f + pan, 12.6f);
            var focus = root.TransformPoint(-1.7f * (1 - pan), 9.7f + 2.3f * pan, .5f);
            Shot(eye, focus, 55, .26f * (Impact(1.37f) + Impact(1.61f)), 4 - 3 * pan);
        }
        else if (time < 5.52f)
        {
            // 손과 포가 양옆으로 벌어지는 동안 두 기체의 경계를 한 화면에 둔다.
            float side = InverseLerp(2.68f, 5.52f, time);
            float drop = Ease(3.6f, 5.6f);
            var eye = root.TransformPoint(5.8f - 9 * side, 5.7f - 2.7f * drop, 22.5f + 2.5f * side);
            float shock = .35f * (Impact(2.74f) + Impact(2.94f)) + .62f * Impact(4.53f);
            Shot(eye, root.TransformPoint(0, 8.65f - 1.58f * drop, 0), 57 - 5 * side, shock, -2 + 3 * side);
        }
        else if (time < 6.56f)
        {
            float pan = Ease(5.52f, 6.72f);
            var eye = root.TransformPoint(-12.2f + 2.4f * pan, 1.86f - 1.15f * pan, 14.6f);
            var focus = root.TransformPoint(-3.8f - 1.9f * pan, 4.34f - 1.58f * pan, 3.7f);
            Shot(eye, focus, 51 - 4 * pan, .57f * Impact(6.08f) + .91f * Impact(6.31f), 3 - 3 * pan);
        }
        else
        {
            float track = Ease(6.56f, 8.31f);
            float widen = Ease(7.88f, 9.55f);
            float back = Ease(9.26f, OmegaChesstron.PhaseDuration);
            var eye = root.TransformPoint(8.6f + 5 * track - 11 * widen, 1.32f + 3.7f * (track - widen),
                12.4f + 2.8f * track + 7 * widen);
            var target = Vector3.Lerp(boss.CrownPoint - Vector3.up * 4.45f, boss.PhaseFocus, widen);
            Shot(Vector3.Lerp(eye, player + Vector3.up * 1.72f, back),
                target, Lerp(55 - 9 * track + 11 * widen, bow ? 79 : 74, back),
                .38f * Impact(9.48f), -4 * (track - widen));
        }
    }

    public void Opening(float t)
    {
        var root = rig.transform;
        if (t < .30f)
        {
            // 착지 직전 발밑의 빈 칸부터 보여 준다.
            var eye = root.TransformPoint(5.4f - t * 4, .34f, 7.3f);
            var target = root.TransformPoint(3.14f, 1.25f, 2.7f);
            float shock = t < .19f ? 0 : Exp(-29 * (t - .19f));
            Shot(eye, target, 56 - 13 * t, shock, -2);
        }
        else if (t < .54f)
        {
            float p = InverseLerp(.30f, .54f, t);
            var king = rig.Head.TransformPoint(Vector3.up * 2.6f);
            Shot(king + root.rotation * new Vector3(-4 + p * 3, -2.4f, 9.2f), king, 46 - p * 3, 0);
        }
        else
        {
            float p = SmoothStep(0, 1, InverseLerp(.54f, 1, t));
            var eye = root.TransformPoint(7 * (1 - p), 1.15f + .57f * p, 16 + 4 * p);
            float match = SmoothStep(0, 1, InverseLerp(.78f, 1, t));
            Shot(eye, root.TransformPoint(0, Lerp(6.25f, 5.61f, match), 0), Lerp(59 - 5 * p, 79, match), 0);
        }
    }

    public void Rook(float t, bool unveiling, Vector3 player, float shake, bool bow)
    {
        var root = rig.transform;
        float p = SmoothStep(0, 1, InverseLerp(.04f, .79f, t));
        float back = SmoothStep(0, 1, InverseLerp(.78f, 1, t));
        var eye = unveiling ? new Vector3(-10 + 14 * p, 3 - p, 13 + 5 * p)
            : new Vector3(8 - 13 * p, 1.1f + 2 * p, 9 + 5 * p);
        float height = unveiling ? Lerp(3.4f, 5.7f, p) : Lerp(4, 5.61f, back);
        Shot(Vector3.Lerp(root.TransformPoint(eye), player + 1.72f * Vector3.up, back),
            root.position + height * Vector3.up, Lerp(unveiling ? 56 : 49, bow ? 79 : 74, back), shake);
    }

    public void Roar(Tormentor boss, bool bow)
    {
        var root = rig.transform;
        float t = boss.RoarProgress;
        float shake = boss.Tremor;
        if (t < .135f)
        {
            var eye = root.TransformPoint(-13, 3.5f - 9 * t, 11);
            Shot(eye, root.TransformPoint(0, 6.5f - 13 * t, 2), 50, 0);
        }
        else if (t < .18f)
        {
            var eye = root.TransformPoint(6 - 5 * t, .52f, 10);
            Shot(eye, root.TransformPoint(2, 1.38f, 5.6f), 51, shake, 2);
        }
        else if (t < .37f)
        {
            // 주먹이 판을 친 뒤에는 밀려나는 플레이어의 눈높이에서 충격파를 보여 준다.
            float push = boss.PushProgress;
            float lift = Sin(PI * push);
            var eye = boss.PhasePlayer + Vector3.up * (1.72f + lift * .7f);
            var target = root.TransformPoint(0, Lerp(1.3f, 6.4f, push), 1);
            Shot(eye, target, 72 + 14 * lift, shake, -2.4f * lift);
        }
        else if (t < .49f)
        {
            var king = rig.Head.TransformPoint(Vector3.up * 1.86f);
            var delta = root.rotation * new Vector3(3.5f, -2.3f, 8);
            Shot(king + delta, king, 41 + shake * 8, shake);
        }
        else
        {
            float p = SmoothStep(0, 1, InverseLerp(.49f, .86f, t));
            float back = SmoothStep(0, 1, InverseLerp(.82f, 1, t));
            var eye = Vector3.Lerp(root.TransformPoint(-4 + 5 * p, .75f + p, 13 + 5 * p),
                boss.PhasePlayer + Vector3.up * 1.72f, back);
            Shot(eye, root.TransformPoint(0, 5.7f, 0), Lerp(61 - 10 * p, bow ? 79 : 74, back), shake);
        }
    }
}
