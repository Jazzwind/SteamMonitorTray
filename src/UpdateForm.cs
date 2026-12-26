using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace SteamMonitorTray {
    internal sealed class UpdateForm : Form {
        private static readonly string[] Modes = { "manual", "notify", "auto" };
        private static readonly string[] ModeTitles = { "手动检查", "每天检查，有新版时提醒", "每天检查并自动更新" };
        private readonly Func<string, UpdateView> read;
        private readonly Action<string, string> command;
        private readonly List<Profile> profiles;
        private readonly Dictionary<Control, string> captions = new Dictionary<Control, string>();
        private readonly Timer timer = new Timer { Interval = 1000 };
        private readonly ComboBox profile = Selector("profile"), mode = Selector("mode");
        private readonly TableLayoutPanel options = Grid(2);
        private readonly Label current = Value("current"), latest = Value("latest"), previous = Value("previous");
        private readonly HelpLabel status = new HelpLabel("") { Name = "status", AccessibleRole = AccessibleRole.StatusBar };
        private readonly HelpLabel lastCheck = new HelpLabel("") { Name = "lastCheck" };
        private readonly Button check, install, rollback;
        private readonly Font emphasis;
        private bool rendering, dispatching;

        internal UpdateForm(Settings settings, Func<string, UpdateView> read, Action<string, string> command) {
            this.read = read; this.command = command;
            profiles = settings.Profiles.ToList();
            SuspendLayout();
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 11F);
            emphasis = new Font(Font.FontFamily, 14F, FontStyle.Bold);
            DoubleBuffered = true;
            AutoScaleDimensions = new SizeF(96F, 96F); AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(710, 440);
            Color ink = SystemInformation.HighContrast ? SystemColors.WindowText : Color.FromArgb(30, 56, 86);
            BackColor = SystemColors.Window; ForeColor = SystemColors.WindowText;
            Panel scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(20, 12, 20, 4) };
            TableLayoutPanel content = Grid(1);
            scroll.Controls.Add(content); Controls.Add(scroll);
            Label heading = new Label { Text = "steam_monitor", AutoSize = true, Font = emphasis, ForeColor = ink, Margin = new Padding(0, 0, 0, 12) };
            content.Controls.Add(heading);
            options.ColumnStyles[0].SizeType = SizeType.AutoSize;
            options.ColumnStyles[1].Width = 100;
            options.RowCount = 2;
            options.RowStyles.Add(new RowStyle(SizeType.Absolute));
            options.RowStyles.Add(new RowStyle(SizeType.Absolute));
            options.Controls.Add(Caption("监测配置"), 0, 0); options.Controls.Add(profile, 1, 0);
            options.Controls.Add(Caption("更新模式"), 0, 1); options.Controls.Add(mode, 1, 1);
            content.Controls.Add(options);
            HelpLabel note = new HelpLabel("") { Margin = new Padding(0, 4, 0, 16) };
            captions.Add(note, "更新模式立即生效。只有正在监测的配置可以更新或回退。新版会先试运行 2 分钟。");
            content.Controls.Add(note);
            TableLayoutPanel versions = Grid(3);
            versions.BackColor = SystemInformation.HighContrast ? SystemColors.Control : Color.FromArgb(240, 245, 251);
            versions.Padding = new Padding(12, 10, 12, 10);
            string[] keys = { "当前版本", "最新正式版", "可回退版本" };
            Label[] values = { current, latest, previous };
            for (int i = 0; i < values.Length; i++) {
                Label caption = Caption(keys[i]); caption.Margin = new Padding(3, 0, 3, 3);
                values[i].Font = emphasis; values[i].ForeColor = ink;
                versions.Controls.Add(caption, i, 0); versions.Controls.Add(values[i], i, 1);
            }
            content.Controls.Add(versions);
            status.ForeColor = ink; status.Margin = new Padding(0, 16, 0, 4);
            lastCheck.Margin = new Padding(0, 2, 0, 8);
            if (SystemInformation.HighContrast) lastCheck.ForeColor = note.ForeColor = SystemColors.WindowText;
            content.Controls.Add(status); content.Controls.Add(lastCheck);
            FlowLayoutPanel actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true,
                WrapContents = true, Padding = new Padding(14, 8, 14, 8), BackColor = SystemColors.Control };
            check = ActionButton("check", "检查更新");
            install = ActionButton("install", "立即更新");
            rollback = ActionButton("rollback", "回退");
            Button close = ActionButton("close", "关闭");
            actions.Controls.AddRange(new Control[] { check, install, rollback, close });
            Controls.Add(actions); CancelButton = close;
            foreach (Profile item in profiles) profile.Items.Add(item.Name);
            if (profiles.Count > 0) profile.SelectedIndex = Math.Max(0, profiles.FindIndex(p => p.AutoStart));
            profile.Enabled = profiles.Count > 0;
            profile.SelectedIndexChanged += delegate { Render(); };
            // A refresh, language change or profile switch must never change the policy.
            mode.SelectionChangeCommitted += delegate {
                if (mode.SelectedIndex >= 0 && mode.Enabled) Dispatch(Modes[mode.SelectedIndex]);
            };
            L.LanguageChanged += Translate;
            Translate();
            timer.Tick += delegate { if (!profile.DroppedDown && !mode.DroppedDown) Render(); };
            Shown += delegate {
                ClientSize = new Size(LogicalToDeviceUnits(710), LogicalToDeviceUnits(440));
                Fit(); if (StartPosition == FormStartPosition.CenterScreen) CenterToScreen();
                timer.Start();
            };
            ResumeLayout(true);
        }

        private static TableLayoutPanel Grid(int columns) {
            TableLayoutPanel grid = new BufferedTable { Dock = DockStyle.Top, AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = columns, Margin = Padding.Empty };
            for (int i = 0; i < columns; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / columns));
            return grid;
        }
        private static ComboBox Selector(string name) {
            return new ComboBox { Name = name, Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(0, 4, 0, 4) };
        }
        private static Label Value(string name) {
            return new Label { Name = name, Dock = DockStyle.Top, AutoSize = true, UseMnemonic = false };
        }
        private Label Caption(string key) {
            Label label = new Label { AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 3, 16, 3), UseMnemonic = false };
            captions.Add(label, key);
            return label;
        }
        private Button ActionButton(string name, string key) {
            Button button = new Button { Name = name, AutoSize = true, MinimumSize = new Size(96, 34),
                Padding = new Padding(9, 2, 9, 2), Margin = new Padding(4), UseVisualStyleBackColor = true };
            captions.Add(button, key);
            button.Click += delegate { if (name == "close") Close(); else if (button.Enabled) Dispatch(name); };
            return button;
        }
        private void Translate() {
            SuspendLayout();
            Text = L.Text("监控引擎更新") + " · SteamMonitorTray";
            RightToLeft = L.IsRtl ? RightToLeft.Yes : RightToLeft.No; RightToLeftLayout = L.IsRtl;
            foreach (var pair in captions) pair.Key.Text = L.Text(pair.Value);
            profile.AccessibleName = L.Text("监测配置"); mode.AccessibleName = L.Text("更新模式");
            mode.Items.Clear(); foreach (string title in ModeTitles) mode.Items.Add(L.Text(title));
            SizeSelectors();
            ResumeLayout(true); Render();
        }
        private string SelectedId { get { return profile.SelectedIndex < 0 ? null : profiles[profile.SelectedIndex].Id; } }
        private void Dispatch(string action) {
            if (dispatching || rendering || IsDisposed || SelectedId == null) return;
            dispatching = true;
            try { command(SelectedId, action); }
            finally { dispatching = false; Render(); }
        }
        private static string Display(string value) { return String.IsNullOrWhiteSpace(value) ? "—" : value; }
        // The GDI labels in .NET Framework can render isolate characters as boxes.
        private static string StatusText(string text) {
            return L.IsRtl && text != null ? text.Replace('\u2068', '\u200E').Replace('\u2069', '\u200E') : text;
        }
        private void Render() {
            if (dispatching || rendering || IsDisposed) return;
            rendering = true;
            try {
                UpdateView view = SelectedId == null ? null : read(SelectedId);
                if (IsDisposed) return;
                bool available = view != null && !view.Busy;
                mode.Enabled = available;
                int index = view == null ? -1 : Array.IndexOf(Modes, view.Mode);
                if (mode.SelectedIndex != index) mode.SelectedIndex = index;
                current.Text = view == null ? "—" : Display(view.Current);
                latest.Text = view == null ? "—" : Display(view.Latest);
                previous.Text = view == null ? "—" : Display(view.Previous);
                status.Text = view == null ? L.Text("未找到监测配置") : StatusText(view.Status);
                lastCheck.Text = view == null ? "" : String.IsNullOrWhiteSpace(view.LastCheck)
                    ? L.Text("尚未检查") : StatusText(L.Text("最近检查时间为 {0}", view.LastCheck));
                check.Enabled = available && view.CanCheck;
                install.Enabled = available && view.CanInstall;
                rollback.Enabled = available && view.CanRollback;
            } finally { rendering = false; }
        }
        private void SizeSelectors() {
            // Native combo boxes can be taller than their table's preferred size.
            int row = 0;
            foreach (ComboBox box in new[] { profile, mode }) {
                box.Font = Font;
                options.RowStyles[row++].Height = box.PreferredHeight + box.Margin.Vertical;
                int width = box.Width;
                foreach (object item in box.Items) width = Math.Max(width,
                    TextRenderer.MeasureText(item.ToString(), box.Font).Width + LogicalToDeviceUnits(34));
                box.DropDownWidth = Math.Min(width, Screen.FromControl(this).WorkingArea.Width);
            }
        }
        private void Fit() {
            SizeSelectors();
            Rectangle area = Screen.FromControl(this).WorkingArea;
            MinimumSize = new Size(Math.Min(LogicalToDeviceUnits(540), area.Width), Math.Min(LogicalToDeviceUnits(350), area.Height));
            Size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
        }
        protected override void OnDpiChanged(DpiChangedEventArgs e) {
            base.OnDpiChanged(e);
            if (IsHandleCreated && !IsDisposed) BeginInvoke((Action)Fit);
        }
        protected override void Dispose(bool disposing) {
            if (disposing) { L.LanguageChanged -= Translate; timer.Dispose(); emphasis.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
