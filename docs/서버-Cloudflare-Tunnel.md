# 아나 서버 — Cloudflare Tunnel로 내보내기 (포트포워딩 없이)

NAS나 리눅스에 Docker로 아나 서버를 띄운 뒤, **공유기 포트포워딩 없이** Cloudflare를 통해 바깥에 내보내는 방법입니다.
준비물: Cloudflare 무료 계정과 **Cloudflare에 연결한 내 도메인** (예: `example.com` → `ahna.example.com`).

- 요청 하나는 100 MB까지만 지나갈 수 있지만, 아나 앱은 큰 파일을 알아서 나눠 보내므로 그대로 쓰면 됩니다.
- 인증서·포트포워딩·DDNS가 필요 없습니다.

## 1. 터널 만들기

1. Cloudflare 대시보드 › **Zero Trust** › Networks › **Tunnels** › Create a tunnel › **Cloudflared** 선택.
2. 이름(예: `ahna`)을 정하고 저장하면 설치 명령이 나옵니다. 그 안의 긴 **토큰**(`eyJ…`)만 복사해 둡니다.
3. **Public Hostname** 탭에서 추가:
   - Subdomain `ahna` · Domain `example.com`
   - Service: Type `HTTP` · URL **`ahna-server:8080`**

## 2. 서버 설정

[NAS](서버-설치-NAS.md) 또는 [리눅스](서버-설치-리눅스.md) 안내의 1–3단계(폴더·`.env`·컨테이너)까지 하고, 이어서:

1. [`server/compose.tunnel.yaml`](../server/compose.tunnel.yaml)을 `compose.yaml` 옆에 넣습니다.
2. `.env`에 두 줄을 넣거나 고칩니다.
   ```
   AHNA_ORIGIN=https://ahna.example.com
   TUNNEL_TOKEN=eyJ...복사한 토큰...
   ```
3. 두 파일을 함께 실행합니다.
   - 리눅스: `docker compose -f compose.yaml -f compose.tunnel.yaml up -d`
   - Synology Container Manager: 두 파일을 하나로 합쳐야 합니다. `compose.tunnel.yaml`의 `cloudflared:` 부분(아래 몇 줄)을 `compose.yaml`의 `services:` 안, `watchtower:` 위에 그대로 붙여 넣고 프로젝트를 다시 빌드하세요.

NAS 안내의 4–6단계(인증서·역방향 프록시·포트포워딩)는 **하지 않아도 됩니다.**

## 3. 확인

- `https://ahna.example.com/download` → 아나 내려받기 화면
- 초대 주소 `https://ahna.example.com/i/초대코드` · 관리자 `https://ahna.example.com/admin`
- 터널 상태는 Zero Trust › Tunnels에서 `HEALTHY` 로 보입니다.
