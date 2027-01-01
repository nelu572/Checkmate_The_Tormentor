using UnityEngine;
using UnityEngine.UI;
using static Ink;
using static PaperCut.Form;
using static UnityEngine.Mathf;

/// <summary>회피 훈련의 준비 신호, 목숨, 공격 예고와 한 판의 기록을 표시한다.</summary>
public sealed partial class DuelUI
{
    internal enum DodgeAction { None = -1, Retry, Exit }

    RectTransform dodgeLayer, dodgeStrip, stock, dashMeter, boardCue, jumpIcon, safeIcon, cueTime;
    Text dodgeScore, streak, bestScore, gained, cueText;
    PaperCut[] hearts;
    PaperCut lostHeart, cueBadge;
    CanvasGroup gainTag, countdown, dodgeResult;
    RectTransform resultCard, resultArt, recordStamp;
    CutMenu resultMenu;
    DodgeAction resultChoice;
    float resultTime, resultExit;
    Text livesText, countNumber, finalScore, finalBest, finalStreak;
    int lastScore, lastLives, lastStreak, lastBest, lastSecond;
    float scorePulse, lifePulse;

    static Text DodgeNumber(Transform parent, float x, float y, int size, int width, Color color)
    {
        var text = Label(parent, "", x, y, size, color, true, width: width);
        text.resizeTextMaxSize = size;
        text.resizeTextMinSize = 14;
        text.resizeTextForBestFit = true;
        return text;
    }

    void BuildDodgeHud()
    {
        var strip = dodgeStrip = Group(bossPanel, "Dodge score", 0, 13, angle: 1.5f);
        Cut(strip, Edge, -15, -35, 942, 26, Red);
        Cut(strip, Torn, 0, -3, 1060, 104, Black);
        Cut(strip, Band, -354, 0, 214, 68, Red, 3);
        Label(strip, "회피 훈련", -354, 0, 34, Paper, angle: 3);
        Label(strip, "점수", -192, 0, 30, Paper);
        dodgeScore = DodgeNumber(strip, -77, 1, 48, 140, Gold);
        Cut(strip, Diamond, 20, 0, 11, 32, Red);
        Label(strip, "연속", 79, 0, 29, Paper);
        streak = DodgeNumber(strip, 155, 0, 39, 76, Gold);
        Cut(strip, Diamond, 212, 0, 11, 32, Red);
        Label(strip, "최고점", 283, 0, 27, Paper);
        bestScore = DodgeNumber(strip, 395, 0, 34, 125, Paper);
        gainTag = Group(strip, "Points", angle: -5).gameObject.AddComponent<CanvasGroup>();
        Cut(gainTag.transform, Band, 0, 0, 156, 45, Gold);
        gained = DodgeNumber(gainTag.transform, 0, 0, 34, 122, Black);
        dodgeStrip.gameObject.SetActive(false);

        dodgeLayer = Full(hud, "Dodge training");
        stock = Group(dodgeLayer, "Lives", angle: 3);
        stock.anchorMin = stock.anchorMax = Vector2.zero;
        Cut(stock, Band, 1, 13, 435, 105, Red, 1);
        Cut(stock, Band, -5, 3, 439, 114, Black);
        Cut(stock, Band, -151, 52, 78, 37, Paper, -5);
        Label(stock, "HP", -151, 52, 28, Black, true, -5);
        livesText = Label(stock, "", -158, -3, 76, Paper, true);
        Label(stock, "/" + DodgeDrill.MaxLives, -112, -17, 38, Paper, true);
        hearts = new PaperCut[DodgeDrill.MaxLives];
        for (int i = 0; i < hearts.Length; i++)
        {
            float x = -52 + 54 * i;
            Cut(stock, Heart, x, 18, 48, 44, Paper);
            hearts[i] = Cut(stock, Heart, x, 18, 40, 36, Red);
        }
        Cut(stock, Pointer, -65, -24, 18, 23, Gold);
        Cut(stock, Pointer, -49, -24, 18, 23, Gold);
        dashMeter = Meter(stock, 63, -24, 200, 12, Gold);
        lostHeart = Cut(stock, Heart, 0, 0, 42, 38, Red);

        boardCue = Group(dodgeLayer, "Board warning", 0, -199, angle: -2);
        boardCue.anchorMin = boardCue.anchorMax = new Vector2(.5f, 1);
        Cut(boardCue, Band, 4, -4, 288, 67, Red);
        Cut(boardCue, Band, 0, 0, 288, 67, Black);
        cueBadge = Cut(boardCue, Diamond, -98, 4, 83, 88, Gold, 6);
        jumpIcon = Group(boardCue, "Jump", -98, 4);
        Cut(jumpIcon, Pointer, 0, 7, 24, 38, Black, 90);
        Cut(jumpIcon, Pointer, 0, -8, 24, 38, Black, 90);
        safeIcon = Group(boardCue, "Open square", -98, 4);
        Cut(safeIcon, Check, 0, 0, 38, 38, Paper);
        cueText = Label(boardCue, "", 30, 1, 35, Paper);
        cueTime = Meter(boardCue, 0, -39, 241, 8, Gold);
        boardCue.gameObject.SetActive(false);
        dodgeLayer.gameObject.SetActive(false);
        BuildCountdown();
        BuildDodgeResult();
    }

