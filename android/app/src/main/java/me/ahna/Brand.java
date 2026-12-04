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
    /** PC 서버(자체 서명 인증서)의 지문. 공인 인증서 서버면 빈 문자열. */
    static volatile String PIN = "";
    static void load(SharedPreferences prefs) { SERVER = prefs.getString("nasAddress", "").trim(); PIN = cleanPin(prefs.getString("nasPin", "")); trustPin(PIN); installTls(); }
    static void save(SharedPreferences prefs, String server) { save(prefs, server, server.equals(SERVER) ? PIN : ""); }
    static void save(SharedPreferences prefs, String server, String pin) { SERVER = server; PIN = cleanPin(pin); trustPin(PIN); prefs.edit().putString("nasAddress", server).putString("nasPin", PIN).commit(); }

    // ── 인증서 지문(pin) ──
    // PC 서버(이 PC를 서버로)는 같은 네트워크 안에서 자체 서명 인증서를 씁니다. 초대 주소의 ?pin= 값
    // (인증서 SHA-256 앞 16바이트, base64url 22자)과 같은 인증서만 믿습니다. 공인 인증서 서버는 평소처럼 확인합니다.
    private static final java.util.Set<String> PINS = java.util.Collections.newSetFromMap(new java.util.concurrent.ConcurrentHashMap<>());
    static void trustPin(String pin) { String p = cleanPin(pin); if (!p.isEmpty()) PINS.add(p); }
    static String cleanPin(String pin) { return pin != null && pin.matches("[A-Za-z0-9_-]{22}") ? pin : ""; }
    static String pinOf(byte[] certificate) {
        try {
            byte[] hash = java.security.MessageDigest.getInstance("SHA-256").digest(certificate);
            return android.util.Base64.encodeToString(java.util.Arrays.copyOf(hash, 16), android.util.Base64.URL_SAFE | android.util.Base64.NO_PADDING | android.util.Base64.NO_WRAP);
        } catch (java.security.NoSuchAlgorithmException e) { return ""; }
    }
    static boolean pinned(java.security.cert.Certificate[] chain) {
        if (PINS.isEmpty() || chain == null || chain.length == 0) return false;
        try { return PINS.contains(pinOf(chain[0].getEncoded())); } catch (java.security.cert.CertificateEncodingException e) { return false; }
    }
    private static javax.net.ssl.SSLContext tls;
    /** 공인 인증서(기기 기본 확인) 또는 저장한 지문과 같은 인증서를 믿는 TLS */
    static synchronized javax.net.ssl.SSLContext tls() {
        if (tls != null) return tls;
        try {
            javax.net.ssl.TrustManagerFactory f = javax.net.ssl.TrustManagerFactory.getInstance(javax.net.ssl.TrustManagerFactory.getDefaultAlgorithm());
            f.init((java.security.KeyStore) null);
            javax.net.ssl.X509TrustManager found = null;
            for (javax.net.ssl.TrustManager t : f.getTrustManagers()) if (t instanceof javax.net.ssl.X509TrustManager) { found = (javax.net.ssl.X509TrustManager) t; break; }
            final javax.net.ssl.X509TrustManager system = found;
            javax.net.ssl.X509ExtendedTrustManager pinnedOrSystem = new javax.net.ssl.X509ExtendedTrustManager() {
                @Override public void checkServerTrusted(java.security.cert.X509Certificate[] chain, String auth, java.net.Socket socket) throws java.security.cert.CertificateException {
                    if (pinned(chain)) return;
                    if (system instanceof javax.net.ssl.X509ExtendedTrustManager) ((javax.net.ssl.X509ExtendedTrustManager) system).checkServerTrusted(chain, auth, socket); else system.checkServerTrusted(chain, auth);
                }
                @Override public void checkServerTrusted(java.security.cert.X509Certificate[] chain, String auth, javax.net.ssl.SSLEngine engine) throws java.security.cert.CertificateException {
                    if (pinned(chain)) return;
                    if (system instanceof javax.net.ssl.X509ExtendedTrustManager) ((javax.net.ssl.X509ExtendedTrustManager) system).checkServerTrusted(chain, auth, engine); else system.checkServerTrusted(chain, auth);
                }
                @Override public void checkServerTrusted(java.security.cert.X509Certificate[] chain, String auth) throws java.security.cert.CertificateException { if (!pinned(chain)) system.checkServerTrusted(chain, auth); }
                @Override public void checkClientTrusted(java.security.cert.X509Certificate[] chain, String auth, java.net.Socket socket) throws java.security.cert.CertificateException { system.checkClientTrusted(chain, auth); }
                @Override public void checkClientTrusted(java.security.cert.X509Certificate[] chain, String auth, javax.net.ssl.SSLEngine engine) throws java.security.cert.CertificateException { system.checkClientTrusted(chain, auth); }
                @Override public void checkClientTrusted(java.security.cert.X509Certificate[] chain, String auth) throws java.security.cert.CertificateException { system.checkClientTrusted(chain, auth); }
                @Override public java.security.cert.X509Certificate[] getAcceptedIssuers() { return system.getAcceptedIssuers(); }
            };
            javax.net.ssl.SSLContext context = javax.net.ssl.SSLContext.getInstance("TLS");
            context.init(null, new javax.net.ssl.TrustManager[] { pinnedOrSystem }, null);
            tls = context;
        } catch (java.security.GeneralSecurityException e) {
            try { tls = javax.net.ssl.SSLContext.getDefault(); } catch (java.security.NoSuchAlgorithmException ignored) { }
        }
        return tls;
    }
    private static boolean installed;
    /** 앱의 모든 HTTPS(HttpURLConnection)에 적용: 지문이 맞으면 주소(IP) 확인도 건너뜁니다(인증서 자체가 맞음). */
    static synchronized void installTls() {
        if (installed) return;
        installed = true;
        javax.net.ssl.HttpsURLConnection.setDefaultSSLSocketFactory(tls().getSocketFactory());
        final javax.net.ssl.HostnameVerifier normal = javax.net.ssl.HttpsURLConnection.getDefaultHostnameVerifier();
        javax.net.ssl.HttpsURLConnection.setDefaultHostnameVerifier((host, session) -> {
            try { if (pinned(session.getPeerCertificates())) return true; } catch (javax.net.ssl.SSLPeerUnverifiedException ignored) { }
            return normal.verify(host, session);
        });
    }
    /** ahna.{기기 ID 32자}.{64자} */
    static boolean isMemberToken(String key) {
        return key != null && key.matches("ahna\\.[0-9a-fA-F]{32}\\.[0-9a-fA-F]{64}");
    }
    /** 초대 주소 읽기: "https://서버/i/코드" (또는 "https://서버#코드", "https://서버 코드") → {서버, 코드}.
     *  코드만 넣으면 서버는 ""(이미 연결했던 서버에 다시 가입). 형식이 틀리면 null. */
    static String[] parseInvite(String input) {
        String[] r = parseInviteWithPin(input);
        return r == null ? null : new String[] { r[0], r[1] };
    }
    /** PC 서버의 초대 주소는 끝에 ?pin=인증서지문 이 붙습니다 → {서버, 코드, 지문(없으면 "")} */
    static String[] parseInviteWithPin(String input) {
        String text = input == null ? "" : input.trim();
        if (text.isEmpty()) return null;
        String tail = "";
        int space = -1;
        for (int i = 0; i < text.length(); i++) { char ch = text.charAt(i); if (ch == ' ' || ch == '\t' || ch == '\n') { space = i; break; } }
        if (space > 0) { tail = text.substring(space + 1).trim(); text = text.substring(0, space); }
        if (!text.contains("://")) { String code = clean(text); return code.length() >= 6 ? new String[] { "", code, "" } : null; }
        try {
            java.net.URI uri = new java.net.URI(text);
            if (!"https".equals(uri.getScheme()) || uri.getHost() == null || uri.getHost().isEmpty() || uri.getRawUserInfo() != null) return null;
            String server = "https://" + uri.getHost() + (uri.getPort() > 0 ? ":" + uri.getPort() : "");
            String pin = "";
            String query = uri.getRawQuery();
            if (query != null) for (String part : query.split("&")) if (part.startsWith("pin=")) { pin = cleanPin(java.net.URLDecoder.decode(part.substring(4), "UTF-8")); if (pin.isEmpty()) return null; }
            String path = uri.getPath() == null ? "" : uri.getPath();
            String code = "";
            if (!tail.isEmpty()) code = clean(tail);
            else if (uri.getFragment() != null && !uri.getFragment().isEmpty()) code = clean(uri.getFragment());
            else if (path.startsWith("/i/")) code = clean(path.substring(3).replace("/", ""));
            else if (!(path.isEmpty() || path.equals("/"))) return null;
            return code.isEmpty() || code.length() >= 6 ? new String[] { server, code, pin } : null;
        } catch (java.net.URISyntaxException | java.io.UnsupportedEncodingException e) { return null; }
    }
    private static String clean(String s) {
        StringBuilder b = new StringBuilder();
        for (char ch : s.trim().toCharArray()) if ((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch == '-' || ch == '_') b.append(ch);
        return b.toString().toUpperCase(java.util.Locale.ROOT);
    }
}
