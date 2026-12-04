#!/usr/bin/env python3
"""정식 배포 마지막 단계: 각 빌드가 릴리스에 올린 파일 정보로 latest.json을 만듭니다.

    WINDOWS='{...}' WINDOWS_SETUP='{...}' IOS='{...}' MAC='{...}' ANDROID='{...}' LINUX='{...}' \
      RELEASE_BASE=https://github.com/OWNER/REPO/releases/download/v1.0 NOTES_URL=… python3 scripts/make_manifest.py 1.0 out/latest.json
(각 값은 scripts/release_asset.py가 출력한 JSON). latest.json도 같은 릴리스에 올리면,
앱은 서버를 거치지 않고 https://github.com/OWNER/REPO/releases/latest/download/latest.json 을 6시간마다 확인합니다.
"""
import datetime, json, os, pathlib, sys

version, output = sys.argv[1].lstrip("vV"), pathlib.Path(sys.argv[2])
base = os.environ["RELEASE_BASE"].rstrip("/")
def asset(env):
    value = os.environ.get(env, "").strip()
    if not value: return None
    a = json.loads(value)
    return {"url": f"{base}/{a['name']}", "sha256": a["sha256"], "size": a["size"]}
missing = [k for k in ("WINDOWS", "IOS", "MAC", "ANDROID", "LINUX") if not os.environ.get(k, "").strip()]
if missing: sys.exit("빌드 결과를 받지 못했습니다: " + ", ".join(missing))
platforms = {k: v for k, v in {"windows": asset("WINDOWS"), "ios": asset("IOS"), "mac": asset("MAC"), "android": asset("ANDROID"), "linux": asset("LINUX")}.items() if v}
setup = asset("WINDOWS_SETUP")
manifest = {
    "name": "아나", "version": version,
    "publishedAt": datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
    "notesUrl": os.environ.get("NOTES_URL", ""), "fullInstallRequired": False,
    "platforms": platforms, "downloads": {"windows": setup["url"]} if setup else {},
}
output.parent.mkdir(parents=True, exist_ok=True)
output.write_text(json.dumps(manifest, ensure_ascii=False, indent=2), encoding="utf-8")
print("버전", version, "· 플랫폼", ", ".join(platforms))
