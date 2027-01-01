using UnityEngine;
using UnityEngine.Rendering;

/// <summary>체스판과 주변의 기물, 실내 조명을 구성한다.</summary>
public sealed class Court : MonoBehaviour
{
    public const float PlayerLimit = 23.5f;

    public static Vector3 ClampPlayer(Vector3 p) =>
        new(Mathf.Clamp(p.x, -PlayerLimit, PlayerLimit), 0, Mathf.Clamp(p.z, -PlayerLimit, PlayerLimit));

    public void Build(Shader sky, bool training = false)
    {
        RenderSettings.skybox = new Material(sky);
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(.37f, .46f, .57f);
        RenderSettings.ambientEquatorColor = new Color(.23f, .27f, .35f);
        RenderSettings.ambientGroundColor = new Color(.32f, .21f, .15f);
        RenderSettings.reflectionIntensity = .34f;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(.036f, .069f, .093f);
        RenderSettings.fogStartDistance = 27;
        RenderSettings.fogEndDistance = 76;

        var key = LightFrom("Window", new Vector3(-.84f, 1, -.5f), new Color(1, .86f, .69f), 2.06f);
        key.shadows = LightShadows.Soft;
        key.shadowStrength = .88f;
        key.shadowBias = .33f;
        key.shadowNormalBias = .2f;
        RenderSettings.sun = key;
        LightFrom("Rim", new Vector3(.45f, .49f, 1), new Color(1, .70f, .40f), 1.24f);
        LightFrom("Fill", new Vector3(.9f, .25f, -.47f), new Color(.46f, .69f, 1), .46f);

        // 밝은 체스판과 그 아래의 어두운 테이블을 분리해 전투 영역의 끝을 드러낸다.
        const float edge = 25.4f;
        Vector3[] corners = {
            new(-edge, 0, -edge), new(-edge, 0, edge), new(edge, 0, edge), new(edge, 0, -edge)
        };
        var veneer = new Material(Resources.Load<Shader>("Shaders/Board"));
        veneer.SetTexture("_Grain", ChessWood.Grain());
        veneer.SetFloat("_PlayerLimit", PlayerLimit);
        Forge.MeshPart(transform, "Inlaid veneer", corners, new[] { 0, 1, 2, 0, 2, 3 }, veneer);
        Forge.Box(transform, new(0, -.65f, 0), new(edge * 2, 1.28f, edge * 2), Forge.Mat("29160F"));
        Forge.Box(transform, new(0, -2, 0), new(175, 1.42f, 175), Forge.Mat("100F10", 0, .19f));

        var ebony = ChessWood.Material("1B1413", .29f);
        var walnut = ChessWood.Material("48291A", .26f);
        if (training)
        {
            // 정면에 표적과 혼동할 수 있는 배경 기물을 두지 않는다.
            Piece("pawn", 11, -53, 16, walnut);
            Piece("rook", 19, 53, 11, ebony);
        }
        else
        {
            Piece("king", 24, -39, 44, ebony);
            Piece("pawn", 13, -28, 52, walnut);
            Piece("bishop", 22, 33, 47, ebony);
            Piece("pawn", 12, 43, 34, walnut);
        }
        Piece("queen", 22, 56, -10, ebony);
        Piece("rook", 16, 23, -48, walnut);
        Piece("pawn", 14, 12, -54, ebony);
        Piece("king", 25, -34, -42, ebony);
        Piece("bishop", 19, -52, 0, walnut);
    }

    /// <summary>이동 한계에 바짝 붙어도 보이도록 체크무늬를 바닥 금선 바깥에 세운다.</summary>
    public GameObject BuildBoundary()
    {
        const float edge = PlayerLimit + .5f;
        var root = Forge.Group(transform, "Court boundary", Vector3.zero);
        var material = new Material(Resources.Load<Shader>("Shaders/CourtBoundary"));
        material.SetFloat("_PlayerLimit", PlayerLimit);
        Vector3[] vertices = {
            new(-edge, 0, edge), new(-edge, 4, edge), new(edge, 4, edge), new(edge, 0, edge)
        };
        var side = Forge.MeshPart(root, "Checker veil", vertices, new[] { 0, 1, 2, 0, 2, 3 }, material);
        side.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        for (int i = 1; i < 4; i++)
            Instantiate(side, root, false).localRotation = Quaternion.Euler(0, 90 * i, 0);
        return root.gameObject;
    }

    void Piece(string piece, float height, float x, float z, Material material)
    {
        var model = ChessWood.Make(transform, piece, height, material, sides: 48);
        model.localPosition = new Vector3(x, -1.29f, z);
        foreach (var part in model.GetComponentsInChildren<MeshRenderer>())
            part.shadowCastingMode = ShadowCastingMode.Off;
    }

    Light LightFrom(string label, Vector3 direction, Color color, float intensity)
    {
        Transform source = Forge.Group(transform, label, Vector3.zero);
        source.rotation = Quaternion.LookRotation(-direction);
        var light = source.gameObject.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = color;
        light.intensity = intensity;
        return light;
    }
}
