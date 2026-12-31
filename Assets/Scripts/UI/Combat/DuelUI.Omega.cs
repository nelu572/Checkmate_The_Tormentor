using UnityEngine;
using UnityEngine.UI;
using static PaperCut.Form;
using static Ink;
using static UnityEngine.Mathf;

/// <summary>오메가 체스트론의 폭탄과 포격, 분리된 두 기체의 체력과 합체 상태를 표시한다.</summary>
public sealed partial class DuelUI
{
    readonly struct UnitBar
    {
        readonly RectTransform fill, trail;
        readonly Text label;

        public UnitBar(Transform parent, string name, float x, Color color)
        {
            var bar = Group(parent, name, x);
            Cut(bar, Torn, 0, 0, 460, 58, Black);
            Cut(bar, Edge, -58, -23, 290, 11, color);
            var tag = Group(bar, "Name", 0, 35, 0, 0, 2);
            Cut(tag, Band, 0, 0, 288, 43, Black);
            Cut(tag, Check, -111, 1, 33, 17, color);
            label = Label(tag, name, 16, 1, 27, Paper, true);
            trail = Meter(bar, 0, 0, 390, 19, Paper);
            fill = Cut(trail.parent, Band, -195, 0, 390, 19, color).rectTransform;
            fill.pivot = trail.pivot;
        }

        public void Show(float health)
        {
            fill.localScale = new Vector3(health, 1, 1);
            float delayed = MoveTowards(trail.localScale.x, health, Time.unscaledDeltaTime * .42f);
            trail.localScale = new Vector3(delayed, 1, 1);
            label.color = health > 0 ? Paper : Color.Lerp(Paper, Black, .46f);
        }
    }

    RectTransform bombPointer, fuse, volleyIcon, crownMeter, crownHit, stunMeter, counterHit;
    RectTransform drillBreak, drillMeter, fusionMarks, pairHealth, alert, dangerTime;
    UnitBar knightBar, drillBar;
    Text crownDamage, counterDamage;
    PaperCut dangerBand, impact;
    PaperCut[] couplings;
    float pushedAt;

    void BuildOmegaHealth()
    {
        fusionMarks = Group(opening, "Couplings");
        couplings = new PaperCut[4];
        for (int i = 0; i < couplings.Length; i++)
        {
            float x = -104 + 28 * i;
            Cut(fusionMarks, Diamond, x, 0, 24, 26, Black);
            couplings[i] = Cut(fusionMarks, Diamond, x, 0, 16, 18, Gold);
        }
        pairHealth = Group(bossPanel, "Phase II");
        knightBar = new UnitBar(pairHealth, "FLYING KNIGHT", -228, Gold);
        drillBar = new UnitBar(pairHealth, "BISHOP DRILL", 228, Red);
        Cut(pairHealth, Band, 0, 35, 144, 43, Black, -2);
        Label(pairHealth, "PHASE  II", 0, 36, 24, Gold, true, -2);
        Cut(pairHealth, Diamond, 0, 0, 45, 47, Paper);
        Cut(pairHealth, Diamond, 0, 0, 37, 40, Black);
        Cut(pairHealth, Crown, 0, 1, 22, 19, Gold);
        pairHealth.gameObject.SetActive(false);

        counterHit = Group(bossPanel, "Bomb counter", 299, -53, 0, 0, 3);
        Cut(counterHit, Torn, 0, 0, 162, 60, Black);
        Cut(counterHit, Flash, -36, -2, 54, 52, Red, 17);
        BombIcon(counterHit, -37, -3);
        counterDamage = Label(counterHit, "", 23, 2, 37, Paper, true);
        counterHit.gameObject.SetActive(false);
    }

    void BuildOmegaMarks()
    {
        drillBreak = Group(hud, "Drill opening", 0, 0, 0, 0, 3);
        Cut(drillBreak, Torn, 0, 0, 140, 45, Black);
        Cut(drillBreak, Crown, -39, 2, 26, 22, Red);
        Label(drillBreak, "그로기", 12, 3, 21, Paper);
        drillMeter = Meter(drillBreak, 0, -15, 106, 7, Red);
        drillBreak.gameObject.SetActive(false);

        crownMeter = Meter(crown, 0, 80, 82, 7, Gold);
        crownHit = Group(bossPanel, "Knight stagger", -288, -57, 0, 0, -3);
        Cut(crownHit, Torn, 0, 0, 161, 62, Black);
        Cut(crownHit, Crown, -35, 2, 41, 32, Gold, -13);
        Cut(crownHit, Flash, -53, 24, 20, 20, Paper);
        Cut(crownHit, Flash, -27, 23, 15, 15, Gold);
        crownDamage = Label(crownHit, "", 21, 3, 36, Gold);
        stunMeter = Meter(crownHit, 0, -24, 118, 6, Paper);
        crownHit.gameObject.SetActive(false);

        bombPointer = Group(hud, "Bomb");
        Cut(bombPointer, Pointer, 0, 0, 45, 51, Black);
        Cut(bombPointer, Pointer, 0, 0, 31, 35, Gold);

        alert = Group(hud, "Danger", 0, -112, 0, 0, -3);
        dangerBand = Cut(alert, Torn, 0, 0, 174, 63, Black);
        impact = Cut(alert, Flash, 0, 5, 47, 44, Gold);
        fuse = BombIcon(alert, -3, 2);
        volleyIcon = Group(alert, "Rook", 0, 5);
        for (int i = -1; i <= 1; i++)
            Panel(volleyIcon, i * 13, 15, 8, 8, Gold);
        Panel(volleyIcon, 0, 8, 34, 7, Gold);
        Panel(volleyIcon, 0, -2, 18, 14, Gold);
        Panel(volleyIcon, 0, -10, 26, 5, Gold);
        Panel(volleyIcon, 0, -15, 36, 6, Gold);
        dangerTime = Meter(alert, 0, -22, 140, 12, Gold);
    }

