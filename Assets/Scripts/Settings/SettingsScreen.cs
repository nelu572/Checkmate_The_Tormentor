using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;
using static Ink;
using static PaperCut.Form;
using static UnityEngine.Mathf;

/// <summary>메인과 일시정지에서 같은 설정을 편집하고 진입한 메뉴로 돌아가는 전용 화면이다.</summary>
internal sealed class SettingsScreen
{
    static readonly string[] Titles = { "사운드", "조작", "화면" };
    readonly CanvasGroup layer;
    readonly CombatAudio sound;
    readonly PaperCut[] tabs = new PaperCut[Titles.Length], actions = new PaperCut[2];
    readonly Text[] tabLabels = new Text[Titles.Length];
    readonly SettingsRow[][] pages = new SettingsRow[Titles.Length][];
    RectTransform left, right, pointer;
    Text title, number;
    Vector2 lastPointer;
    int page, focus; // -1은 탭, 항목 다음 두 칸은 기본값과 뒤로 버튼이다.
    int hoverTab = -1;
    KeyControl repeatKey;
    float progress, entry, repeat;
    bool closing, dragging, changed;
    SettingsRow[] Rows => pages[page];

    public SettingsScreen(Transform canvas, CombatAudio sound)
    {
        this.sound = sound;
        layer = Full(canvas, "Settings").gameObject.AddComponent<CanvasGroup>();
        layer.gameObject.SetActive(false);
    }

    void Build()
    {
        var root = layer.transform;
        Full(root, "Backdrop").gameObject.AddComponent<SettingsBackdrop>().raycastTarget = false;
        left = Group(root, "Navigation");
        var logo = Group(left, "Logo", -632, 306, angle: 8);
        Cut(logo, Torn, 5, -13, 644, 222, Black);
        Cut(logo, Flash, 242, 90, 111, 114, Gold, 7);
        Cut(logo, Flash, 301, 111, 45, 44, Paper, -14);
        Headline(logo, "SETTINGS", 0, 0, 552, 140, Paper, 0);
        Cut(logo, Band, 58, -99, 349, 58, Gold, -3);
        Cut(logo, Check, -54, -94, 74, 27, Black, -3);
        Label(logo, "설정", 74, -99, 38, Black, angle: -3);

        right = Group(root, "Options", angle: 1.5f);
        Cut(right, Diamond, -115, 356, 176, 157, Red, 7);
        number = Label(right, "", -115, 356, 74, Paper, true, 7);
        title = Label(right, "", -2, 352, 82, Paper, width: 450);
        title.alignment = TextAnchor.MiddleLeft;
        title.rectTransform.pivot = new Vector2(0, .5f);
        Cut(right, Edge, 299, 266, 1088, 21, Red);
        Cut(right, Check, 670, 318, 188, 33, Red);
        Cut(right, Crown, 800, 336, 72, 61, Gold, -9);

        for (int i = 0; i < Titles.Length; i++)
        {
            var tab = Group(left, Titles[i], -617 - i * 35, 34 - 130 * i, angle: i == 1 ? 3 : 5);
            Cut(tab, Torn, -7, -10, 452, 123, Black);
            tabs[i] = Cut(tab, Band, 0, 0, 407, 93, Black);
            tabLabels[i] = Label(tab, Titles[i], -24, 0, 46, Paper);
            Cut(tab, Check, 129, -6, 77, 25, Red);
            var options = GameSettings.Pages[i];
            var group = Group(right, Titles[i], 294, 167);
            pages[i] = new SettingsRow[options.Length];
            for (int j = 0; j < options.Length; j++)
                pages[i][j] = new SettingsRow(group, options[j], j);
        }

        actions[0] = Button("전체 기본값", 287, 353);
        actions[1] = Button("뒤로", 676, 275);
        pointer = Group(root, "Focus");
        Cut(pointer, PaperCut.Form.Pointer, -3, -4, 82, 78, Black);
        Cut(pointer, PaperCut.Form.Pointer, 0, 0, 66, 62, Gold);

        PaperCut Button(string label, float x, float width)
        {
            var button = Group(right, label, x, -426, angle: 2);
            Cut(button, Band, 8, -10, width, 88, Red);
            var band = Cut(button, Band, 0, 0, width, 88, Paper);
            Label(button, label, 0, 0, 39, Black);
            return band;
        }
    }

