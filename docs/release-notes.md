**한국어** · [English](#english)

## 아나 {VERSION}

| 기기 | 파일 | 설치 |
|---|---|---|
| Windows | [Ahna-Setup.exe](https://github.com/{REPO}/releases/download/v{VERSION}/Ahna-Setup.exe) | 내려받아 실행하면 설치됩니다. ‘Windows의 PC 보호’ 창이 뜨면 [추가 정보] → [실행] |
| Mac | [Ahna-Mac.zip](https://github.com/{REPO}/releases/download/v{VERSION}/Ahna-Mac.zip) | 압축을 풀고 응용 프로그램 폴더로 옮기기. 처음 열 때 경고가 뜨면 시스템 설정 › 개인정보 보호 및 보안 › [그래도 열기] |
| Android | [Ahna-Android.apk](https://github.com/{REPO}/releases/download/v{VERSION}/Ahna-Android.apk) | 내려받아 설치 (출처를 알 수 없는 앱 허용) |
| iPhone · iPad | [Ahna-iOS.ipa](https://github.com/{REPO}/releases/download/v{VERSION}/Ahna-iOS.ipa) | 서명 전 IPA · Feather · Sideloadly 등으로 설치 |
| 리눅스 (SteamOS 등) | [Ahna-Linux-x64.tar.gz](https://github.com/{REPO}/releases/download/v{VERSION}/Ahna-Linux-x64.tar.gz) | 압축을 풀고 폴더 안에서 `sh install.sh` |

### 2.0에서 달라진 것
- **이 PC를 서버로**: 인터넷 서버 없이, 켜 둔 Windows·Mac·리눅스 PC 한 대가 같은 와이파이 안의 서버가 됩니다. 옵션에서 켜면 초대 주소와 QR이 나옵니다. [안내](https://github.com/{REPO}/blob/main/docs/이-PC를-서버로.md)
- **리눅스판 정식 배포**: SteamOS 데스크톱 모드 등에서 씁니다. 자동 업데이트도 됩니다.
- 글자 보내기: 보낸 뒤 입력칸이 비워집니다.
- 서버: 같은 버전을 다시 올려도 바뀐 파일을 알아채고 다시 받아 둡니다.

처음 실행하면 **초대 주소**(`https://서버/i/초대코드`)를 묻습니다. 서버 관리자에게 받은 주소를 붙여 넣으세요.
서버를 직접 만들려면 [서버 설치 안내](https://github.com/{REPO}#서버-만들기)를 보세요.

각 서버가 1시간 안에 이 버전을 받아 두고 연결된 기기에 알립니다. 앱은 서버의 파일이 이 릴리스와 같은지(SHA-256) 확인한 뒤 설치합니다.

<a id="english"></a>
## Ahna {VERSION} (English)

Download the file for your device above. On first launch the app asks for an **invite address** (`https://server/i/CODE`) from your server admin.

New in 2.0:
- **Use this PC as the server**: a Windows, Mac or Linux PC that stays on becomes the server for your local Wi-Fi — no internet server needed. The invite address carries the PC's self-signed certificate fingerprint (`?pin=`), which every app checks.
- **Linux build** (SteamOS desktop mode etc.) is now released, with automatic updates.
- Sending text clears the input box afterwards.

To host your own server (Docker on a NAS or Linux, or Cloudflare's free tier), see the [README](https://github.com/{REPO}#english).
Each server picks up this version within an hour and notifies its devices; apps verify the files against this release (SHA-256) before installing.
