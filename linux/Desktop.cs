using System.Diagnostics;
namespace Ahna;

// 리눅스 데스크톱(KDE Plasma · SteamOS 데스크톱 모드, GNOME 등)과 이어 주는 작은 도구들.
// 설치할 것 없이 데스크톱에 이미 있는 프로그램(kdialog · zenity · notify-send · gdbus · xdg-open)을 찾아 씁니다.
internal static class Desktop
{
    static readonly string[] PathDirs = (Environment.GetEnvironmentVariable("PATH") ?? "/usr/bin:/bin").Split(':', StringSplitOptions.RemoveEmptyEntries);
    public static string? Which(string name) => PathDirs.Select(d => Path.Combine(d, name)).FirstOrDefault(File.Exists);

    /// 프로그램을 실행하고 표준 출력과 종료 코드를 돌려줍니다(셸을 거치지 않아 인자에 무엇이 들어가도 안전).
    public static async Task<(int Code, string Output)> Run(string program, IEnumerable<string> arguments, TimeSpan? timeout = null)
    {
        var start = new ProcessStartInfo(program) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in arguments) start.ArgumentList.Add(a);
        using var process = Process.Start(start) ?? throw new InvalidOperationException(program + "을(를) 실행하지 못했습니다.");
        var output = process.StandardOutput.ReadToEndAsync();
        _ = process.StandardError.ReadToEndAsync();
        using var cts = new CancellationTokenSource(timeout ?? TimeSpan.FromHours(1));
        try { await process.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException) { try { process.Kill(true); } catch { } return (-1, ""); }
        return (process.ExitCode, await output);
    }
    public static void Start(string program, params string[] arguments)
    {
        try
        {
            var start = new ProcessStartInfo(program) { UseShellExecute = false };
            foreach (var a in arguments) start.ArgumentList.Add(a);
            Process.Start(start)?.Dispose();
        }
        catch { }
    }

    /// 아나 화면을 주소창 없는 앱 창으로: Chrome·Chromium·Edge·Brave의 --app 모드(설치된 것, Flatpak 포함). 없으면 기본 브라우저.
    public static void OpenApp(string url)
    {
        var flag = "--app=" + url;
        foreach (var name in new[] { "google-chrome", "google-chrome-stable", "chromium", "chromium-browser", "microsoft-edge", "microsoft-edge-stable", "brave-browser" })
            if (Which(name) is { } browser) { Start(browser, flag); return; }
        if (Which("flatpak") is { } flatpak)
            foreach (var id in new[] { "com.google.Chrome", "org.chromium.Chromium", "com.microsoft.Edge", "com.brave.Browser" })
                if (Directory.Exists("/var/lib/flatpak/app/" + id) || Directory.Exists(Path.Combine(Home, ".local/share/flatpak/app", id)))
                { Start(flatpak, "run", id, flag); return; }
        Open(url);
    }

    /// 브라우저로 주소 열기, 파일 관리자로 폴더 열기
    public static void Open(string target)
    {
        if (Which("xdg-open") is { } xdg) Start(xdg, target);
        else if (Which("kde-open") is { } kde) Start(kde, target);
        else if (Which("gio") is { } gio) Start(gio, "open", target);
    }

    public static void Notify(string title, string text)
    {
        if (text.Length > 300) text = text[..300];
        if (Which("notify-send") is { } send) Start(send, "--app-name=아나", "--icon=" + Icon, title, text);
        else if (Which("kdialog") is { } kd) Start(kd, "--title", title, "--passivepopup", text, "6");
        else if (Which("gdbus") is { } gdbus)
            Start(gdbus, "call", "--session", "--dest", "org.freedesktop.Notifications", "--object-path", "/org/freedesktop/Notifications",
                "--method", "org.freedesktop.Notifications.Notify", "아나", "0", Icon, title, text, "[]", "{}", "6000");
    }
    static string Icon => Path.Combine(AppContext.BaseDirectory, "ahna.png");
    static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// 보낼 파일 고르기(여러 개). 취소하면 null.
    public static async Task<string[]?> PickFiles()
    {
        (int Code, string Output) r;
        if (Which("kdialog") is { } kd) r = await Run(kd, ["--title", "아나 · 보낼 파일", "--getopenfilename", Home, "--multiple", "--separate-output"]);
        else if (Which("zenity") is { } zen) r = await Run(zen, ["--file-selection", "--title=아나 · 보낼 파일", "--multiple", "--separator=\n"]);
        else throw new InvalidOperationException("파일 선택 창(kdialog 또는 zenity)이 없습니다. 아나 화면에 파일을 끌어다 놓아 보내세요.");
        if (r.Code != 0) return null;
        var files = r.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(Path.IsPathFullyQualified).ToArray();
        return files.Length == 0 ? null : files;
    }
    /// 받을 폴더 고르기. 취소하면 null.
    public static async Task<string?> PickFolder(string current)
    {
        (int Code, string Output) r;
        if (Which("kdialog") is { } kd) r = await Run(kd, ["--title", "아나 · 받을 폴더", "--getexistingdirectory", Directory.Exists(current) ? current : Home]);
        else if (Which("zenity") is { } zen) r = await Run(zen, ["--file-selection", "--directory", "--title=아나 · 받을 폴더"]);
        else return null;
        var path = r.Output.Trim();
        return r.Code == 0 && Path.IsPathFullyQualified(path) ? path : null;
    }
    /// 예/아니오 묻기(시간이 지나면 아니오). 묻는 창이 없으면 아니오.
    public static async Task<bool> Ask(string title, string text, TimeSpan timeout)
    {
        if (Which("kdialog") is { } kd) return (await Run(kd, ["--title", title, "--yesno", text, "--yes-label", "받기", "--no-label", "거절"], timeout)).Code == 0;
        if (Which("zenity") is { } zen) return (await Run(zen, ["--question", "--title=" + title, "--text=" + text, "--ok-label=받기", "--cancel-label=거절", "--timeout=" + (int)timeout.TotalSeconds])).Code == 0;
        return false;
    }

    // 로그인 시 자동 시작: ~/.config/autostart/ahna-open.desktop
    static string AutostartPath => Path.Combine(Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } c ? c : Path.Combine(Home, ".config"), "autostart", "ahna-open.desktop");
    public static bool Autostart => File.Exists(AutostartPath);
    public static void SetAutostart(bool on)
    {
        if (!on) { File.Delete(AutostartPath); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(AutostartPath)!);
        File.WriteAllText(AutostartPath, $"""
            [Desktop Entry]
            Type=Application
            Name=아나
            Comment=로그인하면 아나가 뒤에서 켜져 파일을 받습니다
            Exec="{Environment.ProcessPath}" --background
            Icon={Icon}
            Terminal=false
            X-GNOME-Autostart-enabled=true
            """ + "\n");
    }
}