    public void Open()
    {
        closing = changed = false;
        hoverTab = -1;
        lastPointer = Mouse.current?.position.ReadValue() ?? Vector2.zero;
        layer.alpha = 0;
        layer.gameObject.SetActive(true);
        if (!left) Build();
        ShowPage(0);
    }

    void ShowPage(int index, bool onTab = false)
    {
        page = (index + pages.Length) % pages.Length;
        entry = 0;
        title.text = Titles[page];
        number.text = "0" + (page + 1);
        for (int i = 0; i < pages.Length; i++) pages[i][0].Root.parent.gameObject.SetActive(i == page);
        Select(onTab ? -1 : 0);
    }

    void Select(int index)
    {
        focus = index;
        repeatKey = null;
        for (int i = 0; i < Rows.Length; i++) Rows[i].Refresh(i == focus);
        for (int i = 0; i < actions.Length; i++)
            actions[i].color = i + Rows.Length == focus ? Gold : Paper;
        var target = focus < 0 ? tabs[page].rectTransform :
            focus < Rows.Length ? Rows[focus].Root : actions[focus - Rows.Length].rectTransform;
        pointer.SetParent(target, false);
    }

    void Adjust(int value)
    {
        var row = Rows[focus];
        if (row.Option.Value == value) return;
        row.Option.Set(value);
        sound.ApplyVolume();
        changed = true;
        row.Refresh(true);
        if (!dragging) sound.Play("select");
    }

    void Activate()
    {
        if (focus == Rows.Length + 1)
        {
            Close();
            return;
        }
        if (focus == Rows.Length)
        {
            foreach (var options in GameSettings.Pages)
                foreach (var option in options)
                    if (option.Enabled) option.Reset();
            sound.ApplyVolume();
            changed = true;
            Select(focus);
        }
        else if (focus < 0) Select(0);
        else
        {
            var option = Rows[focus].Option;
            if (!option.Slider) Adjust((option.Value + 1) % option.Choices.Length);
            return;
        }
        sound.Play("confirm");
    }

    void Close()
    {
        dragging = false;
        closing = true;
        if (changed) GameSettings.Save();
        sound.Play("confirm");
    }

    /// <summary>일시정지 중에도 화면을 전환하고 퇴장까지 아래 메뉴의 입력을 막는다.</summary>
    public bool Tick()
    {
        if (!layer.gameObject.activeSelf) return false;
        float dt = Time.unscaledDeltaTime;
        progress = MoveTowards(progress, closing ? 0 : 1, dt * 5);
        layer.alpha = Clamp01(progress * 1.8f);
        left.anchoredPosition = Vector2.left * (720 * (1 - Ink.Pop(progress)));
        right.anchoredPosition = Vector2.right * (970 * (1 - Ink.Pop(progress)));
        entry = Min(1, entry + dt * 6);
        for (int i = 0; i < Rows.Length; i++)
        {
            float t = InverseLerp(.1f * i, .7f + .1f * i, entry);
            Rows[i].Root.anchoredPosition = new Vector2(134 * (1 - Ink.Pop(t)), -140 * i);
        }
        if (!closing) ReadInput();
        for (int i = 0; i < tabs.Length; i++)
        {
            tabs[i].color = i == page ? Gold : i == hoverTab ? Paper : Black;
            tabLabels[i].color = i == page || i == hoverTab ? Black : Paper;
            var tab = tabs[i].rectTransform.parent;
            float scale = i == page || i == hoverTab ? 1.04f : 1;
            tab.localScale = Vector3.Lerp(tab.localScale, Vector3.one * scale, 1 - Exp(-25 * dt));
        }
        float edge = ((RectTransform)pointer.parent).rect.width * .5f;
        pointer.anchoredPosition = Vector2.left * (edge - 8 + 6 * Sin(Time.unscaledTime * 7));
        if (closing && progress <= 0) layer.gameObject.SetActive(false);
        return true;
    }

