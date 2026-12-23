using System;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.RegularExpressions;
using System.Threading;

namespace ExplorerJumpFix
{
    internal enum HelperResult { Nothing, Released, Uncertain }

    // Only the dedicated, same-user JumpViewExecuteHelper server qualifies.
    // Do not terminate Explorer, the desktop, or arbitrary rundll32 processes.
    internal static class JumpHelper
    {
        internal const string HelperId = "{c82192ee-6cb5-4bc0-9ef0-fb818773790a}";
        static readonly string NativeHost = Path.Combine(Environment.SystemDirectory, "rundll32.exe");
        internal static string OwnerSid(ManagementObject row)
        {
            using (var sid = row.InvokeMethod("GetOwnerSid", null, null))
                return sid != null && Convert.ToInt32(sid["ReturnValue"]) == 0 ?
                    sid["Sid"] as string : null;
        }

        internal static bool SameStart(ManagementObject row, DateTime born)
        {
            return Math.Abs((ManagementDateTimeConverter.ToDateTime(
                (string)row["CreationDate"]) - born).TotalMilliseconds) <= 10;
        }
        internal static bool IsHelper(string image, string args, string owner, string user, int session, int current)
        {
            if (session != current || current <= 0 || String.IsNullOrEmpty(owner) ||
                !String.Equals(user, owner, StringComparison.OrdinalIgnoreCase) ||
                !String.Equals(image, NativeHost, StringComparison.OrdinalIgnoreCase) ||
                String.IsNullOrWhiteSpace(args) || args.Length > 1024) return false;
            string exe = Regex.Escape(NativeHost);
            string expression = "^\\s*(?:\"" + exe + "\"|" + exe + "|rundll32\\.exe)" +
                 @"\s+shell32\.dll,\s*SHCreateLocalServerRunDll\s+" + Regex.Escape(HelperId) +
                 @"\s+-Embedding\s*$";
            return Regex.IsMatch(args, expression, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
        }

        internal static HelperResult ReleaseIfStuck()
        {
            try
            {
                int session;
                using (Process own = Process.GetCurrentProcess()) session = own.SessionId;
                string user;
                using (WindowsIdentity me = WindowsIdentity.GetCurrent()) user = me.User.Value;
                var clock = Stopwatch.StartNew();
                string query = "SELECT * FROM Win32_Process WHERE Name='rundll32.exe' AND SessionId=" +
                    session.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                    " AND CommandLine LIKE '%" + HelperId + "%'";
                var options = new EnumerationOptions { Timeout = TimeSpan.FromSeconds(5), ReturnImmediately = true };
                using (var searcher = new ManagementObjectSearcher(@"root\cimv2", query, options))
                using (var entries = searcher.Get())
                {
                    bool uncertain = false;
                    foreach (ManagementObject row in entries)
                    using (row)
                    {
                        int pid = Convert.ToInt32(row["ProcessId"]);
                        using (Process p = Process.GetProcessById(pid))
                        {
                            // A live process handle and birth time prevent following a reused PID.
                            DateTime born = p.StartTime;
                            if (p.HasExited || p.SessionId != session || !SameStart(row, born))
                            { uncertain = true; continue; }
                            string owner = OwnerSid(row);
                            if (!IsHelper(row["ExecutablePath"] as string, row["CommandLine"] as string,
                                owner, user, Convert.ToInt32(row["SessionId"]), session))
                            { uncertain = true; continue; }
                            using (var trace = new WaitTrace())
                            {
                                int blocked = -1;
                                foreach (ProcessThread th in p.Threads)
                                using (th)
                                {
                                    if (clock.ElapsedMilliseconds > 8000) return HelperResult.Uncertain;
                                    bool? match = trace.Waiting(pid, th.Id);
                                    if (match == null) uncertain = true;
                                    if (match == true) { blocked = th.Id; break; }
                                }
                                if (blocked == -1) continue;
                                Thread.Sleep(1200);
                                if (p.HasExited) continue;
                                var d = Detector.Scan(new Settings());
                                if (!d.Matched || !d.Blocked || p.HasExited || p.StartTime != born ||
                                    p.SessionId != session || trace.Waiting(pid, blocked) != true)
                                { uncertain = true; continue; }
                                if (p.HasExited) continue;
                                if (clock.ElapsedMilliseconds > 11000) return HelperResult.Uncertain;
                                p.Kill();
                                // Windows owns activation. The next jump-list click can start a fresh helper.
                                return p.WaitForExit(3000) ? HelperResult.Released : HelperResult.Uncertain;
                            }
                        }
                    }
                    return uncertain ? HelperResult.Uncertain : HelperResult.Nothing;
                }
            }
            catch (Exception) { return HelperResult.Uncertain; }
        }
    }

