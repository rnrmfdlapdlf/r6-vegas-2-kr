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
                if (args[0] == "--render-preview" && (args.Length == 2 || args.Length == 3 && args[2] == "xbox"))
                { using (var form = new MainForm()) { if (args.Length == 3) form.SelectXboxPreview(); form.RenderPreview(Path.GetFullPath(args[1])); } }
                else if (args[0] == "--patch" && (args.Length == 3 || args.Length == 4 && args[3] == "xp"))
                {
                    var sources = XboxSource.Detect(args[1]);
                    Storage.Require(sources.Count == 1, "원본을 하나만 선택해 주세요: " + args[1]);
                    string[] kinds = args[2].ToLowerInvariant().Split('+', ',');
                    Storage.Require(Array.TrueForAll(kinds, k => k == "iso" || k == "god" || k == "xex"), "출력 형식은 iso, god, xex 중에서 선택해 주세요.");
                    var outputs = new XboxPatchEngine.Outputs { Experience = args.Length == 4, Iso = Array.IndexOf(kinds, "iso") >= 0, God = Array.IndexOf(kinds, "god") >= 0, Xex = Array.IndexOf(kinds, "xex") >= 0 };
                    foreach (string result in new XboxPatchEngine(report, Console.WriteLine).Run(sources[0], Path.Combine(assets, "Xbox360"), outputs))
                        Console.WriteLine("result " + result);
                }
                else if (args[0] == "--steam" && args.Length >= 2 && Array.TrueForAll(Options(args), a => a == "pad" || a == "xp")) new SteamPatchEngine(report, Console.WriteLine).Run(Path.GetFullPath(args[1]), Path.Combine(assets, "Steam"), new Cheats { Gamepad = Array.IndexOf(Options(args), "pad") >= 0, Experience = Array.IndexOf(Options(args), "xp") >= 0 });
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

        private static string[] Options(string[] args) { var rest = new string[args.Length - 2]; Array.Copy(args, 2, rest, 0, rest.Length); return rest; }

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
