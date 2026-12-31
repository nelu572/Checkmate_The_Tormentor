using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

/// <summary>시위를 당기는 정도에 맞춰 활대와 화살을 함께 움직이는 1인칭 활이다.</summary>
public sealed class Bow : MonoBehaviour
{
    const float ArrowLength = .88f;
    const float RestHeight = .074f;
    readonly Transform[] strings = new Transform[2];
    Transform arrow;
    Material brass, ivory, walnut, ebony;
    Mesh limbs;
    Vector3[] relaxed, bent, vertices;
    Vector2 sway;
    float lastDraw, lastFlex = -1;

    public Vector3 ArrowTip => arrow.TransformPoint(Vector3.forward * ArrowLength);

    // 손잡이부터 시위 홈까지의 높이와 앞뒤 위치, 단면 반폭과 반두께, 당겼을 때의 높이와 위치이다.
    static readonly (float y, float z, float width, float depth, float drawnY, float drawnZ)[] Sections =
    {
        (.091f, 0,     .021f, .019f, .091f, 0),
        (.099f, .002f, .024f, .022f, .099f, .002f),
        (.109f, .004f, .024f, .022f, .109f, .004f),
        (.115f, .005f, .021f, .018f, .115f, .005f),
        (.153f, .013f, .031f, .020f, .153f, .013f),
        (.188f, .022f, .026f, .017f, .188f, .022f),
        (.201f, .023f, .025f, .016f, .201f, .023f),
        (.208f, .023f, .025f, .016f, .208f, .023f),
        (.228f, .021f, .023f, .014f, .228f, .020f),
        (.255f, .015f, .022f, .013f, .254f, .012f),
        (.290f, .001f, .021f, .011f, .284f, -.010f),
        (.325f,-.024f, .019f, .010f, .306f, -.047f),
        (.363f,-.063f, .018f, .009f, .329f, -.096f),
        (.398f,-.107f, .017f, .009f, .350f, -.149f),
        (.433f,-.148f, .015f, .008f, .370f, -.199f),
        (.465f,-.175f, .014f, .008f, .390f, -.237f),
        (.492f,-.187f, .013f, .009f, .407f, -.263f),
        (.515f,-.188f, .012f, .011f, .424f, -.279f),
        (.523f,-.186f, .013f, .011f, .432f, -.284f),
        (.543f,-.174f, .012f, .010f, .454f, -.293f),
        (.560f,-.154f, .009f, .008f, .480f, -.301f),
        (.567f,-.141f, .007f, .006f, .495f, -.304f),
        (.574f,-.129f, .001f, .001f, .508f, -.304f)
    };

    public void Build()
    {
        var metal = Resources.Load<Shader>("Shaders/BladeSteel");
        Material Metal(Color tint)
        {
            var mat = new Material(metal);
            mat.SetColor("_Tint", tint);
            return mat;
        }
        brass = Metal(new Color(.98f, .68f, .30f));
        ivory = Forge.Mat("F9E2B4", .12f, .52f, .19f);
        walnut = ChessWood.Material("66341E", .55f);
        ebony = ChessWood.Material("271B13", .59f);
        BuildGrip();
        BuildLimbs();
        BuildArrow(Metal(new Color(.88f, .92f, 1)));
        var cord = Forge.Mat("DBC69B", .08f, .4f, .20f);
        for (int i = 0; i < strings.Length; i++)
            strings[i] = Forge.Ring(transform, Vector3.zero, 1, .00135f, .00135f, cord, 6);

        foreach (var renderer in GetComponentsInChildren<Renderer>())
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        Pose(0, 0, 0, 0, 0, Vector2.zero);
    }

    /// <summary>검을 쥔 오른손의 손가락 자세를 유지하고 손목과 활 손잡이를 정렬한다.</summary>
    void BuildGrip()
    {
        var arm = Forge.Group(transform, "Right arm", Vector3.zero);
        var model = Instantiate(Resources.Load<GameObject>("Models/Duelist_Rig"), arm, false);
        foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            var slots = skin.sharedMaterials;
            if (slots[0].name is not ("Kid" or "Cordovan" or "Sleeve"))
            {
                skin.enabled = false;
                continue;
            }
            for (int i = 0; i < slots.Length; i++)
                slots[i] = slots[i].name switch
                {
                    "Kid" => Forge.Mat("29242A", .02f, .29f, .08f),
                    "Cordovan" => Forge.Mat("17151D", .10f, .41f, .06f),
                    _ => Forge.Mat("191822", 0, .22f, .06f)
                };
            skin.sharedMaterials = slots;
        }

