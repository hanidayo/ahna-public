# 아나 (Ahna) · 공개판

> 경상도 말로 "아나~" — 옛다, 받아라. 툭 건네듯 주고받는 앱입니다.

**한국어** · [English](#english)

Windows · Mac · iPhone/iPad · Android 사이에서 파일과 글자(클립보드)를 주고받습니다.
**내 서버를 하나 만들고**, 지인에게 **초대 주소**를 보내면 됩니다.

- 같은 Wi-Fi에서는 서버를 거치지 않고 기기끼리 바로 보냅니다.
- 밖에서는 내 서버를 거쳐 어디서나 보냅니다(서버는 파일을 저장하지 않고 지나가게만 합니다).
- 등록하지 않은 사람과는 **근처 기기(Bluetooth)** 로, 앱이 없는 사람과는 **QR(브라우저)** 로 주고받습니다.
- 앱 업데이트는 서버를 거치지 않고 이 저장소의 [Releases](https://github.com/hanidayo/ahna-public/releases/latest)에서 각 앱이 직접 받습니다.

## 쓰는 사람: 앱 설치

| 기기 | 파일 | |
|---|---|---|
| Windows | [Ahna-Setup.exe](https://github.com/hanidayo/ahna-public/releases/latest/download/Ahna-Setup.exe) | 실행하면 설치. ‘Windows의 PC 보호’가 뜨면 [추가 정보] → [실행] |
| Mac | [Ahna-Mac.zip](https://github.com/hanidayo/ahna-public/releases/latest/download/Ahna-Mac.zip) | 압축을 풀고 응용 프로그램 폴더로. 처음 열 때 경고 → 시스템 설정 › 개인정보 보호 및 보안 › [그래도 열기] |
| Android | [Ahna-Android.apk](https://github.com/hanidayo/ahna-public/releases/latest/download/Ahna-Android.apk) | 내려받아 설치 |
| iPhone · iPad | [Ahna-iOS.ipa](https://github.com/hanidayo/ahna-public/releases/latest/download/Ahna-iOS.ipa) | 서명 전 IPA · [설치 안내](ios/iPhone-설치안내.md) (Feather · Sideloadly) |

처음 열면 **초대 주소**를 묻습니다. 서버 관리자에게 받은 `https://서버/i/초대코드` 를 그대로 붙여 넣으세요.

## 서버 만들기

서버는 아래 중 **하나**만 있으면 됩니다. 앱은 어느 쪽인지 상관없이 똑같이 동작합니다.

| 방법 | 이런 분께 | 비용 | 안내 |
|---|---|---|---|
| **NAS (Docker)** | Synology 등 NAS가 있는 분 | 무료 | [NAS 설치](docs/서버-설치-NAS.md) |
| **리눅스 (Docker)** | 집 PC·미니 PC·라즈베리 파이·VPS에 리눅스가 있는 분 | 무료 | [리눅스 설치](docs/서버-설치-리눅스.md) |
| **Cloudflare Tunnel** | 위 두 가지인데 포트포워딩이 안 되거나 하기 싫은 분 | 무료 | [Tunnel 연결](docs/서버-Cloudflare-Tunnel.md) |
| **Cloudflare 무료 서버** | 켜 둘 컴퓨터가 없는 분 | 무료 한도 안에서 무료 | [Cloudflare 무료 서버](docs/서버-설치-Cloudflare.md) |

[![Deploy to Cloudflare](https://deploy.workers.cloudflare.com/button)](https://deploy.workers.cloudflare.com/?url=https://github.com/hanidayo/ahna-public/tree/main/worker)

서버를 만들면:
1. **초대 주소** `https://(서버 주소)/i/(초대 코드)` 를 지인에게 보냅니다. 브라우저로 열면 앱 내려받기 링크도 함께 보입니다.
2. **관리자 페이지** `https://(서버 주소)/admin` 에서 연결된 기기·사용량을 보고, 공지·알림을 보내거나, 기기를 초기화·차단하고, 하루 사용량 한도를 정합니다.
3. **내려받기 화면** `https://(서버 주소)/d`

### 업데이트는 어떻게 오나요?

```
GitHub Releases (이 저장소)  ──►  각 사용자의 앱  (6시간마다 확인, 서버를 거치지 않음)
GHCR 서버 이미지             ──►  각 서버 (watchtower가 매일 새 이미지로 교체 · 선택)
```

- **앱**: 각 앱이 `releases/latest/download/latest.json` 을 직접 확인합니다. 서버 관리자가 할 일은 없습니다.
  Windows · Mac은 알아서 설치하고, Android는 APK를 받아 열면 되고, iPhone은 새 IPA를 받아 다시 설치합니다.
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
| `mac/` | Mac 앱 (SwiftUI + .NET 수신 구성요소) |
| `ios/` | iPhone · iPad 앱 + 공유 확장 |
| `android/` | Android 앱 |

<a id="english"></a>
## English

[한국어](#아나-ahna--공개판)

Ahna ("here, catch!" in the Gyeongsang dialect of Korean) sends files and clipboard text between Windows, Mac, iPhone/iPad and Android.
You **host your own server** and send friends an **invite address**.

- On the same Wi-Fi, devices talk directly — no server involved.
- Elsewhere, transfers go through your server (it only relays; files are not stored).
- Unregistered people nearby are reached over **Bluetooth LE**; people without the app use a **QR code** in the browser.
- App updates come straight from this repository's [Releases](https://github.com/hanidayo/ahna-public/releases/latest), not through your server.

**Install the app**: download the file for your device from the table above. On first launch, paste the invite address `https://server/i/CODE` you received.

**Host a server** — pick one:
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

**Updates**: apps check `releases/latest/download/latest.json` of this repo every 6 hours. Docker servers are refreshed daily by watchtower (optional). Fork the repo to publish your own builds — CI rewrites the update source to your fork ([docs/직접-배포하기.md](docs/직접-배포하기.md)).
