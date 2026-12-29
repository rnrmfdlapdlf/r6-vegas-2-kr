using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace R6Vegas2KoreanPatcher
{
    // Assets\Tools의 외부 도구 실행. 실행 전에는 파일이 있는지만 보고, 실패했을 때만 배포본과 비교해 참고로 알린다.
    internal static class ToolRunner
    {
        private static readonly Dictionary<string, string> Released = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "xextool.exe", "d93c1b814ad6ff124834f4235bf8aac9f09dba8d69c335ebecc8d6efe8d5a062" },
            { "exiso.exe", "293c152ce3c06368e7c16e75ee43a00551570910a90befcc633f06cddb2e72dc" },
            { "iso2god.exe", "1459fcf8ff5a89e039b02c68c06b006b7a036f3b1ca237c2d7e03d61bd211d47" },
            { "xdelta3.exe", "2081fb24a7b8a89d068b58e7d9353647d5fc1512a68bb6a37f71fc60ca84d943" },
        };

        internal static string PathOf(string name) { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Tools", name); }

        internal static void RequireTools(params string[] names)
        {
            foreach (string name in names.Where(n => n != null))
                Storage.Require(File.Exists(PathOf(name)), name + "를 찾을 수 없습니다. 배포 압축 파일 전체를 해제해 주세요.");
        }

        internal static string Quote(string path)
        {
            Storage.Require(!path.Contains("\"") && !path.EndsWith("\\", StringComparison.Ordinal), "파일 경로가 잘못되었습니다.");
            return "\"" + path + "\"";
        }

        internal static string Run(string name, string arguments, string workingDirectory)
        {
            var info = new ProcessStartInfo(PathOf(name), arguments) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden, RedirectStandardError = true, RedirectStandardOutput = true, WorkingDirectory = workingDirectory };
            info.EnvironmentVariables.Remove("XDELTA");
            int code; string output, details;
            try
            {
                using (var process = Process.Start(info))
                {
                    var error = process.StandardError.ReadToEndAsync(); var stdout = process.StandardOutput.ReadToEndAsync(); process.WaitForExit();
                    output = stdout.GetAwaiter().GetResult(); details = error.GetAwaiter().GetResult(); code = process.ExitCode;
                }
            }
            catch (System.ComponentModel.Win32Exception e) { throw new InvalidDataException(name + "를 실행하지 못했습니다. " + e.Message + Note(name)); }
            if (code != 0) throw new InvalidDataException(name + " 처리에 실패했습니다. " + (details.Trim().Length > 0 ? details.Trim() : output.Trim()) + Note(name));
            return output;
        }

        // 차분을 적용하고 결과 크기와 해시까지 확인한다.
        internal static void ApplyDelta(string original, string delta, string target, long size, string sha256)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            Run("xdelta3.exe", "-d -B 268435456 -f -s " + Quote(original) + " " + Quote(delta) + " " + Quote(target), Path.GetDirectoryName(target));
            Storage.Require(new FileInfo(target).Length == size && Storage.HashFile(target) == sha256, "패치된 파일이 올바르지 않습니다: " + Path.GetFileName(target));
        }

        private static string Note(string name)
        {
            try { return Storage.HashFile(PathOf(name)) == Released[name] ? "" : "\n참고: " + name + "가 배포본과 다릅니다."; }
            catch { return ""; }
        }
    }

    // 원본 → 한글판 파일 하나의 차분 정보
    public class PatchFile
    {
        public string path, sha256, target_sha256, delta, delta_sha256;
        public long size, target_size;
    }

    // 이미 바뀐 설정 파일에서 원본을 되살리는 역방향 차분도 함께 둔다.
    public sealed class GamepadFile : PatchFile { public string reverse, reverse_sha256; }

    internal static class Package
    {
        internal static bool IsHash(string value) { return Regex.IsMatch(value ?? "", "^[a-f0-9]{64}$"); }

        internal static T Load<T>(string folder, string expectedHash)
        {
            string manifest = Path.Combine(folder, "manifest.json");
            Storage.Require(File.Exists(manifest), "패치 자료가 없습니다. 배포 압축 파일 전체를 해제해 주세요.");
            byte[] bytes = File.ReadAllBytes(manifest);
            Storage.Require(Storage.Hash(bytes) == expectedHash, "패치 목록이 손상되었거나 실행 파일과 버전이 다릅니다.");
            return Storage.Json<T>(Storage.Utf8.GetString(bytes));
        }

        internal static void ValidateFiles(PatchFile[] files)
        {
            Storage.Require(files != null && files.Length > 0 && files.All(f => f != null && !string.IsNullOrEmpty(f.path) && f.size > 0 && f.target_size > 0 && f.target_size < 0x40000000L
                && IsHash(f.sha256) && IsHash(f.target_sha256) && IsHash(f.delta_sha256) && Regex.IsMatch(f.delta ?? "", "^d/[0-9a-f]{16}\\.xdelta$")), "패치 파일 목록이 잘못되었습니다.");
            Storage.Require(files.Select(f => f.path).Distinct(StringComparer.OrdinalIgnoreCase).Count() == files.Length, "패치 파일 목록이 중복되었습니다.");
        }

        internal static void RequireDeltas(string folder, IEnumerable<PatchFile> files)
        {
            foreach (var f in files)
            {
                string path = SafePath(folder, f.delta);
                Storage.Require(File.Exists(path) && Storage.HashFile(path) == f.delta_sha256, "패치 자료가 없거나 손상되었습니다: " + f.delta);
            }
        }

        internal static string SafePath(string root, string name)
        {
            Storage.Require(!string.IsNullOrWhiteSpace(name) && !Path.IsPathRooted(name) && !name.Contains(":"), "패치 목록의 경로가 잘못되었습니다.");
            string prefix = Path.GetFullPath(root).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            string path = Path.GetFullPath(Path.Combine(prefix, name));
            Storage.Require(path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase), "패치 목록의 경로가 폴더를 벗어났습니다.");
            return path;
        }

        // 이번 실행이 만든 폴더 안의 것만 지운다. 링크 폴더가 있으면 멈춘다.
        internal static void DeleteTree(string root)
        {
            string prefix = Path.GetFullPath(root).TrimEnd('\\') + "\\";
            Storage.Require((new DirectoryInfo(root).Attributes & FileAttributes.ReparsePoint) == 0, "링크 폴더는 정리하지 않습니다: " + root);
            foreach (string dir in Directory.GetDirectories(root, "*", SearchOption.AllDirectories))
                Storage.Require((new DirectoryInfo(dir).Attributes & FileAttributes.ReparsePoint) == 0, "링크 폴더가 있어 정리를 중단했습니다: " + dir);
            foreach (string file in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
            {
                Storage.Require(Path.GetFullPath(file).StartsWith(prefix, StringComparison.OrdinalIgnoreCase), "임시 경로 확인 실패");
                File.SetAttributes(file, FileAttributes.Normal); File.Delete(file);
            }
            foreach (string dir in Directory.GetDirectories(root, "*", SearchOption.AllDirectories).OrderByDescending(n => n.Length)) Directory.Delete(dir);
            Directory.Delete(root);
        }

        internal static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); else if (Directory.Exists(path)) DeleteTree(path); }
            catch { }
        }
    }
}
