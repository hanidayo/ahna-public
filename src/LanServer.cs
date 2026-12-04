using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Ahna.Relay;
using Ahna.Remote;

namespace Ahna;

/// <summary>
/// 이 PC를 서버로: 인터넷 서버 없이, 같은 네트워크(와이파이·공유기) 안의 기기가 이 PC에 연결해 주고받습니다.
/// Docker 서버판과 같은 서버 코드(RelayHost)를 이 앱 안에서 엽니다.
///  - https://이 PC의 IP:45864 (같은 네트워크): 자체 서명 인증서. 기기는 초대 주소의 ?pin=(인증서 지문)으로 확인합니다.
///  - http://127.0.0.1:45865 (이 PC에서만): 관리자 화면.
/// 비밀 키·초대 코드·관리자 비밀번호·인증서는 데이터 폴더의 lan-server/ 에 둡니다(비밀 값은 RemoteKey로 보호).
/// </summary>
public sealed class LanServer : IAsyncDisposable
{
    public const int Port = 45864;
    public const int AdminPort = 45865;

    sealed class State
    {
        public bool Enabled { get; set; }
        public string KeyProtected { get; set; } = "";
        public string Invite { get; set; } = "";
        public string AdminProtected { get; set; } = "";
        public string CertificatePasswordProtected { get; set; } = "";
        /// 켜기 전에 연결해 있던 서버(끄면 되돌림)
        public string? PreviousUrl { get; set; }
        public string? PreviousKeyProtected { get; set; }
        public string? PreviousPin { get; set; }
    }

    readonly string folder, statePath, certificatePath;
    readonly SemaphoreSlim gate = new(1, 1);
    State state;
    WebApplication? app;
    X509Certificate2? certificate;

    public LanServer(string dataPath)
    {
        folder = Path.Combine(dataPath, "lan-server");
        statePath = Path.Combine(folder, "state.json");
        certificatePath = Path.Combine(folder, "certificate.pfx");
        try { state = File.Exists(statePath) ? JsonSerializer.Deserialize<State>(File.ReadAllText(statePath)) ?? new() : new(); } catch { state = new(); }
    }

    public bool Enabled => state.Enabled;
    public bool Running => app is not null;
    public string? Error { get; private set; }
    public string Invite => state.Invite;
    /// 인증서 지문(초대 주소의 ?pin=). 아직 만들지 않았으면 빈 문자열.
    public string Pin => certificate is null ? "" : Brand.PinOf(certificate.RawData);
    /// 같은 네트워크의 기기가 이 PC에 연결할 주소(https://IP:45864). 네트워크가 없으면 null.
    public static string? Address() => LocalAddress() is { } ip ? $"https://{ip}:{Port}" : null;
    public string? InviteUrl => Address() is { } a && Invite.Length > 0 && Pin.Length > 0 ? Brand.InviteAddress(a, Invite, Pin) : null;
    public string? AdminUrl => Running && Unprotect(state.AdminProtected) is { Length: > 0 } pw ? $"http://127.0.0.1:{AdminPort}/admin#k={Uri.EscapeDataString(pw)}" : null;
    public (string? Url, string? KeyProtected, string? Pin) Previous => (state.PreviousUrl, state.PreviousKeyProtected, state.PreviousPin);

