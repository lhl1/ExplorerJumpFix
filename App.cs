using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using System.ComponentModel;
using System.Reflection;
using System.Threading;

[assembly: AssemblyTitle("资源管理器任务栏修复工具")]
[assembly: AssemblyDescription("针对百度网盘右键扩展导致的文件夹打开卡顿")]
[assembly: AssemblyProduct("ExplorerJumpFix")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace ExplorerJumpFix
{
    internal static class App
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length != 0)
            {
                // A non-interactive check never writes settings or controls any process.
                if (args.Length != 1 || !args[0].Equals("/check", StringComparison.OrdinalIgnoreCase)) return 64;
                try
                {
                    var d = Detector.Scan(new Settings());
                    return !d.Matched ? 10 : d.Blocked ? 0 : 1;
                }
                catch { return 20; }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (Environment.OSVersion.Version.Major < 10)
            {
                MessageBox.Show("此工具适用于 Windows 10 / 11。未作任何修改。", "资源管理器修复");
                return 10;
            }
            bool created;
            using (var guard = new Mutex(true, @"Local\ExplorerJumpFix_536914C9_1", out created))
            {
                if (!created)
                {
                    MessageBox.Show("修复工具已打开，请切换到原窗口。", "资源管理器修复");
                    return 30;
                }
                try { Application.Run(new RepairForm()); }
                finally { guard.ReleaseMutex(); }
            }
            return 0;
        }
    }

    internal sealed class RepairForm : Form
    {
        static readonly Color Ink = Color.FromArgb(24,40,65);
        static readonly Color Muted = Color.FromArgb(76,95,116);
        static readonly Color Blue = Color.FromArgb(22,92,198);
        static readonly Color Line = Color.FromArgb(216,225,236);
        static readonly Color Bg = Color.FromArgb(243,247,252);
        readonly Label status, detail, explanation, hint;
        readonly Button fix, undo, check;
        readonly Panel dot;
        readonly float scale;
        bool busy;

        int S(int px) { return (int)Math.Round(px * scale); }
        Rectangle Box(int x, int y, int width, int height)
        { return new Rectangle(S(x), S(y), S(width), S(height)); }
        Font Type(int size, bool bold)
        { return new Font("Microsoft YaHei UI", size * scale, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel); }

        Label AddText(Control parent, string text, Rectangle b, int size, bool bold, Color color)
        {
            var label = new Label { Bounds=b, Font=Type(size,bold), ForeColor=color, Text=text,
                TextAlign=ContentAlignment.MiddleLeft, UseMnemonic=false, BackColor=Color.Transparent };
            parent.Controls.Add(label);
            return label;
        }

        Button AddButton(Control parent, string text, Rectangle b, bool primary, bool link)
        {
            var button = new Button { Bounds=b, Text=text, AccessibleName=text, Font=Type(14,primary),
                FlatStyle=FlatStyle.Flat, Cursor=Cursors.Hand, UseVisualStyleBackColor=false,
                BackColor=primary ? Blue : Color.White, ForeColor=primary ? Color.White : (link ? Blue : Ink) };
            button.FlatAppearance.BorderSize=primary || link ? 0 : Math.Max(1,S(1));
            button.FlatAppearance.BorderColor=Line;
            button.FlatAppearance.MouseOverBackColor=primary ? Color.FromArgb(14,72,166) : Color.FromArgb(233,242,255);
            button.FlatAppearance.MouseDownBackColor=primary ? Color.FromArgb(10,58,145) : Color.FromArgb(213,229,254);
            parent.Controls.Add(button);
            return button;
        }

        internal RepairForm()
        {
            AutoScaleMode=AutoScaleMode.None;
            using (var g=CreateGraphics()) scale=Math.Max(1.0f,g.DpiX / 96f);
            SuspendLayout();
            Text="资源管理器修复工具";
            Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            ClientSize=new Size(S(596),S(424));
            BackColor=Bg;
            DoubleBuffered=true;
            FormBorderStyle=FormBorderStyle.FixedDialog;
            MaximizeBox=false;
            StartPosition=FormStartPosition.CenterScreen;
            var badge=new PictureBox { Bounds=Box(26,26,54,54), SizeMode=PictureBoxSizeMode.Zoom };
            using (var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("badge.png"))
            using (var img=Image.FromStream(stream)) badge.Image=new Bitmap(img);
            badge.Disposed+=delegate { badge.Image.Dispose(); };
            Controls.Add(badge);
            AddText(this,"修复任务栏文件夹卡顿",Box(94,20,390,38),23,true,Ink);
            AddText(this,"适用于文件资源管理器的固定和常用文件夹",Box(95,56,460,26),14,false,Muted);
            var version=AddText(this,"v1.0",Box(498,24,70,24),13,false,Muted);
            version.TextAlign=ContentAlignment.MiddleRight;
            var panel=new Panel { Bounds=Box(26,102,544,190), BackColor=Color.White };
            panel.Paint+=delegate(object sender, PaintEventArgs e) {
                using (var pen=new Pen(Line,1))
                    e.Graphics.DrawRectangle(pen,0,0,panel.Width-1,panel.Height-1);
            };
            Controls.Add(panel);
            dot=new Panel { Bounds=Box(22,29,10,10), BackColor=Blue };
            using (var path=new GraphicsPath())
            {
                path.AddEllipse(0,0,dot.Width,dot.Height);
                dot.Region=new Region(path);
            }
            panel.Controls.Add(dot);
            status=AddText(panel,"正在检测",Box(42,15,373,38),18,true,Ink);
            check=AddButton(panel,"重新检测",Box(435,17,92,34),false,true);
            detail=AddText(panel,"",Box(21,54,506,30),14,false,Muted);
            panel.Controls.Add(new Panel { Bounds=Box(22,95,500,1), BackColor=Line });
            explanation=AddText(panel,"",Box(21,101,506,80),15,false,Ink);
            hint=AddText(this,"仅修改当前用户的右键扩展设置，保留网盘软件、文件和常用列表。",Box(26,301,548,35),14,false,Muted);
            undo=AddButton(this,"撤销修复",Box(303,354,115,44),false,false);
            fix=AddButton(this,"一键修复",Box(432,354,138,44),true,false);
            AddText(this,"便携版  /  仅当前账户",Box(26,357,248,36),13,false,Muted);
            SetButtons(false,false,false);
            check.Click+=delegate { BeginWork("check"); };
            fix.Click+=delegate { BeginWork("fix"); };
            undo.Click+=delegate {
                if (MessageBox.Show(this,
                    "将移除本工具添加的禁用记录，允许百度网盘右键扩展再次加载。卡顿可能复发。继续撤销吗？",
                    "撤销修复",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes)
                    BeginWork("undo");
            };
            Shown+=delegate { BeginWork("check"); };
            FormClosing+=delegate(object sender, FormClosingEventArgs e) {
                if (busy && e.CloseReason==CloseReason.UserClosing) e.Cancel=true;
            };
            ResumeLayout(false);
        }
        void SetButtons(bool enabled, bool canFix, bool canUndo)
        {
            check.Enabled=enabled;
            fix.Enabled=enabled && canFix;
            fix.BackColor=fix.Enabled ? Blue : Color.FromArgb(222,230,241);
            undo.Enabled=enabled && canUndo;
        }

        internal void ShowResult(Outcome r)
        {
            var d=r.State;
            status.Text=r.Headline;
            detail.Text=d.Detail + (d.Matched ? (d.Blocked ? "    ·    已禁用" : "    ·    已注册") : "");
            explanation.Text=r.Message;
            fix.Text=d.Matched && d.Blocked ? "检查并修复" : "一键修复";
            fix.AccessibleName=fix.Text;
            undo.Visible=d.Ours;
            dot.BackColor=r.Caution ? Color.DarkOrange : !d.Matched ? Muted :
                (d.Blocked ? Color.FromArgb(9,142,102) : Blue);
            hint.Text=d.Ours ? "已保存修改记录。撤销时只移除本工具添加的禁用项。" :
                d.Blocked ? "已保留原有禁用设置。本工具只撤销自己写入的设置。" :
                "保留网盘软件、文件和常用列表，无需重启整个资源管理器。";
            SetButtons(true,d.Matched,d.Ours);
        }
        void BeginWork(string action)
        {
            if (busy) return;
            busy=true;
            SetButtons(false,false,false);
            status.Text=action=="check" ? "正在检测" : action=="fix" ? "正在核对扩展和辅助进程" : "正在撤销";
            dot.BackColor=Blue;
            explanation.Text=action=="fix" ? "如有积压的点击，先前请求的文件夹可能陆续打开。" : "";
            var worker=new BackgroundWorker();
            worker.DoWork+=delegate(object sender, DoWorkEventArgs e) { e.Result=Repair.Run(action); };
            worker.RunWorkerCompleted+=delegate(object sender, RunWorkerCompletedEventArgs e) {
                busy=false;
                if (e.Error==null) ShowResult((Outcome)e.Result);
                else
                {
                    status.Text="操作未完成";
                    dot.BackColor=Color.DarkOrange;
                    detail.Text="请重新检测，以确认当前设置。";
                    explanation.Text=e.Error.Message;
                    explanation.AutoEllipsis=true;
                    SetButtons(true,false,false);
                }
                worker.Dispose();
            };
            worker.RunWorkerAsync();
        }
    }
}
