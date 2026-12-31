**한국어** · [English](#english)

## 아나 {VERSION}

| 기기 | 파일 | 설치 |
|---|---|---|
| Windows | [Ahna-Setup.exe](https://github.com/{REPO}/releases/download/v{VERSION}/Ahna-Setup.exe) | 내려받아 실행하면 설치됩니다. ‘Windows의 PC 보호’ 창이 뜨면 [추가 정보] → [실행] |
| Mac | [Ahna-Mac.zip](https://github.com/{REPO}/releases/download/v{VERSION}/Ahna-Mac.zip) | 압축을 풀고 응용 프로그램 폴더로 옮기기. 처음 열 때 경고가 뜨면 시스템 설정 › 개인정보 보호 및 보안 › [그래도 열기] |
| Android | [Ahna-Android.apk](https://github.com/{REPO}/releases/download/v{VERSION}/Ahna-Android.apk) | 내려받아 설치 (출처를 알 수 없는 앱 허용) |
| iPhone · iPad | [Ahna-iOS.ipa](https://github.com/{REPO}/releases/download/v{VERSION}/Ahna-iOS.ipa) | 서명 전 IPA · Feather · Sideloadly 등으로 설치 |
| 리눅스 (SteamOS 등) | [Ahna-Linux-x64.tar.gz](https://github.com/{REPO}/releases/download/v{VERSION}/Ahna-Linux-x64.tar.gz) | 압축을 풀고 폴더 안에서 `sh install.sh` |

### 2.9에서 달라진 것
- **추가한 기기의 이름이 바뀌면 따라 바뀜**(Windows·리눅스): 예전에는 기기를 추가할 때의 이름(예: ‘나의 Android’)이 계속 남았어요. 이제 그 기기와 연결될 때마다 지금 이름으로 고쳐요. Windows에서 바꾼 이 PC 이름도 다른 기기에 그대로 보여요.

### 2.8에서 달라진 것
- **Windows “이 앱을 열 수 없습니다(복구 필요)” 오류 해결**: 공유 창 등록(앱 신분)을 본체 Ahna.exe에서 떼어 공유 창 전용 AhnaShare.exe로 옮겼어요. 등록이 고장 나도 아나는 항상 실행되고, 실행할 때 고장 난 등록을 스스로 지우고 다시 등록해요.

### 2.7에서 달라진 것
- **Android 기기 이름**: 앱에서 이름을 따로 정하지 않았으면 ‘나의 Android’ 대신 Android 설정의 기기 이름을 써요. 설정에서 이름을 바꾸면 아나를 다시 열 때 서버·근처 기기에 새 이름이 알려져요. 앱 옵션에서 이름을 바꿔도 바로 서버에 다시 알려요(비우면 기기 설정의 이름으로 돌아가요).

### 2.6에서 달라진 것
- **iPhone 공유 메뉴로 보낸 것도 전송 기록에**: 사진 앱 등에서 [공유] → 아나로 보낸 파일·글자가 아나 앱의 전송 기록에 나타나요(앱을 열면 가져옴). 근처 기기로 보낸 것도 포함해요.

### 2.5에서 달라진 것
- **지난 글자 다시 복사**: 보낸 글자와 받은 글자가 최근 30개까지 남아, 보낸 기기에서도 언제든 다시 복사할 수 있어요. Windows·리눅스·Mac은 클립보드 칸의 ‘최근 글자’, iPhone·Android는 전송 기록에 [복사] 버튼이 생겼어요. 전송 기록을 지우면 함께 지워져요.

### 2.4에서 달라진 것
- **이 기기 이름 바꾸기**(Windows·리눅스): 아나 화면 위쪽의 기기 이름을 누르면 이름을 바꿀 수 있어요. 다른 기기에는 새 이름으로 보여요. 비워 두면 컴퓨터 이름으로 돌아가요.

### 2.3에서 달라진 것
- 2.2로 업데이트한 뒤 Windows에서 아나가 실행되지 않던 문제(코드 15612)를 고쳤어요.

### 2.2에서 달라진 것
- **화면 정리**: 위쪽 아나 이름 옆에 짧은 설명이 들어가고, 연결 상태 아래 **[서버 연결]**(지금 연결된 서버 주소를 보고 새 초대 주소로 바꾸기)·**[이 PC를 서버로]** 버튼이 생겼어요. 이 두 가지는 옵션에서 빠졌고, 이 컴퓨터에 연결하기(연결 코드)는 옵션의 기기 추가 쪽으로 옮겼어요.
- 전송 기록(왼쪽)과 도착한 파일(오른쪽)이 나란히 보여요.
- 트레이 아이콘 우클릭 메뉴도 새 디자인으로 바뀌었어요.
- Windows 공유 창에서 아나 아이콘이 보이도록 고쳤어요.

### 2.1에서 달라진 것
- **새 디자인(말랑 클레이)**: Windows 알림이 화면 오른쪽 아래 둥근 카드로 바뀌고, 카드에서 바로 [설치]·[열기]·[보기]를 누를 수 있어요. 방해 금지·전체 화면 중에는 Windows 기본 알림으로 조용히 넘어가요. 클립보드·보내기·근처 기기·QR 창과 아나 화면도 같은 느낌으로 바뀌었어요.
- **아나 전용 창**: Windows에서 아나 화면이 브라우저 대신 아나 창으로 열려요(Windows에 들어 있는 Edge WebView2). 리눅스는 Chrome 계열이 있으면 주소창 없는 앱 창으로 열려요.
- **Windows 공유 창에 아나**: 사진·파일의 [공유]에서 아나를 고를 수 있어요. 설치할 때 Windows 확인 창에서 [예]를 한 번 눌러 주세요.
- 트레이의 클립보드 창도 보낸 뒤 입력칸이 비워져요.

### 2.0에서 달라진 것
- **이 PC를 서버로**: 인터넷 서버 없이, 켜 둔 Windows·Mac·리눅스 PC 한 대가 같은 와이파이 안의 서버가 됩니다. [안내](https://github.com/{REPO}/blob/main/docs/이-PC를-서버로.md)
- **리눅스판 정식 배포** (SteamOS 데스크톱 모드 등), 자동 업데이트.

처음 실행하면 **초대 주소**(`https://서버/i/초대코드`)를 묻습니다. 서버 관리자에게 받은 주소를 붙여 넣으세요.
서버를 직접 만들려면 [서버 설치 안내](https://github.com/{REPO}#서버-만들기)를 보세요.

각 서버가 1시간 안에 이 버전을 받아 두고 연결된 기기에 알립니다. 앱은 서버의 파일이 이 릴리스와 같은지(SHA-256) 확인한 뒤 설치합니다.

<a id="english"></a>
## Ahna {VERSION} (English)

Download the file for your device above. On first launch the app asks for an **invite address** (`https://server/i/CODE`) from your server admin.

New in 2.9: added devices now pick up their new name when they rename (Windows, Linux).
New in 2.8: fixes Windows "This app can't open (repair needed)" — the Share-sheet identity now lives in a separate AhnaShare.exe and repairs itself.
New in 2.7: Android uses the device name from system settings (instead of "My Android") unless you set one in Ahna, and renames reach the server right away.
New in 2.6: files and texts sent from the iPhone Share sheet now show up in the Ahna app's transfer history.
New in 2.5: sent and received texts stay (latest 30) and can be copied again from any device, including the one that sent them.
New in 2.4: click this device's name at the top of the Ahna window (Windows, Linux) to rename it.
New in 2.3: fixes Ahna not starting on Windows after updating to 2.2 (error 15612).
New in 2.2: a tidier main window (description in the header, Server and "Use this PC as server" buttons under the status, history and received files side by side), a new tray menu, and the Ahna icon now shows in the Windows Share sheet.
New in 2.1: a new soft "clay" look, Windows notification cards with action buttons, Ahna opens in its own window (WebView2) instead of the browser, and Ahna appears in the Windows Share sheet.

New in 2.0:
- **Use this PC as the server**: a Windows, Mac or Linux PC that stays on becomes the server for your local Wi-Fi — no internet server needed. The invite address carries the PC's self-signed certificate fingerprint (`?pin=`), which every app checks.
- **Linux build** (SteamOS desktop mode etc.) is now released, with automatic updates.
- Sending text clears the input box afterwards.

To host your own server (Docker on a NAS or Linux, or Cloudflare's free tier), see the [README](https://github.com/{REPO}#english).
Each server picks up this version within an hour and notifies its devices; apps verify the files against this release (SHA-256) before installing.
