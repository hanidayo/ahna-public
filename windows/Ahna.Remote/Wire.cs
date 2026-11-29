using System;
using System.IO;
using System.Linq;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Ahna.Remote;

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
    /// 초대 주소 읽기: "https://서버/i/코드" (또는 "https://서버#코드", "https://서버 코드") → 서버 주소와 초대 코드.
    /// 주소 없이 코드만 넣으면 server는 빈 문자열(이미 연결했던 서버에 다시 가입할 때). 형식이 틀리면 false.
    public static bool TryParseInvite(string input, out string server, out string code)
    {
        server = ""; code = "";
        var text = (input ?? "").Trim();
        if (text.Length == 0) return false;
        var space = text.IndexOfAny(new[] { ' ', '\t', '\n' });
        string tail = "";
        if (space > 0) { tail = text[(space + 1)..].Trim(); text = text[..space]; }
        if (!text.Contains("://")) { code = CleanCode(text); return code.Length >= 6; }
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.UserInfo.Length > 0 || uri.Host.Length == 0) return false;
        server = uri.GetLeftPart(UriPartial.Authority);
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
	public const long MaxFile = 4294967296L;

	public static bool Allowed(string method, string path)
	{
		string text = path.Split('?')[0];
		if (path.Length > 4096 || !path.StartsWith('/') || path.StartsWith("//") || path.Contains('#') || path.Contains('\\'))
		{
			return false;
		}
		bool flag = method == "GET";
		Guid result;
		if (flag)
		{
			bool flag2;
			switch (text)
			{
			case "/":
			case "/index.html":
			case "/app.js":
			case "/style.css":
			case "/api/state":
				flag2 = true;
				break;
			default:
				flag2 = false;
				break;
			}
			flag = flag2 || (text.StartsWith("/api/download/") && Guid.TryParseExact(text.Substring(14), "N", out result));
		}
		bool flag3 = flag;
		if (!flag3)
		{
			bool flag2 = method == "POST";
			if (flag2)
			{
				bool flag4;
				switch (text)
				{
				case "/api/pair":
				case "/api/logout":
				case "/api/upload":
					flag4 = true;
					break;
				default:
					flag4 = false;
					break;
				}
				flag2 = flag4 || (text.StartsWith("/api/received/") && Guid.TryParseExact(text.Substring(14), "N", out result));
			}
			flag3 = flag2;
		}
		return flag3 || GuestAllowed(method, text);
	}

	// 1.2 게스트 링크 (nas/Common/Wire.cs 와 같은 규칙): P = /s/{컴퓨터 ID 32자리 소문자 16진수}/{1회용 토큰}
	// GET P, P/info, P/status, P/file/{0-999} · POST P/decline, P/request, P/upload?i=..&name=..
	private static bool GuestAllowed(string method, string p)
	{
		if (GuestComputer(p) == null)
		{
			return false;
		}
		string rest = p.Substring(36);
		int slash = rest.IndexOf('/');
		string tail = slash < 0 ? "" : rest.Substring(slash);
		if (method == "GET")
		{
			return tail is "" or "/info" or "/status" || (tail.StartsWith("/file/", StringComparison.Ordinal) && tail.Length is > 6 and <= 9 && tail.Substring(6).All(char.IsAsciiDigit) && (tail.Length == 7 || tail[6] != '0'));
		}
		return method == "POST" && tail is "/decline" or "/request" or "/upload";
	}

	public static string? GuestComputer(string path)
	{
		string p = path.Split('?')[0];
		if (p.Length < 58 || !p.StartsWith("/s/", StringComparison.Ordinal) || p[35] != '/')
		{
			return null;
		}
		string cid = p.Substring(3, 32);
		if (!cid.All((char c) => c is >= '0' and <= '9' or >= 'a' and <= 'f'))
		{
			return null;
		}
		string rest = p.Substring(36);
		int slash = rest.IndexOf('/');
		string token = slash < 0 ? rest : rest.Substring(0, slash);
		return token.Length is >= 22 and <= 64 && token.All((char c) => char.IsAsciiLetterOrDigit(c) || c == '-' || c == '_') ? cid : null;
	}

	public static bool LargeBody(string path)
	{
		string p = path.Split('?')[0];
		return p == "/api/upload" || (GuestComputer(p) != null && p.EndsWith("/upload", StringComparison.Ordinal) && p.Count((char c) => c == '/') == 4);
	}

	public static Task SendJson<T>(WebSocket ws, T value, CancellationToken ct)
	{
		return ws.SendAsync(JsonSerializer.SerializeToUtf8Bytes(value), WebSocketMessageType.Text, endOfMessage: true, ct);
	}

	public static async Task<T> ReadJson<T>(WebSocket ws, CancellationToken ct)
	{
		using MemoryStream m = new MemoryStream();
		byte[] buffer = new byte[4096];
		WebSocketReceiveResult webSocketReceiveResult;
		do
		{
			webSocketReceiveResult = await ws.ReceiveAsync(buffer, ct);
			if (webSocketReceiveResult.MessageType != WebSocketMessageType.Text || m.Length + webSocketReceiveResult.Count > 32768)
			{
				throw new IOException("Invalid relay message");
			}
			m.Write(buffer, 0, webSocketReceiveResult.Count);
		}
		while (!webSocketReceiveResult.EndOfMessage);
		T val = JsonSerializer.Deserialize<T>(m.ToArray());
		if (val == null)
		{
			throw new IOException("Missing relay message");
		}
		return val;
	}

	public static async Task SendBody(WebSocket ws, Stream input, long length, CancellationToken ct)
	{
		byte[] buffer = new byte[65536];
		long left = length;
		while (left > 0)
		{
			int n = await input.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, left)), ct);
			if (n == 0)
			{
				throw new IOException("Incomplete body");
			}
			await ws.SendAsync(buffer.AsMemory(0, n), WebSocketMessageType.Binary, endOfMessage: true, ct);
			left -= n;
		}
	}

	/// <summary>ack: 2 MiB마다(그리고 끝에) {"got":받은 양}을 서버에 보냅니다. 보내는 앱의 진행률이 실제로 받은 양을 따르게 합니다.</summary>
	public static async Task ReceiveBody(WebSocket ws, Stream output, long length, CancellationToken ct, bool ack = false)
	{
		byte[] buffer = new byte[65536];
		long left = length;
		long acked = 0L;
		while (left > 0)
		{
			WebSocketReceiveResult r = await ws.ReceiveAsync(buffer, ct);
			if (r.MessageType != WebSocketMessageType.Binary || r.Count == 0 || r.Count > left)
			{
				throw new IOException("Invalid relay body");
			}
			await output.WriteAsync(buffer.AsMemory(0, r.Count), ct);
			left -= r.Count;
			long got = length - left;
			if (ack && (got - acked >= 2097152 || left == 0))
			{
				acked = got;
				await SendJson(ws, new { got }, ct);
			}
		}
	}
}
