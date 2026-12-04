using System.Net.WebSockets;
using System.Text.Json;

namespace Ahna.Remote;

// Ack: 받는 기기가 본문을 받으면서 {"got":받은 양}을 보내 달라는 뜻(서버가 진행률을 알려 줄 때). 예전 기기는 무시합니다.
public sealed record RequestHead(string Method, string Path, long Length, string? Cookie, string? ContentType, bool Ack = false);
public sealed record ResponseHead(int Status, long? Length = null, Dictionary<string,string[]>? Headers = null);
// 공개판(셀프 호스팅) 아나. 서버 주소는 빌드에 넣지 않고, 사용자가 처음 실행할 때 넣는 초대 주소에서 얻습니다.
public static class Brand
{
    public const bool Ahna = true;
    public const string Name = "아나";
    // 앱 업데이트를 받을 GitHub 저장소(Releases). 포크하면 CI가 scripts/set_repo.py로 자기 저장소로 바꿉니다.
    public const string UpdateRepo = "hanidayo/ahna-public";
    public static string UpdateManifest => "https://github.com/" + UpdateRepo + "/releases/latest/download/latest.json";
    public static string ReleasesPage => "https://github.com/" + UpdateRepo + "/releases/latest";
    /// 버전별 공식 업데이트 정보. 서버가 받아 둔 파일이 이것과 같은지(SHA-256) 확인합니다.
    public static string ReleaseManifest(string version) => "https://github.com/" + UpdateRepo + "/releases/download/v" + version + "/latest.json";
    public static bool IsVersion(string? v) => v is { Length: > 0 and < 20 } && v.Split('.') is { Length: 2 or 3 } parts && parts.All(x => x.Length > 0 && x.All(char.IsAsciiDigit));
    // 지금 연결한 아나 서버 주소(경로 없는 HTTPS). 앱이 저장한 설정에서 채웁니다. 아직 연결 전이면 빈 문자열.
    public static string Server { get; set; } = "";
    // A member token from an Ahna server: ahna.{32 hex computer id}.{64 hex}
    public static bool IsMemberToken(string key)
    {
        var p = key.Split('.');
        return p.Length == 3 && p[0] == "ahna" && p[1].Length == 32 && p[2].Length == 64 && p[1].All(Uri.IsHexDigit) && p[2].All(Uri.IsHexDigit);
    }
    // ── 인증서 지문(pin) ──
    // PC 서버(이 PC를 서버로)는 같은 네트워크 안에서 자체 서명 인증서를 씁니다. 초대 주소의 ?pin= 값(인증서 SHA-256 앞 16바이트,
    // base64url 22자)과 같은 인증서만 믿습니다. 공인 인증서(Docker판·Cloudflare)는 지문 없이 평소처럼 확인합니다.
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> pins = new();
    static string pin = "";
    /// 지금 연결한 서버의 인증서 지문(없으면 빈 문자열). 앱이 저장한 설정에서 채웁니다.
    public static string Pin { get => pin; set { pin = CleanPin(value); if (pin.Length > 0) pins[pin] = 0; } }
    public static void TrustPin(string? value) { var p = CleanPin(value); if (p.Length > 0) pins[p] = 0; }
    public static string CleanPin(string? value) => value is { Length: 22 } && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_') ? value : "";
    public static string PinOf(byte[] certificate) => Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(certificate).AsSpan(0, 16)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    public static bool CheckCertificate(System.Security.Cryptography.X509Certificates.X509Certificate? certificate, System.Net.Security.SslPolicyErrors errors)
        => errors == System.Net.Security.SslPolicyErrors.None || certificate is not null && !pins.IsEmpty && pins.ContainsKey(PinOf(certificate.GetRawCertData()));
    /// 아나 서버로 가는 HttpClient: 공인 인증서 또는 저장한 지문과 같은 인증서
    public static System.Net.Http.SocketsHttpHandler Handler(System.Net.Http.SocketsHttpHandler? handler = null)
    {
        handler ??= new System.Net.Http.SocketsHttpHandler();
        handler.SslOptions.RemoteCertificateValidationCallback = (_, c, _, e) => CheckCertificate(c, e);
        return handler;
    }
    public static void Secure(System.Net.WebSockets.ClientWebSocket socket) => socket.Options.RemoteCertificateValidationCallback = (_, c, _, e) => CheckCertificate(c, e);
    /// 초대 주소 만들기: https://서버/i/코드[?pin=지문]
    public static string InviteAddress(string server, string code, string? pinValue = null) => server.TrimEnd('/') + "/i/" + code + (CleanPin(pinValue) is { Length: > 0 } p ? "?pin=" + p : "");

