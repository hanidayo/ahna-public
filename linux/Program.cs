// 아나 리눅스판 — SteamOS 데스크톱 모드 등에서 씁니다.
// 화면은 Windows판과 같은 웹 화면을 브라우저로 열고, 이 프로그램은 뒤에서 파일을 주고받습니다.
//   ahna              아나를 켜고(이미 켜져 있으면 그대로) 화면 열기
//   ahna --background 화면 없이 켜기(로그인 시 자동 시작)
//   ahna --quit       끄기
using System.Diagnostics;
using Ahna;

var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } x ? x : Path.Combine(home, ".local", "share");
var data = Path.Combine(dataHome, "AhnaOpen");
Directory.CreateDirectory(data, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
var pidPath = Path.Combine(data, "ahna.pid");
var urlPath = Path.Combine(data, "owner-url");

int? RunningPid()
{
    try
    {
        if (!int.TryParse(File.ReadAllText(pidPath).Trim(), out var pid)) return null;
        using var p = Process.GetProcessById(pid);
        return !p.HasExited && p.ProcessName.StartsWith("ahna", StringComparison.Ordinal) && pid != Environment.ProcessId ? pid : null;
    }
    catch { return null; }
}

if (args.Contains("--quit"))
{
    if (RunningPid() is { } pid) { try { using var p = Process.GetProcessById(pid); p.Kill(); } catch { } }
    return 0;
}
if (RunningPid() is not null)
{
    // 이미 켜져 있음: 화면만 엽니다.
    if (!args.Contains("--background") && File.Exists(urlPath)) Desktop.OpenApp(File.ReadAllText(urlPath).Trim());
    return 0;
}

RemoteKey.Load(Path.Combine(data, "secret.key"));
var server = new TransferServer(data, 45861);
var outbound = new OutboundDevices(server, data);
try { await server.StartAsync(Path.Combine(AppContext.BaseDirectory, "wwwroot")); }
catch (Exception e)
{
    Desktop.Notify("아나를 켜지 못했습니다", "45861 포트를 다른 프로그램이 쓰고 있는지 확인하세요. " + e.Message);
    return 1;
}
File.WriteAllText(pidPath, Environment.ProcessId.ToString());
using (var stream = new FileStream(urlPath, new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite }))
using (var writer = new StreamWriter(stream)) writer.Write(server.OwnerUrl);
File.SetUnixFileMode(urlPath, UnixFileMode.UserRead | UnixFileMode.UserWrite);

void Notify(string title, string text, bool recipientSaved = false)
{
    var s = server.Settings;
    if (recipientSaved ? s.RecipientSavedNotifications : s.Notifications) Desktop.Notify(title, text);
}

server.Received += text => Notify("아나 · 파일 수신", text);
server.SendPrepared += text => Notify("아나 · 전송 준비", text);
server.Delivered += text => Notify("아나 · 파일 전달 완료", text);
server.ClientSaved += text => Notify("아나 · 상대 기기 저장 완료", text, recipientSaved: true);
server.ClipboardReceived += sender => Notify("아나 · 글자 수신", sender + "에서 글자가 도착했습니다. 아나 화면의 클립보드에서 복사하세요.");
server.NewAnnouncements += list => Desktop.Notify("아나 · 공지", list.Length == 1 ? list[0].Text : list.Length + "개의 새 공지가 있습니다. 아나 화면에서 확인하세요.");
Ahna.Update.UpdateService? updater = null;
server.ServerNotice += (action, text) => { if (action == "update") _ = updater?.CheckAsync(false); else Desktop.Notify("아나 · 서버 알림", text); };

