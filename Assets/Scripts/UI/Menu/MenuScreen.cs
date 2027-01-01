using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using static PaperCut.Form;
using static UnityEngine.Mathf;
using static Ink;

/// <summary>메인과 결과 씬에서 전투 포스터와 선택지를 배치한다.</summary>
[RequireComponent(typeof(Camera))]
public sealed class MenuScreen : MonoBehaviour
{
    [SerializeField] Shader sky;

    const float PrintTime = .125f;
    Summoning summon;
    ChessPoster poster;
    SceneCut cut;
    CutMenu menu, bosses, levels, phases, current, next;
    SettingsScreen settings;
    Difficulty difficulty;
    float pageTime;
    CombatAudio sound;
    RectTransform title, stamp, controls;
    RectTransform headline, mate, ribbon, star, glint;
    UnityEngine.UI.Text subtitle, bossTitle;
    RectTransform resultTag, healthStrip;
    bool result, opening, openingReady;
    float elapsed;
    Vector2 drift;

    void Awake()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        result = gameObject.scene.name == SceneCut.Result;
        opening = !result && !SceneCut.Returning;
        sound = gameObject.AddComponent<CombatAudio>();
        sound.Build(!opening);

        var canvas = Ink.Canvas(result ? "Result" : "Main");
        poster = new ChessPoster(canvas, result, SceneCut.Last.won);
        controls = Full(canvas, "Menu");
        title = Group(controls, "Masthead", 0, 0, 0, 0, result ? 6 : 8);
        if (result) ResultTitle();
        else MainTitle();
        var options = Group(controls, "Decisions", -559, result ? -167 : -137);
        if (!result) options.localScale = Vector3.one * .92f;
        menu = result
            ? new CutMenu(options, sound, "다시 도전", "메인으로")
            : new CutMenu(options, sound, "전투 시작", "훈련장", "설정", "게임 종료");
        current = menu;
        if (!result)
        {
            difficulty = SceneCut.Level;
            var names = new string[BossCatalog.All.Count + 1];
            for (int i = 0; i < BossCatalog.All.Count; i++) names[i] = BossCatalog.All[i].DisplayName;
            names[^1] = "뒤로";
            bosses = Submenu("보스 선택", names);
            levels = Submenu("난이도 선택", "쉬움", "보통", "어려움", "뒤로");
        }
        stamp = Group(controls, "Seal", 859, 442, 0, 0, -11);
        Cut(stamp, Diamond, 6,-5, 135,135, Black);
        Cut(stamp, Diamond, 0,0, 127,127, Gold);
        Cut(stamp, Diamond, 0,0, 106,106, Black);
        Cut(stamp, Crown, 0,2, 53,40, Gold);
        if (!result) settings = new SettingsScreen(canvas, sound);
        cut = new SceneCut(canvas);
        if (opening)
        {
            controls.gameObject.SetActive(false);
            summon = new Summoning(GetComponent<Camera>(), sky, sound);
        }
        Advance(0);
    }

    CutMenu Submenu(string heading, params string[] labels)
    {
        var panel = Group(controls, heading, -559, -149);
        Cut(panel, Band, 12, 99, 340, 57, Red, 3);
        Label(panel, heading, 12, 101, 33, Paper, false, 3);
        return new CutMenu(panel, sound, labels) { IsSubmenu = true };
    }

    void SwitchMenu(CutMenu target)
    {
        next = target;
        next.Reset(target == levels ? (int)difficulty : target == bosses ? BossCatalog.IndexOf(SceneCut.Boss) : 0);
        subtitle.gameObject.SetActive(target == menu);
        bossTitle.gameObject.SetActive(target != menu);
        PreviewBoss(BossCatalog.Get(target == menu ? BossKind.Tormentor : SceneCut.Boss));
        pageTime = 0;
    }

    // 포스터를 먼저 보여 주되 실제 전투할 보스는 선택을 확정할 때만 바꾼다.
    void PreviewBoss(BossDefinition boss)
    {
        poster.Show(boss);
        bossTitle.text = boss.DisplayName;
    }

    /// <summary>첫 화면을 그린 뒤 체스판이 드러나는 동안 로딩 시간과 실행 입력을 흘려보낸다.</summary>
    IEnumerator Start()
    {
        if (!opening) yield break;

        var rendered = new WaitForEndOfFrame();
        float shown = 0;
        while (shown < .32f)
        {
            yield return rendered;
            float dt = Min(Time.unscaledDeltaTime, 1f / 30);
            cut.Tick(dt * 2);
            if (Application.isFocused || Application.runInBackground) shown += dt;
        }

        openingReady = true;
        sound.Play("windup", .66f);
    }

    void MainTitle()
    {
        title.localScale = Vector3.one * .96f;
        Cut(title, Torn, -34, 80, 755, 205, Red, -2);
        Cut(title, Edge, -275, 217, 225, 17, Paper, 5);
        Cut(title, Edge, 241, 142, 308, 51, Red, 14);
        Cut(title, Edge, 283, -74, 333, 64, Paper, 9);
        Cut(title, Check, -217, -123, 247, 46, Paper, -6);
        headline = Headline(title, "CHECK", -49, 103, 657, 176, Paper, -2);
        mate = Headline(title, "MATE", 44, -56, 665, 191, Gold, 2);
        star = Cut(title, Flash, 302, 141, 84, 115, Gold, 8).rectTransform;
        glint = Cut(title, Flash, 370, 178, 33, 40, Paper).rectTransform;
        ribbon = Group(title, "The Tormentor", 88, -161, 0, 0, -5);
        Cut(ribbon, Band, -5, -6, 500, 64, Black);
        Cut(ribbon, Band, 0, 0, 481, 56, Red);
        subtitle = Label(ribbon, "T H E    T O R M E N T O R", 0, 2, 34, Paper, true);
        bossTitle = Label(ribbon, "", 0, 2, 36, Paper);
        bossTitle.gameObject.SetActive(false);
    }

    void ResultTitle()
    {
        var report = SceneCut.Last;
        Cut(title, Torn, 12, 65, 850, 235, report.won ? Red : Paper, 2);
        headline = Headline(title, report.won ? "VICTORY" : "DEFEAT", 0, 95, 774, 211, report.won ? Paper : Red, -1);
        var accent = report.won ? Gold : Red;
        resultTag = Group(title, "Opponent", -62, 223, 0, 0, 3);
        Cut(resultTag, Edge, 0, -4, 620, 75, Black);
        Cut(resultTag, Band, -80, 0, 421, 62, Black);
        Cut(resultTag, Check, -240, 0, 55, 23, accent, -3);
        Label(resultTag, BossCatalog.Get(SceneCut.Boss).DisplayName, -56, 2, 34, Paper);
        Cut(resultTag, Band, 197, -2, 181, 56, accent, -3);
        string level = SceneCut.Level switch
        {
            Difficulty.Easy => "쉬움",
            Difficulty.Hard => "어려움",
            _ => "보통"
        };
        Label(resultTag, level, 197, 0, 28, report.won ? Black : Paper, false, -3);
        Cut(title, Check, 11, -16, 680, 26, Paper);
        ribbon = Group(title, "Record", 0, -119, 0, 0, -4);
        Cut(ribbon, Band, 0, 0, 749, 148, Black);
        Cut(ribbon, Edge, -9, -68, 730, 14, accent);
        int seconds = FloorToInt(report.time);
        void Stat(int x, string key, string value)
        {
            Label(ribbon, key, x, 39, 24, Paper);
            Label(ribbon, value, x, -7, 54, Gold, true);
        }
        Stat(-160, "전투 시간", $"{seconds / 60:00}:{seconds % 60:00}");
        Stat(160, report.won ? "남은 체력" : "보스 체력", (report.won ? report.health : report.enemy) + "%");
        Panel(ribbon, 0, 1, 4, 85, accent, -13);
        healthStrip = Meter(ribbon, 160, -49, 198, 7, accent);
    }

    void Update()
    {
        if (opening && !openingReady) return;

        var keys = Keyboard.current;
        if (summon != null && elapsed >= .15f && elapsed < Summoning.Impact &&
            (Mouse.current?.leftButton.wasPressedThisFrame == true ||
            keys != null && (keys.spaceKey.wasPressedThisFrame || keys.enterKey.wasPressedThisFrame ||
            keys.numpadEnterKey.wasPressedThisFrame || keys.escapeKey.wasPressedThisFrame)))
        {
            sound.Stop();
            summon.Finish();
            summon = null;
            elapsed = Summoning.Impact;
            Advance(0);
            return;
        }

        if (settings != null && settings.Tick()) return;
        Advance(Min(Time.unscaledDeltaTime, summon != null ? 1f / 30 : .06f));
        if (cut.Leaving || summon != null || next != null) return;
        int pick = current.Read();
        if (result)
        {
            if (pick == 0 || keys != null && keys.rKey.wasPressedThisFrame) cut.To(SceneCut.Game, true);
            else if (pick == 1) cut.To(SceneCut.Main);
        }
        else if (current == bosses)
        {
            if (!bosses.IsBack(bosses.Focus)) PreviewBoss(BossCatalog.All[bosses.Focus]);
            if (bosses.IsBack(pick) || keys?.escapeKey.wasPressedThisFrame == true) SwitchMenu(menu);
            else if (pick >= 0)
            {
                SceneCut.SelectBoss(BossCatalog.All[pick].Kind);
                SwitchMenu(levels);
            }
        }
        else if (current == levels)
        {
            if (levels.IsBack(pick) || keys?.escapeKey.wasPressedThisFrame == true) SwitchMenu(bosses);
            else if (pick >= 0)
            {
                difficulty = (Difficulty)pick;
                if (SceneCut.CanStartSecondPhase)
                {
                    phases ??= Submenu("시작 지점", "처음부터", "2페이즈부터", "뒤로");
                    SwitchMenu(phases);
                }
                else cut.StartGame(false, difficulty);
            }
        }
        else if (current == phases)
        {
            if (phases.IsBack(pick) || keys?.escapeKey.wasPressedThisFrame == true) SwitchMenu(levels);
            else if (pick >= 0) cut.StartGame(pick == 1, difficulty);
        }
        else if (pick == 0) SwitchMenu(bosses);
        else if (pick == 1) cut.StartTraining();
        else if (pick == 2) settings.Open();
        else if (pick == 3)
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }

    /// <summary>착지와 동시에 체스판을 잉크로 덮으며 삽화와 제목을 양쪽으로 펼친다.</summary>
    void Advance(float dt)
    {
        float previous = elapsed;
        elapsed += dt;
        if (!opening || cut.Leaving) cut.Tick(dt);
        float slide = opening ? elapsed - Summoning.Impact : elapsed;
        if (slide < 0)
        {
            summon.Sample(previous, elapsed);
            return;
        }

        float ink = summon == null ? 1 : Clamp01(slide / PrintTime);
        Vector2 shake = Vector2.zero;
        if (summon != null)
        {
            shake = summon.Land(ink, previous < Summoning.Impact);
            if (ink >= 1)
            {
                summon.Finish();
                summon = null;
            }
        }

        float spread = SmoothStep(0, 1, slide / (opening ? .30f : .34f));
        float exit = SmoothStep(0, 1, cut.Exit);
        Vector2 pointer = Mouse.current == null ? Vector2.zero :
            Vector2.ClampMagnitude(Mouse.current.position.ReadValue() / new Vector2(Screen.width, Screen.height) - Middle, .6f);
        drift = Vector2.Lerp(drift, pointer, 1 - Exp(-6 * dt));
        var shift = drift * 23 + Vector2.up * (5 * Sin(2.6f * slide));
        poster.Draw(ink, opening ? spread : 1, slide, shake,
            shift * spread + Vector2.right * (455 * (exit + (opening ? 0 : 1 - spread))));

        controls.gameObject.SetActive(true);
        AnimateTitle(slide, exit);
        float buttons = slide - .12f;
        if (opening && buttons >= 0 && buttons < dt) sound.Play("confirm", .55f);
        if (next != null)
        {
            pageTime += dt;
            current.Draw(Clamp01(1 - pageTime / .14f));
            if (pageTime < .14f) return;
            next.Draw(Clamp01((pageTime - .14f) / .20f));
            if (pageTime < .34f) return;
            current = next;
            next = null;
        }
        current.Draw(Clamp01(buttons / .36f) * (1 - cut.Exit));
    }

    /// <summary>제목 두 줄이 위아래에서 맞물리고 리본과 인장이 뒤이어 찍힌다.</summary>
    void AnimateTitle(float time, float exit)
    {
        float enter = SmoothStep(0, 1, time / (opening ? .27f : .23f));
        float sway = Sin(3.1f * time);
        title.anchoredPosition = new Vector2(-494 - 990 * (1 - enter + exit), 179) - drift * 21;
        float first = Ink.Pop(time / .29f);
        headline.localRotation = Quaternion.Euler(0, 0, (result ? -1 : -2) + 11 * (1 - first) + .6f * sway);
        headline.anchoredPosition = new Vector2(result ? 0 : -49, (result ? 95 : 103) + 152 * (1 - first) + 3 * sway);
        float seal = Ink.Pop((time - .17f) / .28f) * (1 - exit);
        stamp.localRotation = Quaternion.Euler(0, 0, -11 - 65 * (1 - seal) + 6 * Sin(2.6f * time));
        stamp.localScale = Vector3.one * (seal * (1 + .045f * Sin(5.2f * time)));
        float band = Ink.Pop((time - .16f) / .23f);
        ribbon.localScale = new Vector3(band, 1, 1);
        if (result)
        {
            float show = Clamp01((time - .09f) / .22f);
            resultTag.anchoredPosition = new Vector2(-62 - 520 * (1 - Ink.Pop(show)), 223);
            int percent = SceneCut.Last.won ? SceneCut.Last.health : SceneCut.Last.enemy;
            healthStrip.localScale = new Vector3(percent * .01f * SmoothStep(0, 1, (time - .32f) / .44f), 1, 1);
            return;
        }

        float second = Ink.Pop((time - .07f) / .25f);
        mate.anchoredPosition = new Vector2(44 - 228 * (1 - second), -56 - 174 * (1 - second) - 3 * sway);
        mate.localRotation = Quaternion.Euler(0, 0, 2 - 14 * (1 - second) - sway);
        mate.localScale = Vector3.one * second;
        float shine = Pow(Max(0, Cos(4.3f * (time - .36f))), 6);
        star.localScale = Vector3.one * Ink.Pop((time - .21f) / .22f) * (.88f + .3f * shine);
        star.localRotation = Quaternion.Euler(0, 0, 8 + 24 * Sin(4.3f * time));
        glint.localScale = Vector3.one * Ink.Pop((time - .28f) / .19f) * (1.23f - .58f * shine);
        glint.localRotation = Quaternion.Euler(0, 0, -108 * time);
    }

    void OnDestroy()
    {
        poster?.Dispose();
        cut?.Dispose();
    }
}