    static RectTransform BombIcon(Transform parent, float x, float y)
    {
        var icon = Group(parent, "Fuse", x, y);
        Cut(icon, Reticle, 0, 0, 32, 32, Gold);
        Cut(icon, Band, 12, 13, 13, 7, Gold, 49);
        Cut(icon, Flash, 20, 20, 20, 20, Paper);
        return icon;
    }

    void UpdateOmega(OmegaChesstron omega, Camera view, bool bow)
    {
        bool paired = omega.Enraged;
        if (pairHealth.gameObject.activeSelf != paired)
        {
            singleHealth.gameObject.SetActive(!paired);
            pairHealth.gameObject.SetActive(paired);
            for (int i = 0; i < marks.Length; i++)
                marks[i].SetDurability(paired ? omega.PartDurability(i) : omega.PawnDurability);
        }
        if (paired)
        {
            knightBar.Show(omega.KnightHealth);
            drillBar.Show(omega.DrillHealth);
        }
        else ShowPawnTracker(omega.Broken, omega.Braced);

        string transition = omega.Transition;
        ShowFusion(omega, transition);
        ShowBombCounter(omega);
        ShowOmegaWarning(omega, view);

        if (transition != null || omega.WakeWarning > 0)
        {
            foreach (var mark in marks) mark.root.gameObject.SetActive(false);
            king.gameObject.SetActive(false);
        }
        else if (paired) TrackPair(omega, view);
        else TrackPawns(omega, view, bow, bow && !omega.Braced);

        if (paired && omega.KnightHealth <= 0)
        {
            crown.gameObject.SetActive(false);
            crownHit.gameObject.SetActive(false);
        }
        else
        {
            bool open = ShowCrown(omega, view, bow || paired);
            ShowCrownHit(omega, open);
        }

        if (paired)
        {
            ShowDrillOpening(omega, view);
            ShowArmWarning(omega, view, .72f);
        }
    }

    void ShowFusion(OmegaChesstron omega, string transition)
    {
        bool fused = omega.ShowBreakGauge;
        fusionMarks.gameObject.SetActive(fused);
        status.rectTransform.anchoredPosition = new Vector2(fused ? 51 : 0, 3);
        if (transition == null && !fused)
        {
            ShowCrownOpening(omega);
            return;
        }

        opening.gameObject.SetActive(true);
        edge.color = fused ? Color.Lerp(Gold, Paper, omega.BreakFlash) : Gold;
        status.color = Black;
        status.text = transition ?? "합체";
        openingTime.localScale = fused ? new Vector3(omega.BreakProgress, 1, 1) : Vector3.zero;
        if (fused)
        {
            for (int i = 0; i < couplings.Length; i++)
                couplings[i].color = omega.BreakProgress * 4 >= i + 1 ? Red : edge.color;
        }
    }

    void TrackPair(OmegaChesstron pair, Camera view)
    {
        for (int i = 0; i < marks.Length; i++)
        {
            if (!pair.PartVisible(i))
            {
                marks[i].root.gameObject.SetActive(false);
                marks[i].broken = false;
                continue;
            }

            float hp = pair.PartIntegrity(i);
            float flash = pair.PartFlash(i);
            Vector3 point = pair.PartPoint(i);
            if (hp <= 0) ShowBreak(i, view, point, flash, true);
            else ShowIntegrityMark(i, view.WorldToViewportPoint(point), true, hp, flash, i < 2 ? Gold : Red, true);
        }
        king.gameObject.SetActive(false);
    }

    void ShowCrownHit(OmegaChesstron omega, bool open)
    {
        if (open) crownMeter.localScale = new Vector3(omega.CrownTime, 1, 1);

        bool blocked = omega.ShotBlocked && !omega.Fallen;
        bool stunned = omega.CrownStun > 0 && omega.CrownDamage > 0;
        crownHit.gameObject.SetActive(blocked || stunned);
        if (blocked || stunned)
        {
            crownDamage.fontSize = blocked ? 24 : 36;
            crownDamage.text = blocked ? "포격 -1" : $"-{omega.CrownDamage}";
            stunMeter.parent.gameObject.SetActive(!blocked);
            float t = blocked ? 1 : Clamp01(omega.CrownStun / omega.CrownStunDuration);
            crownHit.localScale = Vector3.one * (.82f * SmoothStep(0, 1, t * 6));
            stunMeter.localScale = new Vector3(t, 1, 1);
        }
    }

