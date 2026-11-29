#!/usr/bin/env python3
"""Cloudflare 무료 서버판(worker/)의 관리자 화면을 Docker 서버판과 같게 맞춥니다.

    python3 scripts/gen_worker_page.py          # worker/src/admin-page.js 다시 만들기
    python3 scripts/gen_worker_page.py --check  # 같은지 확인만 (CI)
"""
import json, pathlib, re, sys
root = pathlib.Path(__file__).resolve().parents[1]
s = (root / "server/Server/AdminPage.cs").read_text(encoding="utf-8-sig")
m = re.search(r'=> """\n(.*?)\n""".Replace\("__NONCE__", nonce\);', s, re.S)
if not m: sys.exit("AdminPage.cs에서 화면을 찾지 못했습니다.")
out = ("// 자동 생성: scripts/gen_worker_page.py 가 server/Server/AdminPage.cs 에서 그대로 옮깁니다. 직접 고치지 마세요.\n"
       "export const ADMIN_HTML = " + json.dumps(m.group(1), ensure_ascii=False) + ";\n")
target = root / "worker/src/admin-page.js"
if "--check" in sys.argv:
    if target.read_text(encoding="utf-8") != out: sys.exit("worker/src/admin-page.js가 AdminPage.cs와 다릅니다. python3 scripts/gen_worker_page.py 를 실행하세요.")
    print("관리자 화면 같음")
else:
    target.write_text(out, encoding="utf-8"); print("worker/src/admin-page.js 만듦")
