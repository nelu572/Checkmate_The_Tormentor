using UnityEngine;
using UnityEngine.Rendering;

/// <summary>거신병의 공격 범위와 검격, 나무 파편을 표시한다.</summary>
public sealed class CombatEffects : MonoBehaviour
{
    struct Fragment
    {
        public Transform body;
        public MeshRenderer renderer;
        public Vector3 velocity;
        public Vector3 size;
        public float remaining;
        public bool chip;
    }

    readonly Fragment[] fragments = new Fragment[48];
    int next;
    Material gold, white, walnut, warning;
    Transform zone;

    public void Build()
    {
        gold = Forge.Mat("FF9528", 0, .25f, 3);
        white = Forge.Mat("FFDF9E", 0, .25f, 3.7f);
        walnut = Forge.Mat("83512F", .04f);
        Transform debris = Forge.Group(transform, "Fragments", Vector3.zero);
        for (int i = 0; i < fragments.Length; i++)
        {
            var body = Forge.Box(debris, Vector3.zero, Vector3.one, gold);
            var renderer = body.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.enabled = false;
            fragments[i] = new Fragment { body = body, renderer = renderer };
        }

        warning = new Material(Resources.Load<Shader>("CombatWarning"));
        Vector3[] corners = { new(-1, 0, -1), new(-1, 0, 1), new(1, 0, 1), new(1, 0, -1) };
        zone = Forge.MeshPart(transform, "Impact area", corners, new[] { 0, 1, 2, 0, 2, 3 }, warning);
        zone.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        zone.gameObject.SetActive(false);
    }

    public void Warning(string action, Vector3 center, Quaternion rotation, float radius, float progress)
    {
        if (action == "none")
        {
            if (zone.gameObject.activeSelf) zone.gameObject.SetActive(false);
            return;
        }

        center.y = .032f;
        zone.SetPositionAndRotation(center, rotation);
        zone.localScale = Vector3.one * (radius + .6f);
        warning.SetVector("_Attack", new Vector4(radius, Mathf.Clamp01(progress),
            action == "sweep" ? 1 : 0, action == "wave" ? 1 : 0));
        if (!zone.gameObject.activeSelf) zone.gameObject.SetActive(true);
    }

    public void Sparks(Vector3 point, bool heavy)
    {
        for (int i = 0; i < (heavy ? 32 : 15); i++)
        {
            ref Fragment f = ref fragments[next];
            next = (next + 1) % fragments.Length;
            f.chip = (heavy && i % 2 == 0) || (!heavy && i % 3 == 0);
            f.renderer.sharedMaterial = f.chip ? walnut : (i % 3 == 0 ? white : gold);
            f.renderer.enabled = true;

            float angle = Random.value * Mathf.PI * 2;
            var outward = new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle));
            f.body.position = point + outward * (heavy ? Random.Range(.3f, 1.3f) : .05f) + Vector3.up * .11f;
            f.velocity = outward * Random.Range(1.9f, heavy ? 9f : 6f)
                + Vector3.up * (heavy ? Random.Range(2.5f, 8.5f) : Random.Range(-1.8f, 5.4f));
            f.remaining = f.chip ? .64f : Random.Range(.13f, .31f);
            f.size = f.chip ? new Vector3(.48f, .25f, 1.7f) * Random.Range(.08f, heavy ? .25f : .135f)
                : new Vector3(.027f, .03f, Random.Range(.15f, .42f));
            f.body.localScale = f.size;
            f.body.rotation = Quaternion.LookRotation(f.velocity);
        }
    }

    public void Tick(float dt)
    {
        for (int i = 0; i < fragments.Length; i++)
        {
            ref Fragment f = ref fragments[i];
            if (f.remaining <= 0) continue;
            f.remaining -= dt;
            if (f.remaining <= 0 || f.body.position.y < 0)
            {
                f.remaining = 0;
                f.renderer.enabled = false;
                continue;
            }

            f.velocity.y -= 25 * dt;
            f.body.position += f.velocity * dt;
            if (f.chip)
                f.body.Rotate(420 * dt, 200 * dt, 0);
            else
                f.body.rotation = Quaternion.LookRotation(f.velocity);
            f.body.localScale = f.size * Mathf.Clamp01(f.remaining * 6);
        }
    }

    public void ResetEffects()
    {
        zone.gameObject.SetActive(false);
        for (int i = 0; i < fragments.Length; i++)
        {
            fragments[i].remaining = 0;
            fragments[i].renderer.enabled = false;
        }
    }
}
