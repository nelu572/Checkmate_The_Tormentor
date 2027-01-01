using UnityEngine;
using UnityEngine.UI;
using static PaperCut.Form;
using static Ink;
using static UnityEngine.Mathf;

/// <summary>보스와 플레이어의 공통 전투 정보, 컷신 자막, 일시정지 화면을 표시한다.</summary>
public sealed partial class DuelUI : MonoBehaviour
{
    public enum PauseAction { None = -1, Resume, Settings, Retry, Main }

    RectTransform hud, bossPanel, singleHealth, damageTrail, vital, weapon, life, lifeTrail, dodge;
    RectTransform reticle, hitMarker, upper, lower, banner, skipTag, pauseSheet, pauseTitle;
    CanvasGroup hudGroup, pause, cinema, reveal, skipGroup;
    Text hpText, phase, shotTitle, shotCaption, hpLoss;
    Image hitTint, injury;
    PaperCut enemy, bowIcon, swordIcon;
    CutMenu options;
    SettingsScreen settings;
    Duel.State current;
    int lastHP = -1;
    float hudTime, pauseTime, delayedLife, lossTime;
    bool splitPhase;
    string phaseTitle;

    public SceneCut Build(CombatAudio sound, IDuelBoss boss)
    {
        string bossName = boss is TrainingRange ? "훈련장" : BossCatalog.Get(SceneCut.Boss).DisplayName;
        phaseTitle = boss is Tormentor ? "거신병의 포효" : bossName;
        splitPhase = boss is OmegaChesstron;

        var canvas = Ink.Canvas("In battle");
        hud = Full(canvas, "Combat");
        hudGroup = hud.gameObject.AddComponent<CanvasGroup>();
        hitTint = Full(hud, "Impact").gameObject.AddComponent<Image>();
        hitTint.raycastTarget = false;
        injury = Full(hud, "Wound").gameObject.AddComponent<Image>();
        injury.raycastTarget = false;

        BuildTargets(boss);
        BuildHealth(bossName, boss);
        BuildPlayer();
        if (splitPhase) BuildOmegaMarks();
        if (boss is not TrainingRange) BuildCinema(canvas, bossName);
        BuildPause(canvas, sound);
        return new SceneCut(canvas);
    }

    void BuildHealth(string bossName, IDuelBoss boss)
    {
        bossPanel = Group(hud, bossName);
        bossPanel.anchorMin = bossPanel.anchorMax = new Vector2(.5f, 1);
        if (boss is TrainingRange)
        {
            BuildTraining();
            return;
        }
        singleHealth = splitPhase ? Group(bossPanel, "Combined") : bossPanel;
        Cut(singleHealth, Torn, 1, 0, 919, 63, Black, .3f);
        Cut(singleHealth, Edge, -292, -28, 360, 12, Red);
        var tag = Group(singleHealth, "Name", -206, 37, 0, 0, 3);
        Cut(tag, Band, 0, -2, 326, 48, Black);
        Cut(tag, Check, 126, 7, 42, 21, Red);
        Label(tag, bossName, -21, 2, 25, Paper);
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
        phase = Label(tracker, "PHASE  I", boss is ICrownBoss ? -37 : 0, 2, 25, Paper, true);
        if (boss is ICrownBoss crowned) BuildPawnTracker(tracker, crowned.PawnGoal);

        if (marks != null) BuildOpening();
        if (splitPhase) BuildOmegaHealth();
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

    void BuildCinema(RectTransform canvas, string bossName)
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
        shotTitle = Label(banner, bossName, -34, -5, 54, Paper);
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
        string retry = SceneCut.Training ? "훈련 초기화" : "다시 도전";
        options = new CutMenu(Group(pauseSheet, "Options", -77, 8), sound, "계속하기", "설정", retry, "메인으로");
        options.AddSettingsIcon((int)PauseAction.Settings);
        settings = new SettingsScreen(canvas, sound);
    }

    public void Show(Duel.State state)
    {
        current = state;
        bool film = state is Duel.State.Intro or Duel.State.Phase;
        if (cinema) cinema.gameObject.SetActive(film);
        if (film)
        {
            bool phaseTwo = state == Duel.State.Phase;
            if (phaseTwo)
            {
                if (splitPhase) hudTime = 0;
                shotTitle.text = phaseTitle;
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
        bool split = phaseTwo && splitPhase;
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

    public PauseAction PauseChoice(bool escape)
    {
        if (settings.Tick()) return PauseAction.None;
        if (escape) return PauseAction.Resume;
        var choice = (PauseAction)options.Read();
        if (choice != PauseAction.Settings) return choice;
        settings.Open();
        return PauseAction.None;
    }

    public void Animate(float dt, bool leaving)
    {
        bool showHud = current is Duel.State.Fighting or Duel.State.DodgeResult;
        hudTime = MoveTowards(hudTime, showHud && !leaving ? 1 : 0, dt * 4.8f);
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

    /// <summary>공통 체력과 플레이어 상태를 먼저 갱신하고 기물별 표식은 지원하는 보스에만 표시한다.</summary>
    public void UpdateCombat(int hp, IDuelBoss boss, float dash, float hurt, float hit, bool bow, Camera view)
    {
        float health = boss.Health;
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
        bool phaseTwo = boss.Enraged;
        if (boss is TrainingRange range) UpdateTraining(range, bow, dash, view);
        else if (!splitPhase || !phaseTwo)
        {
            enemy.rectTransform.localScale = new Vector3(health, 1, 1);
            delayedLife = MoveTowards(delayedLife, health, Time.unscaledDeltaTime * .12f);
            damageTrail.localScale = new Vector3(delayedLife, 1, 1);
            phase.text = phaseTwo ? "PHASE  II" : "PHASE  I";
            phase.color = phaseTwo ? Gold : Paper;
        }
        bowIcon.gameObject.SetActive(bow);
        swordIcon.gameObject.SetActive(!bow);
        float intensity = GameSettings.ScreenEffects;
        injury.color = new Color(.78f, .03f, .08f, hurt * .09f * intensity);
        hitTint.color = new Color(1, .92f, .64f, hit * .055f * intensity);
        hitMarker.gameObject.SetActive(hit > .05f);
        hitMarker.localScale = Vector3.one * (.86f + .32f * hit);

        switch (boss)
        {
            case BigRook rook:
                UpdateRook(rook, view);
                break;
            case OmegaChesstron omega:
                UpdateOmega(omega, view, bow);
                break;
            case ICrownBoss crowned:
                UpdateCrown(crowned, view, bow);
                break;
        }
    }
}
