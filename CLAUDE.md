# 아나 (Ahna) 공개판 — 작업 안내

- 답은 한국어로. 이 저장소는 **공개**입니다. 실제 서버 주소·초대 코드·키·개인 정보는 소스나 문서에 넣지 않습니다(예시는 `ahna.example.com`).
- 공개판(셀프 호스팅): 서버 주소는 빌드에 넣지 않습니다. 사용자가 처음 실행할 때 **초대 주소** `https://서버/i/초대코드` 를 넣으면
  앱이 서버 주소를 저장하고 초대 코드로 가입합니다(`Brand.TryParseInvite` / `Brand.parseInvite` — C#·Swift·Java 같은 규칙).
- 앱 업데이트: 각 서버가 이 저장소의 GitHub Releases를 1시간마다 확인해 받아 두고(Docker판 `server/Server/Updates.cs`,
  무료판은 주소만) 배포하면 기기에 `update` 알림을 보냅니다. 앱은 `{서버}/_ahna/update/latest.json`을 먼저 보고,
  같은 버전의 `releases/download/vX.Y/latest.json`과 SHA-256·크기가 같을 때만 서버 파일을 씁니다. 서버에 없으면 GitHub에서 바로.
  저장소 이름은 Brand의 `UpdateRepo`에 있고, 포크하면 CI가 `scripts/set_repo.py`로 바꿉니다.
- 서버는 두 가지이며 주소·통신 규칙이 같습니다: Docker판 `server/`(.NET) · Cloudflare 무료판 `worker/`(Workers + Durable Object).
  한쪽 규칙을 바꾸면 다른 쪽도 함께 바꾸고 `scripts/server_smoke.py`(두 서버 모두 CI에서 실행)를 맞춥니다.
  관리자 화면은 `server/Server/AdminPage.cs`가 원본이고 `python3 scripts/gen_worker_page.py`로 worker에 옮깁니다.
- 서버 동작은 `server/Server/RelayHost.cs` 하나에 있고(Docker판 `Program.cs`는 환경 변수만 읽음), 2.0의 **이 PC를 서버로**
  (`src/LanServer.cs`)가 같은 코드를 Windows·Mac 수신기·리눅스 앱 안에서 엽니다: 자체 서명 인증서, 초대 주소 끝 `?pin=`(인증서
  SHA-256 앞 16바이트 base64url 22자). 모든 앱은 공인 인증서가 아니면 저장한 지문과 같을 때만 믿습니다
  (C# `Brand.CheckCertificate/Handler/Secure`, Swift `PinnedTrust`·`Brand.pinnedSession`, Android `Brand.tls()/installTls()`).
- Windows는 `server/Common`의 Wire·RemoteBridge를 그대로 씁니다(예전 `windows/Ahna.Remote` 사본은 없앰).
- 리눅스판은 2.0부터 정식 배포(`Ahna-Linux-x64.tar.gz`, latest.json `linux`). 업데이트는 `windows/Updater/UpdateService.cs`를 같이 씀.
- 지인용 아나와 한 기기에 같이 설치할 수 있도록 식별자를 따로 씁니다: iOS `app.ahna.open`, Android `app.ahna.open`,
  Mac `app.ahna.open.mac`(AhnaOpen.app), Windows `%LOCALAPPDATA%\AhnaOpen`, 리눅스 `~/.local/share/AhnaOpen`,
  포트 45861(화면)·45863(기기 직접 연결)·45864(이 PC를 서버로, HTTPS)·45865(그 관리자 화면, 127.0.0.1).
- 이름·코드·통신(X-Ahna-*, /_ahna/*)은 모두 Ahna로 씁니다.
- 버전은 X.Y (예: 1.0). 빌드 번호는 20000 + 버전에서 계산합니다(`scripts/set_version.py`).
- `windows/Ahna/TransferServer.cs` 와 `src/TransferServer.cs` 는 같은 파일이어야 합니다.
- 화면 색: 파랑(라이트 #005FB8 · 다크 #4CC2FF, 바탕 #EEF1F5 · #1C1C1C), 근처 기기는 보라(#7C3AED · #A78BFA).
- 빌드는 GitHub Actions(release.yml). 빌드한 앱 파일은 Actions 아티팩트로 남기지 않고, 정식 배포 때만 릴리스 vX.Y에 올립니다.
- 커밋 작성자는 Claude <noreply@anthropic.com>.
