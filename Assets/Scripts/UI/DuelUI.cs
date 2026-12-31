using UnityEngine;
using UnityEngine.UI;
using static PaperCut.Form;
using static Ink;
using static UnityEngine.Mathf;

/// <summary>전투 정보와 기물 위의 표식, 컷신 자막, 일시정지 화면을 표시한다.</summary>
public sealed class DuelUI : MonoBehaviour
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

    RectTransform waistBar, waistFill;
    readonly TargetMark[] marks = new TargetMark[4];
    readonly PaperCut[] brokenPawns = new PaperCut[Tormentor.PawnGoal];
    readonly PaperCut[] armTicks = new PaperCut[3];
    RectTransform bombPointer, fuse, rook, crownMeter, crownHit, stunMeter, counterHit;
    RectTransform drillBreak, drillMeter;
    Text crownDamage, counterDamage;
    PaperCut dangerBand, impact, enemy;
    float pushedAt;
    RectTransform armWarning, armPointer, dangerTime, lifeTrail;
    PaperCut armBadge;
    Text armBang;
    RectTransform hud, bossPanel, vital, weapon, life, dodge, damageTrail, opening, openingTime;
    RectTransform fusionMarks;
    PaperCut[] couplings;
    RectTransform singleHealth, pairHealth;
    UnitBar knightBar, drillBar;
    RectTransform reticle, hitMarker, crown, king, alert, guard, upper, lower, banner, skipTag, pauseSheet, pauseTitle;
    CanvasGroup hudGroup, pause, cinema, reveal, skipGroup;
    Text hpText, phase, status, shotTitle, shotCaption, hpLoss;
    Image hitTint, injury;
    PaperCut edge, bowIcon, swordIcon;
    CutMenu options;
    Duel.State current;
    int lastHP = -1;
    float hudTime, pauseTime, delayedLife, crownTime, lossTime;

    public SceneCut Build(CombatAudio sound, int pawnDurability)
    {
        var canvas = Ink.Canvas("In battle");
        hud = Full(canvas, "Combat");
        hudGroup = hud.gameObject.AddComponent<CanvasGroup>();
        hitTint = Full(hud, "Impact").gameObject.AddComponent<Image>();
        hitTint.raycastTarget = false;
        injury = Full(hud, "Wound").gameObject.AddComponent<Image>();
        injury.raycastTarget = false;
        if (SceneCut.Rook) BuildRookTargets();
        else BuildTargets(pawnDurability);
        BuildArmWarning();
        BuildHealth();
        BuildPlayer();
        if (SceneCut.Omega) BuildOmegaMarks();
        BuildCinema(canvas);
        BuildPause(canvas, sound);
        return new SceneCut(canvas);
    }

    void BuildHealth()
    {
        bossPanel = Group(hud, SceneCut.Rook ? "Big Rook" : SceneCut.Omega ? "Omega Chesstron" : "The Tormentor");
        bossPanel.anchorMin = bossPanel.anchorMax = new Vector2(.5f, 1);
        singleHealth = SceneCut.Omega ? Group(bossPanel, "Combined") : bossPanel;
        Cut(singleHealth, Torn, 1, 0, 919, 63, Black, .3f);
        Cut(singleHealth, Edge, -292, -28, 360, 12, Red);
        var tag = Group(singleHealth, "Name", -206, 37, 0, 0, 3);
        Cut(tag, Band, 0, -2, 326, 48, Black);
        Cut(tag, Check, 126, 7, 42, 21, Red);
        Label(tag, BossName(SceneCut.Boss), -21, 2, 25, Paper);
        damageTrail = Meter(singleHealth, 0, 0, 814, 19, Paper);
        enemy = Cut(damageTrail.parent, Band, -407, 0, 814, 19, Red);
        enemy.rectTransform.pivot = new Vector2(0, .5f);
        Panel(singleHealth, 0, 0, 4, 22, Black, -28);
        var crest = Group(singleHealth, "Crest", -420, 17, 0, 0, 6);
        Cut(crest, Diamond, -5, -2, 107, 103, Red);
        Cut(crest, Diamond, 0, 0, 104, 114, Paper);
        Cut(crest, Diamond, 0, 0, 92, 101, Black);
        Cut(crest, Crown, 0, 1, 46, 40, Gold);

        var tracker = Group(singleHealth, "Phase", 315, 37, 0, 0, -2);
        Cut(tracker, Band, 0, 0, 191, 43, Black);
        phase = Label(tracker, "PHASE  I", SceneCut.Rook ? 0 : -37, 2, 25, Paper, true);
        if (!SceneCut.Rook)
        {
            Panel(tracker, 8, 0, 2, 24, Paper, -13);
            for (int i = 0; i < brokenPawns.Length; i++)
                brokenPawns[i] = Cut(tracker, Pawn, 32 + 29 * i, 0, 24, 26, Paper);
            guard = Group(tracker, "Armor", 106, -1);
            Cut(guard, Shield, 0, -1, 39, 43, Black);
            Cut(guard, Shield, 0, 0, 31, 35, Gold);
            Cut(guard, Shield, 0, 0, 22, 26, Black);
            Cut(guard, Crown, 0, 2, 16, 13, Gold);
        }

        opening = Group(bossPanel, "Break", 0, -52, 0, 0, 2);
        edge = Cut(opening, Torn, 0, 0, 314, 49, Gold);
        status = Label(opening, "그로기", 0, 3, 26, Black);
        openingTime = Meter(opening, 0, -27, 266, 7, Gold);

        if (SceneCut.Omega)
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

    void BuildPlayer()
    {
        vital = Group(hud, "Life", 0, 0, 0, 0, 4);
        vital.anchorMin = vital.anchorMax = Vector2.zero;
        Cut(vital, Torn, -10, -5, 428, 100, Black);
        Cut(vital, Edge, 32, 31, 312, 31, Red);
        Cut(vital, Check, -145, -31, 94, 28, Red);
        life = Meter(vital, 47, 3, 250, 20, Red);
        lifeTrail = Cut(life.parent, Band, -125, 0, 250, 20, Paper).rectTransform;
        lifeTrail.pivot = life.pivot;
        life.SetAsLastSibling();
        hpLoss = Label(vital, "-0 HP", 116, 64, 36, Paper, true, -4);
        var outline = hpLoss.gameObject.AddComponent<Outline>();
        outline.effectColor = Black;
        outline.effectDistance = new Vector2(3, -3);
        hpLoss.gameObject.SetActive(false);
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

    void BuildRookTargets()
    {
        int hits = BigRook.WaistHits;
        (waistBar, waistFill) = BuildIntegrity(hud, hits, Max(124, hits * 13), 9);
        waistBar.gameObject.SetActive(false);

        BuildMarks("Leg", BigRook.LegHits, 90, 8);
    }

    void BuildMarks(string name, int durability, float width, float height)
    {
        for (int i = 0; i < marks.Length; i++)
        {
            ref var mark = ref marks[i];
            mark.root = Group(hud, name);
            if (SceneCut.Omega)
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

    void BuildTargets(int pawnDurability)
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

        if (SceneCut.Omega) return;

        alert = Group(hud, "Rebound", 0, -128, 0, 0, -8);
        Cut(alert, Torn, 0, 1, 185, 61, Black);
        Cut(alert, Band, 0, 0, 146, 54, Red);
        for (int i = -1; i <= 1; i += 2)
            Cut(alert, PaperCut.Form.Pointer, i * 92, -2, 36, 50, Paper, i > 0 ? 180 : 0);
        Label(alert, "!", 0, 2, 56, Paper, true);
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
        rook = Group(alert, "Rook", 0, 5);
        for (int i = -1; i <= 1; i++)
            Panel(rook, i * 13, 15, 8, 8, Gold);
        Panel(rook, 0, 8, 34, 7, Gold);
        Panel(rook, 0, -2, 18, 14, Gold);
        Panel(rook, 0, -10, 26, 5, Gold);
        Panel(rook, 0, -15, 36, 6, Gold);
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

    /// <summary>공격하는 부위를 따라가며 세 칸을 채우고 공격 직전에 표식을 닫는다.</summary>
    void ShowArmWarning(ICrownBoss boss, Camera view)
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

        ChargeWarning(progress, boss is OmegaChesstron ? .72f : 1);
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

        skipTag = Group(film, "Skip");
        skipTag.anchorMin = skipTag.anchorMax = new Vector2(.5f, 0);
        skipGroup = skipTag.gameObject.AddComponent<CanvasGroup>();
        Cut(skipTag, Edge, -15, -27, 239, 14, Red, 1);
        Cut(skipTag, Band, -6, -1, 211, 54, Black);
        Cut(skipTag, Band, -76, 2, 63, 59, Red, -4);
        Label(skipTag, "F", -76, 2, 39, Paper, true, -4);
        Label(skipTag, "스킵", 1, 0, 30, Paper);
        Cut(skipTag, Pointer, 52, 0, 18, 23, Paper);
        Cut(skipTag, Pointer, 67, 0, 18, 23, Paper);

        banner = Group(film, "Reveal", 0, 0, 0, 0, 5);
        banner.anchorMin = banner.anchorMax = Vector2.zero;
        reveal = banner.gameObject.AddComponent<CanvasGroup>();
        Cut(banner, Torn, 0, 0, 800, 136, Black);
        Cut(banner, Edge, 22, -58, 770, 32, Red);
        Cut(banner, Check, 193, 56, 216, 36, Paper);
        Cut(banner, Band, -132, 55, 335, 48, Red);
        shotTitle = Label(banner, BossName(SceneCut.Boss), -34, -5, 54, Paper);
        shotCaption = Label(banner, "P H A S E   I", -133, 57, 33, Paper, true);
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
            bool phaseTwo = state == Duel.State.Phase;
            if (phaseTwo)
            {
                if (SceneCut.Omega) hudTime = 0;
                else if (!SceneCut.Rook) shotTitle.text = "거신병의 포효";
                shotCaption.text = "P H A S E   II";
            }
            Cinematic(0, phaseTwo);
        }
        if (state == Duel.State.Paused) options.Reset();
        Animate(0, false);
    }

    public void Cinematic(float progress, bool phaseTwo)
    {
        float letterbox = SmoothStep(0, 1, Min(progress, 1 - progress) * 16);
        upper.anchoredPosition = Vector2.up * (1 - letterbox) * 90;
        lower.anchoredPosition = Vector2.down * (1 - letterbox) * 90;

        // 긴 분리 연출에서도 스킵 안내는 짧게 들어왔다가 빠진다.
        bool split = phaseTwo && SceneCut.Omega;
        float slide = split ? .03f : .07f;
        float enter = InverseLerp(slide, 2 * slide, progress);
        float exit = SmoothStep(0, 1, InverseLerp(1 - slide, 1, progress));
        skipGroup.alpha = SmoothStep(0, 1, enter * 3) * (1 - exit);

        // 컷신 진행도에 맞춰 흔들면 일시정지 후에도 같은 자세에서 이어진다.
        float sway = progress * (split ? 9f : 3.5f) * 2 * PI;
        float weight = SmoothStep(0, 1, enter) * (1 - exit);
        float x = 6 + (Ink.Pop(enter) - 1 + exit) * 92;
        skipTag.anchoredPosition = new Vector2(x, 152 + 2.5f * weight * Cos(sway));
        skipTag.localRotation = Quaternion.Euler(0, 0, 5 + 2.6f * weight * Sin(sway));

        float start = phaseTwo ? .36f : .54f;
        float end = phaseTwo ? .79f : .94f;
        // 두 기체가 분리된 뒤에 자막을 띄운다.
        if (split)
        {
            start = .68f;
            end = .93f;
        }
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

    /// <summary>조준점을 비워 두고 각 기물이나 분리된 기체의 약점에 내구도를 표시한다.</summary>
    void TrackTargets(ICrownBoss boss, Camera view, bool bow, bool exposed, OmegaChesstron pair)
    {
        Vector2 size = hud.rect.size;
        for (int i = 0; i < marks.Length; i++)
        {
            ref var mark = ref marks[i];
            if (pair != null && !pair.PartVisible(i))
            {
                mark.root.gameObject.SetActive(false);
                mark.broken = false;
                continue;
            }

            float hp = pair != null ? pair.PartIntegrity(i) : boss.Integrity(i);
            float flash = pair != null ? pair.PartFlash(i) : boss.PawnFlash(i);
            bool broken = hp <= 0;
            Vector3 point = pair != null ? pair.PartPoint(i) : boss.PawnPoint(i);
            if (broken)
            {
                ShowBreak(i, view, point, flash, pair != null);
                continue;
            }
            mark.broken = false;
            if (pair == null) point += Vector3.up * (bow ? 1.84f : .8f);
            var screen = view.WorldToViewportPoint(point);
            bool visible = pair != null || !exposed &&
                (bow ? screen.z > 4 && boss is not OmegaChesstron { Braced: true }
                     : boss is not OmegaChesstron && screen.z < 6);
            visible &= screen.z > 0 && screen.x > .03f && screen.x < .97f && screen.y > .1f && screen.y < .82f;
            mark.root.gameObject.SetActive(visible);
            if (!visible) continue;

            var pos = Vector2.Scale(size, (Vector2)screen - Middle);
            if (pair != null)
                pos.y = Min(pos.y + Clamp(980 / screen.z, 34, 88), size.y * .31f);
            PlaceTarget(i, pos, pair != null);
            mark.gauge.gameObject.SetActive(true);
            mark.shatter.SetActive(false);
            Color tint = pair != null ? (i < 2 ? Gold : Red) : (hp < 1 ? Gold : Paper);
            UpdateIntegrity(mark.gauge, mark.fill, screen.z, hp, tint, flash);
        }

        if (pair != null)
        {
            king.gameObject.SetActive(false);
            return;
        }
        var pointOnKing = view.WorldToViewportPoint(boss.KingPoint);
        bool showKing = exposed && pointOnKing.z > 1 && pointOnKing.x > .03f && pointOnKing.x < .97f && pointOnKing.y > .04f && pointOnKing.y < .73f;
        king.gameObject.SetActive(showKing);
        if (!showKing) return;
        var marker = Vector2.Scale(size, (Vector2)pointOnKing - Middle) + Vector2.up * 86;
        if (Mathf.Abs(marker.x) < 55 && Mathf.Abs(marker.y) < 68) marker.y = 68;
        king.anchoredPosition = marker;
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

    void ShowCrown(ICrownBoss boss, Camera view, bool bow)
    {
        var pos = view.WorldToViewportPoint(boss.CrownPoint);
        bool open = (bow || boss is OmegaChesstron { Enraged: true }) && boss.CrownOpen &&
            pos.z > 0 && pos.x > .03f && pos.x < .97f && pos.y > .06f;
        if (boss is OmegaChesstron omega)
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
        crown.gameObject.SetActive(open);
        if (!open)
        {
            crownTime = 0;
            return;
        }

        // 왕관이 위쪽 시야 밖으로 벗어나면 화면 끝에서 방향만 알려 준다.
        crownTime += Time.unscaledDeltaTime;
        float limit = SceneCut.Omega ? .765f : .83f;
        bool above = pos.y > limit;
        pos.y = Min(pos.y, limit);
        crown.anchoredPosition = Vector2.Scale(hud.rect.size, (Vector2)pos - Middle);
        float scale = SceneCut.Omega ? 1 : 1 + .42f * Exp(-16 * crownTime) + .07f * Sin(15 * crownTime);
        crown.localScale = Vector3.one * (above ? .63f : scale);
    }

    /// <summary>카메라 뒤로 넘어간 표식도 좌우가 뒤집히지 않게 화면 좌표로 옮긴다.</summary>
    Vector2 Project(Camera view, Vector3 point)
    {
        Vector3 local = view.transform.InverseTransformPoint(point);
        local.z = Max(view.nearClipPlane, local.z);
        Vector2 screen = view.WorldToViewportPoint(view.transform.TransformPoint(local));
        return Vector2.Scale(hud.rect.size, screen - Middle);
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
        rook.gameObject.SetActive(omega.LowVolley);
        fuse.gameObject.SetActive(bomb.Active);
        dangerTime.localScale = new Vector3(Clamp01(seconds / duration), 1, 1);
        float urgent = SmoothStep(0, 1, 1 - seconds / .5f);
        dangerBand.color = Color.Lerp(Black, Red, urgent);
        alert.localScale = Vector3.one * (omega.Enraged ? .95f + urgent * (.15f + .06f * Cos(seconds * PI * 8)) : .78f);
    }

    /// <summary>실제로 잃은 체력을 체력 바 옆에 띄우고 손실 구간을 잠시 남긴다.</summary>
    void ShowPlayerDamage(int hp)
    {
        if (lastHP < 0) lifeTrail.localScale = new Vector3(hp / 100f, 1, 1);
        if (hp < lastHP)
        {
            lossTime = .62f;
            hpLoss.text = $"-{lastHP - hp} HP";
        }
        else lossTime = Max(0, lossTime - Time.unscaledDeltaTime);

        if (lossTime < .42f)
        {
            float fill = MoveTowards(lifeTrail.localScale.x, hp / 100f, Time.unscaledDeltaTime * .7f);
            lifeTrail.localScale = new Vector3(fill, 1, 1);
        }
        hpLoss.gameObject.SetActive(lossTime > 0);
        if (lossTime <= 0) return;
        hpLoss.color = Color.Lerp(Color.clear, Paper, SmoothStep(0, 1, lossTime / .17f));
    }

    void UpdateHud(int hp, float health, bool phaseTwo, float dash, float hurt, float hit, bool bow, bool paired = false)
    {
        if (lastHP < 0) delayedLife = health;
        ShowPlayerDamage(hp);
        if (lastHP != hp)
        {
            lastHP = hp;
            hpText.text = hp.ToString();
            hpText.color = hp <= 30 ? Red : Paper;
            life.localScale = new Vector3(hp / 100f, 1, 1);
        }
        dodge.localScale = new Vector3(dash, 1, 1);
        if (!paired)
        {
            enemy.rectTransform.localScale = new Vector3(health, 1, 1);
            delayedLife = MoveTowards(delayedLife, health, Time.unscaledDeltaTime * .12f);
            damageTrail.localScale = new Vector3(delayedLife, 1, 1);
            phase.text = phaseTwo ? "PHASE  II" : "PHASE  I";
            phase.color = phaseTwo ? Gold : Paper;
        }
        bowIcon.gameObject.SetActive(bow);
        swordIcon.gameObject.SetActive(!bow);
        injury.color = new Color(.78f, .03f, .08f, hurt * .09f);
        hitTint.color = new Color(1, .92f, .64f, hit * .055f);
        hitMarker.gameObject.SetActive(hit > .05f);
        hitMarker.localScale = Vector3.one * (.86f + .32f * hit);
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

    public void UpdateRook(int hp, BigRook boss, float dash, float hurt, float hit, bool bow, Camera view)
    {
        UpdateHud(hp, boss.Health, boss.Enraged, dash, hurt, hit, bow);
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

    public void UpdateCombat(int hp, ICrownBoss boss, float dash, float hurt, float hit, bool bow, Camera view)
    {
        var omega = boss as OmegaChesstron;
        bool paired = omega is { Enraged: true };
        UpdateHud(hp, boss.Health, boss.Enraged, dash, hurt, hit, bow, paired);
        if (omega != null && pairHealth.gameObject.activeSelf != paired)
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
        else
        {
            guard.gameObject.SetActive(omega != null ? omega.Braced : boss.Enraged);
            for (int i = 0; i < brokenPawns.Length; i++) brokenPawns[i].color = i < boss.Broken ? Red : Paper;
        }
        var transition = omega?.Transition;
        bool fused = omega is { ShowBreakGauge: true };
        if (fusionMarks)
        {
            fusionMarks.gameObject.SetActive(fused);
            status.rectTransform.anchoredPosition = new Vector2(fused ? 51 : 0, 3);
        }

        bool exposed = boss.Fallen || boss.Counter;
        float warn = boss.WakeWarning;
        if (transition != null || fused)
        {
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
        else
            ShowOpening(exposed || warn > 0, warn > 0 ? "반격" : boss.Fallen ? "그로기" : "킹 노출", boss.Opening, warn > 0);

        if (omega != null)
        {
            ShowBombCounter(omega);
            ShowOmegaWarning(omega, view);
        }
        else
        {
            alert.gameObject.SetActive(warn > 0);
            if (warn > 0) alert.localScale = Vector3.one * (.78f + .2f * Abs(Sin(warn * PI * 3)) + .22f * warn);
        }
        if (transition == null && !(omega != null && warn > 0)) TrackTargets(boss, view, bow, exposed, paired ? omega : null);
        else
        {
            foreach (var mark in marks) mark.root.gameObject.SetActive(false);
            king.gameObject.SetActive(false);
        }
        if (paired && omega.KnightHealth <= 0)
        {
            crown.gameObject.SetActive(false);
            crownHit.gameObject.SetActive(false);
        }
        else ShowCrown(boss, view, bow);
        if (paired) ShowDrillOpening(omega, view);
        if (omega == null || omega.Enraged) ShowArmWarning(boss, view);
    }
}
