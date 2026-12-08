using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Ahna;

/// <summary>
/// 트레이 아이콘 오른쪽 클릭 메뉴 (시안 A · 말랑 클레이): 연한 바탕, 둥근 모서리, 마우스를 올린 줄은 알약 모양 강조.
/// 끝내기 같은 마지막 항목은 빨간 글자. 다크 모드는 Windows 앱 테마를 따릅니다(열 때마다 다시 읽음).
/// </summary>
internal static class ClayMenu
{
	public static void Apply(ContextMenuStrip menu)
	{
		menu.Font = new Font("Malgun Gothic", 10f);
		menu.ShowImageMargin = false;
		menu.Padding = new Padding(6, 8, 6, 8);
		menu.DropShadowEnabled = true;
		menu.Opening += (_, _) =>
		{
			bool dark = UiTheme.ReadDarkMode();
			menu.Renderer = new Renderer(dark);
			menu.BackColor = dark ? Color.FromArgb(0x26, 0x28, 0x2E) : Color.FromArgb(0xF3, 0xF6, 0xFB);
			foreach (ToolStripItem item in menu.Items)
			{
				if (item is ToolStripMenuItem) { item.Padding = new Padding(10, 7, 18, 7); item.AutoSize = true; }
			}
		};
		menu.Opened += (_, _) =>
		{
			// Windows 11: 둥근 모서리 (DWMWA_WINDOW_CORNER_PREFERENCE = 33, ROUND = 2)
			try { int round = 2; DwmSetWindowAttribute(menu.Handle, 33, ref round, sizeof(int)); } catch { }
		};
	}

	sealed class Renderer : ToolStripProfessionalRenderer
	{
		readonly bool dark;
		Font? bold;
		public Renderer(bool dark) : base(new Colors(dark)) { this.dark = dark; RoundedEdges = true; }

		Color Text => dark ? Color.FromArgb(0xE8, 0xEA, 0xED) : Color.FromArgb(0x1B, 0x1B, 0x1B);
		Color Hover => dark ? Color.FromArgb(0x16, 0x30, 0x3F) : Color.FromArgb(0xDF, 0xEB, 0xF8);
		Color HoverText => dark ? Color.FromArgb(0x4C, 0xC2, 0xFF) : Color.FromArgb(0x00, 0x4A, 0x8F);
		Color Danger => dark ? Color.FromArgb(0xF9, 0x70, 0x66) : Color.FromArgb(0xB4, 0x23, 0x18);

		protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
		{
			using var brush = new SolidBrush(e.ToolStrip.BackColor);
			e.Graphics.FillRectangle(brush, e.AffectedBounds);
		}

		protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
		{
			using var pen = new Pen(dark ? Color.FromArgb(0x3A, 0x3D, 0x45) : Color.FromArgb(0xDC, 0xE3, 0xEE));
			var r = e.AffectedBounds; r.Width -= 1; r.Height -= 1;
			e.Graphics.DrawRectangle(pen, r);
		}

		protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
		{
			if (!e.Item.Selected || !e.Item.Enabled) return;
			var g = e.Graphics;
			g.SmoothingMode = SmoothingMode.AntiAlias;
			var r = new RectangleF(2, 1, e.Item.Width - 4, e.Item.Height - 2);
			using var path = UiTheme.RoundRect(r, r.Height / 2f);
			using var brush = new SolidBrush(Hover);
			g.FillPath(brush, path);
		}

		protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
		{
			bool last = e.Item.Owner is { } owner && owner.Items.IndexOf(e.Item) == owner.Items.Count - 1;
			e.TextColor = !e.Item.Enabled ? Color.Gray : last ? Danger : e.Item.Selected ? HoverText : Text;
			if (e.Item.Selected) { bold ??= new Font(e.Item.Font, FontStyle.Bold); e.TextFont = bold; }
			base.OnRenderItemText(e);
		}

		protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
		{
			int y = e.Item.Height / 2;
			using var pen = new Pen(dark ? Color.FromArgb(0x3A, 0x3D, 0x45) : Color.FromArgb(0xDC, 0xE3, 0xEE));
			e.Graphics.DrawLine(pen, 12, y, e.Item.Width - 12, y);
		}
	}

	sealed class Colors : ProfessionalColorTable
	{
		readonly bool dark;
		public Colors(bool dark) { this.dark = dark; UseSystemColors = false; }
		public override Color ToolStripDropDownBackground => dark ? Color.FromArgb(0x26, 0x28, 0x2E) : Color.FromArgb(0xF3, 0xF6, 0xFB);
		public override Color ImageMarginGradientBegin => ToolStripDropDownBackground;
		public override Color ImageMarginGradientMiddle => ToolStripDropDownBackground;
		public override Color ImageMarginGradientEnd => ToolStripDropDownBackground;
		public override Color MenuBorder => dark ? Color.FromArgb(0x3A, 0x3D, 0x45) : Color.FromArgb(0xDC, 0xE3, 0xEE);
		public override Color MenuItemBorder => Color.Transparent;
	}

	[DllImport("dwmapi.dll")]
	static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
