using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>1인칭 검술 리그와 검 끝을 따라 생기는 잔상이다.</summary>
public sealed class Blade : MonoBehaviour
{
    const string Asset = "Duelist_Rig";
    const int Samples = 18;
    const int PathSteps = 40;
    // 43프레임 길이의 클립에서 실제로 날이 지나가는 구간이다.
    const float ArcStart = 10f / 43;
    const float ArcEnd = 22f / 43;

    sealed class Cut
    {
        public AnimationClip clip;
        public readonly (Vector3 grip, Vector3 tip)[] path = new (Vector3, Vector3)[PathSteps + 1];
    }

    readonly Vector3[] ribbon = new Vector3[Samples * 4];
    Cut[] cuts;
    public int CutCount => cuts.Length;
    AnimationClip parry;
    GameObject model;
    Mesh trail;
    MeshRenderer trailRenderer;
    Vector2 sway;

    public void Build()
    {
        model = Instantiate(Resources.Load<GameObject>(Asset), transform, false);
        var clips = Resources.LoadAll<AnimationClip>(Asset);
        parry = System.Array.Find(clips, clip => clip.name == "Duelist|Parry");
        ApplyMaterials();

        var bones = model.GetComponentsInChildren<Transform>();
        var grip = System.Array.Find(bones, bone => bone.name == "Grip");
        var tip = System.Array.Find(bones, bone => bone.name == "Point");
        string[] order = { "Forehand", "Backhand", "Overhead", "Rising", "Crosscut" };
        cuts = new Cut[order.Length];
        for (int index = 0; index < order.Length; index++)
        {
            string name = "Duelist|" + order[index];
            var cut = new Cut { clip = System.Array.Find(clips, clip => clip.name == name) };
            cuts[index] = cut;

            // 프레임 속도에 관계없이 같은 궤적을 그리도록 동작별로 자루와 칼끝의 위치를 저장한다.
            for (int i = 0; i <= PathSteps; i++)
            {
                float t = Mathf.Lerp(ArcStart, ArcEnd, i / (float)PathSteps);
                cut.clip.SampleAnimation(model, t * cut.clip.length);
                cut.path[i] = (transform.InverseTransformPoint(grip.position),
                    transform.InverseTransformPoint(tip.position));
            }
        }

        BuildTrail(Forge.Mat("FFDA98", .30f, .62f, .93f));
        Pose(-1, 0, 0, 0, Vector2.zero, 0);
    }

