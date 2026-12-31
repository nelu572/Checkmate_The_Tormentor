using UnityEngine;
using static PaperCut.Form;
using static Ink;
using static UnityEngine.Mathf;

/// <summary>폰을 부수고 왕관을 공략하는 보스의 약점과 공격 예고를 표시한다.</summary>
public sealed partial class DuelUI
{
    RectTransform crown, king, rebound, guard;
    PaperCut[] brokenPawns;
    float crownTime;

    void BuildPawnTracker(RectTransform tracker, int pawnGoal)
    {
        brokenPawns = new PaperCut[pawnGoal];
        Panel(tracker, 8, 0, 2, 24, Paper, -13);
        for (int i = 0; i < brokenPawns.Length; i++)
            brokenPawns[i] = Cut(tracker, Pawn, 32 + 29 * i, 0, 24, 26, Paper);
        guard = Group(tracker, "Armor", 106, -1);
        Cut(guard, Shield, 0, -1, 39, 43, Black);
        Cut(guard, Shield, 0, 0, 31, 35, Gold);
        Cut(guard, Shield, 0, 0, 22, 26, Black);
        Cut(guard, Crown, 0, 2, 16, 13, Gold);
    }

    void BuildCrownTargets(int pawnDurability)
    {
        BuildMarks("Pawn", pawnDurability, 77, 6);

        crown = Group(hud, "Crown shot");
        Cut(crown, Crown, 0, 53, 44, 36, Black);
        Cut(crown, Crown, 0, 54, 33, 26, Gold);
        for (int i = -1; i <= 1; i += 2)
        {
            Cut(crown, PaperCut.Form.Pointer, i * 48, 0, 26, 41, Black, i > 0 ? 180 : 0);
            Cut(crown, PaperCut.Form.Pointer, i * 48, 0, 18, 26, Gold, i > 0 ? 180 : 0);
        }
        king = Group(hud, "Exposed king");
        Cut(king, Diamond, 0, 0, 61, 63, Black);
        Cut(king, Crown, 0, 2, 37, 29, Gold);
        Cut(king, PaperCut.Form.Pointer, 0, -37, 20, 36, Black, -90);
        Cut(king, PaperCut.Form.Pointer, 0, -37, 14, 25, Gold, -90);

        if (splitPhase) return;

        rebound = Group(hud, "Rebound", 0, -128, 0, 0, -8);
        Cut(rebound, Torn, 0, 1, 185, 61, Black);
        Cut(rebound, Band, 0, 0, 146, 54, Red);
        for (int i = -1; i <= 1; i += 2)
            Cut(rebound, PaperCut.Form.Pointer, i * 92, -2, 36, 50, Paper, i > 0 ? 180 : 0);
        Label(rebound, "!", 0, 2, 56, Paper, true);
    }

    void UpdateCrown(ICrownBoss boss, Camera view, bool bow)
    {
        ShowPawnTracker(boss.Broken, boss.Enraged);
        ShowCrownOpening(boss);
        float warn = boss.WakeWarning;
        rebound.gameObject.SetActive(warn > 0);
        if (warn > 0) rebound.localScale = Vector3.one * (.78f + .2f * Abs(Sin(warn * PI * 3)) + .22f * warn);

        TrackPawns(boss, view, bow, true);
        ShowCrown(boss, view, bow);
        ShowArmWarning(boss, view, 1);
    }

    void ShowPawnTracker(int broken, bool armored)
    {
        guard.gameObject.SetActive(armored);
        for (int i = 0; i < brokenPawns.Length; i++) brokenPawns[i].color = i < broken ? Red : Paper;
    }

    void ShowCrownOpening(ICrownBoss boss)
    {
        bool exposed = boss.Fallen || boss.Counter;
        float warn = boss.WakeWarning;
        ShowOpening(exposed || warn > 0, warn > 0 ? "반격" : boss.Fallen ? "그로기" : "킹 노출", boss.Opening, warn > 0);
    }

