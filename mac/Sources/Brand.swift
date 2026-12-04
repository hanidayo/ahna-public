// 공개판(셀프 호스팅) 아나 — 앱 · 공유 확장이 함께 씁니다.
import Foundation
import CryptoKit
import Security

enum Brand {
    static let ahna = true
    static let name = "아나"
    /// 앱 업데이트를 받을 GitHub 저장소(Releases). 포크하면 CI가 scripts/set_repo.py로 자기 저장소로 바꿉니다.
    static let updateRepo = "hanidayo/ahna-public"
    static var updateManifest: String { "https://github.com/\(updateRepo)/releases/latest/download/latest.json" }
    static var releasesPage: String { "https://github.com/\(updateRepo)/releases/latest" }
    /// 버전별 공식 업데이트 정보. 서버가 받아 둔 파일이 이것과 같은지(SHA-256) 확인합니다.
    static func releaseManifest(_ version: String) -> String { "https://github.com/\(updateRepo)/releases/download/v\(version)/latest.json" }
    static func isVersion(_ v: String) -> Bool { let p = v.split(separator: ".", omittingEmptySubsequences: false); return (2...3).contains(p.count) && v.count < 20 && p.allSatisfy { !$0.isEmpty && $0.allSatisfy { $0.isASCII && $0.isNumber } } }
    /// 지금 연결한 아나 서버 주소(경로 없는 HTTPS). 빌드에는 없고, 처음 넣은 초대 주소에서 저장해 둔 값입니다.
    /// 본체 앱과 공유 확장이 같은 값을 쓰도록 공통 설정(ComputerVault)에 둡니다. 아직 연결 전이면 빈 문자열.
    static var server: String { ComputerVault.serverURL() }
    /// 아나 서버가 발급한 기기 토큰: ahna.{기기 ID 32자}.{64자}
    static func isMemberToken(_ key: String) -> Bool {
        let p = key.split(separator: ".", omittingEmptySubsequences: false)
        return p.count == 3 && p[0] == "ahna" && p[1].count == 32 && p[2].count == 64 && p[1].allSatisfy { $0.isASCII && $0.isHexDigit } && p[2].allSatisfy { $0.isASCII && $0.isHexDigit }
    }
    // ── 인증서 지문(pin) ──
    // PC 서버(이 PC를 서버로)는 같은 네트워크 안에서 자체 서명 인증서를 씁니다. 초대 주소의 ?pin= 값
    // (인증서 SHA-256 앞 16바이트, base64url 22자)과 같은 인증서만 믿습니다. 공인 인증서 서버는 평소처럼 확인합니다.
    /// 지금 연결한 서버의 인증서 지문(없으면 "")
    static var pin: String { ComputerVault.serverPin() }
    private static var extraPins = Set<String>()
    private static let pinLock = NSLock()
    static func trustPin(_ value: String) { let p = cleanPin(value); guard !p.isEmpty else { return }; pinLock.lock(); extraPins.insert(p); pinLock.unlock() }
    static func isTrusted(pin value: String) -> Bool { if !pin.isEmpty && value == pin { return true }; pinLock.lock(); defer { pinLock.unlock() }; return extraPins.contains(value) }
    static func cleanPin(_ value: String) -> String { value.count == 22 && value.allSatisfy { $0.isASCII && ($0.isLetter || $0.isNumber || $0 == "-" || $0 == "_") } ? value : "" }
    static func pinOf(_ certificate: Data) -> String {
        Data(SHA256.hash(data: certificate).prefix(16)).base64EncodedString().replacingOccurrences(of: "=", with: "").replacingOccurrences(of: "+", with: "-").replacingOccurrences(of: "/", with: "_")
    }
    /// 아나 서버로 가는 기본 연결(공인 인증서 또는 저장한 지문)
    static let session = URLSession(configuration: .default, delegate: PinnedTrust(), delegateQueue: nil)
    static func pinnedSession(_ configuration: URLSessionConfiguration) -> URLSession { URLSession(configuration: configuration, delegate: PinnedTrust(), delegateQueue: nil) }
    /// 초대 주소 읽기: "https://서버/i/코드" (또는 "https://서버#코드", "https://서버 코드") → (서버, 코드).
    /// 코드만 넣으면 server는 ""(이미 연결했던 서버에 다시 가입). 형식이 틀리면 nil.
    static func parseInvite(_ input: String) -> (server: String, code: String)? { parseInviteWithPin(input).map { ($0.server, $0.code) } }
    /// PC 서버의 초대 주소는 끝에 ?pin=인증서지문 이 붙습니다(없으면 "").
    static func parseInviteWithPin(_ input: String) -> (server: String, code: String, pin: String)? {
        var text = input.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !text.isEmpty else { return nil }
        var tail = ""
        if let space = text.firstIndex(where: { $0 == " " || $0 == "\t" || $0 == "\n" }) {
            tail = String(text[text.index(after: space)...]).trimmingCharacters(in: .whitespacesAndNewlines); text = String(text[..<space])
        }
        func clean(_ s: String) -> String { String(s.trimmingCharacters(in: .whitespaces).filter { $0.isASCII && ($0.isLetter || $0.isNumber || $0 == "-" || $0 == "_") }).uppercased() }
        if !text.contains("://") { let code = clean(text); return code.count >= 6 ? ("", code, "") : nil }
        guard let url = URLComponents(string: text), url.scheme == "https", let host = url.host, !host.isEmpty, url.user == nil else { return nil }
        let server = "https://" + host + (url.port.map { ":\($0)" } ?? "")
        var pin = ""
        if let value = url.queryItems?.first(where: { $0.name == "pin" })?.value { pin = cleanPin(value); if pin.isEmpty { return nil } }
        let path = url.path
        var code = ""
        if !tail.isEmpty { code = clean(tail) }
        else if let fragment = url.fragment, !fragment.isEmpty { code = clean(fragment.removingPercentEncoding ?? fragment) }
        else if path.hasPrefix("/i/") { let c = String(path.dropFirst(3)).trimmingCharacters(in: CharacterSet(charactersIn: "/")); code = clean(c.removingPercentEncoding ?? c) }
        else if !(path.isEmpty || path == "/") { return nil }
        return code.isEmpty || code.count >= 6 ? (server, code, pin) : nil
    }
}

/// 서버 인증서 확인: 공인 인증서면 그대로, 아니면 아나가 저장한 지문(PC 서버)과 같을 때만 믿습니다.
class PinnedTrust: NSObject, URLSessionDelegate, @unchecked Sendable {
    func urlSession(_ session: URLSession, didReceive challenge: URLAuthenticationChallenge, completionHandler: @escaping (URLSession.AuthChallengeDisposition, URLCredential?) -> Void) {
        guard challenge.protectionSpace.authenticationMethod == NSURLAuthenticationMethodServerTrust, let trust = challenge.protectionSpace.serverTrust else { completionHandler(.performDefaultHandling, nil); return }
        if SecTrustEvaluateWithError(trust, nil) { completionHandler(.performDefaultHandling, nil); return }
        if let chain = SecTrustCopyCertificateChain(trust) as? [SecCertificate], let leaf = chain.first,
           Brand.isTrusted(pin: Brand.pinOf(SecCertificateCopyData(leaf) as Data)) {
            completionHandler(.useCredential, URLCredential(trust: trust)); return
        }
        completionHandler(.cancelAuthenticationChallenge, nil)
    }
}