    /// <summary>두 기체의 약점이 겹치면 지상 기체의 남은 시간만 왕관 아래쪽으로 옮긴다.</summary>
    void ShowDrillOpening(OmegaChesstron omega, Camera view)
    {
        if (!omega.DrillExposed)
        {
            drillBreak.gameObject.SetActive(false);
            return;
        }

        var screen = view.WorldToViewportPoint(omega.DrillPoint);
        bool visible = screen.z > 0 && screen.x > .04f && screen.x < .96f && screen.y > .06f && screen.y < .87f;
        drillBreak.gameObject.SetActive(visible);
        if (!visible) return;

        Vector2 center = Vector2.Scale(hud.rect.size, (Vector2)screen - Middle);
        var pos = center + Vector2.up * 81;
        var gap = pos - crown.anchoredPosition;
        if (pos.y > hud.rect.height * .3f || crown.gameObject.activeSelf &&
            Abs(gap.x) < 136 && gap.y > -42 && gap.y < 116)
            pos = center - Vector2.up * 74;
        if (Abs(pos.x) < 92 && Abs(pos.y) < 56) pos.y = pos.y < 0 ? -56 : 56;
        drillBreak.anchoredPosition = pos;
        drillMeter.localScale = new Vector3(omega.DrillOpening, 1, 1);
    }

    /// <summary>되돌린 폭탄이 보스에게 입힌 피해를 그로기 표시 오른쪽에 잠시 띄운다.</summary>
    void ShowBombCounter(OmegaChesstron omega)
    {
        float t = omega.CounterFlash;
        if (t <= 0 && !counterHit.gameObject.activeSelf) return;
        float strike = SmoothStep(0, 1, InverseLerp(.63f, .96f, t));
        enemy.color = Color.Lerp(Red, Gold, omega.CounterDamage > 0 ? strike : 0);

        if (t > 0 && !counterHit.gameObject.activeSelf)
        {
            counterDamage.fontSize = omega.CounterDamage > 0 ? 37 : 25;
            counterDamage.text = omega.CounterDamage > 0 ? $"-{omega.CounterDamage}" : $"{omega.CounterGuns} HIT";
        }
        counterHit.gameObject.SetActive(t > 0);
        counterHit.localScale = Vector3.one * (.82f * SmoothStep(0, 1, t * 6));
    }

    /// <summary>폭탄의 방향과 남은 시간, 저공 전열 및 2페이즈 공격의 예고를 표시한다.</summary>
    void ShowOmegaWarning(OmegaChesstron omega, Camera view)
    {
        var bomb = omega.Bomb;
        Vector2 size = hud.rect.size;
        float seconds = omega.DangerSeconds;
        float duration = 1.6f;
        bombPointer.gameObject.SetActive(bomb.Active);
        if (!bomb.Active) pushedAt = 0;
        if (bomb.Active)
        {
            // 폭탄이 시야 아래로 굴러가도 화면 가장자리에서 방향을 가리킨다.
            Vector2 target = Project(view, bomb.Center);
            Vector2 pos = target + Vector2.left * 63;
            if (Abs(pos.x) < 58 && Abs(pos.y) <= 55) pos.x = -58;
            if (Abs(pos.x) < 135 && pos.y < -55 && pos.y > -158) pos.x = -135;
            pos.x = Clamp(pos.x, -size.x * .46f, size.x * .46f);
            pos.y = Clamp(pos.y, -size.y * .42f, size.y * .32f);
            bombPointer.anchoredPosition = pos;
            bombPointer.localRotation = Quaternion.Euler(0, 0, Vector2.SignedAngle(Vector2.right, target - pos));
            seconds = bomb.Remaining;
            duration = OmegaBomb.FuseTime;
            if (bomb.Pushed && pushedAt == 0) pushedAt = seconds;
            fuse.localScale = Vector3.one * (bomb.Pushed ? 1 + .35f * Exp(-10 * (pushedAt - seconds)) : 1);
        }

        bool center = omega.Enraged || omega.LowVolley || omega.WakeWarning > 0;
        bool show = seconds > 0 && (bomb.Active || center);
        alert.gameObject.SetActive(show);
        if (!show) return;
        alert.anchorMin = alert.anchorMax = center ? Middle : Vector2.zero;
        alert.anchoredPosition = center ? Vector2.down * 112 : vital.anchoredPosition + new Vector2(-105, 101);
        impact.gameObject.SetActive(!bomb.Active && !omega.LowVolley);
        volleyIcon.gameObject.SetActive(omega.LowVolley);
        fuse.gameObject.SetActive(bomb.Active);
        dangerTime.localScale = new Vector3(Clamp01(seconds / duration), 1, 1);
        float urgent = SmoothStep(0, 1, 1 - seconds / .5f);
        dangerBand.color = Color.Lerp(Black, Red, urgent);
        alert.localScale = Vector3.one * (omega.Enraged ? .95f + urgent * (.15f + .06f * Cos(seconds * PI * 8)) : .78f);
    }
}
