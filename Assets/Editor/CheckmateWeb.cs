using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.Callbacks;
using UnityEngine;

/// <summary>현재 프로젝트의 웹 빌드와 itch.io 배포를 실행하는 에디터 메뉴이다.</summary>
static class CheckmateWeb
{
    const string BuildMenu = "Checkmate/Web 빌드";
    const string UploadMenu = "Checkmate/itch.io 업로드";
    const string PublishMenu = "Checkmate/Web 빌드 및 배포";
    const string PreviousTarget = "CheckmateWeb.PreviousTarget";
    const string UploadAfterBuild = "CheckmateWeb.UploadAfterBuild";
    const string Output = "Builds/Itch/Checkmate";
    const string Release = "Builds/Itch/Checkmate-Web.zip";
    static readonly string[] RequiredFiles =
    {
        "index.html", "Build/Checkmate.loader.js", "Build/Checkmate.data.gz",
        "Build/Checkmate.framework.js.gz", "Build/Checkmate.wasm.gz",
        "TemplateData/style.css", "CheckmateUI-OFL.txt"
    };
    static bool busy;

    [MenuItem(BuildMenu, false, 10)]
    static void Build() => StartBuild(false);

    [MenuItem(UploadMenu, false, 11)]
    static void Upload() => Run(false, true);

    [MenuItem(PublishMenu, false, 12)]
    static void Publish() => StartBuild(true);

    [MenuItem(BuildMenu, true)]
    [MenuItem(UploadMenu, true)]
    [MenuItem(PublishMenu, true)]
    static bool Available() => !busy && !EditorApplication.isCompiling &&
        !EditorApplication.isPlayingOrWillChangePlaymode && !BuildPipeline.isBuildingPlayer &&
        SessionState.GetInt(PreviousTarget, -1) == -1;

    static void StartBuild(bool upload)
    {
        if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.WebGL, BuildTarget.WebGL))
        {
            EditorUtility.DisplayDialog("Web 빌드", "Unity Hub에서 WebGL Build Support를 설치해 주세요.", "확인");
            return;
        }
        if (!UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        var previous = EditorUserBuildSettings.activeBuildTarget;
        if (previous == BuildTarget.WebGL)
        {
            Run(true, upload);
            return;
        }

        // UNITY_WEBGL 분기가 다시 컴파일된 뒤에만 빌드를 시작한다.
        SessionState.SetInt(PreviousTarget, (int)previous);
        SessionState.SetBool(UploadAfterBuild, upload);
        if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL))
            SessionState.EraseInt(PreviousTarget);
    }

    [DidReloadScripts]
    static void OnScriptsLoaded()
    {
        if (SessionState.GetInt(PreviousTarget, -1) != -1)
            EditorApplication.update += ResumeBuild;
    }

    static void ResumeBuild()
    {
        // 창이 백그라운드여도 리페인트를 기다리지 않고 에셋 임포트가 끝나면 이어간다.
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        EditorApplication.update -= ResumeBuild;
        int previous = SessionState.GetInt(PreviousTarget, -1);
        bool upload = SessionState.GetBool(UploadAfterBuild, false);
        SessionState.EraseInt(PreviousTarget);
        SessionState.EraseBool(UploadAfterBuild);
        if (previous == -1 || EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL) return;
        Run(true, upload, (BuildTarget)previous);
    }

    static async void Run(bool build, bool upload, BuildTarget previous = BuildTarget.WebGL)
    {
        if (busy) return;
        busy = true;
        try
        {
            if (build) BuildWeb();
            if (upload)
            {
                ValidateRelease(Release);
                await ItchPublisher.Push(Path.GetFullPath(Release));
            }
            string message = upload ? "itch.io 동기화 완료 · 변경분은 서버 처리 후 반영" : "웹 빌드 완료";
            Debug.Log(message + "\n" + (upload ? ItchPublisher.GameUrl : Release));
            EditorWindow.focusedWindow?.ShowNotification(new GUIContent(message), 5);
        }
        catch (Exception e)
        {
            Debug.LogError(e.Message);
            EditorWindow.focusedWindow?.ShowNotification(new GUIContent("작업 실패 · 콘솔을 확인해 주세요."), 6);
        }
        finally
        {
            busy = false;
            if (previous != BuildTarget.WebGL)
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildPipeline.GetBuildTargetGroup(previous), previous);
        }
    }

    static void BuildWeb()
    {
        var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
        var compression = PlayerSettings.WebGL.compressionFormat;
        Debug.Log("웹 빌드 시작 · " + Output);
        try
        {
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            Directory.CreateDirectory(Output);
            var report = BuildPipeline.BuildPlayer(scenes, Output, BuildTarget.WebGL, BuildOptions.None);
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("웹 빌드를 완료하지 못했습니다. 콘솔을 확인해 주세요.");
        }
        finally
        {
            PlayerSettings.WebGL.compressionFormat = compression;
            // 빌드 중 디스크에 기록된 압축 설정도 원래 값으로 되돌린다.
            AssetDatabase.SaveAssets();
        }

        Package(Output, Release);
    }

    /// <summary>빌드와 압축이 모두 성공한 경우에만 재업로드용 ZIP을 교체한다.</summary>
    static void Package(string folder, string release)
    {
        string index = Path.Combine(folder, "index.html");
        string html = File.ReadAllText(index);
        const string canvas = "var canvas = document.querySelector(\"#unity-canvas\");";
        if (!html.Contains(canvas) || !html.Contains("</head>"))
            throw new InvalidDataException("Unity 기본 웹 템플릿을 확인해 주세요.");

        if (!html.Contains("id=\"checkmate-fit\""))
        {
            const string fit = @"<style id=""checkmate-fit"">
html,body{margin:0;overflow:hidden;background:#08070d;width:100%;height:100%}
#unity-container{position:fixed!important;inset:0!important;transform:none!important;width:100%!important;height:100%!important}
#unity-canvas{width:100%!important;height:100%!important;display:block;outline:none}
#unity-footer{display:none}
</style>";
            html = html.Replace("</head>", fit + "</head>").Replace(canvas, canvas +
                "\n      canvas.addEventListener(\"contextmenu\", e=>e.preventDefault());" +
                "\n      canvas.addEventListener(\"pointerdown\", ()=>canvas.focus());");
            File.WriteAllText(index, html);
        }
        File.Copy("Assets/Resources/Fonts/CheckmateUI-OFL.txt", Path.Combine(folder, "CheckmateUI-OFL.txt"), true);

        string next = release + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            ZipFile.CreateFromDirectory(folder, next, System.IO.Compression.CompressionLevel.Fastest, false);
            ValidateRelease(next);
            if (File.Exists(release)) File.Replace(next, release, null);
            else File.Move(next, release);
        }
        finally
        {
            File.Delete(next);
        }
    }

    static void ValidateRelease(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("먼저 Checkmate 메뉴에서 Web 빌드를 실행해 주세요.");
        using var zip = ZipFile.OpenRead(path);
        foreach (string name in RequiredFiles)
        {
            if (zip.GetEntry(name) is not { Length: > 0 })
                throw new InvalidDataException("웹 빌드에 필요한 파일이 없습니다.\n" + name);
        }

        // 빌드 폴더에 따로 둔 파일이나 디버그 자료가 함께 공개되는 것을 막는다.
        foreach (var entry in zip.Entries)
        {
            string name = entry.FullName;
            if (!RequiredFiles.Contains(name) && !name.StartsWith("TemplateData/") && !name.StartsWith("StreamingAssets/"))
                throw new InvalidDataException("웹 배포 대상이 아닌 파일이 있습니다.\n" + name);
        }
    }
}
