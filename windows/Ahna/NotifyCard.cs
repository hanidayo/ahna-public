using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Ahna;

/// <summary>
/// 아나 알림 카드 (시안 A · 말랑 클레이): 화면 오른쪽 아래, 작업 표시줄 위에 둥근 카드로 떠오릅니다.
/// 아이콘 타일 · 머리글 · 본문 · (글자 미리보기) · 버튼. 최대 4장까지 쌓이고, 마우스를 올리면 사라지지 않습니다.
/// 방해 금지 · 집중 모드 · 전체 화면(게임·발표) 중에는 Windows 기본 알림으로 넘깁니다(Windows가 알아서 조용히 처리).
/// 창은 반투명 그림자까지 그리는 레이어드 창이며, 포커스를 빼앗지 않습니다.
/// </summary>
internal sealed class NotifyCard : Form
{
	internal enum Kind { File, Clipboard, Update, Nearby, Notice, Warning }

	internal sealed record Spec(Kind Kind, string Title, string Text, string? Preview = null, string? Primary = null, Action? OnPrimary = null, string? Secondary = null, Action? OnSecondary = null, Action? OnClick = null, int TimeoutMs = 6000);

	static readonly List<NotifyCard> stack = new();

	/// 지금 카드를 띄워도 되는지: Windows가 "알림 받을 수 있음"일 때만 (방해 금지·전체 화면·발표 중이면 false)
	public static bool CanShow
	{
		get
		{
			try { return SHQueryUserNotificationState(out int state) == 0 && state == 5; }
			catch { return false; }
		}
	}

	public static void Show(Spec spec, bool dark)
	{
		var card = new NotifyCard(spec, dark);
		stack.Insert(0, card);
		while (stack.Count > 4) stack[^1].Dismiss();
		card.Show();
		Arrange();
	}

