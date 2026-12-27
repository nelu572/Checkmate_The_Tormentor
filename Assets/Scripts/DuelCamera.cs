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
    readonly DepthOfField depth;

    public DuelCamera(Camera view, TormentorRig rig, Volume volume)
    {
        this.view = view;
        this.rig = rig;
        volume.isGlobal = true;
        var profile = volume.profile;
        bloom = profile.Add<Bloom>();
        bloom.threshold.Override(.96f);
        bloom.scatter.Override(.54f);
        vignette = profile.Add<Vignette>();
        vignette.smoothness.Override(.46f);
        color = profile.Add<ColorAdjustments>();
        fringe = profile.Add<ChromaticAberration>();
        depth = profile.Add<DepthOfField>();
        depth.mode.Override(DepthOfFieldMode.Gaussian);
        depth.gaussianMaxRadius.Override(.9f);
        Grade();
    }

    public void Grade(float hit = 0, float parry = 0, float hurt = 0, float rush = 0)
    {
        depth.active = false;
        bloom.intensity.Override(.32f + hit * .24f + parry * .62f);
        vignette.intensity.Override(.15f + hurt * .20f + rush * .09f);
        color.contrast.Override(5 + hit * 13 + parry * 22);
        color.saturation.Override(-3 - parry * 58 - hurt * 14);
        fringe.intensity.Override(.15f * hurt + .07f * rush);
    }

    void Shot(Vector3 eye, Vector3 focus, float fov, float shake, float roll = 0)
    {
        var angle = Quaternion.LookRotation(focus - eye);
        float pulse = Time.unscaledTime;
        angle *= Quaternion.Euler(Cos(pulse * 54) * shake, 0, roll + Sin(pulse * 39) * shake);
        view.transform.SetPositionAndRotation(eye + Vector3.up * (.07f * shake * Sin(pulse * 61)), angle);
        view.fieldOfView = fov;

        float distance = Vector3.Distance(eye, focus);
        depth.active = distance < 13;
        depth.gaussianStart.Override(distance + 2);
        depth.gaussianEnd.Override(distance + 13);
        vignette.intensity.Override(.26f);
        color.contrast.Override(11);
        color.saturation.Override(-7);
        bloom.intensity.Override(.38f + shake * .26f);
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
            Shot(eye, root.TransformPoint(0, 6.25f, 0), 59 - 5 * p, 0);
        }
    }

    public void Roar(float t, float shake)
    {
        var root = rig.transform;
        if (t < .135f)
        {
            var eye = root.TransformPoint(-13, 3.5f - 9 * t, 11);
            Shot(eye, root.TransformPoint(0, 6.5f - 13 * t, 2), 50, 0);
        }
        else if (t < .32f)
        {
            var eye = root.TransformPoint(6 - 5 * t, .52f, 10);
            Shot(eye, root.TransformPoint(2, 1.38f, 5.6f), 51, shake, 2);
        }
        else if (t < .47f)
        {
            var king = rig.Head.TransformPoint(Vector3.up * 1.86f);
            var delta = root.rotation * new Vector3(3.5f, -2.3f, 8);
            Shot(king + delta, king, 41 + shake * 8, shake);
        }
        else
        {
            float p = SmoothStep(0, 1, InverseLerp(.47f, .86f, t));
            var eye = root.TransformPoint(-4 + 5 * p, .75f + p, 13 + 5 * p);
            Shot(eye, root.TransformPoint(0, 5.7f, 0), 61 - 10 * p, shake);
        }
    }
}
