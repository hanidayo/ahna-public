using System.Security.Cryptography;
using System.Text;
namespace Ahna;

// 리눅스판: 저장하는 연결 토큰 등을 암호화하는 키. ~/.local/share/AhnaOpen/secret.key (본인만 읽기, 0600)
// Mac판과 같은 형식(AES-GCM)입니다.
internal static class RemoteKey
{
    static byte[]? key;
    public static void Load(string path)
    {
        if (File.Exists(path))
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length != 32) throw new CryptographicException("secret.key 형식이 올바르지 않습니다.");
            key = bytes; return;
        }
        key = RandomNumberGenerator.GetBytes(32);
        using (var stream = new FileStream(path, new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite }))
            stream.Write(key);
    }
    public static string Protect(string value)
    {
        var nonce = RandomNumberGenerator.GetBytes(12);
        var clear = Encoding.UTF8.GetBytes(value); var encrypted = new byte[clear.Length]; var tag = new byte[16];
        using var aes = new AesGcm(key ?? throw new InvalidOperationException("Key not initialized"), 16);
        aes.Encrypt(nonce, clear, encrypted, tag);
        return "lnx1:" + Convert.ToBase64String(nonce.Concat(tag).Concat(encrypted).ToArray());
    }
    public static string Unprotect(string value)
    {
        if (value.Length == 0) return "";
        if (!value.StartsWith("lnx1:")) throw new CryptographicException("Unrecognized stored secret");
        var data = Convert.FromBase64String(value[5..]);
        if (data.Length < 28) throw new CryptographicException("Incomplete stored secret");
        var clear = new byte[data.Length - 28];
        using var aes = new AesGcm(key ?? throw new InvalidOperationException("Key not initialized"), 16);
        aes.Decrypt(data.AsSpan(0, 12), data.AsSpan(28), data.AsSpan(12, 16), clear);
        return Encoding.UTF8.GetString(clear);
    }
}