    /// 초대 주소 읽기: "https://서버/i/코드" (또는 "https://서버#코드", "https://서버 코드") → 서버 주소와 초대 코드.
    /// 주소 없이 코드만 넣으면 server는 빈 문자열(이미 연결했던 서버에 다시 가입할 때). 형식이 틀리면 false.
    public static bool TryParseInvite(string input, out string server, out string code) => TryParseInvite(input, out server, out code, out _);
    /// PC 서버의 초대 주소는 끝에 ?pin=인증서지문 이 붙습니다(없으면 빈 문자열).
    public static bool TryParseInvite(string input, out string server, out string code, out string pinValue)
    {
        server = ""; code = ""; pinValue = "";
        var text = (input ?? "").Trim();
        if (text.Length == 0) return false;
        var space = text.IndexOfAny(new[] { ' ', '\t', '\n' });
        string tail = "";
        if (space > 0) { tail = text[(space + 1)..].Trim(); text = text[..space]; }
        if (!text.Contains("://")) { code = CleanCode(text); return code.Length >= 6; }
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.UserInfo.Length > 0 || uri.Host.Length == 0) return false;
        server = uri.GetLeftPart(UriPartial.Authority);
        foreach (var part in uri.Query.TrimStart('?').Split('&'))
            if (part.StartsWith("pin=", StringComparison.Ordinal)) { pinValue = CleanPin(Uri.UnescapeDataString(part[4..])); if (pinValue.Length == 0) return false; }
        var path = uri.AbsolutePath;
        if (tail.Length > 0) code = CleanCode(tail);
        else if (uri.Fragment.Length > 1) code = CleanCode(Uri.UnescapeDataString(uri.Fragment[1..]));
        else if (path.StartsWith("/i/", StringComparison.Ordinal)) code = CleanCode(Uri.UnescapeDataString(path[3..].Trim('/')));
        else if (path is not ("/" or "")) return false;
        return code.Length == 0 || code.Length >= 6;
    }
    static string CleanCode(string s) => new string(s.Trim().Where(c => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_').ToArray()).ToUpperInvariant();
}
public static class Wire
{
    public const long MaxFile = 4L * 1024 * 1024 * 1024;
    public static bool Allowed(string method, string path)
    {
        var p=path.Split('?')[0];
        if(path.Length>4096 || !path.StartsWith('/') || path.StartsWith("//") || path.Contains('#') || path.Contains('\\'))return false;
        return method=="GET" && (p is "/" or "/index.html" or "/app.js" or "/style.css" or "/api/state" || p.StartsWith("/api/download/") && Guid.TryParseExact(p[14..],"N",out _))
            || method=="POST" && (p is "/api/pair" or "/api/logout" or "/api/upload" || p.StartsWith("/api/received/") && Guid.TryParseExact(p[14..],"N",out _))
            || GuestAllowed(method,p);
    }
    // 1.2 guest links: P = /s/{computer id: 32 lowercase hex}/{one-time token}. The token is the only credential.
    // GET P, P/info, P/status, P/file/{0-999}; POST P/decline, P/request, P/upload?i=..&name=..
    static bool GuestAllowed(string method,string p)
    {
        if(GuestComputer(p) is null)return false;
        var rest=p[36..];
        var slash=rest.IndexOf('/');var tail=slash<0?"":rest[slash..];
        if(method=="GET")return tail is "" or "/info" or "/status" || tail.StartsWith("/file/") && tail.Length is >6 and <=9 && tail[6..].All(char.IsAsciiDigit) && (tail.Length==7 || tail[6]!='0');
        return method=="POST" && tail is "/decline" or "/request" or "/upload";
    }
    // The host a guest path belongs to, or null when the path is not a well-formed guest path.
    public static string? GuestComputer(string path)
    {
        var p=path.Split('?')[0];
        if(p.Length<3+32+1+22 || !p.StartsWith("/s/") || p[35]!='/')return null;
        var cid=p[3..35];
        if(!cid.All(c=>c is >='0' and <='9' or >='a' and <='f'))return null;
        var rest=p[36..];var slash=rest.IndexOf('/');var token=slash<0?rest:rest[..slash];
        return token.Length is >=22 and <=64 && token.All(c=>char.IsAsciiLetterOrDigit(c)||c=='-'||c=='_')?cid:null;
    }
    // Large raw bodies are allowed only for the normal upload and a guest upload (both ≤ MaxFile, Content-Length required).
    public static bool LargeBody(string path)
    {
        var p=path.Split('?')[0];
        return p=="/api/upload" || GuestComputer(p) is not null && p.EndsWith("/upload",StringComparison.Ordinal) && p.Count(c=>c=='/')==4;
    }
    // A guest page the browser opens directly (camera / shared link): allowed as a cross-site top-level navigation.
    public static bool GuestPage(string method,string path)=>method=="GET" && GuestComputer(path) is not null && path.Split('?')[0].Count(c=>c=='/')==3;
    public static Task SendJson<T>(WebSocket ws,T value,CancellationToken ct)=>ws.SendAsync(JsonSerializer.SerializeToUtf8Bytes(value),WebSocketMessageType.Text,true,ct);
    public static async Task<T> ReadJson<T>(WebSocket ws,CancellationToken ct)
    {
        using var m=new MemoryStream();var buffer=new byte[4096];WebSocketReceiveResult r;
        do {r=await ws.ReceiveAsync(buffer,ct);if(r.MessageType!=WebSocketMessageType.Text || m.Length+r.Count>32768)throw new IOException("Invalid relay message");m.Write(buffer,0,r.Count);}while(!r.EndOfMessage);
        return JsonSerializer.Deserialize<T>(m.ToArray())??throw new IOException("Missing relay message");
    }
    public static async Task SendBody(WebSocket ws,Stream input,long length,CancellationToken ct,Action<long>? sent=null)
    {
        var buffer=new byte[65536];long left=length;
        while(left>0){var n=await input.ReadAsync(buffer.AsMemory(0,(int)Math.Min(buffer.Length,left)),ct);if(n==0)throw new IOException("Incomplete body");await ws.SendAsync(buffer.AsMemory(0,n),WebSocketMessageType.Binary,true,ct);left-=n;sent?.Invoke(length-left);}
    }
    /// ack: 2 MiB마다(그리고 끝에) {"got":받은 양}을 서버에 보냅니다. 보내는 앱의 진행률이 실제로 받은 양을 따르게 합니다.
    public static async Task ReceiveBody(WebSocket ws,Stream output,long length,CancellationToken ct,bool ack=false)
    {
        var buffer=new byte[65536];long left=length,acked=0;
        while(left>0)
        {
            var r=await ws.ReceiveAsync(buffer,ct);if(r.MessageType!=WebSocketMessageType.Binary || r.Count==0 || r.Count>left)throw new IOException("Invalid relay body");
            await output.WriteAsync(buffer.AsMemory(0,r.Count),ct);left-=r.Count;
            var got=length-left;
            if(ack&&(got-acked>=2*1024*1024||left==0)){acked=got;await SendJson(ws,new{got},ct);}
        }
    }
    /// 본문을 보내는 동안 받는 기기가 보낸 {"got"}을 진행률로 넘기고, 다른 메시지(응답 머리)가 오면 그것을 돌려줍니다.
    public static Task<ResponseHead> ReadAfterBody(WebSocket ws,Action<long> got,CancellationToken ct)=>Task.Run(async()=>
    {
        while(true)
        {
            var message=await ReadJson<JsonElement>(ws,ct);
            if(message.ValueKind==JsonValueKind.Object&&message.TryGetProperty("got",out var value)&&value.TryGetInt64(out var n)){got(n);continue;}
            return message.Deserialize<ResponseHead>()??throw new IOException("Missing relay message");
        }
    },ct);
}
