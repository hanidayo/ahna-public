using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Ahna.Remote;

namespace Ahna.Relay;

// 앱 업데이트 받아 두기: GitHub Releases(latest.json)를 1시간마다 확인하고, 새 버전이 있으면 앱 파일을 이 서버(/data/updates)에
// 받아 둡니다(SHA-256 확인). 자동 배포가 켜져 있으면 바로 이 서버의 latest.json을 바꾸고, 연결된 기기에 "update" 알림을 보냅니다.
// 앱은 이 서버의 latest.json을 보고 이 서버에서 파일을 받되, 같은 버전의 GitHub latest.json과 SHA-256이 같은지 확인합니다
// (서버가 파일을 바꿔치기할 수 없음). 서버에 업데이트가 없으면 앱은 GitHub에서 바로 받습니다.
sealed class UpdateState
{
    public bool Auto { get; set; } = true;
    /// 사용자에게 배포한 버전(이 서버의 latest.json)
    public string? Published { get; set; }
    /// 받아 둔 버전(파일이 다 있음)
    public string? Mirrored { get; set; }
    /// GitHub에서 마지막으로 본 최신 버전
    public string? Latest { get; set; }
    public DateTimeOffset? Checked { get; set; }
    public string? Error { get; set; }
}

sealed partial class UpdateMirror
{
    readonly string root, statePath, source, origin;
    readonly bool check;
    readonly HttpClient http = new(new SocketsHttpHandler { AllowAutoRedirect = true, MaxAutomaticRedirections = 6 }) { Timeout = TimeSpan.FromMinutes(30) };
    readonly SemaphoreSlim gate = new(1, 1);
    readonly object stateGate = new();
    UpdateState state;
    /// 새 버전을 배포했을 때(알림 보내기)
    public Action<string>? Published { get; set; }

