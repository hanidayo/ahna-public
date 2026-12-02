#!/bin/sh
# 아나 리눅스판 설치 (SteamOS 데스크톱 모드 등). 관리자 비밀번호가 필요 없습니다.
#   압축을 푼 폴더에서:  sh install.sh
# 프로그램은 ~/.local/share/AhnaOpen/app 에, 앱 메뉴와 로그인 자동 시작에 '아나'가 생깁니다.
set -e
here="$(cd "$(dirname "$0")" && pwd)"
data="${XDG_DATA_HOME:-$HOME/.local/share}"
app="$data/AhnaOpen/app"
# 켜져 있으면 끄고 바꿉니다.
[ -x "$app/ahna" ] && "$app/ahna" --quit 2>/dev/null || true
sleep 1
mkdir -p "$app"
cp -R "$here"/. "$app"/
chmod +x "$app/ahna"
mkdir -p "$data/applications"
cat > "$data/applications/ahna-open.desktop" <<DESKTOP
[Desktop Entry]
Type=Application
Name=아나
GenericName=파일·글자 주고받기
Comment=PC·휴대폰 사이에서 파일과 글자를 주고받습니다
Exec="$app/ahna"
Icon=$app/ahna.png
Terminal=false
Categories=Network;FileTransfer;Utility;
StartupNotify=false
Actions=quit;

[Desktop Action quit]
Name=아나 끄기
Exec="$app/ahna" --quit
DESKTOP
config="${XDG_CONFIG_HOME:-$HOME/.config}"
mkdir -p "$config/autostart"
cat > "$config/autostart/ahna-open.desktop" <<AUTOSTART
[Desktop Entry]
Type=Application
Name=아나
Comment=로그인하면 아나가 뒤에서 켜져 파일을 받습니다
Exec="$app/ahna" --background
Icon=$app/ahna.png
Terminal=false
X-GNOME-Autostart-enabled=true
AUTOSTART
command -v update-desktop-database >/dev/null 2>&1 && update-desktop-database "$data/applications" 2>/dev/null || true
nohup "$app/ahna" >/dev/null 2>&1 &
echo "아나를 설치했습니다. 앱 메뉴에서 '아나'를 찾을 수 있고, 로그인하면 자동으로 켜집니다."
echo "브라우저에 아나 화면이 열리면 초대 주소를 넣어 주세요."
