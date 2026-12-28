using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using Windows.Management.Deployment;

namespace Ahna;

/// <summary>
/// Windows 공유 창에 아나가 나오게 하는 "앱 신분" 등록.
/// 설치 폴더의 identity\Ahna.msix(서명됨)를 설치 폴더를 외부 위치로 해서 이 사용자에게 등록합니다(관리자 권한 필요 없음).
/// 단, 서명 인증서(identity\Ahna-Sign.cer)를 이 PC가 믿어야 하는데, 그건 설치 프로그램이 관리자 확인 한 번으로 해 둡니다.
/// 인증서를 믿지 않거나 패키지가 없으면 조용히 넘어갑니다(우클릭 메뉴 등 나머지는 그대로).
/// </summary>
internal static class PackageIdentity
{
	public const string Name = "AhnaOpen";
	public const string Publisher = "CN=Ahna Open Source";

	static string Folder => Path.Combine(AppContext.BaseDirectory, "identity");
	static string Package => Path.Combine(Folder, "Ahna.msix");
	static string Certificate => Path.Combine(Folder, "Ahna-Sign.cer");

	/// 이 PC가 아나 서명 인증서를 믿는지 (설치 프로그램이 등록함)
	public static bool Trusted
	{
		get
		{
			try
			{
				if (!File.Exists(Certificate)) return false;
				using var cert = X509CertificateLoader.LoadCertificateFromFile(Certificate);
				using var store = new X509Store(StoreName.TrustedPeople, StoreLocation.LocalMachine);
				store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
				return store.Certificates.Find(X509FindType.FindByThumbprint, cert.Thumbprint, validOnly: false).Count > 0;
			}
			catch { return false; }
		}
	}

	/// 등록된 버전(없으면 null)
	static Version? Registered()
	{
		var package = new PackageManager().FindPackagesForUser(string.Empty, Name, Publisher).FirstOrDefault();
		if (package is null) return null;
		var v = package.Id.Version;
		return new Version(v.Major, v.Minor, v.Build, v.Revision);
	}

	/// 앱이 켜질 때: 패키지가 있고 인증서를 믿으면, 등록이 없거나 예전 버전·다른 폴더일 때 등록합니다.
	public static async Task EnsureAsync()
	{
		try
		{
			if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041) || !File.Exists(Package) || !Trusted) return;
			var mine = typeof(PackageIdentity).Assembly.GetName().Version ?? new Version(0, 0);
			var want = new Version(mine.Major, Math.Max(0, mine.Minor), 0, 0);
			var current = new PackageManager().FindPackagesForUser(string.Empty, Name, Publisher).FirstOrDefault();
			if (current is not null)
			{
				var v = current.Id.Version;
				var location = current.EffectiveExternalLocation?.Path ?? "";
				bool healthy = true; try { healthy = current.Status.VerifyIsOK(); } catch { }
				if (healthy && new Version(v.Major, v.Minor, v.Build, v.Revision) >= want
				    && string.Equals(location.TrimEnd('\\'), AppContext.BaseDirectory.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;
				// 고장(복구 필요)이거나 예전 등록이면 지우고 새로 등록
				if (!healthy || v.Major < 2 || v.Minor < 8 && v.Major == 2)
				{
					try { await new PackageManager().RemovePackageAsync(current.Id.FullName); Log(healthy ? "예전 등록 지움" : "고장 난 등록 지움"); } catch (Exception e) { Log("지우기 오류: " + e.Message); }
				}
			}
			var options = new AddPackageOptions
			{
				ExternalLocationUri = new Uri(AppContext.BaseDirectory),
				ForceUpdateFromAnyVersion = true,
				ForceAppShutdown = false
			};
			var result = await new PackageManager().AddPackageByUriAsync(new Uri(Package), options);
			Log(result.IsRegistered ? "등록됨 " + want : "등록 실패: " + result.ErrorText);
		}
		catch (Exception e) { Log("등록 오류: " + e.Message); }
	}

	/// 자동 업데이트로 2.1이 된 PC처럼 아직 인증서를 믿지 않으면: 공유 창에 넣자고 한 번 물어볼 수 있음
	public static bool CanOffer => OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041) && File.Exists(Package) && File.Exists(Certificate) && !Trusted && !File.Exists(OfferedFlag);
	static string OfferedFlag => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AhnaOpen", "identity-offered");
	public static void MarkOffered() { try { File.WriteAllText(OfferedFlag, DateTimeOffset.Now.ToString("O")); } catch { } }

	/// 관리자 확인(Windows 창) 한 번으로 아나 서명 인증서를 믿게 하고, 이어서 등록. 취소하면 false.
	public static async Task<bool> TrustAsync()
	{
		var psi = new ProcessStartInfo("powershell.exe")
		{
			UseShellExecute = true,
			Verb = "runas",
			WindowStyle = ProcessWindowStyle.Hidden,
			Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -Command \"Import-Certificate -FilePath '{Certificate}' -CertStoreLocation Cert:\\LocalMachine\\TrustedPeople | Out-Null\""
		};
		try
		{
			using var process = Process.Start(psi);
			if (process is not null) await process.WaitForExitAsync();
		}
		catch (Win32Exception) { return false; } // [아니요]
		if (!Trusted) return false;
		await EnsureAsync();
		return true;
	}

	/// 제거할 때
	public static async Task RemoveAsync()
	{
		try
		{
			foreach (var package in new PackageManager().FindPackagesForUser(string.Empty, Name, Publisher).ToList())
				await new PackageManager().RemovePackageAsync(package.Id.FullName);
		}
		catch (Exception e) { Log("제거 오류: " + e.Message); }
	}

	static void Log(string text)
	{
		try
		{
			var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AhnaOpen", "identity.log");
			Directory.CreateDirectory(Path.GetDirectoryName(path)!);
			File.AppendAllText(path, $"{DateTimeOffset.Now:O} {text}\n");
		}
		catch { }
	}

	public static string Status => Registered() is { } v ? "공유 창에 등록됨 (" + v + ")" : File.Exists(Package) ? (Trusted ? "등록 전" : "인증서를 믿지 않음 (설치 프로그램에서 허용 필요)") : "패키지 없음";
}
