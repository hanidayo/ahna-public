# 아나 서버 — NAS (Docker)

Synology NAS(DSM 7.2 이상, Container Manager) 기준입니다. QNAP(Container Station) 등 Docker Compose를 쓸 수 있는 NAS도 순서는 같습니다.
준비물: 인터넷에서 접속할 **HTTPS 주소** 하나 (예: Synology DDNS `이름.synology.me` · 내 도메인).

> 포트포워딩을 할 수 없거나 하기 싫으면 5–6단계 대신 [Cloudflare Tunnel](서버-Cloudflare-Tunnel.md)을 쓰세요.

## 1. 폴더와 파일

1. File Station에서 `docker/ahna` 폴더를 만듭니다 (예: `/volume1/docker/ahna`).
2. 이 저장소의 [`server/compose.yaml`](../server/compose.yaml)과 [`server/.env.example`](../server/.env.example)을 내려받아 그 폴더에 넣습니다.
3. `.env.example`의 이름을 **`.env`** 로 바꿉니다(앞의 점 포함). File Station에서 이름 바꾸기가 안 되면 PC에서 바꿔 올립니다.

## 2. `.env` 채우기

| 항목 | 넣을 값 |
|---|---|
| `AHNA_ORIGIN` | 서버 주소. 경로 없이 `https://이름.synology.me` 처럼 |
| `AHNA_KEY` | 64자리 임의의 16진수. PC에서 만들기 — Mac·리눅스: `openssl rand -hex 32` · Windows PowerShell: `-join ((1..64) \| % { '{0:x}' -f (Get-Random -Max 16) })` |
| `AHNA_INVITE` | 초대 코드. 6자 이상, 영문·숫자·`-`·`_` (예: `MYHOME-2026`) |
| `AHNA_ADMIN_PASSWORD` | 관리자 페이지 비밀번호(8자 이상). 비우면 관리자 페이지가 꺼집니다 |
| `TZ` | 하루 사용량이 바뀌는 기준 시간대 (기본 `Asia/Seoul`) |

`AHNA_KEY`를 바꾸면 모든 기기의 연결이 끊기고 초대 주소로 다시 연결해야 합니다. 잘 보관하세요.

## 3. 컨테이너 띄우기

Container Manager › **프로젝트** › **생성**
- 프로젝트 이름: `ahna` · 경로: 위 폴더 · 원본: **기존 docker-compose.yml 사용** → `compose.yaml` 선택
- 웹 포털 설정은 건너뛰고 **완료** → 이미지를 받아 `ahna-server`, `ahna-watchtower` 두 컨테이너가 실행됩니다.

## 4. 인증서

제어판 › 보안 › **인증서** › 추가 › Let's Encrypt로 `AHNA_ORIGIN`의 도메인 인증서를 받습니다 (DDNS는 제어판 › 외부 액세스 › DDNS).

## 5. 역방향 프록시

제어판 › 로그인 포털 › 고급 › **역방향 프록시** › 생성
- 소스: 프로토콜 `HTTPS` · 호스트 이름 `이름.synology.me` · 포트 `443`
- 대상: 프로토콜 `HTTP` · 호스트 이름 `localhost` · 포트 `45833`
- **사용자 지정 머리글** › 생성 › **WebSocket** (Upgrade · Connection 두 줄이 생깁니다)
- 제어판 › 보안 › 인증서 › 설정에서 이 역방향 프록시 항목에 4단계 인증서를 연결합니다.

## 6. 공유기 포트포워딩

공유기 설정에서 **TCP 443 → NAS의 443** 을 열어 줍니다(공유기마다 메뉴 이름이 다릅니다: 포트포워딩 · 가상 서버 · NAT).

## 7. 확인

- 브라우저로 `https://이름.synology.me/download` → 아나 내려받기 화면이 보이면 성공입니다.
- `https://이름.synology.me/i/초대코드` 가 지인에게 보낼 **초대 주소**입니다.
- `https://이름.synology.me/admin` → 관리자 페이지.

## 업데이트 · 관리

- **서버**: watchtower가 매일 04:30 새 이미지를 받아 아나 컨테이너만 바꿉니다. 끄려면 `compose.yaml`에서 `watchtower` 부분을 지우고 프로젝트를 다시 빌드하세요. 직접 바꿀 때는 Container Manager › 프로젝트 › ahna › 작업 › **빌드**(새 이미지 받기).
- **앱**: 서버가 1시간마다 GitHub에서 새 버전을 확인해 `ahna-data` 볼륨에 받아 두고(한 버전에 약 300 MB), 연결된 기기에 알림을 보냅니다. 관리자 페이지 › 앱 업데이트에서 자동 배포를 끄고 직접 [지금 배포]할 수도 있습니다.
- 초대 코드를 바꾸려면 `.env`의 `AHNA_INVITE`를 고치고 프로젝트를 다시 시작합니다(이미 연결된 기기는 그대로 유지).
- 서버는 주고받는 파일을 저장하지 않습니다. 근처 기기로 맡긴 파일만 최대 10분 동안 `ahna-data` 볼륨에 잠시 둡니다.

## 문제 해결

| 증상 | 확인 |
|---|---|
| 앱이 `서버에 연결하지 못했습니다` | 주소가 `https://`인지, 휴대폰 데이터(밖)에서 `/download`가 열리는지 |
| `/download`는 열리는데 연결이 자꾸 끊김 | 역방향 프록시에 **WebSocket 머리글**을 넣었는지 |
| 400 오류 | `.env`의 `AHNA_ORIGIN`이 브라우저 주소와 정확히 같은지(포트 포함) |
| 컨테이너가 바로 꺼짐 | Container Manager › 컨테이너 › ahna-server › 로그: `AHNA_KEY`(64자리 16진수) · `AHNA_INVITE`(6자 이상, 영문·숫자·-·_) |
