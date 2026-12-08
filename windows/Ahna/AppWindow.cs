using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace Ahna;

/// <summary>
/// 아나 화면을 브라우저 대신 아나 전용 창(WebView2, Windows에 들어 있는 Edge 엔진)에 띄웁니다.
/// 주소창·탭이 없고 작업 표시줄에 아나 아이콘으로 뜹니다. WebView2가 없는 PC면 예전처럼 기본 브라우저로 엽니다.
/// 화면 밖 주소(GitHub, 관리자 화면 등)는 기본 브라우저로 엽니다. 창 크기·위치는 기억합니다.
/// </summary>
internal sealed class AppWindow : Form
{
	static AppWindow? current;
	static bool? available;
	readonly WebView2 web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(0xEE, 0xF1, 0xF5) };
	readonly Uri home;
	static string Data => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AhnaOpen");
	static string BoundsPath => Path.Combine(Data, "window.json");

	/// UI 스레드에서 부르세요. 이미 열려 있으면 앞으로 가져오고 주소만 바꿉니다.
	public static void Show(string url)
	{
		if (available == false || !Uri.TryCreate(url, UriKind.Absolute, out var uri)) { Program.Open(url); return; }
		if (current is { IsDisposed: false } open)
		{
			open.Navigate(uri);
			Program.Reveal(open);
			return;
		}
		if (available is null)
		{
			try { available = !string.IsNullOrEmpty(CoreWebView2Environment.GetAvailableBrowserVersionString()); }
			catch { available = false; }
			if (available == false) { Program.Open(url); return; }
		}
		current = new AppWindow(uri);
		current.Show();
		Program.Reveal(current);
	}

	AppWindow(Uri uri)
	{
		home = uri;
		Text = "아나";
		try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? Application.ExecutablePath); } catch { }
		BackColor = Color.FromArgb(0xEE, 0xF1, 0xF5);
		MinimumSize = new Size(420, 520);
		StartPosition = FormStartPosition.Manual;
		LoadBounds();
		Controls.Add(web);
		Load += async (_, _) => await StartAsync();
		FormClosing += (_, _) => SaveBounds();
		FormClosed += (_, _) => { if (current == this) current = null; };
	}

	async Task StartAsync()
	{
		try
		{
			var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Data, "WebView2"));
			await web.EnsureCoreWebView2Async(env);
			var core = web.CoreWebView2;
			core.Settings.IsStatusBarEnabled = false;
			core.Settings.AreDevToolsEnabled = false;
			core.Settings.IsZoomControlEnabled = true;
			core.Settings.AreBrowserAcceleratorKeysEnabled = true;
			core.DocumentTitleChanged += (_, _) => Text = string.IsNullOrWhiteSpace(core.DocumentTitle) ? "아나" : core.DocumentTitle;
			// 새 창(target=_blank, window.open)과 화면 밖 주소는 기본 브라우저로
			core.NewWindowRequested += (_, e) => { e.Handled = true; Program.Open(e.Uri); };
			core.NavigationStarting += (_, e) =>
			{
				if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var target) && !Same(target)) { e.Cancel = true; Program.Open(e.Uri); }
			};
			web.Source = home;
		}
		catch
		{
			// WebView2를 쓸 수 없으면 브라우저로
			available = false;
			Program.Open(home.ToString());
			BeginInvoke(Close);
		}
	}

	bool Same(Uri target) => target.Scheme == home.Scheme && target.Host == home.Host && target.Port == home.Port;

	void Navigate(Uri uri)
	{
		if (web.CoreWebView2 is null) return;
		if (web.Source is { } now && now.GetLeftPart(UriPartial.Query) == uri.GetLeftPart(UriPartial.Query))
		{
			// 같은 화면: #owner=…&options=1 처럼 뒤쪽만 바뀌면 다시 읽지 않고 주소만
			web.CoreWebView2.ExecuteScriptAsync("location.hash = " + JsonSerializer.Serialize(uri.Fragment));
		}
		else web.Source = uri;
	}

	sealed record SavedBounds(int X, int Y, int Width, int Height, bool Maximized);

	void LoadBounds()
	{
		var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 800);
		var size = new Size(Math.Min(1280, area.Width - 80), Math.Min(860, area.Height - 80));
		Bounds = new Rectangle(area.Left + (area.Width - size.Width) / 2, area.Top + (area.Height - size.Height) / 2, size.Width, size.Height);
		try
		{
			if (!File.Exists(BoundsPath)) return;
			var b = JsonSerializer.Deserialize<SavedBounds>(File.ReadAllText(BoundsPath));
			if (b is null || b.Width < 420 || b.Height < 520) return;
			var rect = new Rectangle(b.X, b.Y, b.Width, b.Height);
			foreach (var screen in Screen.AllScreens)
				if (screen.WorkingArea.IntersectsWith(rect)) { Bounds = rect; if (b.Maximized) WindowState = FormWindowState.Maximized; return; }
		}
		catch { }
	}

	void SaveBounds()
	{
		try
		{
			var r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
			Directory.CreateDirectory(Data);
			File.WriteAllText(BoundsPath, JsonSerializer.Serialize(new SavedBounds(r.X, r.Y, r.Width, r.Height, WindowState == FormWindowState.Maximized)));
		}
		catch { }
	}
}
