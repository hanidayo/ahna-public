#!/usr/bin/env python3
"""앱 업데이트를 받을 GitHub 저장소(Releases)와 서버 이미지 이름을 이 저장소로 맞춥니다.

    python3 scripts/set_repo.py OWNER/REPO

포크해서 직접 배포할 때 CI(release.yml)가 ${{ github.repository }}로 자동 실행합니다.
기본값은 hanidayo/ahna-public 입니다. 서버 주소는 앱에 넣지 않습니다(사용자가 초대 주소로 넣음).
"""
import pathlib, re, sys
root = pathlib.Path(__file__).resolve().parents[1]
repo = sys.argv[1].strip()
if not re.fullmatch(r"[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+", repo): sys.exit("저장소는 OWNER/REPO 형식이어야 합니다: " + repo)
files = ["server/Common/Wire.cs", "windows/Ahna.Remote/Wire.cs", "ios/Shared/Brand.swift", "mac/Sources/Brand.swift",
         "android/app/src/main/java/me/ahna/Brand.java", "worker/src/index.js"]
for rel in files:
    p = root / rel
    raw = p.read_bytes(); bom = raw.startswith(b"\xef\xbb\xbf"); s = raw.decode("utf-8-sig")
    if '"hanidayo/ahna-public"' not in s: sys.exit(f"{rel}: 기본 저장소 이름을 찾지 못했습니다.")
    p.write_bytes((b"\xef\xbb\xbf" if bom else b"") + s.replace('"hanidayo/ahna-public"', f'"{repo}"').encode("utf-8"))
compose = root / "server/compose.yaml"
compose.write_text(compose.read_text(encoding="utf-8").replace("ghcr.io/hanidayo/ahna-public-server", f"ghcr.io/{repo.lower()}-server"), encoding="utf-8")
print("업데이트 저장소:", repo)
