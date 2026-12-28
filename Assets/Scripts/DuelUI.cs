using UnityEngine;
using UnityEngine.UI;
using static PaperCut.Form;
using static Ink;
using static UnityEngine.Mathf;

/// <summary>전투 정보와 기물 위의 표식, 컷신 자막, 일시정지 화면을 표시한다.</summary>
public sealed class DuelUI : MonoBehaviour
{
    struct PawnMark
    {
        public RectTransform root, gauge, fill;
        public GameObject shatter;
        public bool broken;
        public Vector3 brokenAt;
    }

    readonly PawnMark[] pawns = new PawnMark[4];
    readonly PaperCut[] brokenPawns = new PaperCut[Tormentor.PawnGoal];
    readonly PaperCut[] armTicks = new PaperCut[3];
    RectTransform armWarning, armPointer;
    PaperCut armBadge;
    Text armBang;
    RectTransform hud, bossPanel, vital, weapon, life, dodge, enemy, damageTrail, opening, openingTime;
    RectTransform reticle, hitMarker, crown, king, alert, guard, upper, lower, banner, pauseSheet, pauseTitle;
    CanvasGroup hudGroup, pause, cinema, reveal;
    Text hpText, phase, status, shotTitle, shotCaption;
    Image hitTint, injury;
    PaperCut edge, bowIcon, swordIcon;
    CutMenu options;
    Duel.State current;
    int lastHP = -1;
    float hudTime, pauseTime, delayedLife, crownTime;

    public SceneCut Build(CombatAudio sound, int pawnDurability)
    {
        var canvas = Ink.Canvas("In battle");
        hud = Full(canvas, "Combat");
        hudGroup = hud.gameObject.AddComponent<CanvasGroup>();
        hitTint = Full(hud, "Impact").gameObject.AddComponent<Image>();
        hitTint.raycastTarget = false;
        injury = Full(hud, "Wound").gameObject.AddComponent<Image>();
        injury.raycastTarget = false;
        BuildTargets(pawnDurability);
        BuildArmWarning();
        BuildHealth();
        BuildPlayer();
        BuildCinema(canvas);
        BuildPause(canvas, sound);
        return new SceneCut(canvas);
    }

    void BuildHealth()
    {
        bossPanel = Group(hud, "The Tormentor");
        bossPanel.anchorMin = bossPanel.anchorMax = new Vector2(.5f, 1);
        Cut(bossPanel, Torn, 1, 0, 919, 63, Black, .3f);
        Cut(bossPanel, Edge, -292, -28, 360, 12, Red);
        var tag = Group(bossPanel, "Name", -206, 37, 0, 0, 3);
        Cut(tag, Band, 0, -2, 326, 48, Black);
        Cut(tag, Check, 126, 7, 42, 21, Red);
        Label(tag, "체크메이트의 거신병", -21, 2, 25, Paper);
        damageTrail = Meter(bossPanel, 0, 0, 814, 19, Paper);
        enemy = Cut(damageTrail.parent, Band, -407, 0, 814, 19, Red).rectTransform;
        enemy.pivot = new Vector2(0, .5f);
        Panel(bossPanel, 0, 0, 4, 22, Black, -28);
        var crest = Group(bossPanel, "Crest", -420, 17, 0, 0, 6);
        Cut(crest, Diamond, -5, -2, 107, 103, Red);
        Cut(crest, Diamond, 0, 0, 104, 114, Paper);
        Cut(crest, Diamond, 0, 0, 92, 101, Black);
        Cut(crest, Crown, 0, 1, 46, 40, Gold);

        var tracker = Group(bossPanel, "Phase", 315, 37, 0, 0, -2);
        Cut(tracker, Band, 0, 0, 191, 43, Black);
        phase = Label(tracker, "PHASE  I", -37, 2, 25, Paper, true);
        Panel(tracker, 8, 0, 2, 24, Paper, -13);
        for (int i = 0; i < brokenPawns.Length; i++)
            brokenPawns[i] = Cut(tracker, Pawn, 32 + 29 * i, 0, 24, 26, Paper);
        guard = Group(tracker, "Armor", 106, -1);
        Cut(guard, Shield, 0, -1, 39, 43, Black);
        Cut(guard, Shield, 0, 0, 31, 35, Gold);
        Cut(guard, Shield, 0, 0, 22, 26, Black);
        Cut(guard, Crown, 0, 2, 16, 13, Gold);

        opening = Group(bossPanel, "Break", 0, -52, 0, 0, 2);
        edge = Cut(opening, Torn, 0, 0, 314, 49, Gold);
        status = Label(opening, "그로기", 0, 3, 26, Black);
        openingTime = Meter(opening, 0, -27, 266, 7, Gold);
    }

