using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>기물의 명암과 깊이를 한 번 촬영해 망점과 외곽선을 입힐 스프라이트로 만든다.</summary>
public sealed class ChessPoster : System.IDisposable
{
    readonly Image cover;
    readonly Material print;
    readonly Texture2D portrait;
    readonly Sprite sprite;

    public ChessPoster(RectTransform canvas, bool results, bool victory)
    {
        cover = Ink.Full(canvas, "Cover art").gameObject.AddComponent<Image>();
        cover.enabled = false;
        cover.raycastTarget = false;
        print = new Material(Resources.Load<Shader>("CourtPrint"));
        print.SetFloat("_Page", results ? victory ? 1 : 2 : 0);
        cover.material = print;
        portrait = Capture(results, victory);
        sprite = Sprite.Create(portrait, new Rect(0, 0, portrait.width, portrait.height),
            Ink.Middle, 100, 0, SpriteMeshType.FullRect);
        cover.sprite = sprite;
    }

    /// <summary>착지 순간에 표시할 포스터와 결과 화면의 기물을 미리 촬영한다.</summary>
    static Texture2D Capture(bool results, bool victory)
    {
        var relief = new Material(Resources.Load<Shader>("PieceInk"));
        var lens = new GameObject("Portrait").AddComponent<Camera>();
        lens.enabled = false;
        lens.backgroundColor = Color.clear;
        lens.clearFlags = CameraClearFlags.SolidColor;
        lens.nearClipPlane = .12f;
        lens.farClipPlane = 62;
        lens.allowMSAA = lens.allowHDR = false;

        GameObject subject;
        Vector3 eye, target;
        float roll;
        if (results && SceneCut.Rook)
        {
            subject = new GameObject("Big Rook");
            var rook = ChessWood.Make(subject.transform, "rook", 12, relief);
            rook.localRotation = victory ? Quaternion.Euler(-20, 12, -64) : Quaternion.Euler(0, 25, -6);
            rook.localPosition = -(rook.localRotation * Vector3.up * 6);
            eye = victory ? new Vector3(2, 2, 18) : new Vector3(-3, -3, 17);
            target = Vector3.zero;
            roll = victory ? 7 : 10;
            lens.fieldOfView = 49;
        }
        else if (results && victory)
        {
            subject = new GameObject("Fallen king");
            var king = ChessWood.Make(subject.transform, "king", 13, relief);
            king.localRotation = Quaternion.Euler(-16, 12, -52);
            king.localPosition = -(king.localRotation * Vector3.up * 6.4f);
            var pawn = ChessWood.Make(subject.transform, "pawn", 4.6f, relief);
            pawn.localPosition = new Vector3(-3.2f, 1.5f, 1);
            pawn.localRotation = Quaternion.Euler(37, 0, 43);
            pawn = ChessWood.Make(subject.transform, "pawn", 5, relief);
            pawn.localPosition = new Vector3(2.4f, -2.9f, -1);
            pawn.localRotation = Quaternion.Euler(9, -12, -116);
            eye = new Vector3(2, .3f, 17);
            target = Vector3.zero;
            roll = 7;
            lens.fieldOfView = 46;
        }
        else
        {
            const string model = "Tormentor_Rig_v10";
            subject = Forge.CreateAnimatedModel(model);
            var skin = subject.GetComponentInChildren<SkinnedMeshRenderer>();
            var colors = skin.sharedMaterials;
            for (int i = 0; i < colors.Length; i++) colors[i] = relief;
            skin.sharedMaterials = colors;
            skin.updateWhenOffscreen = true;
            string pose = results ? "PhaseRoar" : "Idle";
            foreach (var clip in Resources.LoadAll<AnimationClip>(model))
            {
                if (clip.name.Substring(clip.name.LastIndexOf('|') + 1) != pose) continue;
                clip.SampleAnimation(subject, (results ? 98 : Summoning.PoseFrame) / TormentorRig.Fps);
                break;
            }
            skin.rootBone.localPosition = Vector3.zero;
            eye = results ? new Vector3(-4, 1.5f, 13) : Summoning.Eye;
            target = results ? new Vector3(0, 7.7f, 0) : Summoning.Focus;
            roll = results ? 11 : Summoning.Roll;
            lens.fieldOfView = results ? 52 : Summoning.Fov;
        }
        lens.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye) * Quaternion.Euler(0, 0, roll));

        const int width = 1728, height = 1440;
        var previous = RenderTexture.active;
        var plate = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        var picture = new Texture2D(width, height, TextureFormat.RGBA32, false, true)
        {
            name = "Chess print",
            wrapMode = TextureWrapMode.Clamp
        };
        lens.targetTexture = plate;
        lens.Render();
        RenderTexture.active = plate;
        picture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        picture.Apply(false, true);
        RenderTexture.active = previous;
        lens.targetTexture = null;
        RenderTexture.ReleaseTemporary(plate);
        subject.SetActive(false);
        Object.Destroy(subject);
        Object.Destroy(lens.gameObject);
        Object.Destroy(relief);
        return picture;
    }

    public void Draw(float ink, float enter, float time, Vector2 shake, Vector2 shift)
    {
        cover.enabled = true;
        print.SetFloat("_Print", ink);
        print.SetFloat("_Enter", enter);
        print.SetFloat("_Scroll", time);
        print.SetVector("_Shake", shake);
        print.SetVector("_Shift", shift);
    }

    public void Dispose()
    {
        Object.Destroy(sprite);
        Object.Destroy(portrait);
        Object.Destroy(print);
    }
}
