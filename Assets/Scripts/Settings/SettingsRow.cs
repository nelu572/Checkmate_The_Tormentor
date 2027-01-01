using UnityEngine;
using UnityEngine.UI;
using static Ink;
using static PaperCut.Form;

/// <summary>한 항목의 이름과 값을 표시하고 마우스 위치를 슬라이더 값이나 선택지로 바꾼다.</summary>
internal sealed class SettingsRow
{
    static readonly Color Muted = new Color32(157, 151, 167, 255);
    public readonly RectTransform Root;
    public readonly GameSettings.Option Option;
    readonly PaperCut focusBand, shadow, knob, valueBand;
    readonly Text name, value;
    readonly RectTransform track, handle, fill;
    readonly PaperCut[] buttons;
    readonly Text[] labels;

    public SettingsRow(Transform parent, GameSettings.Option option, int index)
    {
        Option = option;
        Root = Group(parent, option.Name, 0, -140 * index, 1080, 114);
        Cut(Root, Edge, 0, -63, 1050, 6, new Color32(96, 88, 105, 255));
        shadow = Cut(Root, Band, 9, -9, 1096, 114, Red, -.6f);
        focusBand = Cut(Root, Band, 0, 0, 1100, 116, Paper);
        name = Label(Root, option.Name, -455, 0, 43, Paper, width: 368);
        name.alignment = TextAnchor.MiddleLeft;
        name.rectTransform.pivot = new Vector2(0, .5f);

        if (!option.Enabled)
        {
            name.color = Muted;
            Cut(Root, Check, 36, 0, 322, 28, new Color32(59, 55, 69, 255));
            Label(Root, option.Choices[0], 352, 0, 33, Muted);
        }
        else if (option.Slider)
        {
            track = Group(Root, "Slider", 82, 0, 428, 94);
            fill = Meter(track, 0, 0, track.rect.width, 22, Red);
            handle = Group(track, "Handle");
            Cut(handle, Diamond, 0, 0, 50, 64, Black);
            knob = Cut(handle, Diamond, 0, 0, 38, 49, Gold);
            Cut(handle, Diamond, 0, 0, 12, 16, Black);
            valueBand = Cut(Root, Band, 402, 0, 158, 74, Black, 2);
            value = Label(Root, "", 402, 0, 47, Paper, true);
        }
        else
        {
            int count = option.Choices.Length;
            buttons = new PaperCut[count];
            labels = new Text[count];
            float step = 600f / count;
            for (int i = 0; i < count; i++)
            {
                float x = -135 + step * (i + .5f);
                buttons[i] = Cut(Root, Band, x, 0, step - 6, 76, Black);
                labels[i] = Label(Root, option.Choices[i], x, 0, 36, Paper);
            }
        }
    }

    public void Refresh(bool selected)
    {
        shadow.enabled = focusBand.enabled = selected;
        if (!Option.Enabled) return;
        name.color = selected ? Black : Paper;
        if (Option.Slider)
        {
            float t = Mathf.InverseLerp(Option.Min, Option.Max, Option.Value);
            value.text = Option.Value + (Option == GameSettings.FieldOfView ? "°" : "%");
            valueBand.enabled = selected;
            value.color = knob.color = selected ? Gold : Paper;
            handle.localScale = Vector3.one * (selected ? 1 : .8f);
            fill.localScale = new Vector3(t, 1, 1);
            handle.anchoredPosition = Vector2.right * ((t - .5f) * track.rect.width);
            return;
        }
        for (int i = 0; i < buttons.Length; i++)
        {
            bool active = i == Option.Value;
            buttons[i].color = active ? (selected ? Gold : Paper) : new Color32(49, 45, 60, 255);
            labels[i].color = active ? Black : Paper;
        }
    }

    public bool OnTrack(Vector2 point) =>
        track && RectTransformUtility.RectangleContainsScreenPoint(track, point);

    public int ValueAt(Vector2 point)
    {
        if (Option.Slider)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(track, point, null, out var local);
            float t = local.x / track.rect.width + .5f;
            return Mathf.RoundToInt(Mathf.Lerp(Option.Min, Option.Max, t));
        }
        for (int i = 0; i < buttons.Length; i++)
            if (RectTransformUtility.RectangleContainsScreenPoint(buttons[i].rectTransform, point)) return i;
        return Option.Value;
    }
}