    void BuildPlayer()
    {
        vital = Group(hud, "Life", 0, 0, 0, 0, 4);
        vital.anchorMin = vital.anchorMax = Vector2.zero;
        Cut(vital, Torn, -10, -5, 428, 100, Black);
        Cut(vital, Edge, 32, 31, 312, 31, Red);
        Cut(vital, Check, -145, -31, 94, 28, Red);
        life = Meter(vital, 47, 3, 250, 20, Red);
        dodge = Meter(vital, 21, -19, 211, 8, Gold);
        Cut(vital, Pointer, 142, -20, 16, 14, Paper);
        Cut(vital, Pointer, 155, -20, 16, 14, Paper);
        hpText = Label(vital, "100", -132, 21, 82, Paper, true, 2);
        Shadow(hpText, 3, -5);
        var tag = Group(vital, "HP", -48, 35, 0, 0, -4);
        Cut(tag, Band, 0, 0, 60, 36, Paper);
        Label(tag, "HP", 0, 1, 28, Black, true);

        weapon = Group(hud, "Weapon", 0, 0, 0, 0, -8);
        weapon.anchorMin = weapon.anchorMax = Vector2.right;
        Cut(weapon, Diamond, 7, -6, 139, 137, Red);
        Cut(weapon, Diamond, 0, 0, 137, 144, Paper);
        Cut(weapon, Diamond, 0, 0, 123, 128, Black);
        bowIcon = Cut(weapon, PaperCut.Form.Bow, 0, 0, 78, 78, Gold, -29);
        swordIcon = Cut(weapon, PaperCut.Form.Blade, 0, 1, 80, 80, Paper, -29);

        reticle = Group(hud, "Aim");
        Cut(reticle, Reticle, 0, 0, 27, 27, Black);
        Cut(reticle, Reticle, 0, 0, 23, 23, Paper);
        hitMarker = Group(reticle, "Contact");
        for (int i = 0; i < 4; i++)
        {
            float angle = i * 90 + 45;
            Vector3 p = Quaternion.Euler(0, 0, angle) * Vector3.right * 24;
            Panel(hitMarker, p.x, p.y, 19, 7, Black, angle);
            Panel(hitMarker, p.x, p.y, 16, 4, Gold, angle);
        }
    }

