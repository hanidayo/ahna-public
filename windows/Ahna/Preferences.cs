using System;
using System.IO;

namespace Ahna;

public sealed class Preferences
{
	private bool? recipientSavedNotifications;

	public string SavePath { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "아나");

	public bool Notifications { get; set; } = true;

	public bool RecipientSavedNotifications
	{
		get
		{
			return recipientSavedNotifications ?? Notifications;
		}
		set
		{
			recipientSavedNotifications = value;
		}
	}

	public bool RemoteEnabled { get; set; }

	public string RemoteUrl { get; set; } = "";

	public string RemoteKeyProtected { get; set; } = "";

	/// PC 서버(자체 서명 인증서)의 지문. 공인 인증서 서버면 빈 문자열. null이면 저장할 때 지금 값을 그대로 둡니다.
	public string? RemotePin { get; set; }
}