    void UpdateDodgeHud(TrainingRange range, float dash, Camera view)
    {
        // 마지막 하트가 빠지는 동안에도 결과 화면을 열기 전까지는 훈련 HUD를 유지한다.
        if (dodgeLayer.gameObject.activeSelf != range.Dodging)
        {
            dodgeLayer.gameObject.SetActive(range.Dodging);
            dodgeStrip.gameObject.SetActive(range.Dodging);
            lastLives = lastScore = lastStreak = lastBest = -1;
            scorePulse = lifePulse = 0;
        }
        ShowCountdown(range.Countdown);
        if (!range.Dodging) return;

        UpdateScore(range);
        UpdateStock(range.Lives, dash);
        UpdateRefuge(range.Board, view);
        bool warning = !range.Board.Seeking && range.Warning;
        if (boardCue.gameObject.activeSelf != warning) boardCue.gameObject.SetActive(warning);
        if (!warning) return;

        bool jump = range.Jumpable;
        jumpIcon.gameObject.SetActive(jump);
        safeIcon.gameObject.SetActive(!jump);
        cueBadge.color = jump ? Gold : Red;
        cueText.fontSize = range.PressureWarning ? 31 : 35;
        cueText.text = range.PressureWarning ? "이동 + 점프" : jump ? "점프" : range.Board.Dropping ? "회피" : "빈칸 이동";
        cueTime.localScale = new Vector3(range.Remaining, 1, 1);
        boardCue.localScale = Vector3.one * (1 + .13f * Pow(1 - range.Remaining, 5));
    }

    void UpdateScore(TrainingRange range)
    {
        scorePulse = Max(0, scorePulse - Time.unscaledDeltaTime * 1.9f);
        if (lastScore != range.Score)
        {
            if (lastScore >= 0 && range.Score > lastScore)
            {
                gained.text = "+" + (range.Score - lastScore);
                scorePulse = 1;
            }
            dodgeScore.text = (lastScore = range.Score).ToString();
        }
        if (lastStreak != range.Streak) streak.text = (lastStreak = range.Streak).ToString();
        if (lastBest != range.BestScore) bestScore.text = (lastBest = range.BestScore).ToString();
        dodgeScore.rectTransform.localScale = Vector3.one * (1 + .16f * Pow(scorePulse, 6));
        gainTag.alpha = SmoothStep(0, 1, scorePulse * 3);
        gainTag.transform.localPosition = new Vector3(-281, -85 + 34 * scorePulse, 0);
    }

