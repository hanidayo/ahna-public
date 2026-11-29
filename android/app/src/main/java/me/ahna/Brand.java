package me.ahna;

import android.content.SharedPreferences;

/** 공개판(셀프 호스팅) 아나: 서버 주소는 빌드에 없고, 처음 넣은 초대 주소에서 저장한 값을 씁니다. */
final class Brand {
    /** 앱 업데이트를 받을 GitHub 저장소(Releases). 포크하면 CI가 scripts/set_repo.py로 자기 저장소로 바꿉니다. */
    static final String UPDATE_REPO = "hanidayo/ahna-public";
    static final String UPDATE_MANIFEST = "https://github.com/" + UPDATE_REPO + "/releases/latest/download/latest.json";
    static final String RELEASES_PAGE = "https://github.com/" + UPDATE_REPO + "/releases/latest";
    /** 버전별 공식 업데이트 정보. 서버가 받아 둔 파일이 이것과 같은지(SHA-256) 확인합니다. */
    static String releaseManifest(String version) { return "https://github.com/" + UPDATE_REPO + "/releases/download/v" + version + "/latest.json"; }
    static boolean isVersion(String v) { return v != null && v.matches("[0-9]{1,6}\\.[0-9]{1,6}(\\.[0-9]{1,6})?"); }
    /** 지금 연결한 아나 서버(경로 없는 HTTPS). 앱·공유 화면이 시작할 때 load()로 채웁니다. 연결 전이면 빈 문자열. */
    static volatile String SERVER = "";
    private Brand() {}
    static void load(SharedPreferences prefs) { SERVER = prefs.getString("nasAddress", "").trim(); }
    static void save(SharedPreferences prefs, String server) { SERVER = server; prefs.edit().putString("nasAddress", server).commit(); }
    /** ahna.{기기 ID 32자}.{64자} */
    static boolean isMemberToken(String key) {
        return key != null && key.matches("ahna\\.[0-9a-fA-F]{32}\\.[0-9a-fA-F]{64}");
    }
    /** 초대 주소 읽기: "https://서버/i/코드" (또는 "https://서버#코드", "https://서버 코드") → {서버, 코드}.
     *  코드만 넣으면 서버는 ""(이미 연결했던 서버에 다시 가입). 형식이 틀리면 null. */
    static String[] parseInvite(String input) {
        String text = input == null ? "" : input.trim();
        if (text.isEmpty()) return null;
        String tail = "";
        int space = -1;
        for (int i = 0; i < text.length(); i++) { char ch = text.charAt(i); if (ch == ' ' || ch == '\t' || ch == '\n') { space = i; break; } }
        if (space > 0) { tail = text.substring(space + 1).trim(); text = text.substring(0, space); }
        if (!text.contains("://")) { String code = clean(text); return code.length() >= 6 ? new String[] { "", code } : null; }
        try {
            java.net.URI uri = new java.net.URI(text);
            if (!"https".equals(uri.getScheme()) || uri.getHost() == null || uri.getHost().isEmpty() || uri.getRawUserInfo() != null) return null;
            String server = "https://" + uri.getHost() + (uri.getPort() > 0 ? ":" + uri.getPort() : "");
            String path = uri.getPath() == null ? "" : uri.getPath();
            String code = "";
            if (!tail.isEmpty()) code = clean(tail);
            else if (uri.getFragment() != null && !uri.getFragment().isEmpty()) code = clean(uri.getFragment());
            else if (path.startsWith("/i/")) code = clean(path.substring(3).replace("/", ""));
            else if (!(path.isEmpty() || path.equals("/"))) return null;
            return code.isEmpty() || code.length() >= 6 ? new String[] { server, code } : null;
        } catch (java.net.URISyntaxException e) { return null; }
    }
    private static String clean(String s) {
        StringBuilder b = new StringBuilder();
        for (char ch : s.trim().toCharArray()) if ((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch == '-' || ch == '_') b.append(ch);
        return b.toString().toUpperCase(java.util.Locale.ROOT);
    }
}