    void ReadInput()
    {
        var keys = Keyboard.current;
        if (keys?.escapeKey.wasPressedThisFrame == true)
        {
            Close();
            return;
        }
        if (Mouse.current != null) ReadMouse(Mouse.current);
        if (keys == null || dragging || closing) return;
        if (keys.anyKey.wasPressedThisFrame) hoverTab = -1;
        bool next = keys.tabKey.wasPressedThisFrame || keys.eKey.wasPressedThisFrame;
        if (next || keys.qKey.wasPressedThisFrame)
        {
            ShowPage(page + (next && !keys.shiftKey.isPressed ? 1 : -1));
            sound.Play("select");
            return;
        }

        bool down = keys.downArrowKey.wasPressedThisFrame || keys.sKey.wasPressedThisFrame;
        bool up = keys.upArrowKey.wasPressedThisFrame || keys.wKey.wasPressedThisFrame;
        if (down != up)
        {
            if (focus < 0) ShowPage(page + (down ? 1 : -1), true);
            else
            {
                int index = focus;
                do index += down ? 1 : -1;
                while (index >= 0 && index < Rows.Length && !Rows[index].Option.Enabled);
                Select(index == Rows.Length + 2 ? -1 : index);
            }
            sound.Play("select");
        }
        if (keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame)
        {
            Activate();
            return;
        }

        bool rightHeld = keys.rightArrowKey.isPressed || keys.dKey.isPressed;
        bool leftHeld = keys.leftArrowKey.isPressed || keys.aKey.isPressed;
        if (leftHeld == rightHeld)
        {
            repeatKey = null;
            return;
        }

        // 현재 항목에서 새로 누른 키만 반복한다. 이전부터 누른 이동 키나 같은 방향의 다른 키는 이어받지 않는다.
        var arrow = rightHeld ? keys.rightArrowKey : keys.leftArrowKey;
        var letter = rightHeld ? keys.dKey : keys.aKey;
        var pressed = arrow.wasPressedThisFrame ? arrow : letter.wasPressedThisFrame ? letter : null;
        if (pressed != null) repeatKey = pressed;
        else
        {
            if (repeatKey == null || !repeatKey.isPressed) return;
            repeat -= Time.unscaledDeltaTime;
            if (repeat > 0) return;
        }
        repeat = pressed != null ? .35f : .065f;
        if (focus < 0)
        {
            if (rightHeld) Select(0);
            else ShowPage(page - 1, true);
        }
        else if (focus >= Rows.Length) Select(Rows.Length + (rightHeld ? 1 : 0));
        else
        {
            var option = Rows[focus].Option;
            int value = option.Value + (rightHeld ? option.Step : -option.Step);
            Adjust(Clamp(value, option.Min, option.Max));
        }
    }

    void ReadMouse(Mouse mouse)
    {
        var point = mouse.position.ReadValue();
        bool press = mouse.leftButton.wasPressedThisFrame;
        if (!dragging && !press && lastPointer == point) return;
        lastPointer = point;
        hoverTab = -1;
        if (dragging)
        {
            Adjust(Rows[focus].ValueAt(point));
            if (!mouse.leftButton.isPressed)
            {
                dragging = false;
                sound.Play("select");
            }
            return;
        }

        bool Contains(RectTransform rect) => RectTransformUtility.RectangleContainsScreenPoint(rect, point);
        for (int i = 0; i < tabs.Length; i++)
        {
            if (!Contains(tabs[i].rectTransform)) continue;
            hoverTab = i;
            if (press)
            {
                ShowPage(i);
                sound.Play("select");
            }
            return;
        }
        for (int i = 0; i < Rows.Length + actions.Length; i++)
        {
            bool action = i >= Rows.Length;
            if (action ? !Contains(actions[i - Rows.Length].rectTransform) :
                !Rows[i].Option.Enabled || !Contains(Rows[i].Root)) continue;
            if (focus != i) Select(i);
            if (!press) return;
            repeatKey = null;
            if (action) Activate();
            else
            {
                var row = Rows[i];
                dragging = row.OnTrack(point);
                if (dragging || !row.Option.Slider) Adjust(row.ValueAt(point));
            }
            return;
        }
    }
}
