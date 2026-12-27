using System;
using System.IO;
using System.Windows.Forms;

namespace R6Vegas2KoreanPatcher
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            AppContext.SetSwitch("Switch.System.IO.UseLegacyPathHandling", false);
            AppContext.SetSwitch("Switch.System.IO.BlockLongPaths", false);
            try
            {
                Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
                if (args.Length == 0) { Application.Run(new MainForm()); return 0; }
                // 아래는 개발용 확인 명령이다.
                string assets = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets");
                int last = -1;
                Action<int> report = v => { if (v / 1000 != last) { last = v / 1000; Console.WriteLine("progress " + v / 100 + "%"); } };
                if (args[0] == "--render-preview" && args.Length == 2)
                { using (var form = new MainForm()) form.RenderPreview(Path.GetFullPath(args[1])); }
                else if (args[0] == "--steam" && (args.Length == 2 || args.Length == 3 && args[2] == "pad")) new SteamPatchEngine(report, Console.WriteLine).Run(Path.GetFullPath(args[1]), Path.Combine(assets, "Steam"), new Cheats { Gamepad = args.Length == 3 });
                else if (args[0] == "--restore" && args.Length == 2) new SteamPatchEngine(report, Console.WriteLine).Restore(Path.GetFullPath(args[1]));
                else throw new ArgumentException("지원하지 않는 인수입니다.");
                return 0;
            }
            catch (Exception e)
            {
                Log(e);
                if (args.Length > 0) { Console.Error.WriteLine(e.GetType().Name + ": " + e.Message); return 1; }
                MessageBox.Show(e.Message, "R6Vegas2KoreanPatcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        internal static void Log(Exception error)
        {
            try
            {
                string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "R6Vegas2KoreanPatcher", "logs");
                Directory.CreateDirectory(path); File.AppendAllText(Path.Combine(path, DateTime.Now.ToString("yyyyMMdd") + ".log"), DateTime.Now.ToString("o") + " " + error + Environment.NewLine);
            }
            catch { }
        }
    }
}
