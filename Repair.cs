using System;
using System.IO;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ExplorerJumpFix
{
    internal sealed class Detection
    {
        internal bool Matched, Blocked, Ours;
        internal string Detail, Version;
    }

    internal sealed class Settings
    {
        internal const string Id = "{6D85624F-305A-491D-8848-C1927AA0D790}";
        internal const string BlockKey = @"Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked";
        const string Prefix = "ExplorerJumpFix/1/";
        readonly string keyPath, backupDir;
        internal Settings() : this(BlockKey, Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ExplorerJumpFix")) {}
        internal Settings(string key, string dir) { keyPath = key; backupDir = dir; }

        static string BackupText(string marker, string key)
        {
            return "ExplorerJumpFix 1.0\r\nHKEY_CURRENT_USER\\" + key + "\r\n" +
                Id + "\r\nPrevious value: absent\r\nNew REG_SZ: " + marker + "\r\n";
        }
        string BackupFile(string marker)
        {
            Guid token;
            if (marker == null || !marker.StartsWith(Prefix, StringComparison.Ordinal) ||
                !Guid.TryParseExact(marker.Substring(Prefix.Length), "N", out token)) return null;
            return Path.Combine(backupDir, "before-" + token.ToString("N") + ".txt");
        }
        static bool Present(RegistryKey key)
        {
            return key != null && Array.Exists(key.GetValueNames(), x =>
                String.Equals(x, Id, StringComparison.OrdinalIgnoreCase));
        }
        bool OwnValue(RegistryKey k)
        {
            if (!Present(k) || k.GetValueKind(Id) != RegistryValueKind.String) return false;
            string marker = k.GetValue(Id, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
            string file = BackupFile(marker);
            if (file == null || !File.Exists(file) || new FileInfo(file).Length > 1024) return false;
            return File.ReadAllText(file, Encoding.UTF8) == BackupText(marker, keyPath);
        }
        internal void Inspect(Detection d)
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(keyPath, false))
            {
                d.Blocked = Present(k);
                d.Ours = d.Blocked && OwnValue(k);
            }
        }
        internal bool Apply(Detection d)
        {
            if (!d.Matched) throw new InvalidOperationException("未核实目标扩展，已停止。");
            using (RegistryKey old = Registry.CurrentUser.OpenSubKey(keyPath, false))
                if (Present(old)) return false;
            string marker = Prefix + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(backupDir);
            string file = BackupFile(marker);
            using (var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(true)))
                writer.Write(BackupText(marker, keyPath));
            if (File.ReadAllText(file, Encoding.UTF8) != BackupText(marker, keyPath))
                throw new IOException("无法确认备份，未写入注册表。");
            using (RegistryKey k = Registry.CurrentUser.CreateSubKey(keyPath))
            {
                if (Present(k)) return false;
                k.SetValue(Id, marker, RegistryValueKind.String);
                k.Flush();
                if (!OwnValue(k)) throw new IOException("写入后校验失败，请重新检测。");
            }
            return true;
        }
        internal bool Undo()
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(keyPath, true))
            {
                if (k == null || !OwnValue(k)) return false;
                k.DeleteValue(Id, true);
                k.Flush();
                if (Present(k)) throw new IOException("撤销后校验失败，请重新检测。");
            }
            return true;
        }
    }

    internal static class Detector
    {
        internal static bool IsTarget(string registration, string dll,
            string product, string company, string original)
        {
            Guid id;
            if (!Guid.TryParse(registration, out id) || id != new Guid(Settings.Id) ||
                String.IsNullOrWhiteSpace(dll) || !Regex.IsMatch(dll, @"^[a-zA-Z]:\\") ||
                !Regex.IsMatch(Path.GetFileName(dll), @"^YunShellExt(?:V[0-9]+)?(?:32|64)?\.dll$",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) return false;
            string brand = (product ?? "") + " " + (company ?? "");
            bool branded = brand.IndexOf("baidu", StringComparison.OrdinalIgnoreCase) >= 0 ||
                           brand.Contains("百度");
            bool installed = Regex.IsMatch(dll, @"\\(?:BaiduNetdisk|BaiduYunGuanjia)\\",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return branded || (installed && String.Equals(original, "YunShellExt.dll",
                StringComparison.OrdinalIgnoreCase));
        }
        internal static Detection Scan(Settings store)
        {
            var d = new Detection { Detail = "未找到匹配的百度网盘右键扩展。" };
            store.Inspect(d);
            using (var cr = RegistryKey.OpenBaseKey(RegistryHive.ClassesRoot,
                Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Registry32))
            {
                string cls = null;
                foreach (string root in new [] { "Directory", "Folder", "AllFilesystemObjects", "*", "lnkfile" })
                {
                    using (var parent = cr.OpenSubKey(root + @"\shellex\ContextMenuHandlers"))
                    {
                        if (parent == null) continue;
                        foreach (var sub in parent.GetSubKeyNames())
                        {
                            if (!sub.Equals("YunShellExt", StringComparison.OrdinalIgnoreCase) &&
                                !sub.Equals(Settings.Id, StringComparison.OrdinalIgnoreCase)) continue;
                            using (var h = parent.OpenSubKey(sub))
                            {
                                if (h == null) continue;
                                string raw = h.GetValue("") as string;
                                Guid id;
                                if (Guid.TryParse(String.IsNullOrEmpty(raw) ? sub : raw, out id)
                                    && id == new Guid(Settings.Id)) { cls = Settings.Id; break; }
                            }
                        }
                    }
                    if (cls != null) break;
                }
                if (cls == null) return d;
                d.Detail = "扩展文件缺失或版本无法核实，已跳过。";
                using (RegistryKey server = cr.OpenSubKey(@"CLSID\" + cls + @"\InprocServer32"))
                {
                    if (server == null) return d;
                    string dll = (server.GetValue("") as string ?? "").Trim().Trim('"');
                    if (!Regex.IsMatch(dll, @"^[a-zA-Z]:\\") || !File.Exists(dll)) return d;
                    var info = FileVersionInfo.GetVersionInfo(dll);
                    if (!IsTarget(cls, dll, info.ProductName, info.CompanyName, info.OriginalFilename)) return d;
                    d.Matched = true;
                    d.Version = info.FileVersion ?? "版本未知";
                    d.Detail = "百度网盘右键扩展  " + d.Version;
                }
            }
            return d;
        }
    }

    internal sealed class Outcome
    {
        internal Detection State;
        internal string Headline, Message;
        internal bool Caution;
    }

    internal static class Repair
    {
        [DllImport("shell32.dll")]
        static extern void SHChangeNotify(int evt, uint flags, IntPtr a, IntPtr b);

        internal static Outcome Run(string action)
        {
            var result = new Outcome();
            var store = new Settings();
            if (action == "undo")
            {
                if (!store.Undo()) throw new InvalidOperationException("原值或备份已变化，未执行撤销。");
                SHChangeNotify(0x08000000, 0x3000, IntPtr.Zero, IntPtr.Zero);
                result.State = Detector.Scan(store);
                result.Headline = "已撤销本工具的修改";
                result.Message = "下次加载时将允许该扩展运行。若菜单未更新，可保存工作后重新登录。";
                return result;
            }
            Detection d = result.State = Detector.Scan(store);
            if (action == "check" || !d.Matched) return Describe(d);
            if (action != "fix") throw new ArgumentException("未知操作");
            bool changed = store.Apply(d);
            d = result.State = Detector.Scan(store);
            if (!d.Blocked || !d.Matched) throw new InvalidOperationException("配置已变化，请重新检测。");
            if (changed) SHChangeNotify(0x08000000, 0x3000, IntPtr.Zero, IntPtr.Zero);
            return AfterFix(d, changed, JumpHelper.ReleaseIfStuck());
        }
        internal static Outcome Describe(Detection d)
        {
            var result=new Outcome { State=d };
            if (!d.Matched)
            {
                result.Headline = "未检测到适用扩展";
                result.Message = "没有更改设置或结束进程。其他原因引起的卡顿需另行排查。";
                return result;
            }
            result.Headline = d.Blocked ? "右键扩展已禁用" : "检测到适用的右键扩展";
            result.Message = d.Blocked ?
                "若单击仍无响应，可点“检查并修复”。确认卡住后，工具会结束对应的任务栏辅助进程。先前点过的文件夹可能一起打开。" :
                "修复会隐藏部分百度网盘右键选项。若确认任务栏辅助进程被此扩展卡住，工具会结束该进程。先前点过的文件夹可能一起打开。";
            return result;
        }
        internal static Outcome AfterFix(Detection d, bool changed, HelperResult h)
        {
            var result = new Outcome { State=d };
            result.Headline = changed ? "已禁用右键扩展" : "已保留禁用设置";
            if (h == HelperResult.Released)
                result.Message = "已释放卡住的辅助进程。先前点击的窗口可能陆续打开。请从任务栏单击一个文件夹验证。";
            else if (h == HelperResult.Uncertain)
            {
                result.Caution = true;
                result.Message = "未能完整核实辅助进程。请试开文件夹。若仍卡住，保存工作后注销并重新登录。";
            }
            else result.Message = "未发现需要结束的辅助进程。请在任务栏右键菜单单击一个文件夹验证。";
            return result;
        }
    }
}