    [GeneratedRegex(@"^[0-9]+\.[0-9]+(\.[0-9]+)?$")] private static partial Regex VersionPattern();
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,99}$")] private static partial Regex NamePattern();
    public static bool IsVersion(string? v) => v is not null && VersionPattern().IsMatch(v);
    public static bool IsName(string? n) => n is not null && NamePattern().IsMatch(n) && !n.Contains("..");

    public UpdateMirror(string dataRoot, string publicOrigin, bool check = true, string? updateSource = null, bool? auto = null, CancellationToken stopping = default)
    {
        root = Path.Combine(dataRoot, "updates"); statePath = Path.Combine(root, "state.json"); origin = publicOrigin; this.check = check;
        source = (updateSource ?? $"https://github.com/{Brand.UpdateRepo}/releases").TrimEnd('/');
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Ahna-Server");
        try { state = File.Exists(statePath) ? JsonSerializer.Deserialize<UpdateState>(File.ReadAllText(statePath)) ?? new() : new(); } catch { state = new(); }
        if (state.Checked is null && auto is bool on) state.Auto = on;
        if (check)
            _ = Task.Run(async () => { try { await Task.Delay(TimeSpan.FromSeconds(20), stopping); while (!stopping.IsCancellationRequested) { await Check(); await Task.Delay(TimeSpan.FromHours(1), stopping); } } catch (OperationCanceledException) { } });
    }

    public object Snapshot() { lock (stateGate) return new { auto = state.Auto, published = state.Published, mirrored = state.Mirrored, latest = state.Latest, @checked = state.Checked, error = state.Error, files = true, check }; }
    void Save() { lock (stateGate) { Directory.CreateDirectory(root); var part = statePath + ".part"; File.WriteAllText(part, JsonSerializer.Serialize(state)); File.Move(part, statePath, true); } }
    public void SetAuto(bool auto) { lock (stateGate) state.Auto = auto; Save(); if (auto) _ = Task.Run(Check); }

    static bool Newer(string a, string? b)
    {
        if (b is null) return true;
        static int[] P(string s) => (s.Split('.').Select(x => int.TryParse(x, out var n) ? n : 0).Concat([0, 0, 0])).Take(3).ToArray();
        var x = P(a); var y = P(b);
        for (var i = 0; i < 3; i++) if (x[i] != y[i]) return x[i] > y[i];
        return false;
    }

    /// GitHub 확인 → 새 버전이면 받아 두기 → 자동 배포면 배포
    public async Task Check()
    {
        if (!await gate.WaitAsync(0)) return;
        try
        {
            var manifest = await http.GetFromJsonAsync<JsonObject>(source + "/latest/download/latest.json") ?? throw new InvalidDataException("업데이트 정보를 읽을 수 없습니다.");
            var version = manifest["version"]?.GetValue<string>();
            if (!IsVersion(version)) throw new InvalidDataException("업데이트 버전 형식이 올바르지 않습니다.");
            lock (stateGate) { state.Latest = version; state.Checked = DateTimeOffset.UtcNow; state.Error = null; }
            // 같은 버전을 다시 올렸으면(파일이 바뀜) 다시 받아 둡니다. 이미 배포한 버전이면 다시 배포합니다.
            var changed = version == state.Mirrored && Changed(version!, manifest);
            if (Newer(version!, state.Mirrored) || changed) await Mirror(version!, manifest);
            bool publish; lock (stateGate) publish = state.Auto && state.Mirrored is not null && (Newer(state.Mirrored, state.Published) || changed && state.Published == version);
            Save();
            if (publish) Publish();
        }
        catch (Exception e) { lock (stateGate) { state.Checked = DateTimeOffset.UtcNow; state.Error = e.Message.Length > 200 ? e.Message[..200] : e.Message; } try { Save(); } catch { } }
        finally { gate.Release(); }
    }

    /// 받아 둔 같은 버전의 latest.json과 파일(SHA-256·크기)이 다른지
    bool Changed(string version, JsonObject manifest)
    {
        try
        {
            var meta = JsonNode.Parse(File.ReadAllText(Path.Combine(root, version, "source.json")))!.AsObject();
            static string Key(JsonNode? m) => string.Join("|", (m?["platforms"] as JsonObject ?? new JsonObject()).OrderBy(p => p.Key).Select(p => p.Key + "=" + p.Value?["sha256"]?.GetValue<string>() + ":" + p.Value?["size"]?.GetValue<long>()));
            return Key(meta["manifest"]) != Key(manifest);
        }
        catch { return true; }
    }

    async Task Mirror(string version, JsonObject manifest)
    {
        var folder = Path.Combine(root, version);
        Directory.CreateDirectory(folder);
        var assets = (manifest["platforms"] as JsonObject ?? throw new InvalidDataException("platforms가 없습니다.")).Select(p => (p.Value?["url"]?.GetValue<string>(), p.Value?["sha256"]?.GetValue<string>(), p.Value?["size"]?.GetValue<long>())).ToList();
        // Windows 설치 파일(downloads.windows)은 SHA-256이 latest.json에 없으면 크기만 맞춰 받습니다.
        foreach (var (url, sha, size) in assets)
        {
            if (url is null || sha is null || size is null) throw new InvalidDataException("업데이트 파일 정보가 올바르지 않습니다.");
            await Fetch(folder, url, sha, size.Value);
        }
        var meta = new JsonObject { ["version"] = version, ["manifest"] = manifest.DeepClone() };
        if (manifest["downloads"]?["windows"]?.GetValue<string>() is { Length: > 0 } setup)
        {
            try { await Fetch(folder, setup, null, null); } catch { meta["noSetup"] = true; }
        }
        await File.WriteAllTextAsync(Path.Combine(folder, "source.json"), meta.ToJsonString());
        lock (stateGate) state.Mirrored = version;
        Prune();
    }

    async Task Fetch(string folder, string url, string? sha, long? size)
    {
        var name = url.Split('/').Last();
        if (!IsName(name)) throw new InvalidDataException("업데이트 파일 이름이 올바르지 않습니다: " + name);
        var target = Path.Combine(folder, name);
        if (File.Exists(target) && (size is null || new FileInfo(target).Length == size) && (sha is null || await Same(target, sha))) return;
        var part = target + ".part";
        using (var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
        {
            response.EnsureSuccessStatusCode();
            await using var input = await response.Content.ReadAsStreamAsync();
            await using var file = File.Create(part);
            await input.CopyToAsync(file);
        }
        if (size is not null && new FileInfo(part).Length != size) { File.Delete(part); throw new InvalidDataException(name + " 크기가 맞지 않습니다."); }
        if (sha is not null)
        {
            await using var check = File.OpenRead(part);
            if (!Convert.ToHexString(await SHA256.HashDataAsync(check)).Equals(sha, StringComparison.OrdinalIgnoreCase)) { check.Close(); File.Delete(part); throw new InvalidDataException(name + " SHA-256이 맞지 않습니다."); }
        }
        File.Move(part, target, true);
    }

    static async Task<bool> Same(string path, string sha) { await using var f = File.OpenRead(path); return Convert.ToHexString(await SHA256.HashDataAsync(f)).Equals(sha, StringComparison.OrdinalIgnoreCase); }

    /// 받아 둔 버전을 사용자에게 배포: 이 서버의 latest.json을 이 서버 주소로 바꿔 쓰고 알립니다.
    public bool Publish()
    {
        string? version; lock (stateGate) version = state.Mirrored;
        if (version is null) return false;
        var meta = JsonNode.Parse(File.ReadAllText(Path.Combine(root, version, "source.json")))!.AsObject();
        var manifest = meta["manifest"]!.DeepClone().AsObject();
        string Local(string url) => $"{origin}/_ahna/update/{version}/{url.Split('/').Last()}";
        foreach (var p in manifest["platforms"]!.AsObject()) p.Value!["url"] = Local(p.Value!["url"]!.GetValue<string>());
        if (manifest["downloads"] is JsonObject downloads && downloads["windows"]?.GetValue<string>() is { Length: > 0 } setup)
        {
            if (meta["noSetup"] is null) downloads["windows"] = Local(setup); else downloads.Remove("windows");
        }
        var path = Path.Combine(root, "latest.json"); var part = path + ".part";
        File.WriteAllText(part, manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true })); File.Move(part, path, true);
        lock (stateGate) state.Published = version;
        Save(); Prune();
        try { Published?.Invoke(version); } catch { }
        return true;
    }

    void Prune()
    {
        HashSet<string> keep; lock (stateGate) keep = new(new[] { state.Published, state.Mirrored }.Where(v => v is not null)!);
        foreach (var dir in Directory.GetDirectories(root)) if (!keep.Contains(Path.GetFileName(dir))) try { Directory.Delete(dir, true); } catch { }
    }

    public string? LatestJson() { var p = Path.Combine(root, "latest.json"); string? pub; lock (stateGate) pub = state.Published; return pub is not null && File.Exists(p) ? p : null; }
    public string? FilePath(string version, string name)
    {
        lock (stateGate) if (version != state.Published && version != state.Mirrored) return null;
        if (!IsVersion(version) || !IsName(name) || name.EndsWith(".part") || name == "source.json") return null;
        var p = Path.Combine(root, version, name); return File.Exists(p) ? p : null;
    }
    /// 내려받기 화면용: 배포한 버전의 파일 주소(없으면 null → GitHub 주소)
    public string? Link(string name)
    {
        string? pub; lock (stateGate) pub = state.Published;
        return pub is not null && FilePath(pub, name) is not null ? $"/_ahna/update/{pub}/{name}" : null;
    }
}