    /// 이 PC의 같은 네트워크 IPv4 주소: 기본 경로(공유기)로 나가는 주소 → 없으면 켜진 사설 주소 중 하나
    public static string? LocalAddress()
    {
        try
        {
            using var probe = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            probe.Connect(new IPEndPoint(IPAddress.Parse("192.0.2.1"), 9)); // 패킷은 보내지 않고 나가는 주소만 고릅니다
            if (probe.LocalEndPoint is IPEndPoint { Address: var a } && Private(a)) return a.ToString();
        }
        catch (SocketException) { }
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
                .OrderByDescending(n => n.GetIPProperties().GatewayAddresses.Count > 0)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses.Select(u => u.Address))
                .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && Private(a))?.ToString();
        }
        catch (NetworkInformationException) { return null; }
    }
    static bool Private(IPAddress a)
    {
        var b = a.GetAddressBytes();
        return b.Length == 4 && (b[0] == 10 || b[0] == 172 && b[1] is >= 16 and <= 31 || b[0] == 192 && b[1] == 168 || b[0] == 100 && b[1] is >= 64 and <= 127);
    }

    /// 켜기: 처음이면 비밀 키·초대 코드·관리자 비밀번호·인증서를 만들고 서버를 엽니다.
    public async Task EnableAsync(string? previousUrl, string? previousKeyProtected, string? previousPin)
    {
        await gate.WaitAsync();
        try
        {
            if (!state.Enabled) { state.PreviousUrl = previousUrl; state.PreviousKeyProtected = previousKeyProtected; state.PreviousPin = previousPin; }
            state.Enabled = true; Save();
            await StartLocked();
        }
        finally { gate.Release(); }
    }

    public async Task DisableAsync()
    {
        await gate.WaitAsync();
        try { state.Enabled = false; state.PreviousUrl = state.PreviousKeyProtected = state.PreviousPin = null; Save(); await StopLocked(); }
        finally { gate.Release(); }
    }

    /// 앱이 켜질 때: 켜 둔 상태였으면 다시 엽니다.
    public async Task ResumeAsync()
    {
        if (!state.Enabled) return;
        await gate.WaitAsync();
        try { await StartLocked(); }
        finally { gate.Release(); }
    }

    /// 초대 코드 새로 만들기: 예전 초대 주소로는 더 이상 가입할 수 없습니다(이미 연결한 기기는 그대로).
    public async Task NewInviteAsync()
    {
        await gate.WaitAsync();
        try { state.Invite = NewCode(); Save(); if (app is not null) { await StopLocked(); await StartLocked(); } }
        finally { gate.Release(); }
    }

    async Task StartLocked()
    {
        if (app is not null) return;
        Error = null;
        try
        {
            Directory.CreateDirectory(folder);
            var key = Unprotect(state.KeyProtected);
            if (key.Length < 64) { key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(); state.KeyProtected = RemoteKey.Protect(key); }
            if (state.Invite.Length < 6) state.Invite = NewCode();
            var admin = Unprotect(state.AdminProtected);
            if (admin.Length < 8) { admin = Convert.ToBase64String(RandomNumberGenerator.GetBytes(18)).Replace('+', '-').Replace('/', '_'); state.AdminProtected = RemoteKey.Protect(admin); }
            certificate ??= LoadCertificate();
            Save();
            var cert = certificate;
            var built = RelayHost.Build(new RelayOptions
            {
                Key = key,
                Lan = true,
                Invite = state.Invite,
                DataRoot = folder,
                AdminPassword = admin,
                UpdateCheck = false,
                Pin = Brand.PinOf(cert.RawData),
                Advertise = Address,
                Listen = k =>
                {
                    k.ListenAnyIP(Port, o => o.UseHttps(cert));
                    k.Listen(IPAddress.Loopback, AdminPort);
                }
            });
            try { await built.StartAsync(); }
            catch { await built.DisposeAsync(); throw; }
            app = built;
        }
        catch (Exception e)
        {
            Error = e is IOException or SocketException || e.InnerException is SocketException
                ? $"포트 {Port}·{AdminPort}을(를) 열지 못했습니다. 다른 프로그램이 쓰고 있는지 확인하세요."
                : "이 PC 서버를 시작하지 못했습니다: " + e.Message;
            throw new InvalidOperationException(Error, e);
        }
    }

    async Task StopLocked()
    {
        if (app is null) return;
        var current = app; app = null;
        try { await current.StopAsync(TimeSpan.FromSeconds(5)); } catch { }
        await current.DisposeAsync();
    }

    /// 자체 서명 인증서(ECDSA P-256, 20년). 지문이 바뀌면 기기가 다시 연결해야 하므로 한 번 만들면 계속 씁니다.
    X509Certificate2 LoadCertificate()
    {
        var password = Unprotect(state.CertificatePasswordProtected);
        if (File.Exists(certificatePath) && password.Length > 0)
        {
            try { return X509CertificateLoader.LoadPkcs12FromFile(certificatePath, password); } catch (CryptographicException) { }
        }
        password = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=Ahna PC server, O=Ahna", ecdsa, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        var names = new SubjectAlternativeNameBuilder(); names.AddDnsName("localhost"); names.AddIpAddress(IPAddress.Loopback);
        request.CertificateExtensions.Add(names.Build());
        using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(20));
        var bytes = created.Export(X509ContentType.Pfx, password);
        var part = certificatePath + ".part";
        File.WriteAllBytes(part, bytes); File.Move(part, certificatePath, true);
        state.CertificatePasswordProtected = RemoteKey.Protect(password);
        // 다시 읽어 키를 운영체제가 쓸 수 있는 형태로 (Windows·Mac의 TLS는 메모리에만 있는 키를 못 씀)
        return X509CertificateLoader.LoadPkcs12(bytes, password);
    }

    static string NewCode()
    {
        const string letters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        return "PC-" + new string(Enumerable.Range(0, 6).Select(_ => letters[RandomNumberGenerator.GetInt32(letters.Length)]).ToArray());
    }
    static string Unprotect(string value) { try { return value.Length == 0 ? "" : RemoteKey.Unprotect(value); } catch { return ""; } }
    void Save()
    {
        Directory.CreateDirectory(folder);
        var part = statePath + ".part";
        File.WriteAllText(part, JsonSerializer.Serialize(state)); File.Move(part, statePath, true);
    }

    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync();
        try { await StopLocked(); }
        finally { gate.Release(); }
        certificate?.Dispose();
    }
}
