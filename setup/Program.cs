using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace GamutSetup
{
    static class Program
    {
        const uint OnlySystemFolder = 0x800;

        [DllImport("kernel32.dll")] static extern bool SetDefaultDllDirectories(uint folders);

        [STAThread]
        static int Main(string[] args)
        {
            SetDefaultDllDirectories(OnlySystemFolder);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var silent = args.Contains("--silent");
            string Value(string name)
            {
                var index = Array.IndexOf(args, name);
                if (index < 0) return null;
                if (index + 1 >= args.Length) throw new SetupException($"{name} needs a value after it.");
                return args[index + 1];
            }
            try
            {
                if (!Installer.HasPayload) return Uninstall(args, silent, Value("--from"));
                if (silent)
                {
                    var options = Installer.Suggested();
                    options.Folder = Value("--dir") ?? options.Folder;
                    if (args.Contains("--no-desktop")) options.Desktop = false;
                    if (args.Contains("--no-start-menu")) options.StartMenu = false;
                    if (args.Contains("--startup")) options.Startup = true;
                    Installer.Install(options, (share, text) => { });
                    return 0;
                }
                return Show(new SetupWindow(null, args.Contains("--update"), args.Contains("--tray")));
            }
            catch (SetupException error)
            {
                if (silent) Console.Error.WriteLine(error.Message);
                else MessageBox.Show(error.Message, "Gamut Setup", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return 1;
            }
        }

        static int Uninstall(string[] args, bool silent, string from)
        {
            var self = Assembly.GetExecutingAssembly().Location;
            if (from == null)
            {
                foreach (var old in Directory.GetFiles(Path.GetTempPath(), "Gamut-uninstall-*.exe"))
                    try { File.Delete(old); } catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { }
                var copy = Path.Combine(Path.GetTempPath(), "Gamut-uninstall-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe");
                File.Copy(self, copy);
                var passed = string.Join(" ", args.Where(a => a == "--silent" || a == "--delete-configs"));
                using (var process = Process.Start(new ProcessStartInfo(copy, $"--from \"{Path.GetDirectoryName(self)}\" {passed}") { UseShellExecute = false, WorkingDirectory = Path.GetTempPath() }))
                    return 0;
            }
            if (!silent) return Show(new SetupWindow(from, false, false));
            System.Threading.Thread.Sleep(400);
            Installer.Uninstall(from, args.Contains("--delete-configs"), (share, text) => { });
            return 0;
        }

        static int Show(SetupWindow window)
        {
            using (window)
            {
                Application.Run(window);
                return window.Result;
            }
        }
    }
}
