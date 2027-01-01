using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>플랫폼별 URP 설정을 기준으로 게임의 렌더링 해상도와 그림자 품질을 조절한다.</summary>
internal static class GraphicsPreset
{
    static UniversalRenderPipelineAsset original, runtime;

    public static void Apply(int quality)
    {
        if (!runtime)
        {
            // 기본 품질에서는 렌더 파이프라인을 교체할 필요가 없다.
            if (quality == 2 || !Application.isPlaying) return;

            original = (UniversalRenderPipelineAsset)QualitySettings.renderPipeline;
            runtime = Object.Instantiate(original);
            runtime.hideFlags = HideFlags.HideAndDontSave;
            QualitySettings.renderPipeline = runtime;
            Application.quitting += Restore;
#if UNITY_EDITOR
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += Restore;
#endif
        }

        // PC 1.0, WebGL 0.8에서 출발하며 품질을 다시 바꿔도 배율이 누적되지 않는다.
        int resolution = original.mainLightShadowmapResolution;
        var (scale, distance, shadowMap) = quality switch
        {
            0 => (.75f, 34f, 512),
            1 => (.875f, 42f, resolution / 2),
            _ => (1f, original.shadowDistance, resolution)
        };
        runtime.renderScale = original.renderScale * scale;
        runtime.shadowDistance = Mathf.Min(original.shadowDistance, distance);
        runtime.mainLightShadowmapResolution = shadowMap;
        runtime.shadowCascadeCount = quality == 2 ? original.shadowCascadeCount : Mathf.Min(2, original.shadowCascadeCount);
    }

    static void Restore()
    {
        Application.quitting -= Restore;
        if (QualitySettings.renderPipeline == runtime) QualitySettings.renderPipeline = original;
#if UNITY_EDITOR
        UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= Restore;
        Object.DestroyImmediate(runtime);
#else
        Object.Destroy(runtime);
#endif
        original = runtime = null;
    }
}
