# 아나 (Ahna) · 공개판

> **아나**는 경상도 말로 "옛다, 받아라~" 하며 무언가를 툭 건넬 때 쓰는 말이에요.
> 그 말처럼 기기 사이에서 파일과 글자를 툭 건네듯 주고받는 앱입니다.

**한국어** · [English](#english)

Windows · Mac · 리눅스 · iPhone/iPad · Android 사이에서 파일과 글자(클립보드)를 주고받습니다.
**내 서버를 하나 만들고**, 지인에게 **초대 주소**를 보내면 됩니다.
서버가 없으면 **켜 둔 PC 한 대를 서버로** 쓸 수 있습니다(같은 와이파이 안에서).

- 같은 Wi-Fi에서는 서버를 거치지 않고 기기끼리 바로 보냅니다.
- 밖에서는 내 서버를 거쳐 어디서나 보냅니다(서버는 파일을 저장하지 않고 지나가게만 합니다).
- 등록하지 않은 사람과는 **근처 기기(Bluetooth)** 로, 앱이 없는 사람과는 **QR(브라우저)** 로 주고받습니다.
- 새 버전은 각 서버가 이 저장소의 [Releases](https://github.com/hanidayo/ahna-public/releases/latest)에서 자동으로 받아 두고, 연결된 기기에 알려 줍니다.

## 쓰는 사람: 앱 설치

| 기기 | 파일 | |
|---|---|---|
| Windows | [Ahna-Setup.exe](https://github.com/hanidayo/ahna-public/releases/latest/download/Ahna-Setup.exe) | 실행하면 설치. ‘Windows의 PC 보호’가 뜨면 [추가 정보] → [실행] |
| Mac | [Ahna-Mac.zip](https://github.com/hanidayo/ahna-public/releases/latest/download/Ahna-Mac.zip) | 압축을 풀고 응용 프로그램 폴더로. 처음 열 때 경고 → 시스템 설정 › 개인정보 보호 및 보안 › [그래도 열기] |
| Android | [Ahna-Android.apk](https://github.com/hanidayo/ahna-public/releases/latest/download/Ahna-Android.apk) | 내려받아 설치 |
| iPhone · iPad | [Ahna-iOS.ipa](https://github.com/hanidayo/ahna-public/releases/latest/download/Ahna-iOS.ipa) | 서명 전 IPA · [설치 안내](ios/iPhone-설치안내.md) (Feather · Sideloadly) |
| 리눅스 (SteamOS 등) | [Ahna-Linux-x64.tar.gz](https://github.com/hanidayo/ahna-public/releases/latest/download/Ahna-Linux-x64.tar.gz) | 압축을 풀고 `sh install.sh` · [안내](linux/먼저읽기.md) |

처음 열면 **초대 주소**를 묻습니다. 서버 관리자에게 받은 `https://서버/i/초대코드` 를 그대로 붙여 넣으세요.

## 서버 만들기

서버는 아래 중 **하나**만 있으면 됩니다. 앱은 어느 쪽인지 상관없이 똑같이 동작합니다.

| 방법 | 이런 분께 | 비용 | 안내 |
|---|---|---|---|
| **이 PC를 서버로** (2.0) | 집·사무실 같은 와이파이 안에서만 쓰는 분. 설치할 것 없음 | 무료 | [이 PC를 서버로](docs/이-PC를-서버로.md) |
| **NAS (Docker)** | Synology 등 NAS가 있는 분 | 무료 | [NAS 설치](docs/서버-설치-NAS.md) |
| **리눅스 (Docker)** | 집 PC·미니 PC·라즈베리 파이·VPS에 리눅스가 있는 분 | 무료 | [리눅스 설치](docs/서버-설치-리눅스.md) |
| **Cloudflare Tunnel** | 위 두 가지인데 포트포워딩이 안 되거나 하기 싫은 분 | 무료 | [Tunnel 연결](docs/서버-Cloudflare-Tunnel.md) |
| **Cloudflare 무료 서버** | 켜 둘 컴퓨터가 없는 분 | 무료 한도 안에서 무료 | [Cloudflare 무료 서버](docs/서버-설치-Cloudflare.md) |

[![Deploy to Cloudflare](https://deploy.workers.cloudflare.com/button)](https://deploy.workers.cloudflare.com/?url=https://github.com/hanidayo/ahna-public/tree/main/worker)

서버를 만들면:
1. **초대 주소** `https://(서버 주소)/i/(초대 코드)` 를 지인에게 보냅니다. 브라우저로 열면 앱 내려받기 링크도 함께 보입니다.
2. **관리자 페이지** `https://(서버 주소)/admin` 에서 초대 주소를 복사하고, 연결된 기기·사용량을 보고, 공지·알림을 보내거나, 기기를 초기화·차단하고, 하루 사용량 한도와 앱 업데이트 배포를 정합니다.
3. **내려받기 화면** `https://(서버 주소)/d`

### 업데이트는 어떻게 오나요?

```
GitHub Releases (이 저장소) ──► 각 서버 (1시간마다 확인 · 앱 파일을 받아 둠) ──► 그 서버의 기기들 (업데이트 알림 → 서버에서 내려받기)
GHCR 서버 이미지            ──► 각 Docker 서버 (watchtower가 매일 새 이미지로 교체 · 선택)
```

- **앱**: 각 서버가 새 버전을 받아 두고 연결된 기기에 알림을 보냅니다. 기기는 자기 서버에서 파일을 받습니다.
  - 관리자 페이지 › 앱 업데이트에서 **자동 배포**를 끄면, 관리자가 [지금 배포]를 누를 때까지 기기에 알리지 않습니다.
  - 앱은 서버 파일이 **GitHub 공식 파일과 같은지(SHA-256)** 확인한 뒤에만 설치합니다. 서버가 파일을 바꿔치기할 수 없습니다.
  - 서버에 받아 둔 업데이트가 없으면(예전 서버 등) 앱은 GitHub에서 바로 받습니다.
  - Windows · Mac은 알아서 설치하고, Android는 APK를 받아 열면 되고, iPhone은 새 IPA를 받아 다시 설치합니다.
  - Cloudflare 무료 서버는 파일을 따로 받아 두지 않고 GitHub 주소를 알려 줍니다(알림·배포 시점 관리는 같음).
- **서버(Docker)**: `compose.yaml`의 watchtower가 매일 04:30 새 서버 이미지로 바꿉니다. 원하지 않으면 watchtower를 지우고 직접 `docker compose pull && docker compose up -d`.
- **서버(Cloudflare)**: 저장소를 포크(또는 배포 버튼으로 복사)한 경우, 새 버전을 가져와 다시 배포합니다 — [안내](docs/서버-설치-Cloudflare.md#업데이트).

## 직접 빌드·배포하기 (포크)

이 저장소를 포크하면 앱과 서버 이미지를 **내 저장소의 Releases와 GHCR**로 직접 배포할 수 있습니다.
CI가 `scripts/set_repo.py`로 업데이트 주소를 내 저장소로 바꾸므로, 내가 배포한 앱은 내 저장소에서 업데이트를 받습니다. → [배포 안내](docs/직접-배포하기.md)

| 폴더 | 내용 |
|---|---|
| `server/` | Docker 서버(.NET) — 기기 연결 · 중계 · 근처 기기 맡기기 · 관리자 페이지. 이미지 `ghcr.io/hanidayo/ahna-public-server` |
| `worker/` | Cloudflare 무료 서버(Workers + Durable Object) — Docker 서버와 같은 기능·같은 통신 규칙 |
| `windows/` | Windows 앱 (.NET, 트레이 + 웹 화면, 설치 파일 하나) |
| `linux/` | 리눅스 앱 (.NET, Windows와 같은 웹 화면) |
| `src/LanServer.cs` | 이 PC를 서버로 — Docker 서버와 같은 서버 코드(`server/Server/RelayHost.cs`)를 앱 안에서 엽니다 |
| `mac/` | Mac 앱 (SwiftUI + .NET 수신 구성요소) |
| `ios/` | iPhone · iPad 앱 + 공유 확장 |
| `android/` | Android 앱 |

<a id="english"></a>
## English

[한국어](#아나-ahna--공개판)

Ahna ("here, catch!" in the Gyeongsang dialect of Korean) sends files and clipboard text between Windows, Mac, Linux, iPhone/iPad and Android.
You **host your own server** and send friends an **invite address** — or, since 2.0, turn on **"Use this PC as the server"** in the desktop app to work on your local Wi-Fi without any server.

- On the same Wi-Fi, devices talk directly — no server involved.
- Elsewhere, transfers go through your server (it only relays; files are not stored).
- Unregistered people nearby are reached over **Bluetooth LE**; people without the app use a **QR code** in the browser.
- New versions are fetched by each server from this repository's [Releases](https://github.com/hanidayo/ahna-public/releases/latest); the server notifies its devices, which download from it.

**Install the app**: download the file for your device from the table above. On first launch, paste the invite address `https://server/i/CODE` you received.

**Host a server** — pick one:
- No server at all: in the Windows/Mac/Linux app, Options › **Use this PC as the server** (same Wi-Fi only; self-signed certificate pinned through the invite address `https://<PC IP>:45864/i/<code>?pin=<fingerprint>`) → [docs/이-PC를-서버로.md](docs/이-PC를-서버로.md)
- Docker on a NAS → [docs/서버-설치-NAS.md](docs/서버-설치-NAS.md)
- Docker on Linux (home PC, mini PC, Raspberry Pi, VPS) → [docs/서버-설치-리눅스.md](docs/서버-설치-리눅스.md)
- Either of the above without port forwarding, via Cloudflare Tunnel → [docs/서버-Cloudflare-Tunnel.md](docs/서버-Cloudflare-Tunnel.md)
- No computer to keep on: Cloudflare Workers free tier → [docs/서버-설치-Cloudflare.md](docs/서버-설치-Cloudflare.md) or the **Deploy to Cloudflare** button above

Docker quick start:
```sh
mkdir ahna && cd ahna
curl -fsSLO https://raw.githubusercontent.com/hanidayo/ahna-public/main/server/compose.yaml
curl -fsSL https://raw.githubusercontent.com/hanidayo/ahna-public/main/server/.env.example -o .env
nano .env            # AHNA_ORIGIN, AHNA_KEY (openssl rand -hex 32), AHNA_INVITE, AHNA_ADMIN_PASSWORD
docker compose up -d # then put an HTTPS reverse proxy in front of 127.0.0.1:45833 (WebSocket on)
```
Invite address: `https://<server>/i/<invite code>` · admin page: `https://<server>/admin` · download page: `https://<server>/d`.

**Updates**: each server checks this repo's releases hourly, keeps a copy of the app files (Docker) and notifies its devices (admins can turn off auto-publish and publish manually). Apps download from their server but only install files whose SHA-256 matches the official GitHub `latest.json` of the same version; without a server copy they fall back to GitHub. Docker servers are refreshed daily by watchtower (optional). Fork the repo to publish your own builds — CI rewrites the update source to your fork ([docs/직접-배포하기.md](docs/직접-배포하기.md)).