    void UpdateStock(int lives, float dash)
    {
        lifePulse = Max(0, lifePulse - Time.unscaledDeltaTime * 2.5f);
        if (lives != lastLives)
        {
            if (lives < lastLives) lifePulse = 1;
            lastLives = lives;
            livesText.text = lives.ToString();
            livesText.color = lives <= 1 ? Red : Paper;
            for (int i = 0; i < hearts.Length; i++)
                hearts[i].color = i < lives ? Red : Black;
        }

        // 잃은 하트만 슬롯에서 튀어나가고, 빈 자리는 흰 선으로 남긴다.
        lostHeart.gameObject.SetActive(lifePulse > 0);
        if (lifePulse > 0)
        {
            var icon = lostHeart.rectTransform;
            icon.anchoredPosition = hearts[lives].rectTransform.anchoredPosition + new Vector2(22, 78) * (1 - lifePulse);
            icon.localRotation = Quaternion.Euler(0, 0, -50 * (1 - lifePulse));
            icon.localScale = Vector3.one * (1 + .32f * Sin(PI * lifePulse));
            lostHeart.color = Color.Lerp(Color.clear, Red, SmoothStep(0, 1, lifePulse * 2));
        }
        livesText.rectTransform.localScale = Vector3.one * (1 + .18f * lifePulse * lifePulse);
        stock.anchoredPosition = vital.anchoredPosition;
        dashMeter.localScale = new Vector3(dash, 1, 1);
    }

    void BuildCountdown()
    {
        var beat = Group(hud, "Countdown", 0, 24, angle: 5);
        countdown = beat.gameObject.AddComponent<CanvasGroup>();
        Cut(beat, Check, 0, -4, 518, 40, Black);
        Cut(beat, Check, 0, 0, 518, 40, Paper);
        Cut(beat, Diamond, -10, -9, 323, 316, Red);
        Cut(beat, Diamond, 0, 0, 315, 307, Black);
        countNumber = Label(beat, "", 0, 4, 221, Paper, true);
        Shadow(countNumber, -6, -7);
        countNumber.GetComponent<Shadow>().effectColor = Red;
        beat.gameObject.SetActive(false);
    }

    void ShowCountdown(float remaining)
    {
        bool visible = remaining > 0;
        if (countdown.gameObject.activeSelf != visible) countdown.gameObject.SetActive(visible);
        if (!visible) return;

        int second = CeilToInt(remaining);
        if (lastSecond != second)
        {
            lastSecond = second;
            countNumber.text = second.ToString();
            countNumber.color = second == 1 ? Gold : Paper;
        }

        float age = second - remaining;
        float exit = SmoothStep(0, 1, (age - .76f) / .24f);
        float punch = 1 - SmoothStep(0, 1, age / .16f);
        countdown.alpha = 1 - exit;
        countdown.transform.localScale = Vector3.one * (1 + .26f * punch - .22f * exit);
        countdown.transform.localRotation = Quaternion.Euler(0, 0, 5 - 11 * punch);
    }