        var bones = model.GetComponentsInChildren<Transform>();
        Vector3 Joint(string key) => arm.InverseTransformPoint(System.Array.Find(bones, b => b.name == key).position);
        Vector3 grip = Joint("Grip"), up = Joint("Point") - grip;
        var forward = Vector3.ProjectOnPlane(grip - Joint("Forearm.R"), up);
        var align = Quaternion.Inverse(Quaternion.LookRotation(forward, up));
        model.transform.localRotation = align * model.transform.localRotation;
        model.transform.localPosition = align * (model.transform.localPosition - grip);
        arm.localRotation = Quaternion.Euler(0, -25, 0);

        Forge.Ring(transform, Vector3.zero, .19f, .016f, .016f, Forge.Mat("38201B"));
        for (int sign = -1; sign <= 1; sign += 2)
        {
            Forge.Ring(transform, Vector3.up * (sign * .058f), .008f, .022f, .022f, brass);
            Forge.Ring(transform, Vector3.up * (sign * .078f), .033f, .019f, .019f, ebony);
            Forge.Ring(transform, Vector3.up * (sign * .093f), .005f, .024f, .024f, brass);
        }
        Forge.Box(transform, new Vector3(-.023f, RestHeight - .01f, 0), new Vector3(.025f, .005f, .028f), brass);
        var seal = Forge.Group(transform, "King seal", new Vector3(0, .152f, -.008f));
        var axis = Quaternion.Euler(90, 0, 0);
        Forge.Ring(seal, Vector3.zero, .007f, .027f, .029f, brass, 24).localRotation = axis;
        Forge.Ring(seal, Vector3.back * .004f, .003f, .023f, .023f, ebony, 24).localRotation = axis;
        var king = ChessWood.Make(seal, "king", .036f, ivory, sides: 24);
        king.localPosition = new Vector3(0, -.017f, -.006f);
        king.localScale = new Vector3(.036f, .036f, .008f);
    }

    /// <summary>양쪽 활대의 나뭇결과 황동 테두리가 함께 휘도록 두 자세에 같은 단면을 연결한다.</summary>
    void BuildLimbs()
    {
        Vector2[] shape = {
            new(1,.5f), new(.72f,1), new(-.72f,1), new(-1,.5f), new(-1,-.50f),
            new(-.86f,-.87f), new(-.70f,-.98f), new(-.12f,-1), new(.12f,-1),
            new(.7f,-.98f), new(.86f,-.87f), new(1,-.5f)
        };
        int sides = shape.Length;
        relaxed = new Vector3[Sections.Length * sides * 2];
        bent = new Vector3[relaxed.Length];
        vertices = new Vector3[relaxed.Length];
        var indices = new List<int>[] { new(), new(), new(), new() };
        for (int half = 0; half < 2; half++)
        for (int i = 0; i < Sections.Length; i++)
        {
            int start = (half * Sections.Length + i) * sides;
            var section = Sections[i];
            for (int j = 0; j < sides; j++)
            {
                int v = start + j;
                float x = shape[j].x * section.width;
                float z = shape[j].y * section.depth;
                float sign = half == 0 ? 1 : -1;
                relaxed[v] = new Vector3(sign * x, sign * section.y, z + section.z);
                bent[v] = new Vector3(sign * x, sign * section.drawnY, z + section.drawnZ);
                if (i == 0) continue;
                int n = start + (j + 1) % sides;
                bool gilded = i is 2 or 7 or 18 or 21 or 22 || j is 5 or 9;
                int slot = gilded ? 2 : j == 7 && i >= 8 ? 3 : j is 6 or 7 or 8 ? 0 : 1;
                indices[slot].AddRange(new[] { v - sides, v, n, v - sides, n, n - sides });
            }
        }
        limbs = new Mesh { name = "Recurve", vertices = relaxed, subMeshCount = indices.Length };
        limbs.MarkDynamic();
        for (int i = 0; i < indices.Length; i++) limbs.SetTriangles(indices[i], i);
        var part = Forge.Group(transform, "Recurve", Vector3.zero);
        part.gameObject.AddComponent<MeshFilter>().sharedMesh = limbs;
        part.gameObject.AddComponent<MeshRenderer>().sharedMaterials = new[] { walnut, ebony, brass, ivory };
    }

    void BuildArrow(Material steel)
    {
        arrow = Forge.Group(transform, "Arrow", Vector3.zero);
        void Shaft(float start, float end, float radius, Material mat)
        {
            var segment = Forge.Ring(arrow, Vector3.forward * ((start + end) * .5f), end - start, radius, radius, mat);
            segment.localRotation = Quaternion.Euler(90, 0, 0);
        }
        Shaft(0, .794f, .007f, walnut);
        Shaft(.006f, .026f, .008f, brass);
        Shaft(.138f, .147f, .0076f, brass);
        Shaft(.745f, .752f, .008f, ivory);
        Shaft(.758f, .793f, .009f, brass);
        Vector3[] head = { new(0,0,ArrowLength), new(-.026f,0,.77f), new(0,.009f,.789f),
            new(.026f,0,.77f), new(0,-.009f,.789f), new(0,0,.782f) };
        var point = Forge.MeshPart(arrow, "Broadhead", head, new[] {
            0,2,1, 0,3,2, 0,4,3, 0,1,4, 5,1,2, 5,2,3, 5,3,4, 5,4,1 }, steel);
        point.localRotation = Quaternion.Euler(0, 0, -23);
        Vector3[] plume = { new(0,.006f,.03f), new(0,.023f,.021f), new(0,.022f,.074f), new(0,.006f,.14f),
            new(0,.006f,.03f), new(0,.023f,.021f), new(0,.022f,.074f), new(0,.006f,.14f) };
        for (int i = 0; i < 3; i++)
        {
            var feather = Forge.MeshPart(arrow, "Fletching", plume, new[] { 0,1,2, 2,3,0, 4,6,5, 6,4,7 }, i == 0 ? brass : ivory);
            feather.localRotation = Quaternion.Euler(0, 0, 120 * i);
        }
    }

    public void Pose(float pull, float release, float lower, float clock, float movement, Vector2 look)
    {
        sway = Vector2.Lerp(sway, Vector2.ClampMagnitude(look, 32), 1 - Exp(-16 * Time.deltaTime));
        // 시위가 먼저 튕기고 손은 직전의 조준 자세에서 천천히 돌아온다.
        if (release <= 0 || pull > 0) lastDraw = pull;
        float aim = Max(pull, lastDraw * SmoothStep(0, 1, release));
        float shake = Sin(PI * release * 4) * release;
        var offset = new Vector3(Sin(clock * 9) * movement * .012f - sway.x * .0006f,
            Sin(clock * 18) * movement * .008f + Sin(clock * 2.1f) * .003f - sway.y * .0005f, 0);
        transform.localPosition = Vector3.Lerp(new Vector3(.27f,-.225f,.54f), new Vector3(.155f,-.158f,.61f), aim)
            + offset * (1 - aim * .75f) + new Vector3(0, -1.25f * lower, .025f * shake);
        transform.localRotation = Quaternion.Euler(8 - 7 * aim + 4 * shake, 4, -17 + 5 * aim - 3 * shake);

        arrow.gameObject.SetActive(release < .2f);
        float flex = pull + shake * .12f;
        if (flex == lastFlex) return;
        lastFlex = flex;
        for (int i = 0; i < vertices.Length; i++)
            vertices[i] = Vector3.LerpUnclamped(relaxed[i], bent[i], flex);
        limbs.vertices = vertices;
        limbs.RecalculateNormals();
        limbs.RecalculateBounds();

        var nock = new Vector3(-.027f, RestHeight, -.154f - .40f * pull + .038f * shake);
        arrow.localPosition = nock;
        for (int i = 0; i < strings.Length; i++)
        {
            var tip = Sections[^3];
            var end = new Vector3(0, (1 - 2 * i) * LerpUnclamped(tip.y, tip.drawnY, flex),
                LerpUnclamped(tip.z, tip.drawnZ, flex));
            strings[i].localPosition = (nock + end) * .5f;
            strings[i].localRotation = Quaternion.FromToRotation(Vector3.up, end - nock);
            strings[i].localScale = new Vector3(1, (end - nock).magnitude, 1);
        }
    }
}
