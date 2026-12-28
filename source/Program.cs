// GameCache Cleaner - the windows you see.
// MIT License. See LICENSE.txt.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("GameCache Cleaner")]
[assembly: AssemblyProduct("GameCache Cleaner")]
[assembly: AssemblyDescription("Clears DirectX, NVIDIA, AMD, Intel and game shader caches")]
[assembly: AssemblyCopyright("MIT License")]
[assembly: AssemblyVersion("1.0.1.0")]
[assembly: AssemblyFileVersion("1.0.1.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.7.2")]

namespace GameCacheCleaner
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool first;
            using (Mutex one = new Mutex(true, "GameCacheCleaner.SingleInstance", out first))
            {
                if (!first) { MessageBox.Show("GameCache Cleaner is already open.", "GameCache Cleaner"); return; }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new MainForm());
            }
        }
    }

    static class Look
    {
        public static readonly Color Ink = Color.FromArgb(28, 34, 43), Soft = Color.FromArgb(92, 102, 117),
            Line = Color.FromArgb(222, 226, 232), Back = Color.FromArgb(246, 247, 249), Go = Color.FromArgb(14, 116, 96),
            Bar = Color.FromArgb(24, 38, 48);
        public static Font F(float size, FontStyle s) { return new Font("Segoe UI", size, s); }
        public static Label Text(string t, float size, FontStyle s, Color c)
        { Label l = new Label(); l.Text = t; l.Font = F(size, s); l.ForeColor = c; l.AutoSize = true; l.Margin = new Padding(0); l.UseMnemonic = false; return l; }
        public static Button Button(string t, bool main)
        {
            Button b = new Button();
            b.Text = t; b.AutoSize = true; b.FlatStyle = FlatStyle.Flat; b.Font = F(10f, main ? FontStyle.Bold : FontStyle.Regular);
            b.Padding = new Padding(12, 5, 12, 5); b.Margin = new Padding(8, 0, 0, 0);
            b.BackColor = main ? Go : Color.White; b.ForeColor = main ? Color.White : Ink;
            b.FlatAppearance.BorderColor = main ? Go : Color.FromArgb(170, 178, 189);
            return b;
        }
    }

    class Row { public Category Cat; public CheckBox Box; public Label Size; }

    public class MainForm : Form
    {
        readonly List<Row> rows = new List<Row>();
        readonly Label gpu, status;
        readonly Button clean, scan;
        readonly ProgressBar bar;
        readonly TableLayoutPanel list;
        volatile bool stop;
        bool busy, cleaning, closeWhenDone;

        public MainForm()
        {
            SuspendLayout();
            Text = "GameCache Cleaner";
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = Look.F(10f, FontStyle.Regular);
            BackColor = Look.Back; ForeColor = Look.Ink;
            ClientSize = new Size(680, 640);
            MinimumSize = new Size(600, 520);
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }

            TableLayoutPanel head = new TableLayoutPanel();
            head.Dock = DockStyle.Top; head.AutoSize = true; head.BackColor = Look.Bar; head.Padding = new Padding(22, 14, 22, 14); head.ColumnCount = 1;
            head.Controls.Add(Look.Text("GameCache Cleaner", 17f, FontStyle.Bold, Color.White));
            gpu = Look.Text("Looking for your video card...", 10f, FontStyle.Regular, Color.FromArgb(190, 206, 214));
            head.Controls.Add(gpu);

            list = new TableLayoutPanel();
            list.Dock = DockStyle.Fill; list.AutoScroll = true; list.Padding = new Padding(22, 10, 22, 6); list.ColumnCount = 2;
            list.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            list.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            TableLayoutPanel foot = new TableLayoutPanel();
            foot.Dock = DockStyle.Bottom; foot.AutoSize = true; foot.BackColor = Color.White; foot.Padding = new Padding(22, 12, 22, 14);
            foot.ColumnCount = 1; foot.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            status = Look.Text(" ", 10.5f, FontStyle.Bold, Look.Ink);
            Label tip = Look.Text("Close your games first. A game's next launch may be slower while it rebuilds.", 9f, FontStyle.Regular, Look.Soft);
            tip.MaximumSize = new Size(630, 0); tip.Margin = new Padding(0, 3, 0, 8);
            bar = new ProgressBar(); bar.Dock = DockStyle.Top; bar.Height = 8; bar.Margin = new Padding(0, 0, 0, 10); bar.Visible = false;
            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.FlowDirection = FlowDirection.RightToLeft; buttons.Dock = DockStyle.Top; buttons.AutoSize = true; buttons.Margin = new Padding(0);
            clean = Look.Button("Clean", true); scan = Look.Button("Scan again", false);
            clean.Click += delegate { if (cleaning) { stop = true; clean.Enabled = false; } else StartClean(); };
            scan.Click += delegate { StartScan(); };
            buttons.Controls.Add(clean); buttons.Controls.Add(scan);
            foot.Controls.Add(status); foot.Controls.Add(tip); foot.Controls.Add(bar); foot.Controls.Add(buttons);

            Controls.Add(list); Controls.Add(foot); Controls.Add(head);
            ResumeLayout(true);
            Shown += delegate { BuildRows(); FindGpu(); StartScan(); };
            FormClosing += delegate(object s, FormClosingEventArgs e)
            { if (cleaning) { e.Cancel = true; closeWhenDone = true; stop = true; } };
        }

        void BuildRows()
        {
            list.SuspendLayout();
            foreach (Category c in Engine.BuildCategories(Places.FromWindows()))
            {
                Row r = new Row(); r.Cat = c;
                FlowLayoutPanel left = new FlowLayoutPanel();
                left.FlowDirection = FlowDirection.TopDown; left.WrapContents = false; left.AutoSize = true; left.Margin = new Padding(0, 5, 0, 5);
                r.Box = new CheckBox();
                r.Box.Text = c.Name; r.Box.Font = Look.F(10.5f, FontStyle.Bold); r.Box.AutoSize = true; r.Box.Checked = c.OnByDefault; r.Box.Margin = new Padding(0);
                r.Box.CheckedChanged += delegate { ShowTotals(); };
                Label d = Look.Text(c.Purpose, 9f, FontStyle.Regular, Look.Soft); d.Margin = new Padding(18, 0, 0, 0);
                left.Controls.Add(r.Box); left.Controls.Add(d);
                r.Size = Look.Text("...", 10.5f, FontStyle.Regular, Look.Ink); r.Size.Anchor = AnchorStyles.Right; r.Size.TextAlign = ContentAlignment.MiddleRight;
                list.Controls.Add(left); list.Controls.Add(r.Size);
                rows.Add(r);
            }
            list.Controls.Add(Look.Text("", 1f, FontStyle.Regular, Look.Soft));   // takes the spare height so the last row lines up
            list.ResumeLayout(true);
        }

        void FindGpu()
        {
            BackgroundWorker w = new BackgroundWorker();
            w.DoWork += delegate(object s, DoWorkEventArgs e) { e.Result = Gpu.Detect(); };
            w.RunWorkerCompleted += delegate(object s, RunWorkerCompletedEventArgs e)
            {
                List<string> n = e.Error == null ? (List<string>)e.Result : new List<string>();
                gpu.Text = n.Count == 0 ? "Video card could not be identified. Cleaning still works." : string.Join("   |   ", n.ToArray());
            };
            w.RunWorkerAsync();
        }

        void SetBusy(bool on, string message)
        {
            busy = on;
            foreach (Row r in rows) r.Box.Enabled = !on;
            scan.Enabled = !on; clean.Enabled = !on || cleaning;
            bar.Visible = on;
            if (message != null) status.Text = message;
        }

        void StartScan()
        {
            if (busy) return;
            bar.Style = ProgressBarStyle.Marquee;
            SetBusy(true, "Scanning. Nothing is being changed.");
            foreach (Row r in rows) r.Size.Text = "...";
            BackgroundWorker w = new BackgroundWorker(); w.WorkerReportsProgress = true;
            w.DoWork += delegate { for (int i = 0; i < rows.Count; i++) { Engine.Scan(rows[i].Cat); w.ReportProgress(i); } };
            w.ProgressChanged += delegate(object s, ProgressChangedEventArgs e) { ShowSize(rows[e.ProgressPercentage]); };
            w.RunWorkerCompleted += delegate(object s, RunWorkerCompletedEventArgs e)
            { SetBusy(false, null); ShowTotals(); if (e.Error != null) status.Text = "The scan stopped: " + e.Error.Message; };
            w.RunWorkerAsync();
        }

        static void ShowSize(Row r)
        {
            int n = r.Cat.Files.Count;
            r.Size.Text = n == 0 ? (r.Cat.Unreadable ? "Protected" : "Empty") : Engine.Size(r.Cat.Bytes) + "\n" + n.ToString("N0") + (n == 1 ? " file" : " files");
            r.Size.ForeColor = n == 0 ? Look.Soft : Look.Ink;
        }

        List<Category> Chosen()
        { List<Category> c = new List<Category>(); foreach (Row r in rows) if (r.Box.Checked && r.Cat.Files.Count > 0) c.Add(r.Cat); return c; }

        void ShowTotals()
        {
            if (busy) return;
            long b = 0; int n = 0;
            foreach (Category c in Chosen()) { b += c.Bytes; n += c.Files.Count; }
            status.Text = n == 0 ? "Nothing selected to clean." : "Selected: " + Engine.Size(b) + " in " + n.ToString("N0") + (n == 1 ? " file" : " files");
            clean.Text = n == 0 ? "Clean" : "Clean " + Engine.Size(b);
            clean.Enabled = n > 0;
        }

        void StartClean()
        {
            List<Category> chosen = Chosen();
            if (busy || chosen.Count == 0) return;
            StringBuilder q = new StringBuilder("This permanently deletes the files in:\n\n");
            foreach (Category c in chosen) q.Append("    " + c.Name + "  (" + Engine.Size(c.Bytes) + ")\n");
            q.Append("\nThey are temporary files that games and Windows rebuild. Close your games before you continue.\n\nClean now?");
            if (MessageBox.Show(this, q.ToString(), "GameCache Cleaner", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            stop = false; cleaning = true;
            bar.Style = ProgressBarStyle.Continuous; bar.Value = 0;
            SetBusy(true, "Cleaning...");
            clean.Text = "Stop";
            BackgroundWorker w = new BackgroundWorker(); w.WorkerReportsProgress = true;
            w.DoWork += delegate(object s, DoWorkEventArgs e)
            { e.Result = Engine.Clean(chosen, delegate(int a, int b) { w.ReportProgress((int)(100L * a / b)); }, delegate { return stop; }); };
            w.ProgressChanged += delegate(object s, ProgressChangedEventArgs e) { bar.Value = e.ProgressPercentage; };
            w.RunWorkerCompleted += delegate(object s, RunWorkerCompletedEventArgs e)
            {
                cleaning = false;
                SetBusy(false, null);
                foreach (Row r in rows) ShowSize(r);
                ShowTotals();
                if (closeWhenDone) { Close(); return; }
                if (e.Error != null) { MessageBox.Show(this, "Cleaning stopped early:\n\n" + e.Error.Message, "GameCache Cleaner", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                using (ResultForm f = new ResultForm((CleanResult)e.Result, Icon)) f.ShowDialog(this);
            };
            w.RunWorkerAsync();
        }
    }

    public class ResultForm : Form
    {
        readonly CleanResult r;

        public ResultForm(CleanResult result, Icon icon)
        {
            r = result;
            SuspendLayout();
            Text = "GameCache Cleaner"; if (icon != null) Icon = icon;
            AutoScaleDimensions = new SizeF(96f, 96f); AutoScaleMode = AutoScaleMode.Dpi;
            Font = Look.F(10f, FontStyle.Regular); BackColor = Color.White; ForeColor = Look.Ink;
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = MinimizeBox = false; ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent; AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;

            TableLayoutPanel p = new TableLayoutPanel();
            p.AutoSize = true; p.Padding = new Padding(26, 20, 26, 18); p.ColumnCount = 2;
            p.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize)); p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

            Wide(p, Look.Text(r.Stopped ? "Cleanup stopped" : "Cleanup completed safely", 16f, FontStyle.Bold, r.Stopped ? Look.Ink : Look.Go), 2);
            Wide(p, Look.Text(r.Skipped.Count > 0 ? "Some files were intentionally left untouched." : "Every selected file was dealt with.", 10f, FontStyle.Regular, Look.Soft), 14);
            Pair(p, "Files deleted", r.Deleted.ToString("N0"));
            Pair(p, "Files skipped", r.Skipped.Count.ToString("N0"));
            Pair(p, "Space recovered", Engine.Size(r.BytesFreed));
            Pair(p, "Cache size", Engine.Size(r.CacheBefore) + " before, " + Engine.Size(r.CacheAfter) + " after");
            if (r.DiskFreeBefore >= 0 && r.DiskFreeAfter >= 0)
                Pair(p, "Free disk space", Engine.Size(r.DiskFreeBefore) + " before, " + Engine.Size(r.DiskFreeAfter) + " after");

            if (r.Skipped.Count > 0)
            {
                Label h = Look.Text("Files left untouched", 10.5f, FontStyle.Bold, Look.Ink); h.Margin = new Padding(0, 14, 0, 2); Wide(p, h, 2);
                Why(p, SkipReason.UsedByWindows, "in use by Windows");
                Why(p, SkipReason.UsedByApp, "in use by a running program");
                Why(p, SkipReason.Protected, "need protected system access");
                Why(p, SkipReason.FailedSafetyCheck, "did not pass the safety check");
                Label n = Look.Text("These were left out on purpose to protect Windows and your programs.", 9f, FontStyle.Regular, Look.Soft); n.Margin = new Padding(0, 6, 0, 0); Wide(p, n, 0);
            }

            FlowLayoutPanel b = new FlowLayoutPanel();
            b.FlowDirection = FlowDirection.RightToLeft; b.AutoSize = true; b.Anchor = AnchorStyles.Right; b.Margin = new Padding(0, 18, 0, 0);
            Button ok = Look.Button("Done", true); ok.DialogResult = DialogResult.OK; b.Controls.Add(ok);
            if (r.Skipped.Count > 0) { Button d = Look.Button("Show skipped files", false); d.Click += delegate { ShowReport(); }; b.Controls.Add(d); }
            p.Controls.Add(b); p.SetColumnSpan(b, 2);
            AcceptButton = CancelButton = ok;
            Controls.Add(p);
            ResumeLayout(true);
        }

        static void Wide(TableLayoutPanel p, Label l, int below)
        { l.Margin = new Padding(l.Margin.Left, l.Margin.Top, 0, below); p.Controls.Add(l); p.SetColumnSpan(l, 2); }

        static void Pair(TableLayoutPanel p, string a, string b)
        {
            Label x = Look.Text(a, 10f, FontStyle.Regular, Look.Soft); x.Margin = new Padding(0, 3, 26, 3);
            Label y = Look.Text(b, 10f, FontStyle.Bold, Look.Ink); y.Margin = new Padding(0, 3, 0, 3);
            p.Controls.Add(x); p.Controls.Add(y);
        }

        void Why(TableLayoutPanel p, SkipReason s, string text)
        { int n = r.Count(s); if (n > 0) Wide(p, Look.Text("\u2022  " + n.ToString("N0") + " " + text, 10f, FontStyle.Regular, Look.Ink), 2); }

        void ShowReport()
        {
            try
            {
                StringBuilder t = new StringBuilder();
                t.AppendLine("GameCache Cleaner - files left untouched, " + DateTime.Now.ToString("g"));
                t.AppendLine();
                foreach (SkippedFile s in r.Skipped) t.AppendLine(s.Detail + "\r\n    " + s.Path);
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GameCacheCleaner");
                Directory.CreateDirectory(dir);
                string f = Path.Combine(dir, "last-skipped.txt");
                File.WriteAllText(f, t.ToString());
                Process.Start("notepad.exe", "\"" + f + "\"");
            }
            catch (Exception x) { MessageBox.Show(this, "Could not open the list:\n\n" + x.Message, "GameCache Cleaner"); }
        }
    }
}
