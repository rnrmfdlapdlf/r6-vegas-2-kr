using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace R6Vegas2KoreanPatcher
{
    // module: 음성 자막을 그리는 DLL, subtitles: 자막 자료와 글꼴. 게임에 원래 없는 파일이라 차분이 아니라 통째로 넣는다.
    public sealed class SteamModule { public string path, sha256, exe_sha256; public long size; public string[] known; }
    public sealed class SteamManifest { public int schema; public string version; public PatchFile[] files; public GamepadFile[] gamepad; public SteamModule module; public SteamModule[] subtitles; }

    // 원본 백업 기록. known: 이 패처가 넣은 적이 있는 한글판 해시(이전 버전 위에 다시 패치할 때 쓴다).
    public sealed class BackupFile { public string path, sha256; public long size; public string[] known; }
    // added: 원본에 없던 파일(DLL, 자막, 설정). 복구할 때 지운다. 이전 버전의 기록에는 없다.
    public sealed class AddedFile { public string path; public string[] known; }
    public sealed class BackupRecord { public int schema; public string version; public BackupFile[] files; public AddedFile[] added; }

    // Steam판: 게임 폴더의 파일을 바꾼다. 결과를 임시 폴더에 모두 만들어 확인하고,
    // 원본 백업과 기록을 먼저 남긴 뒤에 한 파일씩 교체한다. 도중에 실패하면 바꾼 파일을 되돌린다.
    public sealed class SteamPatchEngine
    {
        internal const string BackupFolder = "R6Vegas2KoreanPatch.backup";
        private static readonly string[] RequiredFiles = {
            @"Binaries\R6Vegas2_Game.exe", @"KellerGame\Localization\INT\R6Menus.int", @"KellerGame\CookedPC\Packages\Magma\Magma_Fonts.uppc" };
        private const string OptionsPath = "Binaries/R6Vegas2Subtitle.ini", LogPath = "Binaries/R6Vegas2Subtitle.log", CheatsPath = "Binaries/R6Vegas2Cheats.ini";
        private readonly MonotonicProgress progress;
        private readonly Action<string> message;

        public SteamPatchEngine(Action<int> report, Action<string> message) { progress = new MonotonicProgress(report); this.message = message ?? delegate { }; }

        public static bool IsGameFolder(string root) { return !string.IsNullOrEmpty(root) && RequiredFiles.All(n => File.Exists(Path.Combine(root, n))); }

        public static bool CanRestore(string root)
        {
            try { var record = LoadRecord(root); return record != null && record.files.All(f => File.Exists(BackupPath(root, f.path))); }
            catch { return false; }
        }

        internal static SteamManifest LoadManifest(string package)
        {
            var plan = Package.Load<SteamManifest>(package, BuildInfo.SteamManifestHash);
            Storage.Require(plan != null && plan.schema == 1, "패치 목록이 잘못되었습니다."); Package.ValidateFiles(plan.files.Concat(plan.gamepad ?? new GamepadFile[0]).ToArray());
            Storage.Require(plan.gamepad != null && plan.gamepad.All(f => f.reverse != null && Package.IsHash(f.reverse_sha256)) && plan.module != null && plan.module.size > 0 && Package.IsHash(plan.module.sha256) && plan.module.known != null
                && plan.subtitles != null && plan.subtitles.All(f => f != null && f.size > 0 && Package.IsHash(f.sha256)), "패치 목록이 잘못되었습니다.");
            return plan;
        }

        private static string RecordPath(string root) { return Path.Combine(root, BackupFolder, "record.json"); }
        private static string BackupPath(string root, string path) { return Package.SafePath(Path.Combine(root, BackupFolder, "original"), path); }

        private static BackupRecord LoadRecord(string root)
        {
            string path = RecordPath(root);
            if (!File.Exists(path)) return null;
            Storage.Require((new DirectoryInfo(Path.GetDirectoryName(path)).Attributes & FileAttributes.ReparsePoint) == 0, "백업 폴더가 링크입니다.");
            var record = Storage.Json<BackupRecord>(File.ReadAllText(path, Storage.Utf8));
            Storage.Require(record != null && record.schema == 1 && record.files != null && record.files.Length > 0 && record.files.All(f => f != null && f.size > 0 && Package.IsHash(f.sha256) && f.known != null)
                && record.files.Select(f => f.path).Distinct(StringComparer.OrdinalIgnoreCase).Count() == record.files.Length, "원본 백업 기록이 손상되었습니다.");
            foreach (var f in record.files) Package.SafePath(root, f.path);
            if (record.added == null) record.added = new AddedFile[0];
            Storage.Require(record.added.All(f => f != null && f.known != null), "원본 백업 기록이 손상되었습니다.");
            foreach (var f in record.added) Package.SafePath(root, f.path);
            return record;
        }

        private static void SaveRecord(string root, BackupRecord record)
        {
            string path = RecordPath(root), next = path + ".new";
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            byte[] bytes = Storage.Utf8.GetBytes(new JavaScriptSerializer().Serialize(record));
            using (var f = new FileStream(next, FileMode.Create, FileAccess.Write, FileShare.None)) { f.Write(bytes, 0, bytes.Length); f.Flush(true); }
            if (File.Exists(path)) File.Replace(next, path, null); else File.Move(next, path);
        }

        private static void RequireIdle()
        {
            foreach (string name in new[] { "R6Vegas2_Game", "RainbowSixVegas2_SADS" })
            {
                var running = Process.GetProcessesByName(name);
                foreach (var p in running) p.Dispose();
                if (running.Length > 0) throw new IOException("게임을 종료한 뒤 다시 실행해 주세요.");
            }
        }

        private static void RequireBackups(string root, BackupRecord record)
        {
            foreach (var f in record.files)
            {
                string path = BackupPath(root, f.path);
                Storage.Require(File.Exists(path) && Storage.HashFile(path) == f.sha256, "원본 백업이 없거나 손상되었습니다: " + f.path + "\nSteam의 「게임 파일 무결성 검사」로 원본을 받아 주세요.");
            }
        }

        private static string CurrentHash(string root, string path)
        {
            string file = Package.SafePath(root, path);
            Storage.Require(File.Exists(file), "게임 파일이 없습니다: " + path + "\nSteam의 「게임 파일 무결성 검사」를 실행해 주세요.");
            return Storage.HashFile(file);
        }

        private static void Replace(string next, string target)
        {
            var attributes = File.GetAttributes(target);
            if ((attributes & FileAttributes.ReadOnly) != 0) File.SetAttributes(target, attributes & ~FileAttributes.ReadOnly);
            File.Replace(next, target, null);
        }

        // 백업에서 원본을 되돌린다(사본을 만들어 확인하고 교체).
        private static void PutBack(string root, BackupFile f, string work)
        {
            string copy = Path.Combine(work, "restore.tmp");
            File.Copy(BackupPath(root, f.path), copy, true); File.SetAttributes(copy, FileAttributes.Normal);
            Storage.Require(Storage.HashFile(copy) == f.sha256, "원본 백업을 읽지 못했습니다: " + f.path);
            Replace(copy, Package.SafePath(root, f.path));
        }

        // 게임패드 설정은 게임이나 사용자가 고칠 수 있는 파일이라, 원본 백업이 있으면 지금 내용은 따지지 않는다.
        private static bool IsConfig(string path) { return path.StartsWith("KellerGame/Config/", StringComparison.OrdinalIgnoreCase); }

        // DLL 자리에 다른 프로그램의 파일이 있으면 덮어쓰지 않는다. 비어 있거나 이 패처가 넣은 파일이면 true.
        private static bool ModuleSlotFree(string root, SteamModule module, AddedFile[] added)
        {
            string file = Package.SafePath(root, module.path);
            if (!File.Exists(file)) return true;
            string hash = Storage.HashFile(file);
            return hash == module.sha256 || module.known.Contains(hash) || added.Any(f => f.path == module.path && f.known.Contains(hash));
        }

        private static string PackageFile(string package, SteamModule f) { return Path.Combine(package, Path.GetFileName(f.path)); }

        // 창 모드는 사용자가 고칠 수 있는 설정이라, 이미 있는 파일은 그대로 둔다.
        private const string OptionsText = "[Display]\r\n; 1: 창 모드로 실행\r\nWindowed=0\r\n; 창의 가로 크기 (0: 게임 해상도 그대로)\r\nWidth=1600\r\n";

        // 고른 치트만 적는다. 사용자가 직접 적은 GodMode 줄은 남긴다. 둘 다 없으면 null: 파일을 두지 않는다(DLL은 이 파일이 없으면 치트를 켜지 않는다).
        private static string CheatsText(string file, bool experience)
        {
            string god = File.Exists(file) ? File.ReadAllLines(file).FirstOrDefault(l => l.Trim().StartsWith("GodMode", StringComparison.OrdinalIgnoreCase)) : null;
            if (!experience && god == null) return null;
            return "[Cheats]\r\n" + (god == null ? "" : god.Trim() + "\r\n") + (experience ? ExperienceText : "");
        }
        private const string ExperienceText = "; 싱글 플레이에서 얻는 경험치와 A.C.E.S. 점수의 배수 (2~100, 1: 끔)\r\nExperienceMultiplier=2\r\n";

        private static void Install(string next, string target)
        { if (File.Exists(target)) Replace(next, target); else File.Move(next, target); }

        // 이 패처가 넣은 파일을 지운다. DLL이 다른 것으로 바뀌었으면 남겨 둔다.
        private void RemoveAdded(string root, IEnumerable<AddedFile> added)
        {
            foreach (var f in added)
            {
                string file = Package.SafePath(root, f.path);
                if (!File.Exists(file)) continue;
                if (f.known.Length > 0 && !f.known.Contains(Storage.HashFile(file))) { message("다른 프로그램이 바꾼 파일은 남겨 둡니다: " + f.path); continue; }
                File.SetAttributes(file, FileAttributes.Normal); File.Delete(file);
            }
        }

        private static string NewWork(string root)
        { string work = Path.Combine(root, ".r6v2-work-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(work); return work; }

        public void Run(string root, string package) { Run(root, package, new Cheats()); }

        public void Run(string root, string package, Cheats cheats)
        {
            Storage.Require(IsGameFolder(root), "레인보우 식스 베가스 2 게임 폴더가 아닙니다: " + root);
            RequireIdle();
            var plan = LoadManifest(package);
            var files = plan.files.Concat(cheats.Gamepad ? plan.gamepad : new GamepadFile[0]).ToArray();
            Package.RequireDeltas(package, files);
            var modules = new[] { plan.module }.Concat(plan.subtitles).ToArray();
            foreach (var f in modules) Storage.Require(File.Exists(PackageFile(package, f)) && Storage.HashFile(PackageFile(package, f)) == f.sha256, "패치 자료가 없거나 손상되었습니다: " + Path.GetFileName(f.path));
            ToolRunner.RequireTools("xdelta3.exe");
            progress.Set(500);

            // 1) 현재 파일 확인: 원본이거나, 백업 기록이 있는 한글판이어야 한다
            message("게임 파일 확인 중 (" + files.Length + "개)");
            var record = LoadRecord(root);
            if (record != null) RequireBackups(root, record);
            var saved = (record == null ? new BackupFile[0] : record.files).ToDictionary(f => f.path, StringComparer.OrdinalIgnoreCase);
            var added = record == null ? new AddedFile[0] : record.added;
            // DLL 자리가 차 있으면 음성 자막만 빼고 나머지는 적용한다.
            bool module = ModuleSlotFree(root, plan.module, added);
            if (!module) message("다른 프로그램이 넣은 " + plan.module.path + " 파일이 있어 음성 자막은 넣지 않습니다." + (cheats.Experience ? " 경험치 2배 치트도 넣지 않습니다." : ""));
            else if (CurrentHash(root, "Binaries/R6Vegas2_Game.exe") != plan.module.exe_sha256) message("게임 실행 파일이 확인한 판과 달라 음성 자막이 동작하지 않을 수 있습니다." + (cheats.Experience ? " 경험치 2배 치트도 마찬가지입니다." : ""));
            // 원본 백업 없이 새 설정이 들어 있는 게임패드 파일. 역방향 차분으로 원본을 되살려 백업한다
            var recovered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int done = 0;
            foreach (var f in files)
            {
                string hash = CurrentHash(root, f.path); BackupFile old;
                if (saved.TryGetValue(f.path, out old))
                {
                    Storage.Require(old.sha256 == f.sha256, "원본 백업이 지원하는 판본과 다릅니다: " + f.path);
                    Storage.Require(hash == f.sha256 || hash == f.target_sha256 || old.known.Contains(hash) || IsConfig(f.path), "다른 프로그램이 바꾼 파일이 있습니다: " + f.path + "\nSteam의 「게임 파일 무결성 검사」 후에 다시 실행해 주세요.");
                }
                else if (f is GamepadFile && hash == f.target_sha256) recovered.Add(f.path);
                else
                {
                    Storage.Require(hash != f.target_sha256, "이미 한글 패치가 적용되어 있지만 원본 백업이 없습니다.\nSteam의 「게임 파일 무결성 검사」로 원본을 받은 뒤 다시 실행해 주세요.");
                    Storage.Require(hash == f.sha256, "지원하는 원본이 아닙니다: " + f.path + "\nSteam의 「게임 파일 무결성 검사」로 원본을 받은 뒤 다시 실행해 주세요.");
                }
                progress.Set(500 + 2000 * ++done / files.Length);
            }

            string work = NewWork(root);
            var replaced = new List<BackupFile>(); bool addedTouched = false;
            string[] addedPaths = modules.Select(f => f.path).Concat(new[] { OptionsPath, CheatsPath }).ToArray();
            try
            {
                // 2) 결과를 모두 만들어 확인
                message("한글 파일 만드는 중 (" + files.Length + "개)"); done = 0;
                foreach (var f in files)
                {
                    string original = saved.ContainsKey(f.path) ? BackupPath(root, f.path) : Package.SafePath(root, f.path);
                    if (recovered.Contains(f.path))
                    {
                        var pad = (GamepadFile)f; string reverse = Package.SafePath(package, pad.reverse);
                        Storage.Require(File.Exists(reverse) && Storage.HashFile(reverse) == pad.reverse_sha256, "패치 자료가 없거나 손상되었습니다: " + pad.reverse);
                        string before = Package.SafePath(Path.Combine(work, "old"), f.path);
                        ToolRunner.ApplyDelta(original, reverse, before, f.size, f.sha256); original = before;
                    }
                    ToolRunner.ApplyDelta(original, Package.SafePath(package, f.delta), Package.SafePath(Path.Combine(work, "new"), f.path), f.target_size, f.target_sha256);
                    progress.Set(2500 + 3500 * ++done / files.Length);
                }
                foreach (string path in addedPaths)
                {
                    string now = Package.SafePath(root, path), keep = Package.SafePath(Path.Combine(work, "added"), path), next = Package.SafePath(Path.Combine(work, "new"), path);
                    Directory.CreateDirectory(Path.GetDirectoryName(keep)); Directory.CreateDirectory(Path.GetDirectoryName(next));
                    if (File.Exists(now)) File.Copy(now, keep);
                    if (!module) continue;
                    if (path == OptionsPath) { if (!File.Exists(now)) File.WriteAllText(next, OptionsText, new System.Text.UTF8Encoding(false)); }
                    else if (path == CheatsPath) { string text = CheatsText(now, cheats.Experience); if (text != null) File.WriteAllText(next, text, new System.Text.UTF8Encoding(false)); }
                    else File.Copy(PackageFile(package, modules.First(f => f.path == path)), next);
                }

                // 3) 원본 백업과 기록을 먼저 확정
                message("원본 백업 중");
                foreach (var f in files.Where(f => !saved.ContainsKey(f.path)))
                {
                    string backup = BackupPath(root, f.path);
                    Directory.CreateDirectory(Path.GetDirectoryName(backup));
                    File.Copy(recovered.Contains(f.path) ? Package.SafePath(Path.Combine(work, "old"), f.path) : Package.SafePath(root, f.path), backup, true); File.SetAttributes(backup, FileAttributes.Normal);
                    Storage.Require(Storage.HashFile(backup) == f.sha256, "원본을 백업하지 못했습니다: " + f.path);
                    saved[f.path] = new BackupFile { path = f.path, sha256 = f.sha256, size = f.size, known = new string[0] };
                }
                foreach (var f in files) saved[f.path].known = saved[f.path].known.Concat(new[] { f.target_sha256 }).Distinct().ToArray();
                var nextAdded = !module ? added : new[] {
                    new AddedFile { path = plan.module.path, known = added.Where(f => f.path == plan.module.path).SelectMany(f => f.known).Concat(plan.module.known).Concat(new[] { plan.module.sha256 }).Distinct().ToArray() },
                    new AddedFile { path = OptionsPath, known = new string[0] }, new AddedFile { path = LogPath, known = new string[0] }, new AddedFile { path = CheatsPath, known = new string[0] } }
                    .Concat(plan.subtitles.Select(f => new AddedFile { path = f.path, known = new string[0] })).ToArray();
                var updated = new BackupRecord { schema = 1, version = plan.version, files = saved.Values.OrderBy(f => f.path, StringComparer.Ordinal).ToArray(), added = nextAdded };
                SaveRecord(root, updated);
                progress.Set(7000);

                // 4) 교체. 이번 버전에서 빠진 파일은 원본으로 되돌린다
                message("게임에 적용 중"); done = 0;
                foreach (var f in files)
                {
                    replaced.Add(saved[f.path]);
                    Replace(Package.SafePath(Path.Combine(work, "new"), f.path), Package.SafePath(root, f.path));
                    progress.Set(7000 + 2000 * ++done / files.Length);
                }
                foreach (var f in saved.Values.Where(s => !files.Any(p => p.path.Equals(s.path, StringComparison.OrdinalIgnoreCase)))) { replaced.Add(f); PutBack(root, f, work); }
                addedTouched = true;
                if (module)
                {
                    foreach (string path in addedPaths)
                    {
                        string next = Package.SafePath(Path.Combine(work, "new"), path);
                        if (File.Exists(next)) Install(next, Package.SafePath(root, path));
                    }
                    if (!File.Exists(Package.SafePath(Path.Combine(work, "new"), CheatsPath)) && CheatsText(Package.SafePath(root, CheatsPath), cheats.Experience) == null) RemoveAdded(root, new[] { new AddedFile { path = CheatsPath, known = new string[0] } });
                    foreach (var f in modules) Storage.Require(CurrentHash(root, f.path) == f.sha256, "적용한 파일이 올바르지 않습니다: " + f.path);
                }
                else if (added.Length > 0)
                {
                    // 그 사이 다른 프로그램이 DLL을 바꿨으면 이 패처가 넣은 나머지 파일을 뺀다
                    RemoveAdded(root, added);
                    updated.added = new AddedFile[0]; SaveRecord(root, updated);
                }
                foreach (var f in files) Storage.Require(CurrentHash(root, f.path) == f.target_sha256, "적용한 파일이 올바르지 않습니다: " + f.path);
                progress.Set(9900);
            }
            catch
            {
                var failed = new List<string>();
                if (addedTouched)
                    foreach (string path in addedPaths)
                        try
                        {
                            string keep = Package.SafePath(Path.Combine(work, "added"), path), now = Package.SafePath(root, path);
                            if (File.Exists(keep)) File.Copy(keep, now, true); else if (module && File.Exists(now)) File.Delete(now);
                        }
                        catch { failed.Add(path); }
                foreach (var f in replaced) try { PutBack(root, f, work); } catch { failed.Add(f.path); }
                if (failed.Count > 0) message("원본으로 되돌리지 못한 파일이 있습니다. [원본 복구]를 눌러 주세요: " + string.Join(", ", failed));
                else if (replaced.Count > 0) message("바꾼 파일을 원본으로 되돌렸습니다.");
                throw;
            }
            finally { Package.TryDelete(work); }
        }

        public void Restore(string root)
        {
            RequireIdle();
            var record = LoadRecord(root);
            Storage.Require(record != null, "원본 백업이 없습니다.");
            message("원본 백업 확인 중 (" + record.files.Length + "개)");
            RequireBackups(root, record); progress.Set(3000);
            foreach (var f in record.files)
            {
                string hash = CurrentHash(root, f.path);
                Storage.Require(hash == f.sha256 || f.known.Contains(hash) || IsConfig(f.path), "다른 프로그램이 바꾼 파일이 있어 복구를 멈췄습니다: " + f.path + "\nSteam의 「게임 파일 무결성 검사」로 원본을 받아 주세요.");
            }
            string work = NewWork(root);
            try
            {
                message("원본 복구 중"); int done = 0;
                RemoveAdded(root, record.added);
                foreach (var f in record.files) { PutBack(root, f, work); progress.Set(3000 + 5500 * ++done / record.files.Length); }
                foreach (var f in record.files) Storage.Require(CurrentHash(root, f.path) == f.sha256, "복구한 파일이 올바르지 않습니다: " + f.path);
            }
            finally { Package.TryDelete(work); }
            // 기록을 먼저 지워야 정리가 중단되어도 불완전한 백업을 쓰지 않는다
            File.Delete(RecordPath(root));
            foreach (var f in record.files) File.Delete(BackupPath(root, f.path));
            foreach (string dir in Directory.GetDirectories(Path.Combine(root, BackupFolder), "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length).Concat(new[] { Path.Combine(root, BackupFolder) }))
                if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
        }
    }
}
