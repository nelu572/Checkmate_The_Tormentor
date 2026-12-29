using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading.Tasks;
using UnityEditor;

/// <summary>공식 butler로 체크메이트의 브라우저 실행 채널을 갱신한다.</summary>
static class ItchPublisher
{
    internal const string GameUrl = "https://nelu572.itch.io/checkmate-the-tormentor";
    const string Channel = "nelu572/checkmate-the-tormentor:html5";
    const string Download = "https://broth.itch.zone/butler/windows-amd64/15.32.0/archive/default";
    const string ButlerHash = "C3358DECBF3AC585833CE12B464C084D7049D51928FB57087A22A6FD2911BC98";

    internal static async Task Push(string zip)
    {
        int progress = Progress.Start("Checkmate · itch.io", "배포 도구 확인 중");
        try
        {
            string butler = await GetButler();
            string credentials = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".config", "itch", "butler_creds");
            if (!File.Exists(credentials) && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("BUTLER_API_KEY")))
            {
                Progress.Report(progress, -1, "브라우저에서 itch.io 로그인을 완료해 주세요.");
                await Execute(butler, "login", "itch.io 계정 연결에 실패했습니다.");
            }

            Progress.Report(progress, -1, "웹 빌드 변경분 업로드 중");
            await Execute(butler, $"push --if-changed \"{zip}\" {Channel}",
                "itch.io 업로드에 실패했습니다. 네트워크와 계정 권한을 확인한 뒤 'itch.io 업로드'로 다시 시도해 주세요.");
        }
        finally
        {
            Progress.Remove(progress);
        }
    }

    static async Task<string> GetButler()
    {
        if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            throw new PlatformNotSupportedException("현재 itch.io 업로드는 Windows 에디터에서 지원합니다.");

        string path = Path.GetFullPath("Library/CheckmatePublisher/butler.exe");
        if (File.Exists(path) && Verified(File.ReadAllBytes(path))) return path;

        using var client = new HttpClient();
        byte[] bytes = await client.GetByteArrayAsync(Download);
        using var archive = new ZipArchive(new MemoryStream(bytes));
        using var entry = archive.GetEntry("butler.exe").Open();
        using var exe = new MemoryStream();
        entry.CopyTo(exe);
        byte[] binary = exe.ToArray();
        if (!Verified(binary)) throw new InvalidDataException("butler 검증에 실패해 설치를 중단했습니다.");
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, binary);
        return path;
    }

    static bool Verified(byte[] binary)
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(binary)).Replace("-", "") == ButlerHash;
    }

    static async Task Execute(string exe, string arguments, string error)
    {
        // 로그인 주소와 인증 정보가 Unity 콘솔이나 빌드 로그에 남지 않도록 한다.
        using var process = Process.Start(new ProcessStartInfo(exe, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        });
        await Task.WhenAll(process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync(),
            Task.Run(() => process.WaitForExit()));
        if (process.ExitCode != 0) throw new InvalidOperationException(error + " (butler " + process.ExitCode + ")");
    }
}
