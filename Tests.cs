using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Management;
using System.Security.Principal;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace ExplorerJumpFix
{
    internal static class Tests
    {
        static int passed;
        static void Assert(bool condition, string label)
        {
            if (!condition) throw new Exception(label);
            Console.WriteLine("PASS  " + label); passed++;
        }

        static void CheckSettings()
        {
            string id = "ExplorerJumpFixTest-" + Guid.NewGuid().ToString("N");
            string tmp = Path.Combine(Path.GetTempPath(), id);
            string path = @"Software\" + id;
            var settings = new Settings(path, tmp);
            var good = new Detection { Matched = true };
            using (var k = Registry.CurrentUser.CreateSubKey(path))
                k.SetValue("Unrelated", "preserved");
            try
            {
                settings.Inspect(good);
                Assert(!good.Blocked && !good.Ours, "initial absent");
                bool rejected=false;
                try { settings.Apply(new Detection()); } catch(InvalidOperationException) { rejected=true; }
                Assert(rejected && !Directory.Exists(tmp), "unmatched cannot write");
                Assert(settings.Apply(good), "apply to isolated test key");
                settings.Inspect(good);
                Assert(good.Blocked && good.Ours, "backup verified and value belongs to this tool");
                Assert(!settings.Apply(good) && Directory.GetFiles(tmp).Length==1, "repeat does not overwrite");
                Assert(settings.Undo(), "undo from valid backup");
                settings.Inspect(good);
                Assert(!good.Blocked && !settings.Undo(), "repeated undo safe");
                using (var k = Registry.CurrentUser.OpenSubKey(path,true))
                {
                    Assert((string)k.GetValue("Unrelated")=="preserved", "other registry values untouched");
                    k.SetValue(Settings.Id,"");
                    Assert(!settings.Apply(good) && !settings.Undo() && k.GetValue(Settings.Id)!=null, "preserve empty existing value");
                    k.SetValue(Settings.Id,12,RegistryValueKind.DWord);
                    Assert(!settings.Apply(good) && !settings.Undo() && (int)k.GetValue(Settings.Id)==12, "preserve existing DWORD");
                    k.DeleteValue(Settings.Id);
                    settings.Apply(good);
                    string marker=(string)k.GetValue(Settings.Id);
                    string file=Path.Combine(tmp,"before-"+marker.Substring(marker.LastIndexOf('/')+1)+".txt");
                    string saved=File.ReadAllText(file);
                    File.WriteAllText(file,"changed");
                    Assert(!settings.Undo() && (string)k.GetValue(Settings.Id)==marker, "altered backup prevents undo");
                    File.WriteAllText(file,saved);
                    k.SetValue(Settings.Id,"existing choice");
                    Assert(!settings.Undo() && (string)k.GetValue(Settings.Id)=="existing choice", "respect later changes");
                    k.SetValue(Settings.Id,marker);
                    File.Delete(file);
                    Assert(!settings.Undo(), "missing backup prevents undo");
                }
            }
            finally
            {
                Registry.CurrentUser.DeleteSubKey(path,false);
                if(Directory.Exists(tmp))
                {
                    foreach(var f in Directory.GetFiles(tmp,"before-*.txt")) File.Delete(f);
                    Directory.Delete(tmp);
                }
            }
        }

        static void CheckIdentity()
        {
            const string dll=@"C:\Example\BaiduNetdisk\YunShellExtV164.dll";
            Assert(Detector.IsTarget(Settings.Id,dll,"BaiduYunGuanjia Application","","YunShellExt.dll"),"known extension");
            Assert(Detector.IsTarget(Settings.Id,dll.Replace("V164","V1"),"","","YunShellExt.dll"),"alternate filename");
            Assert(!Detector.IsTarget(Settings.Id,dll,"","","Other.dll"),"unverified product");
            Assert(!Detector.IsTarget(Settings.Id,dll+".bak","Baidu","","YunShellExt.dll"),"mismatched file");
            Assert(!Detector.IsTarget(JumpHelper.HelperId,dll,"Baidu","","YunShellExt.dll"),"mismatched CLSID");
            string image=Path.Combine(Environment.SystemDirectory,"rundll32.exe");
            string cmd=image+" shell32.dll,SHCreateLocalServerRunDll "+JumpHelper.HelperId+" -Embedding";
            Assert(JumpHelper.IsHelper(image,cmd,"SID","SID",1,1),"dedicated JumpView helper");
            Assert(JumpHelper.IsHelper(image,cmd.Replace(image,"\""+image+"\""),"SID","SID",1,1),"quoted helper");
            Assert(!JumpHelper.IsHelper(image,cmd,"SID","other",1,1),"other account rejected");
            Assert(!JumpHelper.IsHelper(image,cmd,"SID","SID",2,1),"other session rejected");
            Assert(!JumpHelper.IsHelper(image,cmd+" /extra","SID","SID",1,1),"extra arguments rejected");
            Assert(!JumpHelper.IsHelper(image,cmd.Replace(JumpHelper.HelperId,Settings.Id),"SID","SID",1,1),"other COM server rejected");
            Assert(!JumpHelper.IsHelper(image+"x",cmd,"SID","SID",1,1),"other executable rejected");
            Assert(!JumpHelper.IsHelper(image,cmd.Replace("shell32.dll","another.dll"),"SID","SID",1,1),"other DLL rejected");
        }

        static void CheckTrace()
        {
            using (var current=Process.GetCurrentProcess())
            using (var user=WindowsIdentity.GetCurrent())
            using (var self=new ManagementObject("Win32_Process.Handle='" + current.Id + "'"))
            {
                self.Get();
                Assert(JumpHelper.OwnerSid(self)==user.User.Value,"live process owner SID check");
                Assert(JumpHelper.SameStart(self,current.StartTime),"live process creation time check");
                Assert(!JumpHelper.SameStart(self,current.StartTime.AddMinutes(-2)),"reused PID rejected");
            }
            IntPtr block=Marshal.AllocHGlobal(560);
            try
            {
                Marshal.Copy(new byte[560],0,block,560);
                Marshal.WriteInt32(block,0,8); Marshal.WriteInt32(block,4,3);
                Marshal.WriteInt32(block,8,81); Marshal.WriteInt32(block,12,27);
                Marshal.WriteInt32(block,280,5);
                var text=Encoding.Unicode.GetBytes(Settings.Id.ToLowerInvariant()+"\0");
                Marshal.Copy(text,0,IntPtr.Add(block,288),text.Length);
                Assert(WaitTrace.Matches(block,2,81,27),"matching direct COM wait");
                Assert(!WaitTrace.Matches(block,2,81,28),"wrong thread rejected");
                Assert(!WaitTrace.Matches(block,2,82,27),"wrong PID rejected");
                Assert(!WaitTrace.Matches(block,1,81,27),"short chain rejected");
                Marshal.WriteInt32(block,280,2);
                Assert(!WaitTrace.Matches(block,2,81,27),"non-COM wait rejected");
                Marshal.WriteInt32(block,280,5); Marshal.WriteInt16(block,290,(short)'9');
                Assert(!WaitTrace.Matches(block,2,81,27),"different COM wait rejected");
            }
            finally { Marshal.FreeHGlobal(block); }
            var idle=new ManualResetEvent(false);
            var worker=new Thread(delegate() { idle.WaitOne(5000); });
            worker.Start();
            try
            {
                using(var wct=new WaitTrace())
                using(var current=Process.GetCurrentProcess())
                {
                    bool checkedOne=false;
                    foreach(ProcessThread th in current.Threads)
                    using(th)
                    {
                        var state=wct.Waiting(current.Id,th.Id);
                        if(state.HasValue) { checkedOne=true; Assert(!state.Value,"native read-only wait on test process"); break; }
                    }
                    Assert(checkedOne,"WCT available");
                }
            }
            finally { idle.Set(); worker.Join(); idle.Dispose(); }
        }

        static void CreateTree(Control root)
        {
            if (root.Handle == IntPtr.Zero) throw new Exception("Control creation failed");
            foreach (Control child in root.Controls) CreateTree(child);
            root.PerformLayout();
        }
        static void Render(Outcome state, string name)
        {
            using(var form=new RepairForm())
            {
                form.ShowResult(state);
                CreateTree(form);
                using(var bmp=new Bitmap(form.Width,form.Height))
                {
                    form.DrawToBitmap(bmp,new Rectangle(0,0,form.Width,form.Height));
                    bmp.Save(Path.Combine("out",name+".png"),ImageFormat.Png);
                }
            }
        }
        [STAThread]
        public static int Main()
        {
            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                CheckIdentity(); CheckSettings(); CheckTrace();
                var live=Repair.Run("check");
                Console.WriteLine("Read-only live detection: matched={0}, blocked={1}, owned={2}",
                    live.State.Matched, live.State.Blocked, live.State.Ours);
                Render(live,"detected");
                Assert(!Repair.Describe(new Detection()).State.Matched, "skip unmatched configuration");
                Assert(Repair.AfterFix(new Detection(),false,HelperResult.Uncertain).Caution, "uncertain helper warns");
                Render(Repair.Describe(new Detection { Matched=true, Detail="百度网盘右键扩展  8.11.2.101" }),"ready");
                Render(Repair.Describe(new Detection { Matched=false, Detail="未找到匹配的百度网盘右键扩展。" }),"skipped");
                Render(Repair.AfterFix(new Detection { Matched=true, Blocked=true, Ours=true,
                    Detail="百度网盘右键扩展  8.11.2.101" },true,HelperResult.Released),"fixed");
                Console.WriteLine("{0} checks passed.",passed);
                return 0;
            }
            catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }
}