    void BuildDodgeResult()
    {
        var layer = Full(hud, "Dodge result");
        dodgeResult = layer.gameObject.AddComponent<CanvasGroup>();
        var dim = Full(layer, "Dim").gameObject.AddComponent<Image>();
        dim.color = new Color(.026f, .018f, .044f, .66f);
        dim.raycastTarget = false;

        var band = Group(layer, "Finish line", 0, 68, angle: 4);
        Panel(band, 0, -18, 5200, 481, Red, -1);
        Panel(band, 0, 0, 5200, 470, Black);
        Cut(band, Check, 0, 251, 5200, 34, Paper);

        // 쓰러진 폰과 튀어 오른 왕관을 점수 반대편에 배치한다.
        resultArt = Group(band, "Fallen pawn", -445, 0);
        Cut(resultArt, Band, -792, 0, 2220, 470, Red);
        Cut(resultArt, Check, -519, -162, 998, 126, new Color32(185, 10, 36, 255));
        var fallen = Group(resultArt, "Pawn", -33, -23, angle: -51);
        Cut(fallen, Pawn, 14, -14, 422, 431, Black);
        Cut(fallen, Pawn, 0, 0, 411, 420, Paper);
        Cut(fallen, Pawn, 0, 0, 367, 383, Black);
        Cut(fallen, Edge, -39, 13, 495, 38, Red, 28);
        Cut(resultArt, Crown, 191, 163, 116, 92, Gold, -18);
        Cut(resultArt, Flash, 265, 208, 63, 63, Paper, -9);

        resultCard = Group(band, "Score", 269, 0);
        Cut(resultCard, Band, 0, 171, 456, 74, Red);
        Label(resultCard, "회피 훈련 종료", 0, 172, 45, Paper);
        finalScore = DodgeNumber(resultCard, 0, 32, 204, 696, Gold);
        Shadow(finalScore, -6, -6);
        Cut(resultCard, Band, 0, -86, 674, 4, Paper);
        Label(resultCard, "최고점", -253, -143, 32, Paper);
        finalBest = DodgeNumber(resultCard, -108, -142, 52, 175, Paper);
        Cut(resultCard, Diamond, 8, -142, 12, 37, Red);
        Label(resultCard, "최고 연속", 123, -143, 32, Paper);
        finalStreak = DodgeNumber(resultCard, 261, -142, 52, 120, Paper);

        recordStamp = Group(resultCard, "New record", 328, 143, angle: -15);
        Cut(recordStamp, Band, 0, 0, 202, 71, Gold);
        Label(recordStamp, "신기록", 0, 0, 41, Black);
        Cut(recordStamp, Flash, 93, 31, 42, 42, Paper, 11);

        var choices = Group(layer, "Dodge options", -35, -277);
        choices.localScale = Vector3.one * .9f;
        resultMenu = new CutMenu(choices, GetComponent<CombatAudio>(), "다시 시작", "연습 종료");
        layer.gameObject.SetActive(false);
    }

    internal void OpenDodgeResult(TrainingRange range)
    {
        dodgeLayer.gameObject.SetActive(false);
        dodgeStrip.gameObject.SetActive(false);
        countdown.gameObject.SetActive(false);
        clockSign.gameObject.SetActive(false);

        finalScore.text = range.Score.ToString();
        finalBest.text = range.BestScore.ToString();
        finalStreak.text = range.BestStreak.ToString();
        recordStamp.gameObject.SetActive(range.NewRecord);
        resultChoice = DodgeAction.None;
        resultTime = resultExit = 0;
        resultMenu.Reset();
        dodgeResult.gameObject.SetActive(true);
        DrawDodgeResult();
    }

    /// <summary>메뉴가 자리 잡은 뒤 한 번만 선택을 받고, 퇴장 모션이 끝나면 선택한 동작을 반환한다.</summary>
    internal DodgeAction DodgeChoice(float dt)
    {
        if (!dodgeResult.gameObject.activeSelf) return DodgeAction.None;
        resultTime += dt;
        if (resultChoice != DodgeAction.None) resultExit = MoveTowards(resultExit, 1, dt / .19f);
        DrawDodgeResult();
        if (resultChoice == DodgeAction.None && resultTime >= .42f)
            resultChoice = (DodgeAction)resultMenu.Read();

        if (resultExit < 1) return DodgeAction.None;
        dodgeResult.gameObject.SetActive(false);
        return resultChoice;
    }

    void DrawDodgeResult()
    {
        float enter = Ink.Pop(resultTime / .34f);
        float exit = SmoothStep(1, 0, resultExit);
        dodgeResult.alpha = SmoothStep(0, 1, resultTime / .16f) * exit;
        resultArt.anchoredPosition = new Vector2(-445 - 660 * (2 - enter - exit), 0);
        resultCard.anchoredPosition = new Vector2(269 + 580 * (2 - enter - exit), 0);
        finalScore.rectTransform.localScale = Vector3.one * Ink.Pop((resultTime - .09f) / .27f);
        recordStamp.localScale = Vector3.one * Ink.Pop((resultTime - .4f) / .2f);
        resultMenu.Draw(InverseLerp(.15f, .42f, resultTime) * exit);
    }
}
