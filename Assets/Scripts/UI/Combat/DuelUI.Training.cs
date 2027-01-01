using UnityEngine;
using UnityEngine.UI;
using static Ink;
using static PaperCut.Form;

public sealed partial class DuelUI
{
    Text bowCount, swordCount, contactText;
    RectTransform weaponStrip, clockSign;
    Text modeName;
    RectTransform refugeMark, refugeArrow, refugeTime;
    Text refugeDistance;
    int lastMeters = -1;
    CanvasGroup contactTag;
    int lastArrows = -1, lastSwings = -1, lastHits;

    void BuildTraining()
    {
        var strip = weaponStrip = Group(bossPanel, "Practice", 0, 13, angle: 1.5f);
        Cut(strip, Edge, 0, -32, 662, 23, Red);
        Cut(strip, Torn, 0, -3, 742, 97, Black);
        Cut(strip, Band, -238, 0, 193, 65, Red, 3);
        Label(strip, "훈련장", -238, 0, 36, Paper, angle: 3);
        Cut(strip, PaperCut.Form.Bow, -97, 0, 44, 47, Gold, -25);
        bowCount = Counter(3);
        Cut(strip, Diamond, 93, 0, 9, 24, Red);
        Cut(strip, PaperCut.Form.Blade, 134, 0, 48, 49, Paper, -26);
        swordCount = Counter(231);

        Text Counter(int x)
        {
            var counter = Label(strip, "", x, 0, 36, Paper, true, width: 148);
            counter.resizeTextMaxSize = 36;
            counter.resizeTextMinSize = 14;
            counter.resizeTextForBestFit = true;
            return counter;
        }

        var tag = Group(hud, "Practice hit", 0, -190, angle: 3);
        contactTag = tag.gameObject.AddComponent<CanvasGroup>();
        Cut(tag, Band, 4, -5, 310, 52, Red);
        Cut(tag, Band, 0, 0, 308, 51, Black);
        contactText = Label(tag, "", 0, 0, 29, Paper);

        BuildDodgeHud();

        refugeMark = Group(dodgeLayer, "King's square");
        Cut(refugeMark, Band, 0, 0, 170, 58, Black, 2);
        Cut(refugeMark, Diamond, -51, 1, 85, 80, Gold);
        Cut(refugeMark, Diamond, -51, 1, 74, 69, Black);
        Cut(refugeMark, Crown, -51, 1, 38, 30, Gold);
        refugeDistance = Label(refugeMark, "", 29, 1, 33, Paper);
        refugeTime = Meter(refugeMark, 0, -31, 149, 7, Gold);
        refugeArrow = Group(refugeMark, "Direction");
        Cut(refugeArrow, Pointer, 0, 0, 32, 52, Black);
        Cut(refugeArrow, Pointer, 0, 0, 24, 39, Gold);
        refugeMark.gameObject.SetActive(false);

        clockSign = Group(null, "Chess clock sign", w: 320, h: 128);
        var board = clockSign.gameObject.AddComponent<Canvas>();
        board.renderMode = RenderMode.WorldSpace;
        var print = Group(clockSign, "Mode", angle: 3);
        Cut(print, Band, 5, -5, 277, 74, Red);
        Cut(print, Band, 0, 0, 280, 74, Black);
        var keyCap = Group(print, "Interact", -102, 2, angle: -5);
        Cut(keyCap, Band, 0, 0, 51, 52, Gold);
        Label(keyCap, "E", 0, 0, 39, Black, true);
        modeName = Label(print, "회피 훈련", 20, 2, 42, Paper);
        Cut(clockSign, Pointer, 0, -69, 36, 57, Gold, -90);
        clockSign.gameObject.SetActive(false);
    }

    void UpdateTraining(TrainingRange range, bool bow, float dash, Camera view)
    {
        bool dodging = range.Dodging;
        if (weaponStrip.gameObject.activeSelf == dodging)
        {
            weaponStrip.gameObject.SetActive(!dodging);
            vital.gameObject.SetActive(!dodging);
            weapon.gameObject.SetActive(!dodging);
            reticle.gameObject.SetActive(!dodging);
            modeName.text = dodging ? "무기 훈련" : "회피 훈련";
        }
        UpdateClockSign(range, view);
        UpdateDodgeHud(range, dash, view);
        if (dodging)
        {
            contactTag.alpha = 0;
            return;
        }

        int hits = range.BowHits + range.SwordHits;
        if (lastArrows != range.Arrows || lastSwings != range.Swings || hits != lastHits)
        {
            bowCount.text = $"{range.BowHits} / {range.Arrows}";
            swordCount.text = $"{range.SwordHits} / {range.Swings}";
            lastArrows = range.Arrows;
            lastSwings = range.Swings;
        }
        bowCount.color = bow ? Gold : Paper;
        swordCount.color = bow ? Paper : Gold;

        if (hits != lastHits)
        {
            lastHits = hits;
            contactText.text = range.PieceName + (range.UpperHit ? " 상단  " : " 하단  ") + range.Distance + "m";
            contactText.color = range.UpperHit ? Gold : Paper;
        }
        contactTag.alpha = Mathf.Clamp01(range.Feedback * 3);
        contactTag.transform.localScale = Vector3.one * (1 + .18f * Mathf.Pow(range.Feedback, 6));
    }

