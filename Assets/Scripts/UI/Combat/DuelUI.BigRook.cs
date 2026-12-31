using UnityEngine;
using static PaperCut.Form;
using static Ink;
using static UnityEngine.Mathf;

/// <summary>빅룩의 허리 균열과 다리별 내구도, 착지 예고를 표시한다.</summary>
public sealed partial class DuelUI
{
    RectTransform waistBar, waistFill;

    void BuildRookTargets()
    {
        int hits = BigRook.WaistHits;
        (waistBar, waistFill) = BuildIntegrity(hud, hits, Max(124, hits * 13), 9);
        waistBar.gameObject.SetActive(false);

        BuildMarks("Leg", BigRook.LegHits, 90, 8);
    }

    // 발밑 원은 1인칭 시야 밖으로 나갈 수 있어 위험 구역 안에서만 조준점 아래에 표시한다.
    void ShowLandingWarning(float progress)
    {
        armWarning.gameObject.SetActive(progress > 0);
        if (progress <= 0) return;
        armWarning.anchoredPosition = new Vector2(0, -159);
        armPointer.localRotation = Quaternion.identity;
        ChargeWarning(progress, .75f);
    }

    void UpdateRook(BigRook boss, Camera view)
    {
        ShowOpening(boss.Fallen, "그로기", boss.Opening);

        ShowLandingWarning(boss.LandingWarning);
        TrackLegs(boss, view);
        if (!boss.ShowWaist)
        {
            waistBar.gameObject.SetActive(false);
            return;
        }

        var target = boss.WaistPoint;
        var screen = view.WorldToViewportPoint(target);
        bool visible = screen.z > 0 && screen.x > 0 && screen.x < 1 && screen.y > .03f && screen.y < .8f;
        waistBar.gameObject.SetActive(visible);
        if (!visible) return;

        // 금이 커질수록 바를 위로 띄워 균열과 조준점을 가리지 않는다.
        float ratio = boss.WaistIntegrity;
        float spread = InverseLerp(1, 2f / 3, ratio);
        var anchor = view.WorldToViewportPoint(target + view.transform.up * (1 + spread * .5f + (1 - ratio) * .2f));
        var point = Vector2.Scale(hud.rect.size, (Vector2)screen - Middle);
        point.y += Max(57 + 23 * spread, (anchor.y - screen.y) * hud.rect.height);
        float margin = waistFill.rect.width * .5f + 24;
        if (Abs(point.x) < margin + 16 && Abs(point.y) < 48) point.y = 48;
        var halfHud = hud.rect.size * .5f;
        point.x = Clamp(point.x, margin - halfHud.x, halfHud.x - margin);
        point.y = Min(point.y, halfHud.y - 156);
        waistBar.anchoredPosition = point;
        UpdateIntegrity(waistBar, waistFill, screen.z, ratio, ratio < 1 ? Gold : Paper, boss.WaistFlash);
    }

    void TrackLegs(BigRook boss, Camera view)
    {
        bool show = boss.ShowLegs;
        for (int i = 0; i < marks.Length; i++)
        {
            ref var mark = ref marks[i];
            float ratio = boss.LegIntegrity(i);
            if (ratio <= 0)
            {
                ShowBreak(i, view, boss.LegBreakPoint(i), boss.LegFlash(i));
                continue;
            }
            mark.broken = false;
            if (!show || !boss.LegExposed(i))
            {
                mark.root.gameObject.SetActive(false);
                continue;
            }

            var screen = view.WorldToViewportPoint(boss.LegPoint(i));
            bool visible = screen.z > 0 && screen.x > .03f && screen.x < .97f && screen.y > .05f && screen.y < .8f;
            mark.root.gameObject.SetActive(visible);
            if (!visible) continue;

            var pos = Vector2.Scale(hud.rect.size, (Vector2)screen - Middle);
            PlaceTarget(i, pos + Vector2.up * 36);
            mark.shatter.SetActive(false);
            mark.gauge.gameObject.SetActive(true);
            Color color = boss.OneLegBroken ? Gold : Paper;
            UpdateIntegrity(mark.gauge, mark.fill, screen.z, ratio, color, boss.LegFlash(i));
        }
    }
}