// 웹 화면의 [파일 보내기]: 파일 선택 창 → 이 컴퓨터에 연결한 기기로
server.PickRequested = async target =>
{
    var files = await Desktop.PickFiles();
    if (files is null) return;
    if (outbound.Owns(target)) outbound.StartSend(target, files);
    else await server.AddPathsAsync(files, target);
};
outbound.PickFiles = Desktop.PickFiles;
string? dropFolder = null;
outbound.Finished = text =>
{
    var folder = Interlocked.Exchange(ref dropFolder, null);
    if (folder is not null) try { Directory.Delete(folder, true); } catch { }
    Notify("아나 · 다른 기기로 보내기", text);
};
// 웹 화면에 끌어다 놓은 파일을 [이 컴퓨터가 추가한 기기]로 보내기. 끝나면 임시 폴더를 지웁니다.
server.ExternalDropOwns = id => outbound.Owns(id);
server.ExternalDrop = (id, folder, files) =>
{
    if (Interlocked.CompareExchange(ref dropFolder, folder, null) != null) throw new ArgumentException("다른 파일을 보내는 중입니다. 끝난 뒤 다시 시도하세요.");
    try { outbound.StartSend(id, files); }
    catch { Interlocked.CompareExchange(ref dropFolder, null, folder); throw; }
};
server.ExternalDevices = outbound;
server.FolderPickRequested = () => Desktop.PickFolder(server.Settings.SavePath);
server.ReceivedFolderRequested = () => { Directory.CreateDirectory(server.Settings.SavePath); Desktop.Open(server.Settings.SavePath); };
server.IntegrationsRead = () => new TransferServer.IntegrationState(Desktop.Autostart, false);
server.IntegrationsWrite = state => Desktop.SetAutostart(state.Startup);
// QR로 받기 요청(앱 없는 상대가 이 컴퓨터로 올리려 할 때): 확인 창으로 묻습니다(30초 뒤 거절).
server.GuestRequested = ticket => _ = Task.Run(async () =>
{
    var accept = await Desktop.Ask("아나 · 받기 요청", $"{(string.IsNullOrWhiteSpace(ticket.Peer) ? "상대" : ticket.Peer)}이(가) 파일 {ticket.Files.Length}개를 보내려고 합니다. 받을까요? (확인 숫자 {ticket.Code})", TimeSpan.FromSeconds(30));
    server.AnswerGuest(ticket.Token, accept);
});
outbound.Start();

if (!args.Contains("--background")) Desktop.OpenApp(server.OwnerUrl);
// 처음 실행: 초대 주소를 넣도록 화면이 옵션을 엽니다(웹 화면이 알아서).

var stop = new TaskCompletionSource();
// 업데이트(2.0부터 정식 배포): 6시간마다 확인해 알리고, 아나 화면의 옵션에서 [설치]를 누르면 바꾼 뒤 다시 켭니다.
updater = new Ahna.Update.UpdateService
{
    Notify = (title, text, _) => Desktop.Notify(title, text),
    RequestExit = () => stop.TrySetResult(),
    IsBusy = () => false
};
server.UpdateRequested = async install =>
{
    var current = Ahna.Update.UpdateService.CurrentText;
    if (install)
    {
        if (updater.Pending is not { } pending) return new TransferServer.UpdateState(current, null, false, false, "설치할 새 버전이 없습니다. 먼저 업데이트를 확인하세요.");
        _ = Task.Run(updater.InstallPendingAsync);
        return new TransferServer.UpdateState(current, pending.Version, true, false, "v" + pending.Version + "을 내려받아 설치합니다. 끝나면 아나가 다시 켜집니다(화면을 새로 고치세요).");
    }
    var manifest = await updater.CheckAsync(false) ?? updater.Pending;
    if (manifest is not null) return new TransferServer.UpdateState(current, manifest.Version, true, false, "새 버전 v" + manifest.Version + "이 있습니다");
    return updater.LastError is { } error ? new TransferServer.UpdateState(current, null, false, false, "업데이트 확인 실패 · " + error) : new TransferServer.UpdateState(current, current, false, false, "최신 버전입니다");
};
updater.Start();
AppDomain.CurrentDomain.ProcessExit += (_, _) => stop.TrySetResult();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.TrySetResult(); };
using var sigterm = System.Runtime.InteropServices.PosixSignalRegistration.Create(System.Runtime.InteropServices.PosixSignal.SIGTERM, c => { c.Cancel = true; stop.TrySetResult(); });
await stop.Task;
updater.Dispose();
outbound.Dispose();
await server.DisposeAsync();
try { File.Delete(pidPath); } catch { }
return 0;
