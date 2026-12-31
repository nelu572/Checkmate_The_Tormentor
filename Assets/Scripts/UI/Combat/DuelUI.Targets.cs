using UnityEngine;
using UnityEngine.UI;
using static PaperCut.Form;
using static Ink;
using static UnityEngine.Mathf;

/// <summary>부위 내구도와 파괴 위치, 공격 예고, 그로기 게이지의 공통 표시이다.</summary>
public sealed partial class DuelUI
{
    struct TargetMark
    {
        public RectTransform root, gauge, fill;
        public RectTransform[] dividers;
        public GameObject shatter;
        public bool broken;
        public Vector3 brokenAt;

        public void SetDurability(int count)
        {
            broken = false;
            for (int i = 0; i < dividers.Length; i++)
            {
                dividers[i].gameObject.SetActive(i + 1 < count);
                dividers[i].anchoredPosition = new Vector2(77f * (i + 1) / count - 38.5f, 0);
            }
        }
    }

    TargetMark[] marks;
    readonly PaperCut[] armTicks = new PaperCut[3];
    RectTransform armWarning, armPointer, opening, openingTime;
    PaperCut armBadge, edge;
    Text armBang, status;

    void BuildTargets(IDuelBoss boss)
    {
        if (boss is BigRook) BuildRookTargets();
        else if (boss is ICrownBoss crowned) BuildCrownTargets(crowned.PawnDurability);
        else return;

        BuildArmWarning();
    }

    void BuildOpening()
    {
        opening = Group(bossPanel, "Break", 0, -52, 0, 0, 2);
        edge = Cut(opening, Torn, 0, 0, 314, 49, Gold);
        status = Label(opening, "그로기", 0, 3, 26, Black);
        openingTime = Meter(opening, 0, -27, 266, 7, Gold);
    }

    void ShowOpening(bool visible, string words, float remaining, bool warning = false)
    {
        opening.gameObject.SetActive(visible);
        if (!visible) return;
        edge.color = warning ? Red : Gold;
        status.color = warning ? Paper : Black;
        status.text = words;
        openingTime.localScale = new Vector3(remaining, 1, 1);
    }

    static (RectTransform gauge, RectTransform fill) BuildIntegrity(Transform parent, int sections, float width, float height)
    {
        var gauge = Group(parent, "Integrity", 0, 0, 0, 0, 4);
        var fill = Meter(gauge, 0, 0, width, height, Paper);
        for (int bar = 1; bar < sections; ++bar)
            Panel(gauge, width * bar / sections - width * .5f, 0, height / 3, height, Black, -18);
        return (gauge, fill);
    }

    static void UpdateIntegrity(RectTransform gauge, RectTransform fill, float depth, float ratio, Color color, float flash)
    {
        gauge.localScale = Vector3.one * (Clamp(18 / depth, .68f, 1) + flash * .24f);
        fill.localScale = new Vector3(ratio, 1, 1);
        fill.GetComponent<PaperCut>().color = Color.Lerp(color, Color.white, flash);
    }

    void BuildMarks(string name, int durability, float width, float height)
    {
        marks = new TargetMark[4];
        for (int i = 0; i < marks.Length; i++)
        {
            ref var mark = ref marks[i];
            mark.root = Group(hud, name);
            if (splitPhase)
            {
                mark.gauge = Group(mark.root, "Integrity", 0, 0, 0, 0, 4);
                mark.fill = Meter(mark.gauge, 0, 0, 77, 6, Paper);
                int segments = Max(durability, 6);
                mark.dividers = new RectTransform[segments - 1];
                for (int bar = 0; bar < mark.dividers.Length; ++bar)
                    mark.dividers[bar] = Panel(mark.gauge, 0, 0, 2, 6, Black, -18).rectTransform;
                mark.SetDurability(durability);
            }
            else (mark.gauge, mark.fill) = BuildIntegrity(mark.root, durability, width, height);
            var shattered = Group(mark.root, "Shattered", 0, 0, 0, 0, 9);
            Cut(shattered, Torn, 0, -2, 157, 51, Black);
            Label(shattered, "BREAK!", 0, 2, 38, Gold, true);
            mark.shatter = shattered.gameObject;
            mark.root.gameObject.SetActive(false);
        }
    }