    /// <summary>왕관 칸의 경계까지 남은 거리와 시간을 표시하고, 시야 밖에서는 화면 가장자리로 방향을 안내한다.</summary>
    void UpdateRefuge(DodgeBoard board, Camera view)
    {
        if (refugeMark.gameObject.activeSelf != board.Seeking) refugeMark.gameObject.SetActive(board.Seeking);
        if (!board.Seeking)
        {
            lastMeters = -1;
            return;
        }

        int meters = Mathf.CeilToInt(board.DistanceToSafety);
        if (meters != lastMeters)
        {
            lastMeters = meters;
            refugeDistance.text = meters > 0 ? meters + "m" : board.Marching ? "이동" : "안전";
            refugeDistance.color = meters == 0 ? Gold : Paper;
            refugeArrow.gameObject.SetActive(meters > 0 || board.Marching);
        }
        refugeTime.localScale = new Vector3(board.Remaining, 1, 1);
        Vector2 size = hud.rect.size;
        Vector3 target = meters == 0 && board.Marching ? board.GuidePoint : board.RefugeCenter;
        Vector3 delta = target - view.transform.position;
        delta.y = 0;
        Vector3 local = Quaternion.Euler(0, -view.transform.eulerAngles.y, 0) * delta;
        if (meters == 0)
        {
            refugeMark.anchoredPosition = Vector2.down * (.24f * size.y);
            if (board.Marching) PointToRefuge(new Vector2(local.x, local.z).normalized);
            return;
        }

        Vector3 point = view.WorldToViewportPoint(board.RefugeCenter);
        Vector2 limit = new(size.x * .5f - 152, size.y * .5f - 130);
        Vector2 pos = new((point.x - .5f) * size.x, (point.y - .5f) * size.y + 103);
        Vector2 direction = Vector2.down;
        if (local.z <= 0)
        {
            // 뒤쪽의 칸은 투영하면 좌우가 뒤집히므로 수평 방향을 화면 테두리에 직접 대응시킨다.
            direction = new Vector2(local.x, local.z) / Mathf.Max(Mathf.Abs(local.x), -local.z);
            pos = Vector2.Scale(direction, limit);
        }
        else if (point.z <= 0) pos = Vector2.down * limit.y;
        else if (Mathf.Abs(pos.x) > limit.x) direction = Vector2.right * Mathf.Sign(pos.x);
        else if (pos.y > limit.y) direction = Vector2.up;

        // 왼쪽 아래의 남은 기물과 위쪽 점수판을 피해 방향 표식을 배치한다.
        float bottom = pos.x < 560 - size.x * .5f ? -limit.y + 115 : -limit.y;
        refugeMark.anchoredPosition = new Vector2(Mathf.Clamp(pos.x, -limit.x, limit.x),
            Mathf.Clamp(pos.y, bottom, limit.y - 132));
        PointToRefuge(direction);
    }

    void PointToRefuge(Vector2 direction)
    {
        refugeArrow.anchoredPosition = new Vector2(direction.x * 113, direction.y * 58);
        refugeArrow.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
    }

    void UpdateClockSign(TrainingRange range, Camera view)
    {
        bool visible = range.NearClock && (!range.Dodging || range.Lives > 0);
        if (clockSign.gameObject.activeSelf != visible) clockSign.gameObject.SetActive(visible);
        if (!visible) return;

        Vector3 facing = range.ClockPosition - view.transform.position;
        facing.y = 0;
        float scale = Mathf.Clamp(facing.magnitude * .00125f, .0025f, .024f);
        clockSign.localScale = Vector3.one * scale;
        clockSign.SetPositionAndRotation(range.ClockPosition + Vector3.up * (2.04f + scale * 103),
            Quaternion.LookRotation(facing));
    }
}
