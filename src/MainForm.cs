using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace R6Vegas2KoreanPatcher
{
    public sealed class MainForm : Form
    {
        private const string HomePageUrl = "https://rnrmfdlapdlf.github.io/";
        private const string SteamFolder = @"SteamLibrary\steamapps\common\Rainbow Six Vegas 2";
        private static readonly string AssetsRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets");

        private readonly ThemedProgressBar progress = new ThemedProgressBar();
        private readonly TextBox log = new TextBox();
        private BadgeLink homePage;

        private StatusLabel pcFolderLabel, pcRecordLabel;
        private ActionButton pcPatch, pcRestore;
        private CheckBox pcGamepad, pcExperience;
        private string pcFolder;
        private bool pcSearching = true;

        private bool working;

        public MainForm()
        {
            UiTheme.LoadFonts(Path.Combine(AssetsRoot, "Fonts"));
            Text = "레인보우 식스 베가스 2 한글 패치";
            Font = new Font("Malgun Gothic", 9F, FontStyle.Regular, GraphicsUnit.Point);
            BackColor = UiTheme.PageBackground; ForeColor = UiTheme.Text;
            Size = new Size(1100, 700);
            // 창 크기는 고정한다 (배경을 한 번만 그려 두고 쓰기 위해).
            FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
            DoubleBuffered = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            StartPosition = FormStartPosition.CenterScreen;

            SpaceTableLayout root = new SpaceTableLayout { ColumnCount = 1, RowCount = 3, Dock = DockStyle.Fill, Padding = new Padding(18, 12, 18, 14) };
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 110F));

            root.Controls.Add(BuildBody(BuildPcDropPanel(), BuildPcOptionsPanel(), BuildButtonPanel(pcPatch = new ActionButton("한글 패치", "A", UiTheme.Green), pcRestore = new ActionButton("원본 복구", "B", UiTheme.Red))), 0, 0);

            progress.Dock = DockStyle.Fill; progress.Margin = new Padding(0, 0, 0, 2); progress.Maximum = 10000;
            root.Controls.Add(progress, 0, 1);

            WinPanel logCard = new WinPanel(null) { Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(12, 10, 10, 10), BackColor = UiTheme.Card };
            log.Dock = DockStyle.Fill; log.BorderStyle = BorderStyle.None; log.BackColor = UiTheme.Fill; log.ForeColor = UiTheme.Text;
            log.ReadOnly = true; log.Multiline = true; log.ScrollBars = ScrollBars.Vertical; log.WordWrap = false; log.ShortcutsEnabled = true; log.TabStop = true;
            log.AccessibleName = "로그";
            logCard.Controls.Add(log);
            root.Controls.Add(logCard, 0, 2);

            // Dock 순서: 위쪽 막대를 먼저 붙이고, 본문(Fill)은 맨 앞으로 가져와 남은 공간을 채운다.
            Controls.Add(BuildTopBar());
            Controls.Add(root);
            root.BringToFront();

            pcPatch.Click += async delegate { if (pcPatch.Enabled) await InstallPc(); };
            pcRestore.Click += async delegate { if (pcRestore.Enabled) await RestorePc(); };
            FormClosing += delegate(object sender, FormClosingEventArgs e) { if (working) e.Cancel = true; };
            Shown += async delegate { await SearchSteam(); };

            SetStatus("Steam 설치 폴더를 찾고 있습니다.");
            RefreshState();
        }

        // 창 전체를 한 번에 그려 화면에 내보낸다 (컨트롤이 하나씩 나타나지 않게).
        protected override CreateParams CreateParams
        {
            get { CreateParams p = base.CreateParams; p.ExStyle |= 0x02000000; return p; }
        }

        // ---------- 화면 구성 (imas 패처와 같은 배치) ----------

        private Control BuildTopBar()
        {
            TopBar bar = new TopBar("레인보우 식스 베가스 2 한글 패치", BuildInfo.Version);
            homePage = new BadgeLink("배포 사이트") { Size = new Size(140, 40), Anchor = AnchorStyles.Top | AnchorStyles.Right };
            homePage.Click += delegate
            {
                try { Process.Start(HomePageUrl); }
                catch (Exception ex) { AppendStatus("배포 사이트를 열 수 없습니다: " + HomePageUrl + Environment.NewLine + ex.Message); }
            };
            bar.Controls.Add(homePage);
            bar.Resize += delegate { homePage.Location = new Point(bar.ClientSize.Width - 20 - homePage.Width, (60 - homePage.Height) / 2); };
            return bar;
        }

        private static Control BuildBody(Control left, Control middle, Control right)
        {
            SpaceTableLayout body = new SpaceTableLayout { ColumnCount = 3, RowCount = 1, Dock = DockStyle.Fill, Margin = new Padding(0) };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40F));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40F));
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            body.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            body.Controls.Add(left, 0, 0); body.Controls.Add(middle, 1, 0); body.Controls.Add(right, 2, 0);
            return body;
        }

        private static TableLayoutPanel InnerLayout()
        {
            return new SpaceTableLayout { ColumnCount = 1, Dock = DockStyle.Fill, Margin = new Padding(0) };
        }

        private WinPanel BuildDropCard(string caption, DropZone zone, StatusLabel[] statusLabels, Action click, DragEventHandler enter, DragEventHandler drop)
        {
            WinPanel panel = new WinPanel(caption) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 10, 8), Cursor = Cursors.Hand };
            TableLayoutPanel inner = InnerLayout();
            inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 130F));
            inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 14F));
            foreach (var label in statusLabels) inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 36F));
            inner.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            inner.RowCount = inner.RowStyles.Count;
            panel.Controls.Add(inner);
            zone.Dock = DockStyle.Fill; zone.Margin = new Padding(0);
            inner.Controls.Add(zone, 0, 0);
            for (int i = 0; i < statusLabels.Length; i++) inner.Controls.Add(statusLabels[i], 0, 2 + i);
            AttachDropHandlers(panel, click, enter, drop);
            return panel;
        }

        private void AttachDropHandlers(Control control, Action click, DragEventHandler enter, DragEventHandler drop)
        {
            control.AllowDrop = true;
            control.Click += delegate { if (!working) click(); };
            control.DragEnter += enter; control.DragDrop += drop;
            foreach (Control child in control.Controls) AttachDropHandlers(child, click, enter, drop);
        }

        private static StatusLabel CreateStatusLabel(string name)
        {
            return new StatusLabel { Dock = DockStyle.Fill, Margin = new Padding(0), AccessibleName = name };
        }

        private Control BuildPcDropPanel()
        {
            pcFolderLabel = CreateStatusLabel("게임 폴더 상태"); pcRecordLabel = CreateStatusLabel("패치 기록 상태");
            return BuildDropCard("게임 폴더", new DropZone("게임 폴더를 여기에 드래그 & 드롭", "Steam 설치 폴더는 자동으로 찾습니다\n(클릭해서 폴더 선택)"),
                new[] { pcFolderLabel, pcRecordLabel }, ChoosePcFolder,
                delegate(object sender, DragEventArgs e) { e.Effect = !working && DroppedFolder(e.Data) != null ? DragDropEffects.Copy : DragDropEffects.None; },
                delegate(object sender, DragEventArgs e) { if (!working) SelectPcFolder(DroppedFolder(e.Data)); });
        }

        // 표준 배치를 따라 치트 구역을 둔다.
        private Control BuildPcOptionsPanel()
        {
            WinPanel panel = new WinPanel("패치 옵션") { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 10, 8) };
            TableLayoutPanel layout = InnerLayout();
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowCount = layout.RowStyles.Count;
            panel.Controls.Add(layout);
            layout.Controls.Add(new SectionHeading("치트", false) { Dock = DockStyle.Fill, Margin = new Padding(0) }, 0, 0);
            pcGamepad = new GameCheckBox("게임패드 지원 확대 (Xbox One · PlayStation)") { Dock = DockStyle.Fill, Margin = new Padding(0) };
            layout.Controls.Add(pcGamepad, 0, 1);
            pcExperience = new GameCheckBox("경험치 2배 (계급 · A.C.E.S., 싱글 플레이)") { Dock = DockStyle.Fill, Margin = new Padding(0) };
            layout.Controls.Add(pcExperience, 0, 2);
            return panel;
        }

        private Control BuildButtonPanel(ActionButton patch, ActionButton restore)
        {
            TableLayoutPanel layout = InnerLayout();
            layout.Margin = new Padding(0, 0, 0, 8);
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 78F));
            if (restore != null) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 78F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            layout.RowCount = layout.RowStyles.Count;
            layout.Controls.Add(patch, 0, 1);
            if (restore != null) layout.Controls.Add(restore, 0, 2);
            return layout;
        }

        // ---------- 상태 표시 ----------

        private static void SetLabel(StatusLabel label, string text, StatusState state) { label.Text = text; label.State = state; }

        private void RefreshState()
        {
            bool idle = !working;
            if (pcSearching) SetLabel(pcFolderLabel, "Steam 설치 폴더 찾는 중", StatusState.Busy);
            else if (pcFolder == null) SetLabel(pcFolderLabel, "(필수) 레인보우 식스 베가스 2 Steam 설치 폴더", StatusState.Missing);
            bool canRestore = pcFolder != null && SteamPatchEngine.CanRestore(pcFolder);
            if (pcFolder == null) SetLabel(pcRecordLabel, "", StatusState.None);
            else if (canRestore) SetLabel(pcRecordLabel, "원본 백업 있음 (원본 복구 가능)", StatusState.Ready);
            else SetLabel(pcRecordLabel, "패치 기록 없음", StatusState.None);
            pcGamepad.Enabled = pcExperience.Enabled = idle;
            pcPatch.Enabled = idle && pcFolder != null;
            pcRestore.Enabled = idle && canRestore;
        }

        private void SetStatus(string message)
        {
            log.Text = message; log.SelectionStart = log.TextLength; log.SelectionLength = 0; log.ScrollToCaret();
        }

        private void AppendStatus(string message)
        {
            if (string.IsNullOrEmpty(message)) return;
            string[] lines = log.Lines;
            if (lines.Length > 0 && string.Equals(lines[lines.Length - 1], message, StringComparison.Ordinal)) return;
            if (log.TextLength > 0) log.AppendText(Environment.NewLine);
            log.AppendText(message); log.SelectionStart = log.TextLength; log.SelectionLength = 0; log.ScrollToCaret();
        }

        // ---------- PC (Steam) ----------

        // 게임 폴더 경로는 정해져 있고 이용자가 바꿀 수 있는 것은 드라이브뿐이라, 드라이브 문자만 바꿔 가며 찾는다.
        internal static List<string> FindSteamFolders()
        {
            var found = new List<string>();
            foreach (var drive in DriveInfo.GetDrives().OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    char letter = char.ToUpperInvariant(drive.Name[0]);
                    if (letter < 'C' || letter > 'Z' || !drive.IsReady) continue;
                    string folder = Path.Combine(drive.Name, SteamFolder);
                    if (SteamPatchEngine.IsGameFolder(folder)) found.Add(folder);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return found;
        }

        private async Task SearchSteam()
        {
            pcSearching = true; RefreshState();
            List<string> found;
            try { found = await Task.Run(() => FindSteamFolders()); }
            catch (Exception e) { Program.Log(e); found = new List<string>(); }
            pcSearching = false;
            if (pcFolder == null && found.Count > 0)
            {
                pcFolder = found[0];
                SetLabel(pcFolderLabel, pcFolder, StatusState.Ready);
                AppendStatus("게임 폴더를 찾았습니다: " + pcFolder + "  [한글 패치] 버튼을 눌러 주세요.");
            }
            else if (pcFolder == null) AppendStatus("Steam 설치 폴더를 찾지 못했습니다. 게임 폴더를 드래그하거나 클릭해서 선택해 주세요.");
            RefreshState();
        }

        private void ChoosePcFolder()
        {
            using (var dialog = new FolderBrowserDialog { Description = "레인보우 식스 베가스 2 게임 폴더 선택", ShowNewFolderButton = false })
            {
                if (pcFolder != null) dialog.SelectedPath = pcFolder;
                if (dialog.ShowDialog(this) == DialogResult.OK) SelectPcFolder(dialog.SelectedPath);
            }
        }

        private void SelectPcFolder(string path)
        {
            if (path == null) return;
            if (!SteamPatchEngine.IsGameFolder(path)) { AppendStatus("게임 설치 폴더가 아닙니다: " + path + "  (Binaries와 KellerGame 폴더가 들어 있는 Rainbow Six Vegas 2 폴더를 선택해 주세요.)"); return; }
            pcFolder = Path.GetFullPath(path).TrimEnd('\\');
            SetLabel(pcFolderLabel, "선택한 폴더: " + pcFolder, StatusState.Ready);
            RefreshState();
            AppendStatus(pcRestore.Enabled ? "패치 기록과 원본 백업이 있습니다. 한글 패치 또는 원본 복구를 선택해 주세요." : "게임 폴더를 선택했습니다: " + pcFolder + "  [한글 패치] 버튼을 눌러 주세요.");
        }

        private static string DroppedFolder(IDataObject data)
        {
            string[] paths = DroppedPaths(data);
            return paths.Length == 1 && Directory.Exists(paths[0]) ? paths[0] : null;
        }

        private static string[] DroppedPaths(IDataObject data)
        {
            if (data == null || !data.GetDataPresent(DataFormats.FileDrop)) return new string[0];
            return (data.GetData(DataFormats.FileDrop) as string[]) ?? new string[0];
        }

        private async Task RunWork(string start, Func<Action<int>, Action<string>, string[]> work, Func<string[], string> done, string failed)
        {
            working = true; progress.Value = 0; RefreshState();
            AppendStatus(start);
            var report = new Progress<int>(value => { if (value > progress.Value) progress.Value = value; });
            var messages = new Progress<string>(AppendStatus);
            try
            {
                string[] result = await Task.Run(() => work(v => ((IProgress<int>)report).Report(v), m => ((IProgress<string>)messages).Report(m)));
                progress.Value = 10000;
                string text = done(result);
                AppendStatus(text);
                MessageBox.Show(this, text, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception e)
            {
                Program.Log(e);
                AppendStatus(failed + " " + e.Message.Replace("\n", Environment.NewLine));
                MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally { working = false; RefreshState(); }
        }

        private Task InstallPc()
        {
            string folder = pcFolder; var cheats = new Cheats { Gamepad = pcGamepad.Checked, Experience = pcExperience.Checked };
            return RunWork("한글 패치를 시작합니다: " + folder,
                (report, message) => { new SteamPatchEngine(report, message).Run(folder, Path.Combine(AssetsRoot, "Steam"), cheats); return null; },
                result => "패치가 완료되었습니다.", "패치를 완료하지 못했습니다.");
        }

        private Task RestorePc()
        {
            string folder = pcFolder;
            return RunWork("패치 기록과 백업을 검사하고 원본을 복구하고 있습니다.",
                (report, message) => { new SteamPatchEngine(report, message).Restore(folder); return null; },
                result => "원본 복구가 완료되었습니다. 한글 패치를 다시 적용할 수 있습니다.", "원본 복구를 완료하지 못했습니다.");
        }

        // ---------- 미리보기 ----------

        public void RenderPreview(string path)
        {
            ShowInTaskbar = false; Opacity = 0; Show(); PerformLayout(); Application.DoEvents();
            using (var image = new Bitmap(Width, Height)) { DrawToBitmap(image, new Rectangle(0, 0, Width, Height)); image.Save(path); }
            Close();
        }
    }
}