    void PlaceTarget(int i, Vector2 pos, bool paired = false)
    {
        // 정면에서 앞뒤 폰이 겹치거나 조준점과 맞닿으면 표시만 위로 띄운다.
        if (paired)
        {
            if (Abs(pos.x) < 46 && Abs(pos.y) < 27) pos.y = 28;
        }
        else if (Abs(pos.x) < 54 && Abs(pos.y) < 56) pos.y = 58;
        for (int j = 0; j < i; j++)
        {
            var other = marks[j].root;
            if (!other.gameObject.activeSelf) continue;
            var gap = pos - other.anchoredPosition;
            if (Abs(gap.x) < 76 && Abs(gap.y) < 22) pos.y = other.anchoredPosition.y + 26;
        }
        marks[i].root.anchoredPosition = pos;
    }

    // 파손 표식은 다음 동작에서 부품이 사라져도 처음 부러진 자리에 남긴다.
    void ShowBreak(int i, Camera view, Vector3 point, float flash, bool paired = false)
    {
        ref var mark = ref marks[i];
        if (!mark.broken) mark.brokenAt = point;
        mark.broken = true;
        var screen = view.WorldToViewportPoint(mark.brokenAt + Vector3.up * (1.85f - flash));
        bool visible = flash > 0 && screen.z > 0 && screen.x > .03f && screen.x < .97f && screen.y > .1f && screen.y < .82f;
        mark.root.gameObject.SetActive(visible);
        if (!visible) return;

        PlaceTarget(i, Vector2.Scale(hud.rect.size, (Vector2)screen - Middle), paired);
        mark.gauge.gameObject.SetActive(false);
        mark.shatter.SetActive(true);
        mark.shatter.transform.localScale = Vector3.one * Min(1, flash * 5) * (paired ? .7f : 1);
    }

    void BuildArmWarning()
    {
        armWarning = Group(hud, "Arm warning");
        Cut(armWarning, Diamond, -4, -4, 124, 145, Black, 10);
        Cut(armWarning, Diamond, 0, 0, 115, 136, Paper, 10);
        armBadge = Cut(armWarning, Diamond, 0, 0, 99, 117, Red, 10);
        armBang = Label(armWarning, "!", 1, 5, 78, Paper, true, 9);
        Shadow(armBang, 3, -3);
        armPointer = Group(armWarning, "Direction");
        Cut(armPointer, Pointer, 0, -76, 32, 47, Black, -89);
        Cut(armPointer, Pointer, 0, -74, 24, 34, Gold, -89);
        for (int i = 0; i < armTicks.Length; i++)
        {
            Cut(armWarning, Band, 61, 22 - 19 * i, 35, 18, Black, 11);
            armTicks[i] = Cut(armWarning, Band, 61, 22 - 19 * i, 27, 10, Gold, 11);
        }
        armWarning.gameObject.SetActive(false);
    }

    void ChargeWarning(float progress, float size)
    {
        float scale = SmoothStep(0, 1, progress / .17f) * SmoothStep(0, 1, (1 - progress) / .08f);
        armWarning.localScale = Vector3.one * scale * size * (.88f + .26f * progress + .15f * Sin(PI * InverseLerp(.74f, .99f, progress)));
        int lit = FloorToInt(progress * 3.5f);
        for (int i = 0; i < armTicks.Length; i++)
            armTicks[i].color = i < lit ? Gold : new Color(.23f, .18f, .16f);
        bool ready = lit == armTicks.Length;
        armBadge.color = ready ? Gold : Red;
        armBang.color = ready ? Black : Paper;
    }

    /// <summary>카메라 뒤로 넘어간 표식도 좌우가 뒤집히지 않게 화면 좌표로 옮긴다.</summary>
    Vector2 Project(Camera view, Vector3 point)
    {
        Vector3 local = view.transform.InverseTransformPoint(point);
        local.z = Max(view.nearClipPlane, local.z);
        Vector2 screen = view.WorldToViewportPoint(view.transform.TransformPoint(local));
        return Vector2.Scale(hud.rect.size, screen - Middle);
    }
}
