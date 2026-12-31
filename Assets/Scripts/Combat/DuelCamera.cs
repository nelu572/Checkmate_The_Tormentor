using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using static UnityEngine.Mathf;

/// <summary>컷신 카메라의 이동과 전투 중 시점 효과를 적용한다.</summary>
public sealed class DuelCamera
{
    readonly Camera view;
    readonly Transform root;
    readonly Bloom bloom;
    readonly Vignette vignette;
    readonly ColorAdjustments color;
    readonly ChromaticAberration fringe;
    readonly DuelImpulse ink;
    Vector2 momentum; // 카메라 기준 좌우·전후 대시의 여운
    Pose lastHit;
    float hitFov, pullback, orbit;

    public DuelCamera(Camera view, Transform root, Volume volume, DuelImpulse ink = null)
    {
        this.view = view;
        this.root = root;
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

    internal void FirstPerson(PlayerMotor player, PlayerWeapons weapons, BossEncounter encounter, float moving)
    {
        float kick = weapons.Kick;
        float rush = player.Rush;
        var aim = encounter.Aim;
        float shake = Lerp(1, aim.shake, weapons.AimWeight);
        float shock = (encounter.Boss.Tremor + player.Hurt * .65f + kick * .64f) * shake;
        var offset = weapons.SwingOffset;
        float height = PlayerMotor.EyeHeight + Sin(player.Step * 18) * moving * .032f + Sin(Time.time * 61) * shock * .052f;
        view.fieldOfView = (weapons.BowEquipped ? Lerp(79, aim.fov, weapons.AimWeight) : 74) + 7 * rush - kick * 2.2f;
        view.transform.SetPositionAndRotation(player.Position + Vector3.up * height,
            Quaternion.Euler(player.Pitch - player.Hurt * 3 * shake + offset.y + Cos(Time.time * 48) * shock,
                player.Yaw + offset.x, Sin(Time.time * 39) * shock - offset.x));
        var localDash = player.LocalDash;
        Combat(kick, player.Hurt, rush, new Vector2(localDash.x, localDash.z));
    }

    /// <summary>조준 방향을 유지하며 이동 방향으로 카메라를 기울이고 대시가 끝날 때 짧게 반동을 준다.</summary>
    void Combat(float kick, float hurt, float rush, Vector2 localDash)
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

    internal void Shot(Vector3 eye, Vector3 focus, float fov, float shake, float roll = 0)
    {
        ClearImpulse();
        float blend = SmoothStep(0, 1, 1 - pullback);
        if (pullback > 0)
        {
            // 몸을 관통하지 않도록 보스 둘레를 돌며 첫 컷의 거리와 높이에 맞춘다.
            Vector3 center = root.position;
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
}
