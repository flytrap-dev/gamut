using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GamutSetup
{
    public sealed class SetupWindow : Form
    {
        const int LogicalWidth = 560, LogicalHeight = 470, Side = 32;

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, uint attribute, ref int value, uint size);
        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wide, IntPtr extra);

        readonly bool updating, updateNow, openInTray;
        readonly Version current, offered;
        string removeFrom;
        readonly CloseButton close = new CloseButton();
        readonly Panel page = new Panel();
        InstallOptions options;
        bool busy, finished;
        string installed;

        public bool ShowFocus { get; private set; }

        public SetupWindow(string removeFrom, bool updateNow, bool openInTray)
        {
            this.removeFrom = removeFrom;
            this.openInTray = openInTray;
            var removing = removeFrom != null;
            if (!removing) options = Installer.Suggested();
            updating = !removing && Installer.InstalledFolder() != null;
            this.updateNow = updateNow && updating;
            Version.TryParse(Installer.InstalledVersion(), out current);
            Version.TryParse(Installer.Version, out offered);

            AutoScaleMode = AutoScaleMode.None;
            using (var graphics = Graphics.FromHwnd(IntPtr.Zero)) Style.Scale = graphics.DpiX / 96f;
            Text = removing ? "Uninstall Gamut" : "Gamut Setup";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = page.BackColor = Style.Back;
            ClientSize = new Size(Style.Px(LogicalWidth), Style.Px(LogicalHeight));
            DoubleBuffered = true;
            close.SetBounds(ClientSize.Width - Style.Px(48), Style.Px(6), Style.Px(42), Style.Px(32));
            close.Click += (s, e) => Close();
            page.SetBounds(0, Style.Px(44), ClientSize.Width, ClientSize.Height - Style.Px(44));
            page.MouseDown += Drag;
            Controls.Add(page);
            Controls.Add(close);
            if (removing) ShowRemove(); else if (this.updateNow) Shown += (s, e) => Update(); else ShowStart();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                parameters.Style |= 0x20000 | 0x80000;
                parameters.ClassStyle |= 0x20000;
                return parameters;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            var round = 2;
            DwmSetWindowAttribute(Handle, 33, ref round, 4);
            var border = 0x00333333;
            DwmSetWindowAttribute(Handle, 34, ref border, 4);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Style.Mark(e.Graphics, Style.Px(16), Style.Px(12), Style.Px(20));
            using (var font = Style.Text(14, true)) TextRenderer.DrawText(e.Graphics, Text, font, new Point(Style.Px(43), Style.Px(12)), Style.Ink);
        }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Drag(this, e); }

        void Drag(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            ReleaseCapture();
            SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero);
        }

        protected override bool ProcessDialogKey(Keys key)
        {
            if (key == Keys.Escape && !busy) { Close(); return true; }
            if ((key & Keys.KeyCode) == Keys.Tab && !ShowFocus) { ShowFocus = true; Invalidate(true); }
            return base.ProcessDialogKey(key);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
            base.OnFormClosing(e);
        }

        void Clear()
        {
            page.SuspendLayout();
            while (page.Controls.Count > 0) page.Controls[0].Dispose();
            page.ResumeLayout();
            AcceptButton = null;
        }

        int InnerWidth => LogicalWidth - Side * 2;

        T Place<T>(T control, int x, int y, int width, int height) where T : Control
        {
            control.SetBounds(Style.Px(x), Style.Px(y), Style.Px(width), Style.Px(height));
            page.Controls.Add(control);
            return control;
        }

        Label Write(string text, int y, int height, float size, Color color, bool title = false, int x = Side, int width = 0)
        {
            var label = new Label { Text = text, Font = title ? Style.Title(size) : Style.Text(size), ForeColor = color, BackColor = Color.Transparent, UseMnemonic = false, AutoEllipsis = true, UseCompatibleTextRendering = false, Padding = Padding.Empty, Margin = Padding.Empty };
            label.MouseDown += Drag;
            return Place(label, title ? x - 7 : x - 3, y, width == 0 ? InnerWidth + 6 : width, height);
        }

        FlatButton Button(string text, bool primary, int x, int width, Action run)
        {
            var button = Place(new FlatButton(text, primary), x, LogicalHeight - 44 - 24 - 38, width, 38);
            button.Click += (s, e) => run();
            if (primary) { AcceptButton = button; ActiveControl = button; }
            return button;
        }

        void ShowStart(string problem = null)
        {
            if (updating) ShowMaintenance(problem, problem != null); else ShowOptions(problem);
        }

        void ShowMaintenance(string note = null, bool bad = false)
        {
            Clear();
            Write("Gamut is already installed", 14, 44, 30, Style.Ink, true);
            Write(note ?? $"You have version {current}. What would you like to do?", 60, 40, 14, bad ? Color.FromArgb(255, 143, 143) : Style.Soft);
            var newer = offered > current;
            var update = newer ? Choice($"Update to {offered}", "Keeps your configs and shortcuts", 112, Update)
                : Choice("Check for updates", "Looks on GitHub for a newer version", 112, UpdateOnline);
            if (offered < current) Choice($"Go back to {offered}", "This setup file is older than the version you have", 184, () => ShowOptions());
            else Choice("Repair", newer ? $"Puts every file back, using version {offered}" : "Puts every file back and lets you change shortcuts", 184, () => ShowOptions());
            Choice("Uninstall", "Removes Gamut and puts your display back to normal", 256, () => { removeFrom = Installer.InstalledFolder(); ShowRemove(); });
            Write(Installer.InstalledFolder() ?? "", LogicalHeight - 44 - 24 - 30, 22, 12.5f, Style.Quiet, width: 350);
            Button("Close", false, Side + InnerWidth - 110, 110, Close);
            ActiveControl = update;
        }

        ChoiceRow Choice(string text, string detail, int y, Action run)
        {
            var row = Place(new ChoiceRow(text, detail), Side, y, InnerWidth, 64);
            row.Click += (s, e) => run();
            return row;
        }

        new void Update() => Install("Updating Gamut", ShowStart);

        void UpdateOnline()
        {
            Release latest = null;
            string setup = null;
            _ = Work("Checking for updates", report =>
            {
                latest = Online.Latest();
                if (latest != null && latest.Version > current) setup = Online.Download(latest, report);
            }, () =>
            {
                if (setup == null) { ShowMaintenance($"Version {current} is the newest one."); return; }
                using (Process.Start(new ProcessStartInfo(setup, "--update") { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() })) { }
                Close();
            }, ShowStart);
        }

        void Install(string title, Action<string> failed) => _ = Work(title, report =>
        {
            installed = Installer.CleanFolder(options.Folder);
            Installer.Install(options, report);
        }, () => { if (updateNow) OpenApp(); else ShowInstalled(); }, failed);

        void OpenApp()
        {
            try
            {
                using (Process.Start(new ProcessStartInfo(Path.Combine(installed, Installer.AppExe), openInTray ? "--tray" : "") { UseShellExecute = true, WorkingDirectory = installed })) { }
                Close();
            }
            catch (System.ComponentModel.Win32Exception error) { MessageBox.Show(this, error.Message, "Gamut"); }
        }

        void ShowOptions(string problem = null)
        {
            Clear();
            var goingBack = updating && offered < current;
            Write(goingBack ? $"Go back to {offered}" : updating ? "Repair Gamut" : "Install Gamut", 14, 44, 30, Style.Ink, true);
            var about = updating ? $"Puts back every file of version {offered}. Your configs stay as they are."
                : $"Version {Installer.Version}. Installs just for you, with no administrator password.";
            Write(problem ?? about, 60, problem == null ? 22 : 40, 14, problem == null ? Style.Soft : Color.FromArgb(255, 143, 143));

            Write("Folder", 106, 20, 12.5f, Style.Quiet);
            var frame = Place(new Panel { BackColor = Style.Back }, Side, 128, InnerWidth - 104, 36);
            var input = new TextBox { Text = options.Folder, BorderStyle = BorderStyle.None, BackColor = Style.Back, ForeColor = Style.Ink, Font = Style.Text(14), AccessibleName = "Folder", ReadOnly = updating };
            input.SetBounds(Style.Px(11), (frame.Height - input.PreferredHeight) / 2, frame.Width - Style.Px(22), input.PreferredHeight);
            frame.Controls.Add(input);
            frame.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var pen = new Pen(input.Focused ? Style.Focus : Style.Edge, (input.Focused ? 2 : 1) * Style.Scale))
                using (var shape = Style.Round(new RectangleF(1, 1, frame.Width - 3, frame.Height - 3), Style.Px(5))) e.Graphics.DrawPath(pen, shape);
            };
            input.GotFocus += (s, e) => frame.Invalidate();
            input.LostFocus += (s, e) => frame.Invalidate();
            input.TextChanged += (s, e) => options.Folder = input.Text;
            var browse = Place(new FlatButton("Browse", false) { Enabled = !updating }, Side + InnerWidth - 94, 128, 94, 36);
            browse.Click += (s, e) =>
            {
                using (var dialog = new FolderBrowserDialog { Description = "Choose where to install Gamut. A Gamut folder is made inside it.", SelectedPath = Path.GetDirectoryName(options.Folder) ?? "" })
                    if (dialog.ShowDialog(this) == DialogResult.OK) input.Text = Path.Combine(dialog.SelectedPath, "Gamut");
            };

            var desktop = Place(new SwitchRow("Desktop shortcut", "An icon on your desktop", options.Desktop), Side - 10, 180, InnerWidth + 20, 48);
            var menu = Place(new SwitchRow("Start menu shortcut", "Find it by searching for Gamut", options.StartMenu), Side - 10, 230, InnerWidth + 20, 48);
            var startup = Place(new SwitchRow("Start with Windows", "Puts your config on at sign-in and waits in the tray", options.Startup), Side - 10, 280, InnerWidth + 20, 48);
            desktop.CheckedChanged += (s, e) => options.Desktop = desktop.Checked;
            menu.CheckedChanged += (s, e) => options.StartMenu = menu.Checked;
            startup.CheckedChanged += (s, e) => options.Startup = startup.Checked;

            Write($"Needs {Installer.PayloadBytes() / 1048576} MB", LogicalHeight - 44 - 24 - 30, 22, 12.5f, Style.Quiet, width: 200);
            if (updating) Button("Back", false, Side + InnerWidth - 250, 110, () => ShowMaintenance());
            Button(goingBack ? "Go back" : updating ? "Repair" : "Install", true, Side + InnerWidth - 130, 130, () => Install(updating && !goingBack ? "Repairing Gamut" : "Installing Gamut", ShowOptions));
        }

        async Task Work(string title, Action<Action<double, string>> job, Action done, Action<string> failed)
        {
            Clear();
            busy = true;
            close.Enabled = false;
            Write(title, 130, 44, 30, Style.Ink, true);
            var status = Write("Getting ready", 178, 22, 14, Style.Soft);
            var line = Place(new ProgressLine(), Side, 222, InnerWidth, 6);
            var started = Stopwatch.StartNew();
            string problem = null;
            try
            {
                await Task.Run(() => job((share, text) => BeginInvoke((Action)(() =>
                {
                    if (line.IsDisposed) return;
                    line.Set(share);
                    if (status.Text != text) status.Text = text;
                }))));
                var rest = 700 - (int)started.ElapsedMilliseconds;
                await Task.Delay(Math.Max(250, rest));
            }
            catch (SetupException error) { problem = error.Message; }
            catch (Exception error) { problem = "Something went wrong: " + error.Message; }
            busy = false;
            close.Enabled = true;
            if (problem != null) { failed(problem); return; }
            finished = true;
            done();
        }

        void ShowInstalled()
        {
            Clear();
            Write(updating && offered == current ? "Gamut is repaired" : updating && offered > current ? "Gamut is up to date" : "Gamut is installed", 130, 44, 30, Style.Ink, true);
            Write(options.Startup ? "It will start with Windows and wait in the tray." : "You can turn on Start with Windows later in Settings.", 178, 22, 14, Style.Soft);
            Write(installed, 204, 22, 12.5f, Style.Quiet);
            Button("Close", false, Side + InnerWidth - 270, 110, Close);
            Button("Open Gamut", true, Side + InnerWidth - 150, 150, OpenApp);
        }

        void ShowRemove(string problem = null)
        {
            Clear();
            Write("Uninstall Gamut", 14, 44, 30, Style.Ink, true);
            Write(problem ?? "Your display goes back to normal, and Gamut and its shortcuts are removed.", 60, 40, 14, problem == null ? Style.Soft : Color.FromArgb(255, 143, 143));
            var data = Place(new SwitchRow("Delete my configs too", "Leave this off if you might install Gamut again", false), Side - 10, 118, InnerWidth + 20, 48);
            Write("Windows and NVIDIA settings you changed in Optimizer stay as they are. To undo them, cancel and switch them back in Gamut first.", 186, 44, 13, Style.Quiet);
            Button("Cancel", false, Side + InnerWidth - 250, 110, Close);
            Button("Uninstall", true, Side + InnerWidth - 130, 130, () =>
            {
                var removeData = data.Checked;
                _ = Work("Removing Gamut", report => Installer.Uninstall(removeFrom, removeData, report), ShowRemoved, ShowRemove);
            });
        }

        void ShowRemoved()
        {
            Clear();
            Write("Gamut is gone", 130, 44, 30, Style.Ink, true);
            Write(Directory.Exists(Installer.DataFolder) ? "Your configs are still saved in case you come back." : "Nothing of it is left on this PC.", 178, 22, 14, Style.Soft);
            Button("Close", true, Side + InnerWidth - 110, 110, Close);
        }

        public int Result => finished ? 0 : 1;
    }
}
