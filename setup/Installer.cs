using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace GamutSetup
{
    public sealed class SetupException : Exception
    {
        public SetupException(string message) : base(message) { }
    }

    public sealed class InstallOptions
    {
        public string Folder = Installer.DefaultFolder;
        public bool Desktop = true;
        public bool StartMenu = true;
        public bool Startup;
    }

    public static class Installer
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Gamut";
        const string ManifestName = "installed-files.txt";
        public const string AppExe = "Gamut.exe", UninstallExe = "Uninstall.exe";

        static string Folder(Environment.SpecialFolder folder) => Environment.GetFolderPath(folder);

        public static string DefaultFolder => Path.Combine(Folder(Environment.SpecialFolder.LocalApplicationData), "Programs", "Gamut");
        public static string DataFolder => Path.Combine(Folder(Environment.SpecialFolder.LocalApplicationData), "Gamut");
        public static string DesktopLink => Path.Combine(Folder(Environment.SpecialFolder.DesktopDirectory), "Gamut.lnk");
        public static string StartMenuLink => Path.Combine(Folder(Environment.SpecialFolder.Programs), "Gamut.lnk");
        public static string Version => Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion;
        public static bool HasPayload => Assembly.GetExecutingAssembly().GetManifestResourceInfo("payload.zip") != null;

        static ZipArchive OpenPayload() => new ZipArchive(Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"), ZipArchiveMode.Read);

        public static long PayloadBytes()
        {
            using (var zip = OpenPayload()) return zip.Entries.Sum(e => e.Length);
        }

        public static string InstalledFolder()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(UninstallKey))
            {
                var folder = key?.GetValue("InstallLocation") as string;
                return folder != null && File.Exists(Path.Combine(folder, ManifestName)) ? folder : null;
            }
        }

        public static string InstalledVersion()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(UninstallKey)) return key?.GetValue("DisplayVersion") as string;
        }

        public static InstallOptions Suggested()
        {
            var existing = InstalledFolder();
            var options = new InstallOptions();
            using (var run = Registry.CurrentUser.OpenSubKey(RunKey)) options.Startup = run?.GetValue("Gamut") != null;
            if (existing == null) return options;
            options.Folder = existing;
            options.Desktop = File.Exists(DesktopLink);
            options.StartMenu = File.Exists(StartMenuLink);
            return options;
        }

        public static string CleanFolder(string typed)
        {
            string folder;
            try
            {
                if (string.IsNullOrWhiteSpace(typed) || !Path.IsPathRooted(typed.Trim())) throw new ArgumentException();
                folder = Path.GetFullPath(Environment.ExpandEnvironmentVariables(typed.Trim())).TrimEnd('\\');
            }
            catch (Exception error) when (error is ArgumentException || error is NotSupportedException || error is PathTooLongException)
            {
                throw new SetupException("That is not a full folder path. It should look like C:\\Games\\Gamut.");
            }
            var root = Path.GetPathRoot(folder);
            if (folder.StartsWith(@"\\") || !Directory.Exists(root)) throw new SetupException("Choose a folder on a drive in this PC.");
            var ours = File.Exists(Path.Combine(folder, ManifestName));
            var taken = folder.Length <= 3 || (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any());
            if (!ours && taken) folder = Path.Combine(folder.Length <= 3 ? root : folder, "Gamut");
            if (string.Equals(folder, DataFolder, StringComparison.OrdinalIgnoreCase)) throw new SetupException("That folder holds your configs. Choose a different one.");
            if (!File.Exists(Path.Combine(folder, ManifestName)) && Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
                throw new SetupException("That folder already has other files in it. Choose an empty one.");
            return folder;
        }

        static string Inside(string folder, string relative)
        {
            var full = Path.GetFullPath(Path.Combine(folder, relative));
            if (!full.StartsWith(folder.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) throw new SetupException("The setup file is damaged. Download it again.");
            return full;
        }

        static List<string> ReadManifest(string folder)
        {
            var path = Path.Combine(folder, ManifestName);
            return File.Exists(path) ? File.ReadAllLines(path).Where(l => l.Length > 0).ToList() : new List<string>();
        }

        static bool IsRunning()
        {
            if (!Mutex.TryOpenExisting("Gamut.SingleInstance", out var mutex)) return false;
            mutex.Dispose();
            return true;
        }

        public static void CloseApp()
        {
            if (!IsRunning()) return;
            if (EventWaitHandle.TryOpenExisting("Gamut.Quit", out var quit))
                using (quit)
                {
                    quit.Set();
                    var clock = Stopwatch.StartNew();
                    while (IsRunning() && clock.ElapsedMilliseconds < 12000) Thread.Sleep(100);
                }
            if (IsRunning()) throw new SetupException("Gamut is still open. Right-click its tray icon, choose Quit, then try again.");
            Thread.Sleep(300);
        }

        public static void Install(InstallOptions options, Action<double, string> report)
        {
            var folder = CleanFolder(options.Folder);
            var existing = InstalledFolder();
            if (existing != null && !string.Equals(existing, folder, StringComparison.OrdinalIgnoreCase))
                throw new SetupException($"Gamut is already installed in {existing}. Uninstall it first to move it.");
            report(0.02, "Closing Gamut");
            CloseApp();

            var backup = folder + ".backup";
            var staging = folder + ".new";
            var moved = new List<string>();
            var added = new List<string>();
            var previous = ReadManifest(folder);
            var existed = Directory.Exists(folder);
            try
            {
                Discard(staging);
                Discard(backup);
                var files = Extract(staging, (share) => report(0.05 + share * 0.75, "Copying files"));
                report(0.82, "Putting files in place");
                Directory.CreateDirectory(folder);
                foreach (var file in previous.Concat(files).Concat(new[] { ManifestName }).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    var current = Inside(folder, file);
                    if (!File.Exists(current)) continue;
                    Move(current, Inside(backup, file));
                    moved.Add(file);
                }
                foreach (var file in files)
                {
                    Move(Inside(staging, file), Inside(folder, file));
                    added.Add(file);
                }
                added.Add(ManifestName);
                File.WriteAllLines(Path.Combine(folder, ManifestName), files);
                report(0.92, "Adding shortcuts");
                Register(folder, options, files);
            }
            catch (Exception error)
            {
                foreach (var file in added) TryDelete(Path.Combine(folder, file));
                foreach (var file in moved) try { Move(Path.Combine(backup, file), Path.Combine(folder, file)); } catch (IOException) { }
                Discard(staging);
                RemoveEmptyFolders(backup);
                if (!existed) RemoveEmptyFolders(folder);
                throw Explain(error);
            }
            Discard(staging);
            Discard(backup);
            RemoveEmptyFolders(folder);
            report(1, "Done");
        }

        static Exception Explain(Exception error)
        {
            if (error is SetupException) return error;
            if (error is UnauthorizedAccessException) return new SetupException("Windows did not allow writing to that folder. Choose one inside your own user folder.");
            if (error is IOException && (error.HResult & 0xFFFF) == 112) return new SetupException("There is not enough free space on that drive. Gamut needs about 250 MB while it installs.");
            if (error is IOException) return new SetupException("A file is in use, so nothing was changed. Close Gamut and try again.");
            if (error is InvalidDataException) return new SetupException("The setup file is damaged. Download it again.");
            return new SetupException("Setup could not finish, so nothing was changed. " + error.Message);
        }

        static List<string> Extract(string staging, Action<double> report)
        {
            var files = new List<string>();
            var buffer = new byte[256 * 1024];
            using (var zip = OpenPayload())
            {
                double total = Math.Max(1, zip.Entries.Sum(e => e.Length));
                long done = 0;
                foreach (var entry in zip.Entries.Where(e => e.Name.Length > 0))
                {
                    var relative = entry.FullName.Replace('/', '\\');
                    var target = Inside(staging, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    using (var input = entry.Open())
                    using (var output = File.Create(target))
                    {
                        int count;
                        while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            output.Write(buffer, 0, count);
                            done += count;
                            report(done / total);
                        }
                    }
                    if (new FileInfo(target).Length != entry.Length) throw new InvalidDataException();
                    files.Add(relative);
                }
            }
            return files;
        }

        static void Move(string from, string to)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            File.Move(from, to);
        }

        static void Discard(string folder)
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }

        static void TryDelete(string file)
        {
            try { File.Delete(file); }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException) { }
        }

        static void RemoveEmptyFolders(string folder)
        {
            if (!Directory.Exists(folder)) return;
            foreach (var child in Directory.GetDirectories(folder)) RemoveEmptyFolders(child);
            if (!Directory.EnumerateFileSystemEntries(folder).Any()) try { Directory.Delete(folder); } catch (IOException) { }
        }

        static void Register(string folder, InstallOptions options, List<string> files)
        {
            var exe = Path.Combine(folder, AppExe);
            SetLink(DesktopLink, options.Desktop, exe, folder);
            SetLink(StartMenuLink, options.StartMenu, exe, folder);

            using (var run = Registry.CurrentUser.CreateSubKey(RunKey))
            using (var approved = Registry.CurrentUser.CreateSubKey(ApprovedKey))
            {
                if (options.Startup)
                {
                    run.SetValue("Gamut", $"\"{exe}\" --tray");
                    approved.DeleteValue("Gamut", false);
                }
                else run.DeleteValue("Gamut", false);
            }

            var uninstaller = Path.Combine(folder, UninstallExe);
            using (var key = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                key.SetValue("DisplayName", "Gamut");
                key.SetValue("DisplayVersion", Version);
                key.SetValue("Publisher", "Gamut");
                key.SetValue("DisplayIcon", exe);
                key.SetValue("InstallLocation", folder);
                key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
                key.SetValue("UninstallString", $"\"{uninstaller}\"");
                key.SetValue("QuietUninstallString", $"\"{uninstaller}\" --silent");
                key.SetValue("EstimatedSize", (int)(files.Sum(f => new FileInfo(Path.Combine(folder, f)).Length) / 1024), RegistryValueKind.DWord);
                key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            }
        }

        static void SetLink(string path, bool wanted, string exe, string folder)
        {
            if (!wanted) { RemoveLink(path, folder); return; }
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var link = (IShellLinkW)new ShellLink();
            link.SetPath(exe);
            link.SetWorkingDirectory(folder);
            link.SetIconLocation(exe, 0);
            link.SetDescription("Color, resolution and optimizer for your games");
            ((IPersistFile)link).Save(path, true);
        }

        static void RemoveLink(string path, string folder)
        {
            if (!File.Exists(path)) return;
            var link = (IShellLinkW)new ShellLink();
            ((IPersistFile)link).Load(path, 0);
            var target = new StringBuilder(1024);
            link.GetPath(target, target.Capacity, IntPtr.Zero, 0);
            if (string.Equals(target.ToString(), Path.Combine(folder, AppExe), StringComparison.OrdinalIgnoreCase)) TryDelete(path);
        }

        public static void Uninstall(string folder, bool removeData, Action<double, string> report)
        {
            var files = ReadManifest(folder);
            if (files.Count == 0) throw new SetupException("Gamut is not installed in this folder.");
            report(0.05, "Closing Gamut");
            CloseApp();
            RemoveLink(DesktopLink, folder);
            RemoveLink(StartMenuLink, folder);
            var left = 0;
            for (var i = 0; i < files.Count; i++)
            {
                var file = Inside(folder, files[i]);
                for (var attempt = 0; attempt < 10 && File.Exists(file); attempt++)
                {
                    TryDelete(file);
                    if (File.Exists(file)) Thread.Sleep(150);
                }
                if (File.Exists(file)) left++;
                report(0.1 + 0.75 * (i + 1) / files.Count, "Removing files");
            }
            if (left > 0) throw new SetupException("Some files are in use. Close Gamut and try again.");
            File.Delete(Path.Combine(folder, ManifestName));
            RemoveEmptyFolders(folder);
            using (var run = Registry.CurrentUser.CreateSubKey(RunKey))
            using (var approved = Registry.CurrentUser.CreateSubKey(ApprovedKey))
                if (run.GetValue("Gamut") is string command && command.IndexOf(folder + "\\", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    run.DeleteValue("Gamut", false);
                    approved.DeleteValue("Gamut", false);
                }
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);
            if (removeData)
            {
                report(0.92, "Removing your configs");
                try { Discard(DataFolder); }
                catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
                {
                    throw new SetupException("Gamut is gone, but some config files were in use. You can delete %LOCALAPPDATA%\\Gamut yourself.");
                }
            }
            report(1, "Done");
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int length, IntPtr data, uint flags);
            void GetIDList(out IntPtr list);
            void SetIDList(IntPtr list);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int length);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder folder, int length);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string folder);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder arguments, int length);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string arguments);
            void GetHotkey(out short hotkey);
            void SetHotkey(short hotkey);
            void GetShowCmd(out int command);
            void SetShowCmd(int command);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder path, int length, out int index);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string path, int index);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string path, uint reserved);
            void Resolve(IntPtr window, uint flags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
        }
    }
}