    void ApplyMaterials()
    {
        var steel = Resources.Load<Shader>("BladeSteel");
        Material Metal(Color tint)
        {
            var mat = new Material(steel);
            mat.SetColor("_Tint", tint);
            return mat;
        }
        Material Wood(string tone)
        {
            var mat = ChessWood.Material(tone, .58f);
            mat.SetFloat("_UseUV", 1);
            return mat;
        }

        var blade = Metal(Color.white);
        blade.SetFloat("_Blade", 1);
        var palette = new Dictionary<string, Material>
        {
            ["Steel"] = blade,
            ["Ebony"] = Wood("271B13"),
            ["Walnut"] = Wood("4C2818"),
            ["Brass"] = Metal(new Color(.98f, .68f, .30f)),
            ["PaleGold"] = Metal(new Color(1, .83f, .52f)),
            ["Wrap"] = Forge.Mat("38201B", 0, .32f, .06f),
            ["DarkSteel"] = Forge.Mat("383340", .55f, .52f, .09f),
            ["Kid"] = Forge.Mat("29242A", .02f, .29f, .08f),
            ["Cordovan"] = Forge.Mat("17151D", .1f, .41f, .06f),
            ["Dusky"] = Forge.Mat("49332B", .04f, .31f, .08f),
            ["Thread"] = Forge.Mat("B88C58", .1f, .34f, .12f),
            ["Sleeve"] = Forge.Mat("191822", 0, .22f, .06f)
        };
        foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            var slots = skin.sharedMaterials;
            for (int i = 0; i < slots.Length; i++)
                slots[i] = palette[slots[i].name];
            skin.sharedMaterials = slots;
            skin.shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    void BuildTrail(Material crystal)
    {
        var indices = new int[(Samples - 1) * 12];
        for (int i = 0; i < indices.Length / 6; i++)
        {
            int v = i * 2, j = i * 6;
            indices[j] = v;
            indices[j + 1] = v + 1;
            indices[j + 2] = v + 4;
            indices[j + 3] = v + 4;
            indices[j + 4] = v + 1;
            indices[j + 5] = v + 5;
        }
        var arc = Forge.MeshPart(transform, "Slash", ribbon, indices, crystal);
        trail = arc.GetComponent<MeshFilter>().sharedMesh;
        trail.MarkDynamic();
        trailRenderer = arc.GetComponent<MeshRenderer>();
        trailRenderer.shadowCastingMode = ShadowCastingMode.Off;
    }

    public void Pose(float swing, int cutIndex, float clock, float movement, Vector2 look, float dash,
        float guard = -1, float draw = 0)
    {
        sway = Vector2.Lerp(sway, Vector2.ClampMagnitude(look, 32), 1 - Mathf.Exp(-16 * Time.deltaTime));
        Vector3 offset = new(Mathf.Sin(clock * 9) * movement * .013f - sway.x * .0007f,
            Mathf.Sin(clock * 18) * movement * .008f + Mathf.Sin(clock * 2.1f) * .004f - sway.y * .0006f - dash * .043f,
            -dash * .025f);
        offset.y -= draw * .52f;

        if (guard >= 0)
        {
            trailRenderer.enabled = false;
            parry.SampleAnimation(model, guard * parry.length);
            model.transform.localPosition = offset;
            return;
        }

        var cut = cuts[swing < 0 ? 0 : cutIndex];
        cut.clip.SampleAnimation(model, Mathf.Max(0, swing) * cut.clip.length);
        model.transform.localPosition = offset;

        trailRenderer.enabled = swing > ArcStart && swing < .60f;
        if (!trailRenderer.enabled) return;

        // 지나온 칼끝의 경로를 카메라 좌표에서 다시 그려 시점 회전과 프레임 속도에 영향을 받지 않는다.
        var path = cut.path;
        float last = Mathf.Min(ArcEnd, swing);
        float fade = Mathf.Clamp01((.60f - swing) / .10f);
        for (int i = 0; i < Samples; i++)
        {
            float f = i / (Samples - 1f);
            float t = Mathf.Lerp(Mathf.Max(ArcStart, swing - .125f), last, f);
            float index = Mathf.InverseLerp(ArcStart, ArcEnd, t) * PathSteps;
            int j = Mathf.Min((int)index, PathSteps - 1);
            Vector3 grip = Vector3.Lerp(path[j].grip, path[j + 1].grip, index - j);
            Vector3 tip = Vector3.Lerp(path[j].tip, path[j + 1].tip, index - j);

            // 칼날이 카메라를 향하는 순간에도 잔상이 눕지 않게 진행 방향의 수직으로 폭을 준다.
            Vector3 tangent = path[j + 1].tip - path[j].tip;
            Vector3 width = Vector3.Cross(tip + offset, tangent).normalized
                * (Mathf.Sin(Mathf.PI * f) * .0045f * tip.z * fade);
            Vector3 outer = Vector3.Lerp(grip, tip, .98f) + offset;
            Vector3 inner = Vector3.Lerp(grip, tip, cutIndex == CutCount - 1 ? .48f : .63f) + offset;
            int k = 4 * i;
            ribbon[k] = outer - width;
            ribbon[k + 1] = outer + width;
            ribbon[k + 2] = inner - width * .34f;
            ribbon[k + 3] = inner + width * .34f;
        }
        trail.vertices = ribbon;
        trail.RecalculateNormals();
        trail.RecalculateBounds();
    }
}