	/// 작업 표시줄 위 오른쪽 아래부터 위로 쌓기 (새 카드가 맨 아래)
	static void Arrange()
	{
		var area = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1280, 800);
		int? cardBottom = null;
		foreach (var card in stack)
		{
			if (card.IsDisposed) continue;
			int edge = (int)(16 * card.s);
			cardBottom ??= area.Bottom - edge;
			int x = area.Right - edge - (card.Margin0 + (int)Math.Ceiling(card.cardRect.Width));
			int y = cardBottom.Value - (card.Margin0 + (int)Math.Ceiling(card.cardRect.Height));
			card.Location = new Point(x, y);
			cardBottom = y + card.Margin0 - card.Gap;
			card.Render();
		}
	}

	readonly Spec spec;
	readonly bool dark;
	readonly float s;
	readonly System.Windows.Forms.Timer timer = new() { Interval = 30 };
	readonly Font headerFont, bodyFont, buttonFont, previewFont;
	int elapsed;
	float alpha;
	bool hover, closing;
	Point mouse = new(-1, -1);
	RectangleF cardRect, closeRect, primaryRect, secondaryRect;
	int Margin0 => (int)(14 * s);
	int ShadowBottom => (int)(8 * s);
	int Gap => (int)(10 * s);

	NotifyCard(Spec spec, bool dark)
	{
		this.spec = spec;
		this.dark = dark;
		FormBorderStyle = FormBorderStyle.None;
		ShowInTaskbar = false;
		StartPosition = FormStartPosition.Manual;
		TopMost = true;
		CreateHandle();
		s = DeviceDpi / 96f;
		headerFont = new Font("Malgun Gothic", 9f, FontStyle.Bold);
		bodyFont = new Font("Malgun Gothic", 10.5f);
		buttonFont = new Font("Malgun Gothic", 10f, FontStyle.Bold);
		previewFont = new Font("Consolas", 10f);
		Size = Measure();
		timer.Tick += (_, _) => Tick();
		timer.Start();
	}

	protected override bool ShowWithoutActivation => true;

	protected override CreateParams CreateParams
	{
		get
		{
			var cp = base.CreateParams;
			cp.ExStyle |= 0x00080000 /* LAYERED */ | 0x00000080 /* TOOLWINDOW */ | 0x08000000 /* NOACTIVATE */ | 0x00000008 /* TOPMOST */;
			return cp;
		}
	}

	// ── 크기와 배치 ──
	float W => 392 * s;
	float Pad => 16 * s;
	float Tile => 44 * s;
	float ButtonH => 36 * s;

	Size Measure()
	{
		using var bmp = new Bitmap(1, 1);
		using var g = Graphics.FromImage(bmp);
		float textW = W - Pad * 2 - Tile - 14 * s;
		float h = Pad;
		h += g.MeasureString("가", headerFont).Height + 4 * s;
		h += Math.Min(g.MeasureString(spec.Text, bodyFont, (int)textW).Height, bodyFont.GetHeight(g) * 3 + 2);
		if (spec.Preview is { Length: > 0 }) h += 8 * s + 34 * s;
		if (spec.Primary is not null || spec.Secondary is not null) h += 10 * s + ButtonH;
		h = Math.Max(h + Pad, Tile + Pad * 2);
		cardRect = new RectangleF(Margin0, Margin0, W, h);
		return new Size((int)Math.Ceiling(W + Margin0 * 2), (int)Math.Ceiling(h + Margin0 * 2 + ShadowBottom));
	}

	// ── 색 ──
	Color Ink => dark ? Color.FromArgb(0xE8, 0xEA, 0xED) : Color.FromArgb(0x1B, 0x1B, 0x1B);
	Color Sub => dark ? Color.FromArgb(0xA7, 0xAE, 0xB8) : Color.FromArgb(0x5C, 0x65, 0x73);
	Color CardFill => dark ? Color.FromArgb(0x2B, 0x2E, 0x35) : Color.White;
	Color Accent => dark ? Color.FromArgb(0x4C, 0xC2, 0xFF) : Color.FromArgb(0x00, 0x5F, 0xB8);
	Color OnAccent => dark ? Color.FromArgb(0x00, 0x20, 0x33) : Color.White;
	Color Soft => dark ? Color.FromArgb(0x38, 0x3C, 0x45) : Color.FromArgb(0xED, 0xF2, 0xF9);

	(Color Tile, Color Glyph, Color Header) KindColors() => spec.Kind switch
	{
		Kind.Nearby => dark ? (Color.FromArgb(0x3B, 0x2D, 0x63), Color.FromArgb(0xA7, 0x8B, 0xFA), Color.FromArgb(0xA7, 0x8B, 0xFA)) : (Color.FromArgb(0xE8, 0xDE, 0xFC), Color.FromArgb(0x6D, 0x28, 0xD9), Color.FromArgb(0x6D, 0x28, 0xD9)),
		Kind.Update => dark ? (Color.FromArgb(0x1D, 0x40, 0x2C), Color.FromArgb(0x4A, 0xDE, 0x80), Color.FromArgb(0x4A, 0xDE, 0x80)) : (Color.FromArgb(0xD9, 0xF2, 0xE4), Color.FromArgb(0x0F, 0x7A, 0x45), Color.FromArgb(0x0F, 0x7A, 0x45)),
		Kind.Clipboard => dark ? (Color.FromArgb(0x4A, 0x33, 0x1C), Color.FromArgb(0xFD, 0xBA, 0x74), Color.FromArgb(0xFD, 0xBA, 0x74)) : (Color.FromArgb(0xFD, 0xE7, 0xD2), Color.FromArgb(0xB4, 0x53, 0x0F), Color.FromArgb(0xA0, 0x4A, 0x0C)),
		Kind.Warning => dark ? (Color.FromArgb(0x4A, 0x22, 0x22), Color.FromArgb(0xF9, 0x70, 0x66), Color.FromArgb(0xF9, 0x70, 0x66)) : (Color.FromArgb(0xFD, 0xE2, 0xE0), Color.FromArgb(0xB4, 0x23, 0x18), Color.FromArgb(0xB4, 0x23, 0x18)),
		_ => dark ? (Color.FromArgb(0x16, 0x30, 0x3F), Color.FromArgb(0x4C, 0xC2, 0xFF), Color.FromArgb(0x4C, 0xC2, 0xFF)) : (Color.FromArgb(0xD6, 0xE6, 0xF8), Color.FromArgb(0x00, 0x5F, 0xB8), Color.FromArgb(0x00, 0x5F, 0xB8)),
	};

	// ── 그리기 ──
	void Render()
	{
		if (IsDisposed || Width <= 0 || Height <= 0) return;
		using var bmp = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
		using (var g = Graphics.FromImage(bmp))
		{
			g.SmoothingMode = SmoothingMode.AntiAlias;
			g.PixelOffsetMode = PixelOffsetMode.HighQuality;
			g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
			g.Clear(Color.Transparent);
			float radius = 24 * s;
			// 부드러운 그림자: 여러 겹을 옅게
			for (int i = 12; i >= 1; i--)
			{
				float spread = i * 1.1f * s;
				var r = new RectangleF(cardRect.X - spread, cardRect.Y - spread + 6 * s, cardRect.Width + spread * 2, cardRect.Height + spread * 2);
				using var path = UiTheme.RoundRect(r, radius + spread);
				using var brush = new SolidBrush(Color.FromArgb(dark ? 9 : 6, 20, 40, 90));
				g.FillPath(brush, path);
			}
			using (var path = UiTheme.RoundRect(cardRect, radius))
			{
				using (var brush = new SolidBrush(CardFill)) g.FillPath(brush, path);
				// 클레이 느낌: 아래쪽 안쪽 그늘
				var state = g.Save();
				g.SetClip(path);
				var shade = new RectangleF(cardRect.X, cardRect.Bottom - 10 * s, cardRect.Width, 10 * s);
				using (var lg = new LinearGradientBrush(shade, Color.FromArgb(0, 0, 40, 100), Color.FromArgb(dark ? 40 : 16, 0, 40, 100), LinearGradientMode.Vertical)) g.FillRectangle(lg, shade);
				g.Restore(state);
				if (dark) { using var pen = new Pen(Color.FromArgb(40, 255, 255, 255), 1); g.DrawPath(pen, path); }
			}
			var (tileColor, glyph, headerColor) = KindColors();
			var tile = new RectangleF(cardRect.X + Pad, cardRect.Y + Pad, Tile, Tile);
			using (var path = UiTheme.RoundRect(tile, 15 * s))
			using (var brush = new SolidBrush(tileColor)) g.FillPath(brush, path);
			DrawGlyph(g, tile, glyph);

			float left = tile.Right + 14 * s, top = cardRect.Y + Pad, textW = cardRect.Right - Pad - left;
			var headerH = g.MeasureString("가", headerFont).Height;
			using (var brush = new SolidBrush(headerColor)) g.DrawString(spec.Title, headerFont, brush, new RectangleF(left, top, textW - 24 * s, headerH), new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });
			closeRect = new RectangleF(cardRect.Right - Pad - 22 * s, top - 3 * s, 22 * s, 22 * s);
			if (hover)
			{
				bool over = closeRect.Contains(mouse);
				if (over) { using var path = UiTheme.RoundRect(closeRect, 11 * s); using var b = new SolidBrush(Soft); g.FillPath(b, path); }
				using var pen = new Pen(Sub, 1.6f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round };
				float c = 5 * s, cx = closeRect.X + closeRect.Width / 2, cy = closeRect.Y + closeRect.Height / 2;
				g.DrawLine(pen, cx - c, cy - c, cx + c, cy + c); g.DrawLine(pen, cx + c, cy - c, cx - c, cy + c);
			}
			top += headerH + 4 * s;
			float bodyH = Math.Min(g.MeasureString(spec.Text, bodyFont, (int)textW).Height, bodyFont.GetHeight(g) * 3 + 2);
			using (var brush = new SolidBrush(Ink)) g.DrawString(spec.Text, bodyFont, brush, new RectangleF(left, top, textW, bodyH), new StringFormat { Trimming = StringTrimming.EllipsisWord });
			top += bodyH;
			if (spec.Preview is { Length: > 0 } preview)
			{
				top += 8 * s;
				var box = new RectangleF(left, top, textW, 34 * s);
				using (var path = UiTheme.RoundRect(box, 12 * s)) using (var b = new SolidBrush(dark ? Color.FromArgb(0x22, 0x25, 0x2B) : Color.FromArgb(0xF4, 0xF6, 0xFA))) g.FillPath(b, path);
				using var brush = new SolidBrush(Ink);
				g.DrawString(preview.ReplaceLineEndings(" "), previewFont, brush, new RectangleF(box.X + 10 * s, box.Y + 8 * s, box.Width - 20 * s, box.Height - 10 * s), new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap });
				top += 34 * s;
			}
			primaryRect = secondaryRect = RectangleF.Empty;
			if (spec.Primary is not null || spec.Secondary is not null)
			{
				top += 10 * s;
				float x = left;
				if (spec.Primary is { } p) { primaryRect = Button(g, p, x, top, true); x = primaryRect.Right + 8 * s; }
				if (spec.Secondary is { } sec) secondaryRect = Button(g, sec, x, top, false);
			}
		}
		Apply(bmp, (byte)Math.Clamp(alpha * 255, 0, 255));
	}

	RectangleF Button(Graphics g, string text, float x, float y, bool primary)
	{
		float w = g.MeasureString(text, buttonFont).Width + 30 * s;
		var r = new RectangleF(x, y, w, ButtonH);
		bool over = r.Contains(mouse);
		using (var path = UiTheme.RoundRect(r, ButtonH / 2))
		{
			var fill = primary ? (over ? UiTheme.Mix(Accent, Color.White, dark ? 0.12f : 0.1f) : Accent) : (over ? UiTheme.Mix(Soft, Ink, 0.06f) : Soft);
			using (var b = new SolidBrush(fill)) g.FillPath(b, path);
			var state = g.Save(); g.SetClip(path);
			var shade = new RectangleF(r.X, r.Bottom - 4 * s, r.Width, 4 * s);
			using (var b = new SolidBrush(Color.FromArgb(primary ? 40 : 18, 0, 0, 0))) g.FillRectangle(b, shade);
			g.Restore(state);
		}
		using var brush = new SolidBrush(primary ? OnAccent : (dark ? Ink : Color.FromArgb(0x2A, 0x3B, 0x52)));
		g.DrawString(text, buttonFont, brush, r, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
		return r;
	}

	void DrawGlyph(Graphics g, RectangleF tile, Color color)
	{
		float ox = tile.X + tile.Width * 0.27f, oy = tile.Y + tile.Height * 0.27f;
		using var pen = new Pen(color, 2.2f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
		float k = tile.Width * 0.46f / 24f;
		PointF Q(float x, float y) => new(ox + x * k, oy + y * k);
		switch (spec.Kind)
		{
			case Kind.Update:
				g.DrawLine(pen, Q(12, 3), Q(12, 15)); g.DrawLines(pen, new[] { Q(7, 11), Q(12, 16), Q(17, 11) }); g.DrawLine(pen, Q(5, 20), Q(19, 20)); break;
			case Kind.Clipboard:
				g.DrawRectangle(pen, ox + 8 * k, oy + 3 * k, 8 * k, 4 * k);
				g.DrawLines(pen, new[] { Q(8, 5), Q(5, 5), Q(5, 21), Q(19, 21), Q(19, 5), Q(16, 5) }); break;
			case Kind.Nearby:
				g.DrawEllipse(pen, ox + 9 * k, oy + 9 * k, 6 * k, 6 * k);
				g.DrawArc(pen, ox + 3 * k, oy + 3 * k, 18 * k, 18 * k, 135, 90); g.DrawArc(pen, ox + 3 * k, oy + 3 * k, 18 * k, 18 * k, -45, 90); break;
			case Kind.Warning:
				g.DrawLine(pen, Q(12, 6), Q(12, 13)); g.DrawLine(pen, Q(12, 17.5f), Q(12, 18)); g.DrawEllipse(pen, ox + 2 * k, oy + 2 * k, 20 * k, 20 * k); break;
			case Kind.Notice:
				UiTheme.DrawPlane(g, Rectangle.Round(tile), color); break;
			default:
				g.DrawLines(pen, new[] { Q(14, 3), Q(6, 3), Q(5, 4), Q(5, 20), Q(6, 21), Q(18, 21), Q(19, 20), Q(19, 8), Q(14, 3), Q(14, 8), Q(19, 8) }); break;
		}
	}

	// ── 움직임 · 마우스 ──
	void Tick()
	{
		if (closing)
		{
			alpha -= 0.12f;
			if (alpha <= 0) { timer.Stop(); stack.Remove(this); Close(); Arrange(); return; }
			Render(); return;
		}
		if (alpha < 1) { alpha = Math.Min(1, alpha + 0.12f); Render(); }
		if (!hover) elapsed += timer.Interval;
		if (elapsed >= spec.TimeoutMs) Dismiss();
	}

	public void Dismiss() { closing = true; if (!timer.Enabled) timer.Start(); }

	protected override void OnMouseMove(MouseEventArgs e)
	{
		mouse = e.Location;
		bool inside = cardRect.Contains(mouse);
		if (inside != hover) hover = inside;
		Cursor = primaryRect.Contains(mouse) || secondaryRect.Contains(mouse) || closeRect.Contains(mouse) ? Cursors.Hand : Cursors.Default;
		Render();
		base.OnMouseMove(e);
	}

	protected override void OnMouseLeave(EventArgs e)
	{
		hover = false; mouse = new Point(-1, -1); Render();
		base.OnMouseLeave(e);
	}

	protected override void OnMouseClick(MouseEventArgs e)
	{
		base.OnMouseClick(e);
		if (closing || !cardRect.Contains(e.Location)) return;
		Action? action = null;
		if (e.Button == MouseButtons.Right || closeRect.Contains(e.Location)) action = null;
		else if (primaryRect.Contains(e.Location)) action = spec.OnPrimary;
		else if (secondaryRect.Contains(e.Location)) action = spec.OnSecondary;
		else action = spec.OnClick;
		Dismiss();
		try { action?.Invoke(); } catch { }
	}

	protected override void Dispose(bool disposing)
	{
		if (disposing) { timer.Dispose(); headerFont.Dispose(); bodyFont.Dispose(); buttonFont.Dispose(); previewFont.Dispose(); }
		base.Dispose(disposing);
	}

	// ── 반투명 레이어드 창 ──
	void Apply(Bitmap bitmap, byte opacity)
	{
		IntPtr screen = GetDC(IntPtr.Zero), memory = CreateCompatibleDC(screen), hBitmap = IntPtr.Zero, old = IntPtr.Zero;
		try
		{
			hBitmap = bitmap.GetHbitmap(Color.FromArgb(0));
			old = SelectObject(memory, hBitmap);
			var size = new SIZE { cx = bitmap.Width, cy = bitmap.Height };
			var source = new POINT();
			var top = new POINT { x = Left, y = Top };
			var blend = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = opacity, AlphaFormat = 1 };
			UpdateLayeredWindow(Handle, screen, ref top, ref size, memory, ref source, 0, ref blend, 2);
		}
		finally
		{
			ReleaseDC(IntPtr.Zero, screen);
			if (hBitmap != IntPtr.Zero) { SelectObject(memory, old); DeleteObject(hBitmap); }
			DeleteDC(memory);
		}
	}

	[StructLayout(LayoutKind.Sequential)] struct POINT { public int x, y; }
	[StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
	[StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
	[DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize, IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
	[DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
	[DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
	[DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hDC);
	[DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
	[DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
	[DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr hObject);
	[DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
}
