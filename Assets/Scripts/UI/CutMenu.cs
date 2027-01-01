using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static Ink;
using static PaperCut.Form;
using static UnityEngine.Mathf;

/// <summary>잉크 띠가 차례로 튀어나오고 선택한 항목이 앞으로 나오는 메뉴이다.</summary>
public sealed class CutMenu
{
    struct Row
    {
        public RectTransform root, arrow, check;
        public PaperCut band, gear;
        public Text label;
        public float weight;
    }

    readonly Row[] rows;
    readonly Transform panel;
    public bool IsSubmenu { get; set; }
    public int Focus => focus;
    readonly CombatAudio sound;
    int focus;
    float focusTime;
    Vector2 lastPointer;

    public CutMenu(Transform parent, CombatAudio sound, params string[] labels)
    {
        panel = parent;
        this.sound = sound;
        rows = new Row[labels.Length];
        for (int i = 0; i < labels.Length; ++i)
        {
            ref var row = ref rows[i];
            row.root = Group(parent, labels[i], 0, 0, 435, 91, i % 2 == 0 ? 4 : 2);
            Cut(row.root, Torn, -4, -8, 488, 112, Black, -1);
            Cut(row.root, Edge, -113, -41, 257, 16, Red, 1);
            row.band = Cut(row.root, Band, 0, 1, 432, 84, Paper);
            row.label = Label(row.root, labels[i], -13, 3, 41, Black);
            // 선택 화살표와 체크무늬 사이를 넘는 이름만 줄인다.
            const float labelWidth = 252;
            if (row.label.preferredWidth > labelWidth)
                row.label.fontSize = FloorToInt(row.label.fontSize * labelWidth / row.label.preferredWidth);
            row.label.rectTransform.anchoredPosition = new Vector2(Min(-13, 82 - row.label.preferredWidth * .5f), 3);
            row.arrow = Group(row.root, "Focus");
            Cut(row.arrow, PaperCut.Form.Pointer, 7, -3, 96, 93, Black, -5);
            Cut(row.arrow, PaperCut.Form.Pointer, 0, 1, 77, 72, Gold, -5);
            row.check = Cut(row.root, Check, 143, -7, 73, 28, Black, -5).rectTransform;
        }
        Reset();
    }

    public bool IsBack(int index) => IsSubmenu && index == rows.Length - 1;

    public void AddSettingsIcon(int index)
    {
        ref var row = ref rows[index];
        row.gear = Cut(row.root, Gear, -88, 3, 35, 35, Paper);
    }

    public void Reset(int selection = 0)
    {
        focus = selection;
        focusTime = 0;
        lastPointer = Mouse.current?.position.ReadValue() ?? Vector2.zero;
        for (int i = 0; i < rows.Length; i++) rows[i].weight = i == focus ? 1 : 0;
        Draw(0);
    }

    public void Draw(float progress)
    {
        panel.gameObject.SetActive(progress > 0);
        if (progress <= 0) return;

        // 뒤로 버튼을 포함해 네 줄까지는 원래 크기와 등장 간격을 유지한다.
        float fit = 3f / Max(3, rows.Length - 1);
        if (IsSubmenu)
            panel.localScale = Vector3.one * (.85f * fit * Ink.Pop(progress));
        float stagger = .16f * fit;

        focusTime += Time.unscaledDeltaTime;
        float beat = .5f - .5f * Cos(7.3f * focusTime);
        for (int i = 0; i < rows.Length; i++)
        {
            ref var row = ref rows[i];
            float delay = stagger * i;
            float t = InverseLerp(delay, .98f - stagger * (rows.Length - 1 - i), progress);
            float slide = 1 - Pow(1 - t, 3);
            bool selected = i == focus;
            row.weight = Lerp(row.weight, selected ? 1 : 0, 1 - Exp(-27 * Time.unscaledDeltaTime));
            float w = row.weight;
            bool back = IsBack(i);
            row.root.anchoredPosition = new Vector2(29 * i + 48 * w - 1080 * (1 - slide), -116 * i + (back ? 12 : 0));
            row.root.localScale = Vector3.one * ((.92f + .12f * w + .07f * Sin(t * PI)) * (back ? .72f : 1));
            row.root.localRotation = Quaternion.Euler(0, 0, (i % 2 == 0 ? 4 : 2) - (1 - t) * 9);
            row.band.color = Color.Lerp(Black, Paper, w);
            row.label.color = Color.Lerp(Paper, Black, w);
            if (row.gear) row.gear.color = row.label.color;
            row.arrow.gameObject.SetActive(selected);
            row.check.gameObject.SetActive(selected);
            if (!selected) continue;

            float pop = Ink.Pop(Min(focusTime / .16f, t));
            row.arrow.anchoredPosition = new Vector2(-231 - 16 * beat - 44 * (1 - pop), 0);
            row.arrow.localScale = Vector3.one * (pop * (1.09f - .12f * beat));
            row.check.localScale = Vector3.one * pop;
            row.check.localRotation = Quaternion.Euler(0, 0, -5 + 8 * Sin(7.3f * focusTime));
        }
    }

    /// <summary>화살표로 고른 항목은 실제로 마우스를 다시 움직일 때까지 유지한다.</summary>
    public int Read()
    {
        var mouse = Mouse.current;
        var keyboard = Keyboard.current;
        int previous = focus;
        bool clicked = false;
        if (mouse != null && panel.gameObject.activeSelf)
        {
            var position = mouse.position.ReadValue();
            if (position != lastPointer || mouse.leftButton.wasPressedThisFrame)
            {
                lastPointer = position;
                for (int i = 0; i < rows.Length; i++)
                {
                    if (!RectTransformUtility.RectangleContainsScreenPoint(rows[i].root, position)) continue;
                    focus = i;
                    clicked = mouse.leftButton.wasPressedThisFrame;
                    break;
                }
            }
        }
        if (keyboard != null)
        {
            if (keyboard.downArrowKey.wasPressedThisFrame || keyboard.sKey.wasPressedThisFrame)
                focus = (focus + 1) % rows.Length;
            if (keyboard.upArrowKey.wasPressedThisFrame || keyboard.wKey.wasPressedThisFrame)
                focus = (focus + rows.Length - 1) % rows.Length;
            clicked |= keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame;
        }
        if (previous != focus)
        {
            focusTime = 0;
            sound.Play("select");
        }
        if (!clicked) return -1;
        sound.Play("confirm");
        return focus;
    }
}