    void TrackPawns(ICrownBoss boss, Camera view, bool bow, bool allowMarks)
    {
        bool exposed = boss.Fallen || boss.Counter;
        for (int i = 0; i < marks.Length; i++)
        {
            float hp = boss.Integrity(i);
            float flash = boss.PawnFlash(i);
            Vector3 point = boss.PawnPoint(i);
            if (hp <= 0)
            {
                ShowBreak(i, view, point, flash);
                continue;
            }
            var screen = view.WorldToViewportPoint(point + Vector3.up * (bow ? 1.84f : .8f));
            bool visible = allowMarks && !exposed && (bow ? screen.z > 4 : screen.z < 6);
            ShowIntegrityMark(i, screen, visible, hp, flash, hp < 1 ? Gold : Paper);
        }

        Vector2 size = hud.rect.size;
        var pointOnKing = view.WorldToViewportPoint(boss.KingPoint);
        bool showKing = exposed && pointOnKing.z > 1 && pointOnKing.x > .03f && pointOnKing.x < .97f && pointOnKing.y > .04f && pointOnKing.y < .73f;
        king.gameObject.SetActive(showKing);
        if (!showKing) return;
        var marker = Vector2.Scale(size, (Vector2)pointOnKing - Middle) + Vector2.up * 86;
        if (Mathf.Abs(marker.x) < 55 && Mathf.Abs(marker.y) < 68) marker.y = 68;
        king.anchoredPosition = marker;
    }

    /// <summary>기물이나 분리된 기체의 내구도를 조준점과 겹치지 않게 배치한다.</summary>
    void ShowIntegrityMark(int i, Vector3 screen, bool visible, float hp, float flash, Color tint, bool paired = false)
    {
        ref var mark = ref marks[i];
        mark.broken = false;
        Vector2 size = hud.rect.size;
        visible &= screen.z > 0 && screen.x > .03f && screen.x < .97f && screen.y > .1f && screen.y < .82f;
        mark.root.gameObject.SetActive(visible);
        if (!visible) return;

        var pos = Vector2.Scale(size, (Vector2)screen - Middle);
        if (paired)
            pos.y = Min(pos.y + Clamp(980 / screen.z, 34, 88), size.y * .31f);
        PlaceTarget(i, pos, paired);
        mark.gauge.gameObject.SetActive(true);
        mark.shatter.SetActive(false);
        UpdateIntegrity(mark.gauge, mark.fill, screen.z, hp, tint, flash);
    }

    bool ShowCrown(ICrownBoss boss, Camera view, bool canTarget)
    {
        var pos = view.WorldToViewportPoint(boss.CrownPoint);
        bool open = canTarget && boss.CrownOpen && pos.z > 0 && pos.x > .03f && pos.x < .97f && pos.y > .06f;
        crown.gameObject.SetActive(open);
        if (!open)
        {
            crownTime = 0;
            return false;
        }

        // 왕관이 위쪽 시야 밖으로 벗어나면 화면 끝에서 방향만 알려 준다.
        crownTime += Time.unscaledDeltaTime;
        float limit = splitPhase ? .765f : .83f;
        bool above = pos.y > limit;
        pos.y = Min(pos.y, limit);
        crown.anchoredPosition = Vector2.Scale(hud.rect.size, (Vector2)pos - Middle);
        float scale = splitPhase ? 1 : 1 + .42f * Exp(-16 * crownTime) + .07f * Sin(15 * crownTime);
        crown.localScale = Vector3.one * (above ? .63f : scale);
        return true;
    }

    /// <summary>공격하는 부위를 따라가며 세 칸을 채우고 공격 직전에 표식을 닫는다.</summary>
    void ShowArmWarning(ICrownBoss boss, Camera view, float size)
    {
        var (point, progress) = boss.ArmCue;
        armWarning.gameObject.SetActive(progress > 0);
        if (progress <= 0) return;

        Vector2 target = Project(view, point);
        Vector2 pos = target + Vector2.up * Lerp(181, 151, progress);
        Vector2 limit = hud.rect.size * .5f - new Vector2(110, 120);
        pos /= Max(1, Max(Abs(pos.x) / limit.x, Abs(pos.y) / limit.y));
        pos.y = Min(pos.y, limit.y - 104 * InverseLerp(630, 520, Abs(pos.x)));
        if (Abs(pos.x) < 96 && Abs(pos.y) < 100) pos.y = 106;
        armWarning.anchoredPosition = pos;
        armPointer.localRotation = Quaternion.Euler(0, 0, Vector2.SignedAngle(Vector2.down, target - pos));

        ChargeWarning(progress, size);
    }
}