    internal sealed class WaitTrace : IDisposable
    {
        const int NodeSize = 280; // WAITCHAIN_NODE_INFO, 8-byte aligned union, 128 WCHAR name
        const int Capacity = 16;
        IntPtr session, nodes;

        [DllImport("advapi32.dll")] static extern IntPtr OpenThreadWaitChainSession(uint flags, IntPtr callback);
        [DllImport("advapi32.dll")] static extern void CloseThreadWaitChainSession(IntPtr session);
        [DllImport("advapi32.dll")] static extern void RegisterWaitChainCOMCallback(IntPtr state, IntPtr activation);
        [DllImport("advapi32.dll", SetLastError=true)] static extern bool GetThreadWaitChain(
            IntPtr session, UIntPtr context, uint flags, uint tid, ref uint count, IntPtr array, out int cycle);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll", ExactSpelling=true, CharSet=CharSet.Ansi)]
        static extern IntPtr GetProcAddress(IntPtr module, string symbol);

        internal WaitTrace()
        {
            var ole = GetModuleHandle("ole32.dll");
            var state = GetProcAddress(ole, "CoGetCallState");
            var activation = GetProcAddress(ole, "CoGetActivationState");
            if (state == IntPtr.Zero || activation == IntPtr.Zero)
                throw new InvalidOperationException("无法获取系统 COM 等待信息。");
            RegisterWaitChainCOMCallback(state, activation);
            session = OpenThreadWaitChainSession(0, IntPtr.Zero);
            if (session == IntPtr.Zero) throw new InvalidOperationException("等待链不可用。");
            nodes = Marshal.AllocHGlobal(NodeSize * Capacity);
        }

        internal static bool Matches(IntPtr data, uint count, int pid, int tid)
        {
            if (data == IntPtr.Zero || count < 2 || count > Capacity ||
                Marshal.ReadInt32(data, 0) != 8 || Marshal.ReadInt32(data, 4) != 3 ||
                Marshal.ReadInt32(data, 8) != pid || Marshal.ReadInt32(data, 12) != tid) return false;
            int kind = Marshal.ReadInt32(data, NodeSize);
            if (kind != 5 && kind != 9) return false; // direct COM call or COM activation
            string name = Marshal.PtrToStringUni(IntPtr.Add(data, NodeSize + 8), 128).Split('\0')[0];
            return String.Equals(name, Settings.Id, StringComparison.OrdinalIgnoreCase);
        }
        internal bool? Waiting(int pid, int tid)
        {
            uint n = Capacity;
            int cycle;
            if (!GetThreadWaitChain(session, UIntPtr.Zero, 7, (uint)tid, ref n, nodes, out cycle))
                return null;
            return Matches(nodes, n, pid, tid);
        }
        public void Dispose()
        {
            if (session != IntPtr.Zero) { CloseThreadWaitChainSession(session); session = IntPtr.Zero; }
            if (nodes != IntPtr.Zero) { Marshal.FreeHGlobal(nodes); nodes = IntPtr.Zero; }
        }
    }
}