    void BuildTargets(int pawnDurability)
    {
        for (int i = 0; i < pawns.Length; i++)
        {
            ref var mark = ref pawns[i];
            mark.root = Group(hud, "Pawn");
            mark.gauge = Group(mark.root, "Integrity", 0, 0, 0, 0, 4);
            mark.fill = Meter(mark.gauge, 0, 0, 77, 6, Paper);
            for (int bar = 1; bar < pawnDurability; ++bar)
                Panel(mark.gauge, 77f * bar / pawnDurability - 38.5f, 0, 2, 6, Black, -18);
            var shattered = Group(mark.root, "Shattered", 0, 0, 0, 0, 9);
            Cut(shattered, Torn, 0, -2, 157, 51, Black);
            Label(shattered, "BREAK!", 0, 2, 38, Gold, true);
            mark.shatter = shattered.gameObject;
        }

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

        alert = Group(hud, "Rebound", 0, -128, 0, 0, -8);
        Cut(alert, Torn, 0, 1, 185, 61, Black);
        Cut(alert, Band, 0, 0, 146, 54, Red);
        for (int i = -1; i <= 1; i += 2)
            Cut(alert, PaperCut.Form.Pointer, i * 92, -2, 36, 50, Paper, i > 0 ? 180 : 0);
        Label(alert, "!", 0, 2, 56, Paper, true);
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

    /// <summary>공격할 주먹을 따라가며 세 칸을 채우고, 휘두르거나 내려찍기 직전에 표식을 닫는다.</summary>
    void ShowArmWarning(Tormentor boss, Camera view)
    {
        var (point, progress) = boss.ArmCue;
        armWarning.gameObject.SetActive(progress > 0);
        if (progress <= 0) return;

        // 주먹이 카메라 옆을 지나도 화면 좌우가 뒤집히지 않도록 투영할 깊이만 제한한다.
        Vector3 local = view.transform.InverseTransformPoint(point);
        local.z = Max(view.nearClipPlane, local.z);
        Vector2 screen = view.WorldToViewportPoint(view.transform.TransformPoint(local));
        Vector2 fist = Vector2.Scale(hud.rect.size, screen - Middle);
        Vector2 pos = fist + Vector2.up * Lerp(181, 151, progress);
        Vector2 limit = hud.rect.size * .5f - new Vector2(110, 120);
        pos /= Max(1, Max(Abs(pos.x) / limit.x, Abs(pos.y) / limit.y));
        pos.y = Min(pos.y, limit.y - 104 * InverseLerp(630, 520, Abs(pos.x)));
        if (Abs(pos.x) < 96 && Abs(pos.y) < 100) pos.y = 106;
        armWarning.anchoredPosition = pos;
        armPointer.localRotation = Quaternion.Euler(0, 0, Vector2.SignedAngle(Vector2.down, fist - pos));

        float scale = SmoothStep(0, 1, progress / .17f) * SmoothStep(0, 1, (1 - progress) / .08f);
        armWarning.localScale = Vector3.one * scale * (.88f + .26f * progress + .15f * Sin(PI * InverseLerp(.74f, .99f, progress)));
        int lit = FloorToInt(progress * 3.5f);
        for (int i = 0; i < armTicks.Length; i++)
            armTicks[i].color = i < lit ? Gold : new Color(.23f, .18f, .16f);
        bool ready = lit == armTicks.Length;
        armBadge.color = ready ? Gold : Red;
        armBang.color = ready ? Black : Paper;
    }

    void BuildCinema(RectTransform canvas)
    {
        var film = Full(canvas, "Cinema");
        cinema = film.gameObject.AddComponent<CanvasGroup>();
        upper = Panel(film, 0, 0, 0, 85, Black).rectTransform;
        lower = Panel(film, 0, 0, 0, 85, Black).rectTransform;
        upper.anchorMin = Vector2.up;
        upper.anchorMax = Vector2.one;
        upper.pivot = new Vector2(.5f, 1);
        lower.anchorMin = Vector2.zero;
        lower.anchorMax = Vector2.right;
        lower.pivot = new Vector2(.5f, 0);
        banner = Group(film, "Reveal", 0, 0, 0, 0, 5);
        banner.anchorMin = banner.anchorMax = Vector2.zero;
        reveal = banner.gameObject.AddComponent<CanvasGroup>();
        Cut(banner, Torn, 0, 0, 800, 136, Black);
        Cut(banner, Edge, 22, -58, 770, 32, Red);
        Cut(banner, Check, 193, 56, 216, 36, Paper);
        Cut(banner, Band, -132, 55, 335, 48, Red);
        shotTitle = Label(banner, "체크메이트의 거신병", -34, -5, 54, Paper);
        shotCaption = Label(banner, "THE TORMENTOR", -133, 57, 33, Paper, true);
    }

    void BuildPause(Transform canvas, CombatAudio sound)
    {
        var layer = Full(canvas, "Pause");
        pause = layer.gameObject.AddComponent<CanvasGroup>();
        var dim = Full(layer, "Dim").gameObject.AddComponent<Image>();
        dim.color = new Color(.024f, .018f, .04f, .62f);
        dim.raycastTarget = false;
        pauseSheet = Group(layer, "Intermission");
        var stripe = Group(pauseSheet, "Backdrop", -895, 0, 0, 0, -18);
        Panel(stripe, 0, 0, 1600, 3300, Red);
        Panel(stripe, -160, 0, 1794, 3290, Black);
        Panel(stripe, 821, 0, 13, 3280, Paper);
        Cut(stripe, Check, 771, 0, 3180, 48, Black, 90);
        Cut(pauseSheet, Edge, 9, 138, 855, 68, Gold, 4);
        Cut(pauseSheet, Torn, -3, 211, 782, 218, Red, 7);
        pauseTitle = Headline(pauseSheet, "PAUSE", -13, 237, 637, 174, Paper, 8);
        Cut(pauseSheet, Check, -199, 118, 257, 34, Paper, 5);
        options = new CutMenu(Group(pauseSheet, "Options", -77, 8), sound, "계속하기", "다시 도전", "메인으로");
    }

    public void Show(Duel.State state)
    {
        current = state;
        bool film = state is Duel.State.Intro or Duel.State.Phase;
        cinema.gameObject.SetActive(film);
        if (film)
        {
            bool roar = state == Duel.State.Phase;
            shotTitle.text = roar ? "거신병의 포효" : "체크메이트의 거신병";
            shotCaption.text = roar ? "P H A S E   II" : "THE TORMENTOR";
            Cinematic(0, roar);
        }
        if (state == Duel.State.Paused) options.Reset();
        Animate(0, false);
    }

    public void Cinematic(float progress, bool phaseTwo)
    {
        float letterbox = SmoothStep(0, 1, Min(progress, 1 - progress) * 16);
        upper.anchoredPosition = Vector2.up * (1 - letterbox) * 90;
        lower.anchoredPosition = Vector2.down * (1 - letterbox) * 90;
        float start = phaseTwo ? .36f : .54f;
        float end = phaseTwo ? .79f : .94f;
        float show = SmoothStep(0, 1, Min(progress - start, end - progress) * 13);
        reveal.alpha = show;
        banner.anchoredPosition = new Vector2(417 - (1 - show) * 684, 214);
    }

    public int PauseChoice() => options.Read();

    public void Animate(float dt, bool leaving)
    {
        hudTime = MoveTowards(hudTime, current == Duel.State.Fighting && !leaving ? 1 : 0, dt * 4.8f);
        float t = SmoothStep(0, 1, hudTime);
        hud.gameObject.SetActive(hudTime > 0);
        hudGroup.alpha = t;
        bossPanel.anchoredPosition = new Vector2(0, Lerp(56, -92, t));
        vital.anchoredPosition = new Vector2(Lerp(-254, 244, t), 90);
        weapon.anchoredPosition = new Vector2(Lerp(115, -114, t), 111);

        pauseTime = MoveTowards(pauseTime, current == Duel.State.Paused && !leaving ? 1 : 0, dt * 3.6f);
        pause.gameObject.SetActive(pauseTime > 0);
        if (pauseTime <= 0) return;
        float slide = 1 - Pow(1 - pauseTime, 3);
        pause.alpha = slide;
        pauseSheet.anchoredPosition = new Vector2(Lerp(-1510, -538, slide), 0);
        float pop = Ink.Pop(pauseTime);
        pauseTitle.localScale = Vector3.one * pop;
        pauseTitle.localRotation = Quaternion.Euler(0, 0, 8 + (1 - pop) * 19 + 1.3f * Sin(3 * Time.unscaledTime));
        options.Draw(pauseTime);
    }

    /// <summary>조준점을 가리지 않도록 폰 내구도와 노출된 킹의 표식을 배치한다.</summary>
    void TrackTargets(Tormentor boss, Camera view, bool bow, bool exposed)
    {
        Vector2 size = hud.rect.size;
        for (int i = 0; i < pawns.Length; i++)
        {
            ref var mark = ref pawns[i];
            float hp = boss.Integrity(i);
            float flash = boss.PawnFlash(i);
            bool broken = hp <= 0;
            if (broken && !mark.broken) mark.brokenAt = boss.PawnPoint(i);
            mark.broken = broken;
            Vector3 point = broken ? mark.brokenAt + Vector3.up * (1.85f - flash)
                : boss.PawnPoint(i) + Vector3.up * (bow ? 1.84f : .8f);
            var screen = view.WorldToViewportPoint(point);
            bool visible = broken ? flash > 0 : !exposed && (bow ? screen.z > 4 : screen.z < 6);
            visible &= screen.z > 0 && screen.x > .03f && screen.x < .97f && screen.y > .1f && screen.y < .82f;
            mark.root.gameObject.SetActive(visible);
            if (!visible) continue;

            var pos = Vector2.Scale(size, (Vector2)screen - Middle);
            // 정면에서 앞뒤 폰이 겹치거나 조준점과 맞닿으면 표시만 위로 띄운다.
            if (Mathf.Abs(pos.x) < 54 && Mathf.Abs(pos.y) < 56) pos.y = 58;
            for (int j = 0; j < i; j++)
            {
                var other = pawns[j].root;
                if (!other.gameObject.activeSelf) continue;
                var gap = pos - other.anchoredPosition;
                if (Mathf.Abs(gap.x) < 76 && Mathf.Abs(gap.y) < 22) pos.y = other.anchoredPosition.y + 26;
            }
            mark.root.anchoredPosition = pos;
            mark.gauge.gameObject.SetActive(!broken);
            mark.shatter.SetActive(broken);
            if (broken)
            {
                mark.shatter.transform.localScale = Vector3.one * Min(1, flash * 5);
                continue;
            }

            float scale = Mathf.Clamp(18 / screen.z, .68f, 1) + flash * .24f;
            mark.gauge.localScale = Vector3.one * scale;
            mark.fill.localScale = new Vector3(hp, 1, 1);
            mark.fill.GetComponent<PaperCut>().color = Color.Lerp(hp < 1 ? Gold : Paper, Color.white, flash);
        }

        var pointOnKing = view.WorldToViewportPoint(boss.KingPoint);
        bool showKing = exposed && pointOnKing.z > 1 && pointOnKing.x > .03f && pointOnKing.x < .97f && pointOnKing.y > .04f && pointOnKing.y < .73f;
        king.gameObject.SetActive(showKing);
        if (!showKing) return;
        var marker = Vector2.Scale(size, (Vector2)pointOnKing - Middle) + Vector2.up * 86;
        if (Mathf.Abs(marker.x) < 55 && Mathf.Abs(marker.y) < 68) marker.y = 68;
        king.anchoredPosition = marker;
    }

    void ShowCrown(Tormentor boss, Camera view, bool bow)
    {
        var pos = view.WorldToViewportPoint(boss.CrownPoint);
        bool open = bow && boss.CrownOpen && pos.z > 0 && pos.x > .03f && pos.x < .97f && pos.y > .06f;
        crown.gameObject.SetActive(open);
        if (!open)
        {
            crownTime = 0;
            return;
        }

        // 왕관이 위쪽 시야 밖으로 벗어나면 화면 끝에서 방향만 알려 준다.
        crownTime += Time.unscaledDeltaTime;
        bool above = pos.y > .83f;
        pos.y = Min(pos.y, .83f);
        crown.anchoredPosition = Vector2.Scale(hud.rect.size, (Vector2)pos - Middle);
        crown.localScale = Vector3.one * (above ? .63f : 1 + .42f * Exp(-16 * crownTime) + .07f * Sin(15 * crownTime));
    }

    public void UpdateCombat(int hp, Tormentor boss, float dash, float hurt, float hit, bool bow, Camera view)
    {
        if (lastHP < 0) delayedLife = boss.Health;
        if (lastHP != hp)
        {
            lastHP = hp;
            hpText.text = hp.ToString();
            hpText.color = hp <= 30 ? Red : Paper;
            life.localScale = new Vector3(hp / 100f, 1, 1);
        }
        dodge.localScale = new Vector3(dash, 1, 1);
        enemy.localScale = new Vector3(boss.Health, 1, 1);
        delayedLife = MoveTowards(delayedLife, boss.Health, Time.unscaledDeltaTime * .12f);
        damageTrail.localScale = new Vector3(delayedLife, 1, 1);
        guard.gameObject.SetActive(boss.Enraged);
        phase.text = boss.Enraged ? "PHASE  II" : "PHASE  I";
        phase.color = boss.Enraged ? Gold : Paper;
        for (int i = 0; i < brokenPawns.Length; i++) brokenPawns[i].color = i < boss.Broken ? Red : Paper;

        bool exposed = boss.Fallen || boss.Counter;
        float warn = boss.WakeWarning;
        opening.gameObject.SetActive(exposed);
        if (exposed)
        {
            edge.color = warn > 0 ? Red : Gold;
            status.color = warn > 0 ? Paper : Black;
            status.text = warn > 0 ? "반격" : boss.Fallen ? "그로기" : "킹 노출";
            openingTime.localScale = new Vector3(boss.Opening, 1, 1);
        }
        alert.gameObject.SetActive(warn > 0);
        if (warn > 0) alert.localScale = Vector3.one * (.78f + .2f * Abs(Sin(warn * PI * 3)) + .22f * warn);
        bowIcon.gameObject.SetActive(bow);
        swordIcon.gameObject.SetActive(!bow);
        TrackTargets(boss, view, bow, exposed);
        ShowCrown(boss, view, bow);
        ShowArmWarning(boss, view);
        injury.color = new Color(.78f, .03f, .08f, hurt * .09f);
        hitTint.color = new Color(1, .92f, .64f, hit * .055f);
        hitMarker.gameObject.SetActive(hit > .05f);
        hitMarker.localScale = Vector3.one * (.86f + .32f * hit);
    }
}
