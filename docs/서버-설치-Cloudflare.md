# 아나 서버 — Cloudflare 무료 서버 (Workers)

켜 둘 컴퓨터나 NAS가 없을 때, Cloudflare의 무료 Workers에서 아나 서버를 돌리는 방법입니다.
Docker 서버판과 기능·주소가 같아서 앱은 차이를 모릅니다(기기 연결, 서버 중계, 근처 기기 맡기기, 관리자 페이지·공지·사용량 한도).
준비물: Cloudflare 무료 계정. **신용카드는 필요 없습니다.**

## 무료 한도 — 몇 명이 쓰기엔 충분합니다

| 항목 | 무료 한도 | 아나에서는 |
|---|---|---|
| Workers 요청 | 하루 10만 건 | 앱 화면·전송 요청. 평소 사용으로는 한참 남음 |
| Durable Object 실행 시간 | 하루 13,000 GB-초 | 기기가 연결돼 있는 동안 서버 하나(128 MB)가 켜져 있음 → 하루 종일 켜져도 약 10,800 |
| Durable Object 저장 공간 | 5 GB | 근처 기기로 맡긴 파일만 최대 10분 보관 |
| 요청 하나 크기 | 100 MB | 앱이 큰 파일을 자동으로 나눠 보냄 |

- 같은 Wi-Fi 안의 전송은 서버를 거치지 않으므로 한도와 상관없습니다.
- 매우 큰 파일을 자주 밖에서 주고받는다면 집 서버(NAS·리눅스)가 더 빠르고 넉넉합니다.
- 한도를 넘으면 그날(UTC 0시까지)은 서버 전송이 멈추고, 다음 날 다시 됩니다. 돈이 청구되지는 않습니다(무료 플랜).

## 방법 1. 버튼으로 (가장 쉬움)

1. [README의 **Deploy to Cloudflare** 버튼](../README.md#서버-만들기)을 누릅니다.
2. Cloudflare에 로그인하고 GitHub 계정을 연결하면, 내 GitHub에 서버 코드 사본을 만들고 배포합니다.
3. 비밀값 세 개를 묻습니다. **자리 표시 값을 꼭 바꾸세요** (그대로 두면 서버가 켜지지 않습니다).
   - `AHNA_KEY` : 64자리 임의의 16진수. [이 페이지](https://www.random.org/cgi-bin/randbyte?nbytes=32&format=h)의 글자에서 띄어쓰기를 빼거나, `openssl rand -hex 32` 로 만듭니다.
   - `AHNA_INVITE` : 초대 코드. 6자 이상, 영문·숫자·`-`·`_`
   - `AHNA_ADMIN_PASSWORD` : 관리자 페이지 비밀번호(8자 이상)
4. 배포가 끝나면 주소가 나옵니다: `https://ahna.(내 이름).workers.dev`

## 방법 2. 명령으로

PC에 [Node.js LTS](https://nodejs.org)를 설치하고:

```sh
git clone https://github.com/hanidayo/ahna-public.git      # 또는 ZIP으로 받아 풀기
cd ahna-public/worker
npm install
npx wrangler login                     # 브라우저가 열리면 Cloudflare 로그인 · 허용
npx wrangler deploy                    # 처음이면 workers.dev 하위 도메인을 정하라고 묻습니다
npx wrangler secret put AHNA_KEY       # 64자리 16진수 붙여 넣기 (openssl rand -hex 32)
npx wrangler secret put AHNA_INVITE
npx wrangler secret put AHNA_ADMIN_PASSWORD
```

## 확인

- `https://ahna.(내 이름).workers.dev/download` → 아나 내려받기 화면 (비밀값이 없으면 ‘설정이 필요합니다’ 안내가 보입니다)
- 초대 주소: `https://ahna.(내 이름).workers.dev/i/초대코드` · 관리자: `/admin`
- 내 도메인을 쓰려면 Cloudflare 대시보드 › Workers & Pages › ahna › 설정 › 도메인 및 경로 › 사용자 지정 도메인 추가. 주소가 바뀌면 지인에게 새 초대 주소를 보내야 합니다.

## 업데이트

**앱 업데이트**는 서버가 1시간마다 GitHub에서 새 버전을 확인하고, 배포하면 연결된 기기에 알림을 보냅니다. 무료판은 파일을 따로 받아 두지 않아서 기기는 GitHub에서 내려받습니다. 관리자 페이지 › 앱 업데이트에서 자동 배포를 끄고 직접 [지금 배포]할 수 있습니다.

**서버 프로그램**을 새 버전으로 바꾸려면:

- **방법 1로 만든 경우**: 내 GitHub에 만들어진 저장소를 열고 이 저장소의 새 내용을 가져옵니다(GitHub의 **Sync fork** 또는 새 `worker/` 폴더로 덮어쓰기). Cloudflare가 자동으로 다시 배포합니다.
- **방법 2로 만든 경우**: `git pull` 후 `cd worker && npx wrangler deploy`.

연결된 기기 정보와 관리자 설정은 유지됩니다. `AHNA_KEY`를 바꾸면 모든 기기가 초대 주소로 다시 연결해야 합니다.

## 알아 둘 것

- 서버 상태는 Durable Object 하나에 있습니다. Cloudflare가 서버를 옮기거나 다시 시작하면 기기들이 몇 초 안에 자동으로 다시 연결합니다(근처 기기로 맡겨 두던 파일은 사라질 수 있음).
- 관리자 페이지의 IP는 Cloudflare가 알려 주는 접속 IP입니다.
- 하루 사용량의 0시 기준은 `wrangler.toml`의 `AHNA_TZ` (기본 `Asia/Seoul`).
