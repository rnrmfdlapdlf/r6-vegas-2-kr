using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;

namespace R6Vegas2KoreanPatcher
{
    // 전술 장비 화면 느낌의 어두운 테마. 게임 그림은 쓰지 않고 모두 직접 그린다. 배치는 imas 패처와 같다.
    internal static class UiTheme
    {
        public static readonly Color PageBackground = Color.FromArgb(21, 25, 30);
        public static readonly Color TopBar = Color.FromArgb(13, 16, 20);
        public static readonly Color Card = Color.FromArgb(32, 38, 45);
        public static readonly Color CardLine = Color.FromArgb(62, 72, 83);
        public static readonly Color Fill = Color.FromArgb(14, 17, 21);
        public static readonly Color Accent = Color.FromArgb(242, 158, 44);
        public static readonly Color AccentDark = Color.FromArgb(176, 98, 18);
        public static readonly Color Green = Color.FromArgb(104, 190, 92);
        public static readonly Color Red = Color.FromArgb(226, 84, 72);
        public static readonly Color Text = Color.FromArgb(236, 240, 243);
        public static readonly Color SubText = Color.FromArgb(158, 169, 180);
        public static readonly Color Muted = Color.FromArgb(104, 114, 124);

        private static PrivateFontCollection medium, bold;
        private static Bitmap backdrop;

        public static void LoadFonts(string folder)
        {
            medium = Load(Path.Combine(folder, "title_Medium.ttf"));
            bold = Load(Path.Combine(folder, "title_Bold.ttf")) ?? medium;
        }

        private static PrivateFontCollection Load(string path)
        {
            if (!File.Exists(path)) return null;
            try { var fonts = new PrivateFontCollection(); fonts.AddFontFile(path); return fonts.Families.Length > 0 ? fonts : null; }
            catch { return null; }
        }

        public static Font Font(float size, bool isBold)
        {
            var fonts = isBold ? bold : medium;
            if (fonts != null) return new Font(fonts.Families[0], size, FontStyle.Regular, GraphicsUnit.Point);
            return new Font("Malgun Gothic", size, isBold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
        }

        public static void PrepareGraphics(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        }

        // 왼쪽 위와 오른쪽 아래 모서리를 깎은 판
        public static GraphicsPath CutCorners(RectangleF r, float cut)
        {
            var path = new GraphicsPath();
            path.AddPolygon(new[] {
                new PointF(r.Left, r.Top + cut), new PointF(r.Left + cut, r.Top), new PointF(r.Right, r.Top),
                new PointF(r.Right, r.Bottom - cut), new PointF(r.Right - cut, r.Bottom), new PointF(r.Left, r.Bottom) });
            return path;
        }

        public static StringFormat Format(StringAlignment horizontal)
        { return new StringFormat { Alignment = horizontal, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap }; }

        public static void DrawText(Graphics g, string text, Font font, Color color, RectangleF bounds, StringAlignment align)
        { using (var brush = new SolidBrush(color)) using (var format = Format(align)) g.DrawString(text, font, brush, bounds, format); }

        // 조준경 표시(상단 바와 아이콘, 배경의 옅은 무늬에 쓴다)
        public static void DrawReticle(Graphics g, RectangleF r, Color color, float width)
        {
            float cx = r.Left + r.Width / 2F, cy = r.Top + r.Height / 2F, radius = r.Width * .36F, inner = r.Width * .14F, outer = r.Width * .5F;
            using (var pen = new Pen(color, width))
            {
                g.DrawEllipse(pen, cx - radius, cy - radius, radius * 2F, radius * 2F);
                g.DrawLine(pen, cx - outer, cy, cx - inner, cy); g.DrawLine(pen, cx + inner, cy, cx + outer, cy);
                g.DrawLine(pen, cx, cy - outer, cx, cy - inner); g.DrawLine(pen, cx, cy + inner, cx, cy + outer);
            }
            using (var brush = new SolidBrush(color)) g.FillEllipse(brush, cx - width, cy - width, width * 2F, width * 2F);
        }

        // 창 배경은 한 번만 그려 두고 컨트롤마다 자기 자리만 붙인다(창 크기는 고정).
        private static Bitmap Backdrop(Size size)
        {
            if (backdrop != null && backdrop.Size == size) return backdrop;
            if (backdrop != null) backdrop.Dispose();
            backdrop = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height));
            using (var g = Graphics.FromImage(backdrop))
            {
                var all = new Rectangle(Point.Empty, backdrop.Size);
                using (var brush = new LinearGradientBrush(all, Color.FromArgb(38, 45, 53), PageBackground, LinearGradientMode.Vertical)) g.FillRectangle(brush, all);
                PrepareGraphics(g);
                using (var pen = new Pen(Color.FromArgb(9, 255, 255, 255), 1F))
                    for (int x = -size.Height; x < size.Width; x += 14) g.DrawLine(pen, x, size.Height, x + size.Height, 0);
                DrawReticle(g, new RectangleF(size.Width - 330, 90, 380, 380), Color.FromArgb(20, Accent), 3F);
            }
            return backdrop;
        }

