#!/bin/sh
# 아나 리눅스판 지우기. 받은 파일(다운로드/아나)은 그대로 둡니다.
#   sh ~/.local/share/AhnaOpen/app/uninstall.sh          프로그램만 지우기(연결 정보는 남김)
#   sh ~/.local/share/AhnaOpen/app/uninstall.sh --all    연결 정보까지 모두 지우기
data="${XDG_DATA_HOME:-$HOME/.local/share}"
config="${XDG_CONFIG_HOME:-$HOME/.config}"
[ -x "$data/AhnaOpen/app/ahna" ] && "$data/AhnaOpen/app/ahna" --quit 2>/dev/null
sleep 1
rm -f "$data/applications/ahna-open.desktop" "$config/autostart/ahna-open.desktop"
if [ "$1" = "--all" ]; then rm -rf "$data/AhnaOpen"; else rm -rf "$data/AhnaOpen/app"; fi
echo "아나를 지웠습니다."
