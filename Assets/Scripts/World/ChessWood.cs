using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

/// <summary>선반에서 깎은 듯한 기물의 윤곽을 높이 1 기준으로 회전시켜 만든다.</summary>
public static class ChessWood
{
    static readonly Dictionary<(string piece, int sides), Mesh> pieces = new();
    static Shader lacquer;
    static Texture2D grain;

    /// <summary>체스판과 기물이 공유하는 나뭇결 격자의 네 모서리 값을 한 텍셀에 저장한다.</summary>
    internal static Texture2D Grain()
    {
        if (grain) return grain;
        const int width = 384, height = 96;
        grain = new Texture2D(width, height, TextureFormat.RGBAFloat, false, true)
        {
            name = "Wood grain", filterMode = FilterMode.Point
        };

        // WoodNoise.hlsl의 해시와 같은 식이다. 판 가장자리와 기물 UV의 저주파 영역만 미리 계산한다.
        static float Hash(int x, int y)
        {
            static float Frac(float value) => value - Floor(value);
            float a = Frac(x * .1031f), b = Frac(y * .1030f), c = Frac(x * .0973f);
            float d = a * (b + 33.33f) + b * (c + 33.33f) + c * (a + 33.33f);
            return Frac(((a + d) + (b + d)) * (c + d));
        }

        var pixels = grain.GetPixelData<Vector4>(0);
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            int u = x - 128, v = y - 32;
            pixels[y * width + x] = new Vector4(Hash(u, v), Hash(u + 1, v), Hash(u, v + 1), Hash(u + 1, v + 1));
        }
        grain.Apply(false, true);
        return grain;
    }

    public static Material Material(string hex, float gloss = .52f)
    {
        if (!lacquer) lacquer = Resources.Load<Shader>("Shaders/TurnedWood");
        ColorUtility.TryParseHtmlString(hex.StartsWith("#") ? hex : "#" + hex, out Color tone);
        var wood = new Material(lacquer) { name = "Lacquer " + hex };
        wood.SetTexture("_Grain", Grain());
        wood.SetColor("_BaseColor", tone);
        wood.SetFloat("_Gloss", gloss);
        return wood;
    }

    public static Transform Make(Transform parent, string piece, float height, Material mat, int sides = 72)
    {
        if (!pieces.TryGetValue((piece, sides), out Mesh mesh) || !mesh)
        {
            mesh = Turn(piece, sides);
            mesh.UploadMeshData(true);
            pieces[(piece, sides)] = mesh;
        }
        return Mount(parent, piece, height, mat, mesh);
    }

    internal static Transform Mount(Transform parent, string piece, float height, Material mat, Mesh mesh)
    {
        var root = Forge.Group(parent, piece, Vector3.zero);
        root.localScale = Vector3.one * height;
        root.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        root.gameObject.AddComponent<MeshRenderer>().sharedMaterial = mat;

        if (piece == "king")
        {
            Forge.Box(root, new Vector3(0, .918f, 0), new Vector3(.048f, .164f, .053f), mat);
            Forge.Box(root, new Vector3(0, .943f, 0), new Vector3(.134f, .048f, .052f), mat);
        }
        else if (piece == "rook")
        {
            for (int i = 0; i < 6; i++)
            {
                var rotation = Quaternion.Euler(0, i * 60, 0);
                Forge.Box(root, rotation * new Vector3(0, .946f, .189f), new Vector3(.132f, .108f, .109f), mat)
                    .localRotation = rotation;
            }
        }
        return root;
    }

    internal static Mesh Turn(string kind, int sides)
    {
        float width = kind == "pawn" ? .31f : kind == "rook" ? .305f : .244f;
        var profile = new List<Vector2>();
        void Add(float y, float r) => profile.Add(new Vector2(width * r, y));

        // 받침 아래 펠트, 바깥 테두리, 볼록한 굽과 가는 홈
        Add(0, 0); Add(0, .91f); Add(.009f, .928f); Add(.018f, .928f);
        Add(.018f, .96f); Add(.023f, .986f); Add(.033f, 1);
        Add(.059f, 1); Add(.07f, .982f); Add(.076f, .946f);
        Add(.079f, .91f); Add(.083f, .907f); Add(.088f, .938f);
        Add(.099f, .955f); Add(.115f, .956f); Add(.13f, .937f);
        Add(.15f, .886f); Add(.17f, .815f); Add(.198f, .67f);
        Add(.207f, .648f); Add(.214f, .65f); Add(.22f, .712f);
        Add(.235f, .716f); Add(.242f, .69f); Add(.245f, .595f);

        if (kind == "rook")
        {
            Add(.27f, .572f); Add(.29f, .59f); Add(.304f, .69f); Add(.332f, .69f);
            Add(.34f, .61f); Add(.666f, .54f); Add(.68f, .62f); Add(.699f, .625f);
            Add(.71f, .59f); Add(.75f, .775f); Add(.768f, .816f);
            Add(.897f, .816f); Add(.907f, .8f); Add(.907f, .4f); Add(.88f, .4f); Add(.88f, 0);
        }
        else
        {
            bool pawn = kind == "pawn";
            float neck = pawn ? .563f : .607f;
            Add(.256f, .537f); Add(.282f, .48f); Add(.32f, .426f);
            Add(.38f, .37f); Add(.458f, .331f); Add(neck - .044f, .326f);
            Add(neck - .02f, .34f); Add(neck, .392f);
            Add(neck + .014f, .522f); Add(neck + .021f, .616f);
            Add(neck + .03f, .659f); Add(neck + .047f, .66f);
            Add(neck + .055f, .64f); Add(neck + .06f, .44f);
            Add(neck + .07f, .388f);
            if (pawn)
            {
                for (int i = -11; i <= 18; i++)
                {
                    // 저공 전열의 작은 폰은 목과의 접점은 그대로 두고 머리를 경도와 같은 15도 간격으로 깎는다.
                    if (sides == 24 && i != -11 && i % 3 != 0) continue;
                    float a = i * PI / 36;
                    Add(.806f + .194f * Sin(a), .194f / width * Cos(a));
                }
            }
            else
            {
                Add(.681f, .44f); Add(.686f, .56f); Add(.706f, .56f);
                Add(.71f, .48f); Add(.724f, .425f);
                if (kind == "king")
                {
                    Add(.75f, .45f); Add(.797f, .566f); Add(.811f, .576f);
                    Add(.821f, .574f); Add(.824f, .48f); Add(.829f, .44f);
                    Add(.846f, .38f); Add(.858f, .255f); Add(.862f, .13f); Add(.862f, 0);
                }
                else
                {
                    if (kind == "queen")
                    {
                        Add(.761f, .478f); Add(.816f, .598f); Add(.853f, .711f);
                        Add(.861f, .714f); Add(.865f, .532f); Add(.9f, .45f);
                    }
                    else
                    {
                        Add(.73f, .486f); Add(.77f, .552f); Add(.805f, .546f);
                        Add(.843f, .476f); Add(.88f, .353f);
                    }
                    Add(.921f, .274f); Add(.937f, .127f); Add(.957f, .169f);
                    Add(.977f, .157f); Add(.993f, .1f); Add(1, 0);
                }
            }
        }

        var radial = new Vector2[sides];
        for (int j = 0; j < sides; j++)
        {
            float a = 2 * PI * j / sides;
            radial[j] = new Vector2(Cos(a), Sin(a));
        }
        var points = new Vector3[profile.Count * sides];
        var triangles = new int[(profile.Count - 1) * sides * 6];
        int index = 0;
        for (int i = 0; i < profile.Count; i++)
        for (int j = 0; j < sides; j++)
        {
            int v = i * sides + j, next = i * sides + (j + 1) % sides;
            points[v] = new Vector3(radial[j].x * profile[i].x, profile[i].y, radial[j].y * profile[i].x);
            if (i == 0) continue;
            triangles[index++] = v - sides; triangles[index++] = v; triangles[index++] = next;
            triangles[index++] = v - sides; triangles[index++] = next; triangles[index++] = next - sides;
        }
        var mesh = new Mesh { name = kind, vertices = points, triangles = triangles };
        mesh.RecalculateNormals();
        return mesh;
    }
}