        public static void PaintPage(Control control, Graphics g)
        {
            Form form = control.FindForm();
            if (form == null || !form.IsHandleCreated || !control.IsHandleCreated) { g.Clear(PageBackground); return; }
            Point at = form.PointToClient(control.PointToScreen(Point.Empty));
            g.DrawImage(Backdrop(form.ClientSize), new Rectangle(Point.Empty, control.Size), new Rectangle(at, control.Size), GraphicsUnit.Pixel);
        }

        // 카드 안의 컨트롤은 카드 색, 그 밖은 창 배경
        public static void PaintBackdrop(Control control, Graphics g)
        {
            for (Control parent = control.Parent; parent != null; parent = parent.Parent)
                if (parent is WinPanel) { g.Clear(Card); return; }
            PaintPage(control, g);
        }

        public static void DrawBadge(Graphics g, RectangleF r, string letter, Color color, bool enabled)
        {
            Color face = enabled ? color : Muted;
            using (var brush = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1F, r.Width, r.Height + 2F), ControlPaint.Light(face, .5F), ControlPaint.Dark(face, .05F), LinearGradientMode.Vertical)) g.FillEllipse(brush, r);
            using (var pen = new Pen(Color.FromArgb(150, 0, 0, 0), 1.5F)) g.DrawEllipse(pen, r);
            using (var font = new Font("Segoe UI", r.Height * .56F, FontStyle.Bold, GraphicsUnit.Pixel)) using (var brush = new SolidBrush(Color.White))
            using (var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                g.DrawString(letter, font, brush, new RectangleF(r.X, r.Y + 1F, r.Width, r.Height), format);
        }
    }

    internal abstract class ThemedControl : Control
    {
        protected bool Hovering, Pressing;
        protected ThemedControl(bool selectable)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.Selectable, selectable); TabStop = selectable; BackColor = Color.Transparent;
        }
        protected override void OnMouseEnter(EventArgs e) { Hovering = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Hovering = Pressing = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { Pressing = true; if (TabStop) Focus(); Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { Pressing = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnKeyUp(KeyEventArgs e) { if (TabStop && Enabled && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)) OnClick(EventArgs.Empty); base.OnKeyUp(e); }
        protected override void OnPaintBackground(PaintEventArgs e) { UiTheme.PaintBackdrop(this, e.Graphics); }
    }

    internal sealed class SpaceTableLayout : TableLayoutPanel
    {
        public SpaceTableLayout() { DoubleBuffered = true; }
        protected override void OnPaintBackground(PaintEventArgs e) { UiTheme.PaintBackdrop(this, e.Graphics); }
    }

    internal sealed class SpaceTabPage : TabPage
    {
        public SpaceTabPage(string text) : base(text) { DoubleBuffered = true; UseVisualStyleBackColor = false; }
        protected override void OnPaintBackground(PaintEventArgs e) { UiTheme.PaintPage(this, e.Graphics); }
    }

    internal sealed class TopBar : ThemedControl
    {
        private readonly string title, version;
        private readonly Font titleFont = UiTheme.Font(14F, true), versionFont = UiTheme.Font(9.5F, false);
        public TopBar(string title, string version) : base(false) { this.title = title; this.version = version; Dock = DockStyle.Top; Height = 60; }
        protected override void Dispose(bool disposing) { if (disposing) { titleFont.Dispose(); versionFont.Dispose(); } base.Dispose(disposing); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(UiTheme.TopBar); UiTheme.PrepareGraphics(g);
            using (var brush = new SolidBrush(UiTheme.Accent)) g.FillRectangle(brush, 0, Height - 2, Width, 2);
            UiTheme.DrawReticle(g, new RectangleF(18F, 12F, 34F, 34F), UiTheme.Accent, 2.2F);
            float width = g.MeasureString(title, titleFont).Width;
            UiTheme.DrawText(g, title, titleFont, UiTheme.Text, new RectangleF(62F, 0F, width + 6F, Height - 2F), StringAlignment.Near);
            UiTheme.DrawText(g, version, versionFont, UiTheme.Accent, new RectangleF(66F + width, 4F, 120F, Height - 2F), StringAlignment.Near);
        }
    }

    internal sealed class BadgeLink : ThemedControl
    {
        public BadgeLink(string text) : base(true)
        { Text = text; Font = UiTheme.Font(11F, true); Cursor = Cursors.Hand; AccessibleRole = AccessibleRole.Link; AccessibleName = text; }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.Clear(UiTheme.TopBar); UiTheme.PrepareGraphics(g);
            UiTheme.DrawBadge(g, new RectangleF(4F, (Height - 28F) / 2F, 28F, 28F), "Y", UiTheme.Accent, true);
            UiTheme.DrawText(g, Text, Font, Hovering || Focused ? UiTheme.Accent : UiTheme.Text, new RectangleF(40F, 0F, Width - 40F, Height), StringAlignment.Near);
        }
    }

    internal sealed class WinPanel : Panel
    {
        private readonly Font captionFont = UiTheme.Font(11.5F, true);
        private readonly int captionHeight;
        public WinPanel(string caption)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            Text = caption; captionHeight = string.IsNullOrEmpty(caption) ? 0 : 38;
            Padding = new Padding(16, captionHeight + 12, 16, 12);
        }
        protected override void Dispose(bool disposing) { if (disposing) captionFont.Dispose(); base.Dispose(disposing); }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics; UiTheme.PaintPage(this, g); UiTheme.PrepareGraphics(g);
            using (var path = UiTheme.CutCorners(new RectangleF(1F, 1F, Width - 3F, Height - 3F), 11F))
            {
                using (var brush = new SolidBrush(UiTheme.Card)) g.FillPath(brush, path);
                if (captionHeight > 0)
                {
                    var state = g.Save(); g.SetClip(path);
                    using (var brush = new SolidBrush(Color.FromArgb(24, 28, 34))) g.FillRectangle(brush, 0, 0, Width, captionHeight);
                    using (var brush = new SolidBrush(UiTheme.Accent)) g.FillRectangle(brush, 0, captionHeight - 2, 74, 2);
                    g.Restore(state);
                    UiTheme.DrawText(g, Text, captionFont, UiTheme.Text, new RectangleF(16F, 1F, Width - 32F, captionHeight - 2F), StringAlignment.Near);
                }
                using (var pen = new Pen(UiTheme.CardLine, 1.4F)) g.DrawPath(pen, path);
            }
        }
    }

    internal sealed class SectionHeading : ThemedControl
    {
        private readonly bool divider;
        public SectionHeading(string text, bool divider) : base(false) { Text = text; this.divider = divider; Font = UiTheme.Font(11F, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; UiTheme.PrepareGraphics(g);
            float top = divider ? 14F : 0F;
            if (divider) using (var pen = new Pen(UiTheme.CardLine, 1F)) g.DrawLine(pen, 0F, 6F, Width, 6F);
            using (var brush = new SolidBrush(UiTheme.Accent)) g.FillRectangle(brush, 0F, top + (Height - top) / 2F - 7F, 4F, 14F);
            UiTheme.DrawText(g, Text, Font, UiTheme.Accent, new RectangleF(12F, top, Width - 12F, Height - top), StringAlignment.Near);
        }
    }

    internal sealed class GameCheckBox : CheckBox
    {
        public GameCheckBox(string text)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            Text = text; AccessibleName = text; AutoSize = false; Font = UiTheme.Font(10.5F, false); Cursor = Cursors.Hand;
        }
        protected override void OnPaintBackground(PaintEventArgs e) { UiTheme.PaintBackdrop(this, e.Graphics); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; UiTheme.PaintBackdrop(this, g); UiTheme.PrepareGraphics(g);
            var box = new RectangleF(8F, (Height - 18F) / 2F, 18F, 18F);
            using (var brush = new SolidBrush(Checked ? (Enabled ? UiTheme.Accent : UiTheme.Muted) : UiTheme.Fill)) g.FillRectangle(brush, box);
            using (var pen = new Pen(Checked ? UiTheme.AccentDark : UiTheme.Muted, 1.4F)) g.DrawRectangle(pen, box.X, box.Y, box.Width, box.Height);
            if (Checked) using (var pen = new Pen(UiTheme.TopBar, 2.6F)) g.DrawLines(pen, new[] { new PointF(box.X + 4F, box.Y + 9F), new PointF(box.X + 8F, box.Y + 13F), new PointF(box.X + 14.5F, box.Y + 5F) });
            UiTheme.DrawText(g, Text, Font, Enabled ? UiTheme.Text : UiTheme.Muted, new RectangleF(36F, 0F, Width - 36F, Height), StringAlignment.Near);
            if (Focused && ShowFocusCues) using (var pen = new Pen(UiTheme.SubText, 1F) { DashStyle = DashStyle.Dot }) g.DrawRectangle(pen, 2, 2, Width - 5, Height - 5);
        }
    }

    // 한글 패치·원본 복구 버튼
    internal sealed class ActionButton : ThemedControl
    {
        private readonly string badge; private readonly Color badgeColor;
        public ActionButton(string text, string badge, Color badgeColor) : base(true)
        {
            Text = text; AccessibleName = text; AccessibleRole = AccessibleRole.PushButton; this.badge = badge; this.badgeColor = badgeColor;
            Font = UiTheme.Font(14F, true); Anchor = AnchorStyles.None; Size = new Size(190, 64); Enabled = false; Cursor = Cursors.Hand;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; UiTheme.PrepareGraphics(g);
            bool active = Enabled && (Hovering || Focused);
            var face = new RectangleF(2F, Pressing && Enabled ? 4F : 2F, Width - 5F, Height - 8F);
            using (var path = UiTheme.CutCorners(face, 11F))
            {
                using (var brush = new LinearGradientBrush(new RectangleF(face.X, face.Y - 1F, face.Width, face.Height + 2F), active ? Color.FromArgb(78, 88, 99) : Color.FromArgb(58, 67, 77), Color.FromArgb(28, 33, 39), LinearGradientMode.Vertical)) g.FillPath(brush, path);
                using (var pen = new Pen(!Enabled ? UiTheme.CardLine : active ? UiTheme.Accent : UiTheme.AccentDark, 2F)) g.DrawPath(pen, path);
            }
            UiTheme.DrawBadge(g, new RectangleF(face.X + 18F, face.Y + (face.Height - 32F) / 2F, 32F, 32F), badge, badgeColor, Enabled);
            UiTheme.DrawText(g, Text, Font, Enabled ? UiTheme.Text : UiTheme.Muted, new RectangleF(face.X + 58F, face.Y, face.Width - 64F, face.Height), StringAlignment.Near);
        }
    }

    // 판(PC/Xbox) 탭
    internal sealed class EditionTabs : TabControl
    {
        public EditionTabs()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.UserPaint, true);
            SizeMode = TabSizeMode.Fixed; ItemSize = new Size(190, 40); Font = UiTheme.Font(12F, true);
        }
        protected override void OnPaintBackground(PaintEventArgs e) { UiTheme.PaintPage(this, e.Graphics); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; UiTheme.PrepareGraphics(g);
            for (int i = 0; i < TabCount; i++)
            {
                Rectangle r = GetTabRect(i); bool selected = i == SelectedIndex;
                var face = new RectangleF(r.Left + 1F, r.Top + 2F, r.Width - 8F, r.Height - 5F);
                using (var path = UiTheme.CutCorners(face, 8F))
                {
                    using (var brush = new SolidBrush(selected ? UiTheme.Accent : UiTheme.Card)) g.FillPath(brush, path);
                    using (var pen = new Pen(selected ? UiTheme.Accent : UiTheme.CardLine, 1.4F)) g.DrawPath(pen, path);
                }
                UiTheme.DrawText(g, TabPages[i].Text, Font, selected ? UiTheme.TopBar : UiTheme.SubText, face, StringAlignment.Center);
            }
        }
    }

    internal sealed class ThemedProgressBar : ThemedControl
    {
        private int maximum = 100, value;
        public ThemedProgressBar() : base(false) { AccessibleRole = AccessibleRole.ProgressBar; AccessibleName = "패치 진행률"; }
        public int Maximum { get { return maximum; } set { maximum = value; Invalidate(); } }
        public int Value { get { return value; } set { this.value = Math.Max(0, Math.Min(maximum, value)); Invalidate(); } }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; UiTheme.PrepareGraphics(g);
            var track = new RectangleF(1F, 6F, Width - 3F, Height - 12F);
            using (var brush = new SolidBrush(UiTheme.Fill)) g.FillRectangle(brush, track);
            float width = track.Width * value / Math.Max(1, maximum);
            if (width > 1F) using (var brush = new LinearGradientBrush(track, UiTheme.AccentDark, UiTheme.Accent, LinearGradientMode.Horizontal)) g.FillRectangle(brush, track.X, track.Y, width, track.Height);
            using (var pen = new Pen(UiTheme.CardLine, 1.4F)) g.DrawRectangle(pen, track.X, track.Y, track.Width, track.Height);
        }
    }

    // 파일을 끌어다 놓는 점선 영역
    internal sealed class DropZone : ThemedControl
    {
        private readonly string hint; private readonly Font hintFont = UiTheme.Font(9.5F, false);
        public DropZone(string title, string hint) : base(false) { Text = title; this.hint = hint; Font = UiTheme.Font(12.5F, true); Cursor = Cursors.Hand; }
        protected override void Dispose(bool disposing) { if (disposing) hintFont.Dispose(); base.Dispose(disposing); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; UiTheme.PrepareGraphics(g);
            var zone = new RectangleF(1F, 1F, Width - 3F, Height - 3F);
            using (var path = UiTheme.CutCorners(zone, 10F))
            {
                using (var brush = new SolidBrush(UiTheme.Fill)) g.FillPath(brush, path);
                using (var pen = new Pen(Hovering ? UiTheme.Accent : UiTheme.Muted, 1.8F) { DashStyle = DashStyle.Dash }) g.DrawPath(pen, path);
            }
            UiTheme.DrawText(g, Text, Font, UiTheme.Text, new RectangleF(8F, Height / 2F - 38F, Width - 16F, 30F), StringAlignment.Center);
            using (var brush = new SolidBrush(UiTheme.SubText)) using (var format = new StringFormat { Alignment = StringAlignment.Center })
                g.DrawString(hint, hintFont, brush, new RectangleF(8F, Height / 2F, Width - 16F, 44F), format);
        }
    }

    internal enum StatusState { None, Busy, Ready, Missing }

    // 파일 상태 줄: ✔ / ❌ 표시는 직접 그린다
    internal sealed class StatusLabel : ThemedControl
    {
        private StatusState state;
        public StatusLabel() : base(false) { Font = UiTheme.Font(10F, false); }
        public StatusState State { get { return state; } set { state = value; Invalidate(); } }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; UiTheme.PrepareGraphics(g);
            float cy = Height / 2F;
            if (state == StatusState.Ready) using (var pen = new Pen(UiTheme.Green, 3F)) g.DrawLines(pen, new[] { new PointF(4F, cy), new PointF(9F, cy + 5F), new PointF(17F, cy - 6F) });
            else if (state == StatusState.Missing) using (var pen = new Pen(UiTheme.Red, 3F)) { g.DrawLine(pen, 5F, cy - 5F, 15F, cy + 5F); g.DrawLine(pen, 15F, cy - 5F, 5F, cy + 5F); }
            else if (state == StatusState.Busy) using (var brush = new SolidBrush(UiTheme.Accent)) for (int i = 0; i < 3; i++) g.FillEllipse(brush, 3F + i * 6F, cy - 2F, 4F, 4F);
            Color color = state == StatusState.Missing ? UiTheme.Red : state == StatusState.Ready ? UiTheme.Text : UiTheme.SubText;
            UiTheme.DrawText(g, Text, Font, color, new RectangleF(26F, 0F, Width - 26F, Height), StringAlignment.Near);
        }
    }
}
