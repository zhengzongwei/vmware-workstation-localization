using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace VmwareLocalization.Installer
{
    internal sealed class PatchException : Exception
    {
        public PatchException(string message) : base(message) { }
        public PatchException(string message, Exception inner) : base(message, inner) { }
    }

    internal sealed class InstallInfo
    {
        public bool Found;
        public string Error;
        public string InstallPath;
        public string ExePath;
        public string FileVersion;
        public string Version;
        public string Build;
    }

    internal sealed class PatchOptions
    {
        public string Locale = "zh_CN";
        public string Release = "26H2";
        public string InstallPath { get; set; }
        public string PreferencesPath { get; set; }
        public string BackupRoot { get; set; }
        public string CacheRoot { get; set; }
        public string LogPath { get; set; }
        public bool SkipProcessCheck;
        public bool ForceRestore { get; set; }
    }

    internal sealed class PatchOutcome
    {
        public string Action;
        public string Headline;
        public string Message;
        public string InstallPath;
        public string BackupDir;
        public int FilesWritten;
    }

    internal sealed class PatchProgress
    {
        public string Message;
        public int Percent;
    }

    /// <summary>
    /// Native .NET Framework patch engine. It performs the same pinned-resource
    /// installation and rollback contract as the PowerShell scripts, without
    /// requiring PowerShell at runtime.
    /// </summary>
    internal sealed class PatchEngine
    {
        private static readonly Regex VmsgLine = new Regex("^([^=]+?)\\s*=\\s*\"(.*)\"\\s*$");
        private static readonly Regex VersionLine = new Regex(@"(?<version>\d+\.\d+\.\d+)\s+build-(?<build>\d+)");
        private static readonly Regex LocaleLine = new Regex(@"^\s*pref\.locale\s*=");
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        private const string TrayPatchResourceName = "Payload.tray-patch.json";
        private const string TrayOriginalBackupName = "vmware-tray.original.exe";

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr BeginUpdateResourceW(string fileName, bool deleteExistingResources);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool UpdateResourceW(
            IntPtr updateHandle,
            IntPtr resourceType,
            IntPtr resourceName,
            ushort language,
            byte[] data,
            uint dataSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool EndUpdateResourceW(IntPtr updateHandle, bool discard);

        private readonly PatchOptions options;
        private readonly Action<PatchProgress> progress;
        private readonly JavaScriptSerializer serializer = new JavaScriptSerializer();

        public PatchEngine(PatchOptions options, Action<PatchProgress> progress)
        {
            this.options = options ?? new PatchOptions();
            this.progress = progress;
        }

        public static string DefaultBackupRoot()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"vmware-workstation-localization\backups");
        }

        public static string DefaultLogPath()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"vmware-workstation-localization\logs\patcher.log");
        }

        private string GetBackupRoot()
        {
            return string.IsNullOrEmpty(options.BackupRoot) ? DefaultBackupRoot() : options.BackupRoot;
        }

        private string GetLogPath()
        {
            return string.IsNullOrEmpty(options.LogPath) ? DefaultLogPath() : options.LogPath;
        }

        private string GetPreferencesPath()
        {
            if (!string.IsNullOrEmpty(options.PreferencesPath)) return options.PreferencesPath;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"VMware\preferences.ini");
        }

        private void Log(string message)
        {
            try
            {
                string logPath = GetLogPath();
                string parent = Path.GetDirectoryName(logPath);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                File.AppendAllText(logPath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + message + Environment.NewLine, Utf8NoBom);
            }
            catch
            {
                // Diagnostics must never break installation.
            }
        }

        private void Report(string message, int percent)
        {
            int safe = Math.Max(0, Math.Min(100, percent));
            Log(message + " [" + safe.ToString() + "%]");
            if (progress != null)
            {
                progress(new PatchProgress { Message = message, Percent = safe });
            }
        }

        public static InstallInfo DetectInstallation(string forcedPath)
        {
            try
            {
                string path = forcedPath;
                if (string.IsNullOrEmpty(path))
                {
                    object value = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\VMware, Inc.\VMware Workstation", "InstallPath", null);
                    if (value == null)
                    {
                        value = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\VMware, Inc.\VMware Workstation", "InstallPath", null);
                    }
                    path = value as string;
                }
                if (string.IsNullOrEmpty(path))
                {
                    return new InstallInfo { Found = false, Error = "未在注册表中找到 VMware Workstation 的安装位置。" };
                }
                path = Path.GetFullPath(path.TrimEnd('\\', '/'));
                string exe = Path.Combine(path, "vmware.exe");
                if (!File.Exists(exe))
                {
                    return new InstallInfo { Found = false, Error = "安装目录中没有找到 vmware.exe：" + path };
                }
                string fileVersion = FileVersionInfo.GetVersionInfo(exe).FileVersion ?? "";
                Match match = VersionLine.Match(fileVersion);
                if (!match.Success)
                {
                    return new InstallInfo
                    {
                        Found = true,
                        InstallPath = path,
                        ExePath = exe,
                        FileVersion = fileVersion,
                        Version = "",
                        Build = "",
                        Error = "无法识别已安装的 VMware Workstation 版本。"
                    };
                }
                return new InstallInfo
                {
                    Found = true,
                    InstallPath = path,
                    ExePath = exe,
                    FileVersion = fileVersion,
                    Version = match.Groups["version"].Value,
                    Build = match.Groups["build"].Value
                };
            }
            catch (Exception ex)
            {
                return new InstallInfo { Found = false, Error = "检测 VMware Workstation 失败：" + ex.Message };
            }
        }

        private static byte[] ReadResource(string name)
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (stream == null) throw new PatchException("补丁内部资源缺失：" + name);
                using (MemoryStream memory = new MemoryStream())
                {
                    stream.CopyTo(memory);
                    return memory.ToArray();
                }
            }
        }

        private static string ResourceName(string locale, string release, string fileName)
        {
            return "Payload.catalogs." + locale + "." + release + "." + fileName.Replace('/', '.');
        }

        private static Dictionary<string, object> Deserialize(byte[] data)
        {
            string text = Encoding.UTF8.GetString(data).TrimStart('\ufeff');
            object parsed = new JavaScriptSerializer().DeserializeObject(text);
            Dictionary<string, object> dictionary = parsed as Dictionary<string, object>;
            if (dictionary == null) throw new PatchException("清单格式不受支持。");
            return dictionary;
        }

        private static Dictionary<string, object> ObjectValue(Dictionary<string, object> source, string key)
        {
            Dictionary<string, object> value = source[key] as Dictionary<string, object>;
            if (value == null) throw new PatchException("清单字段缺失或无效：" + key);
            return value;
        }

        private static object[] ArrayValue(Dictionary<string, object> source, string key)
        {
            object[] value = source[key] as object[];
            if (value == null) throw new PatchException("清单字段缺失或无效：" + key);
            return value;
        }

        private static string StringValue(Dictionary<string, object> source, string key)
        {
            object value = source[key];
            if (value == null) throw new PatchException("清单字段缺失：" + key);
            return Convert.ToString(value);
        }

        private static string Sha256Hex(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(data);
                StringBuilder builder = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) builder.Append(hash[i].ToString("x2"));
                return builder.ToString();
            }
        }

        private static string Sha256File(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream stream = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(stream);
                StringBuilder builder = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) builder.Append(hash[i].ToString("x2"));
                return builder.ToString();
            }
        }

        private static void AssertHash(string actual, string expected, string label)
        {
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            {
                throw new PatchException(label + " 的 SHA-256 校验失败。");
            }
        }

        private void AssertVersion(InstallInfo info)
        {
            Dictionary<string, object> manifest = Deserialize(ReadResource(ResourceName(options.Locale, options.Release, "manifest.json")));
            Dictionary<string, object> target = ObjectValue(manifest, "target");
            string wantedVersion = StringValue(target, "version");
            string wantedBuild = StringValue(target, "build");
            if (!info.Found) throw new PatchException(info.Error);
            if (info.Version != wantedVersion || info.Build != wantedBuild)
            {
                string actual = string.IsNullOrEmpty(info.FileVersion) ? "未知版本" : info.FileVersion;
                throw new PatchException("当前 Workstation 版本为 " + actual + "，此补丁仅适用于 " + wantedVersion + " build-" + wantedBuild + "。");
            }
        }

        private InstallInfo ValidateInstall()
        {
            Report("正在检查 VMware Workstation 安装...", 2);
            InstallInfo info = DetectInstallation(options.InstallPath);
            AssertVersion(info);
            return info;
        }

        private static List<Process> FindProcesses(Predicate<string> match)
        {
            List<Process> found = new List<Process>();
            foreach (Process process in Process.GetProcesses())
            {
                bool keep = false;
                try { keep = match(process.ProcessName); } catch { }
                if (keep) found.Add(process);
                else process.Dispose();
            }
            return found;
        }

        private static void DisposeProcesses(List<Process> processes)
        {
            foreach (Process process in processes)
            {
                try { process.Dispose(); } catch { }
            }
        }

        private static bool AnyAlive(List<Process> processes)
        {
            foreach (Process process in processes)
            {
                try
                {
                    process.Refresh();
                    if (!process.HasExited) return true;
                }
                catch
                {
                }
            }
            return false;
        }

        private static void WaitForExit(List<Process> processes, int milliseconds)
        {
            Stopwatch watch = Stopwatch.StartNew();
            while (AnyAlive(processes) && watch.ElapsedMilliseconds < milliseconds)
            {
                System.Threading.Thread.Sleep(100);
            }
        }

        /// <summary>
        /// Patch-pack behavior: stop idle Workstation/tray automatically. Never
        /// terminate a running VM. Only vmware-tray is force-closed because it has
        /// no document state and usually cannot be asked to close through a window.
        /// </summary>
        private void PrepareWorkstationProcesses()
        {
            if (options.SkipProcessCheck) return;
            Report("正在检查 VMware 进程...", 4);

            List<Process> vms = FindProcesses(delegate(string name)
            {
                string lower = name.ToLowerInvariant();
                return lower.StartsWith("vmware-vmx") || lower == "vmware-kvm";
            });
            if (vms.Count > 0)
            {
                DisposeProcesses(vms);
                throw new PatchException("检测到虚拟机仍在运行。请先关闭或挂起正在运行的虚拟机，然后重试。为避免丢失工作，本补丁不会自动关闭正在运行的虚拟机。");
            }

            List<Process> main = FindProcesses(delegate(string name) { return name.Equals("vmware", StringComparison.OrdinalIgnoreCase); });
            try
            {
                if (main.Count > 0)
                {
                    Report("检测到 Workstation 正在运行，正在安全关闭...", 5);
                    foreach (Process process in main)
                    {
                        try { process.CloseMainWindow(); } catch { }
                    }
                    WaitForExit(main, 8000);
                    if (AnyAlive(main))
                    {
                        throw new PatchException("VMware Workstation 没有正常退出。请手动关闭正在运行的 Workstation 窗口，然后重试。");
                    }
                }
            }
            finally
            {
                DisposeProcesses(main);
            }

            List<Process> trays = FindProcesses(delegate(string name) { return name.Equals("vmware-tray", StringComparison.OrdinalIgnoreCase); });
            try
            {
                if (trays.Count > 0)
                {
                    Report("正在关闭 VMware 托盘图标...", 7);
                    foreach (Process process in trays)
                    {
                        try
                        {
                            if (!process.HasExited) process.Kill();
                        }
                        catch
                        {
                        }
                    }
                    WaitForExit(trays, 2500);
                    if (AnyAlive(trays))
                    {
                        throw new PatchException("无法关闭 VMware 托盘进程。请在任务管理器中退出 VMware 托盘图标后重试。");
                    }
                }
            }
            finally
            {
                DisposeProcesses(trays);
            }
        }

        private Dictionary<string, object> BaseMetadata()
        {
            return Deserialize(ReadResource("Payload.catalogs." + options.Locale + ".base.json"));
        }

        private string GetCacheRoot(Dictionary<string, object> baseMeta)
        {
            if (!string.IsNullOrEmpty(options.CacheRoot)) return options.CacheRoot;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"vmware-workstation-localization\cache", options.Locale + "-" + StringValue(baseMeta, "version"));
        }

        private void DownloadWithProgress(string url, string destination, int startPercent, int endPercent, string label)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.UserAgent = "vmware-workstation-localization/2.0";
            request.Timeout = 30000;
            request.ReadWriteTimeout = 30000;
            request.AllowAutoRedirect = true;
            WebResponse response;
            try
            {
                response = request.GetResponse();
            }
            catch (Exception ex)
            {
                throw new PatchException("下载基础语言资源失败：" + label + "。请检查网络后重试。", ex);
            }
            using (response)
            using (Stream input = response.GetResponseStream())
            using (FileStream output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                if (input == null) throw new PatchException("下载基础语言资源失败：" + label + "。");
                long total = response.ContentLength;
                long received = 0;
                byte[] buffer = new byte[65536];
                int lastPercent = -1;
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, read);
                    received += read;
                    if (total > 0)
                    {
                        int partial = (int)Math.Min(100, received * 100 / total);
                        int mapped = startPercent + (endPercent - startPercent) * partial / 100;
                        if (mapped != lastPercent)
                        {
                            lastPercent = mapped;
                            Report("正在下载基础语言资源：" + label + "（" + partial.ToString() + "%）", mapped);
                        }
                    }
                }
            }
        }

        private Dictionary<string, string> EnsureBaseFiles(Dictionary<string, object> baseMeta)
        {
            string cacheRoot = GetCacheRoot(baseMeta);
            if (!Directory.Exists(cacheRoot)) Directory.CreateDirectory(cacheRoot);
            object[] files = ArrayValue(baseMeta, "files");
            Dictionary<string, string> paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < files.Length; i++)
            {
                Dictionary<string, object> file = files[i] as Dictionary<string, object>;
                if (file == null) throw new PatchException("基础资源清单无效。");
                string name = StringValue(file, "name");
                string url = StringValue(file, "url");
                string expected = StringValue(file, "sha256");
                if (Path.GetFileName(name) != name) throw new PatchException("基础资源名称无效：" + name);
                string cached = Path.Combine(cacheRoot, name);
                int start = 12 + i * 16;
                int end = start + 15;
                bool valid = false;
                if (File.Exists(cached))
                {
                    try { valid = string.Equals(Sha256File(cached), expected, StringComparison.OrdinalIgnoreCase); } catch { valid = false; }
                }
                if (!valid)
                {
                    try { if (File.Exists(cached)) File.Delete(cached); } catch { }
                    Report("正在获取基础语言资源 " + (i + 1).ToString() + "/" + files.Length.ToString() + "：" + name, start);
                    string partial = cached + ".download-" + Guid.NewGuid().ToString("N");
                    try
                    {
                        DownloadWithProgress(url, partial, start, end, name);
                        AssertHash(Sha256File(partial), expected, "下载的 " + name);
                        if (File.Exists(cached)) File.Delete(cached);
                        File.Move(partial, cached);
                    }
                    catch (PatchException)
                    {
                        try { if (File.Exists(partial)) File.Delete(partial); } catch { }
                        throw;
                    }
                    catch (Exception ex)
                    {
                        try { if (File.Exists(partial)) File.Delete(partial); } catch { }
                        throw new PatchException("获取基础语言资源失败：" + name + "。请检查网络后重试。", ex);
                    }
                }
                Report("基础语言资源已就绪 " + (i + 1).ToString() + "/" + files.Length.ToString(), end);
                paths[name] = cached;
            }
            return paths;
        }

        private sealed class VmsgDocument
        {
            public readonly List<string> Keys = new List<string>();
            public readonly Dictionary<string, string> Values = new Dictionary<string, string>(StringComparer.Ordinal);
        }

        private static VmsgDocument ParseVmsg(string text, string label)
        {
            VmsgDocument document = new VmsgDocument();
            string normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
            string[] lines = normalized.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (string.IsNullOrWhiteSpace(line)) continue;
                Match match = VmsgLine.Match(line);
                if (!match.Success) throw new PatchException(label + " 第 " + (i + 1).ToString() + " 行格式无效。");
                string key = match.Groups[1].Value.Trim();
                string value = match.Groups[2].Value;
                if (value.IndexOf('"') >= 0) throw new PatchException(label + " 中的 " + key + " 含有未转义引号。");
                if (document.Values.ContainsKey(key)) throw new PatchException(label + " 中存在重复键：" + key);
                document.Keys.Add(key);
                document.Values[key] = value;
            }
            return document;
        }

        private static string ReadTextFile(string path)
        {
            using (StreamReader reader = new StreamReader(path, Encoding.UTF8, true))
            {
                return reader.ReadToEnd();
            }
        }

        private sealed class BuiltCatalog
        {
            public byte[] Bytes;
            public string Sha256;
        }

        private sealed class Metadata
        {
            public Dictionary<string, object> Manifest;
            public Dictionary<string, object> Target;
            public Dictionary<string, object> Result;
            public Dictionary<string, object> Base;
            public List<string> InstalledFileNames = new List<string>();
            public string Version;
            public string Build;
            public int ReferenceKeyCount;
        }

        private Metadata LoadMetadata()
        {
            Metadata meta = new Metadata();
            meta.Manifest = Deserialize(ReadResource(ResourceName(options.Locale, options.Release, "manifest.json")));
            meta.Target = ObjectValue(meta.Manifest, "target");
            meta.Result = ObjectValue(meta.Manifest, "result");
            meta.Base = BaseMetadata();
            meta.Version = StringValue(meta.Target, "version");
            meta.Build = StringValue(meta.Target, "build");
            meta.ReferenceKeyCount = Convert.ToInt32(meta.Target["reference_key_count"]);
            foreach (object item in ArrayValue(meta.Base, "files"))
            {
                Dictionary<string, object> file = item as Dictionary<string, object>;
                if (file == null) throw new PatchException("基础资源清单无效。");
                meta.InstalledFileNames.Add(StringValue(file, "name"));
            }
            return meta;
        }

        private BuiltCatalog BuildCatalog(InstallInfo info, Metadata meta, Dictionary<string, string> cache)
        {
            try
            {
                string referencePath = Path.Combine(info.InstallPath, "messages", "ja", "vmware.vmsg");
                if (!File.Exists(referencePath)) throw new PatchException("安装目录缺少官方 ja 目录，无法校验键集合。");
                VmsgDocument reference = ParseVmsg(ReadTextFile(referencePath), "官方 ja 目录");
                if (reference.Keys.Count != meta.ReferenceKeyCount)
                {
                    throw new PatchException("官方参考目录的键数量与清单不一致。已安装文件可能损坏或不是预期版本。");
                }

                string vmsgCache = cache["vmware.vmsg"];
                string actualBaseHash = Sha256File(vmsgCache);
                string expectedBaseHash = null;
                foreach (object item in ArrayValue(meta.Base, "files"))
                {
                    Dictionary<string, object> file = item as Dictionary<string, object>;
                    if (file != null && StringValue(file, "name") == "vmware.vmsg") expectedBaseHash = StringValue(file, "sha256");
                }
                AssertHash(actualBaseHash, expectedBaseHash, "基础 vmware.vmsg");
                VmsgDocument baseCatalog = ParseVmsg(ReadTextFile(vmsgCache), "基础 vmware.vmsg");
                Dictionary<string, string> final = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (string key in reference.Keys)
                {
                    string value;
                    if (baseCatalog.Values.TryGetValue(key, out value)) final[key] = value;
                }

                foreach (object item in ArrayValue(meta.Manifest, "overlays"))
                {
                    Dictionary<string, object> overlay = item as Dictionary<string, object>;
                    if (overlay == null) throw new PatchException("覆盖层清单无效。");
                    string fileName = StringValue(overlay, "file");
                    string mode = StringValue(overlay, "mode");
                    byte[] data = ReadResource(ResourceName(options.Locale, options.Release, fileName));
                    AssertHash(Sha256Hex(data), StringValue(overlay, "sha256"), "内嵌覆盖层 " + fileName);
                    VmsgDocument entries = ParseVmsg(Encoding.UTF8.GetString(data), fileName);
                    foreach (string key in entries.Keys)
                    {
                        if (!reference.Values.ContainsKey(key)) throw new PatchException(fileName + " 含有当前版本不存在的键：" + key);
                        if (mode == "replace")
                        {
                            if (!final.ContainsKey(key)) throw new PatchException(fileName + " 的替换目标不在基础目录中：" + key);
                            final[key] = entries.Values[key];
                        }
                        else if (mode == "append")
                        {
                            if (final.ContainsKey(key)) throw new PatchException(fileName + " 的增量键已存在：" + key);
                            final[key] = entries.Values[key];
                        }
                        else
                        {
                            throw new PatchException("不支持的覆盖层模式：" + mode);
                        }
                    }
                }

                if (final.Count != reference.Keys.Count)
                {
                    throw new PatchException("合并后的键数量为 " + final.Count.ToString() + "，应为 " + reference.Keys.Count.ToString() + "。");
                }
                StringBuilder builder = new StringBuilder();
                foreach (string key in reference.Keys)
                {
                    string value;
                    if (!final.TryGetValue(key, out value) || string.IsNullOrEmpty(value)) throw new PatchException("合并目录缺少译文：" + key);
                    if (value.IndexOf('"') >= 0) throw new PatchException("译文包含未转义引号：" + key);
                    builder.Append(key).Append(" = \"").Append(value).Append("\"").Append("\r\n");
                }
                byte[] bytes = Utf8NoBom.GetBytes(builder.ToString());
                string hash = Sha256Hex(bytes);
                AssertHash(hash, StringValue(meta.Result, "sha256"), "合并后的 vmware.vmsg");
                int expectedBytes = Convert.ToInt32(meta.Result["bytes"]);
                if (bytes.Length != expectedBytes)
                {
                    throw new PatchException("合并目录大小不符：实际 " + bytes.Length.ToString() + "，预期 " + expectedBytes.ToString() + "。");
                }
                return new BuiltCatalog { Bytes = bytes, Sha256 = hash };
            }
            catch (PatchException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new PatchException("合并和校验中文目录失败：" + ex.Message, ex);
            }
        }

        private string ResolveBackupRoot()
        {
            string root = GetBackupRoot();
            if (!Directory.Exists(root)) Directory.CreateDirectory(root);
            return root;
        }

        private static string PrefLine(string preferencesPath)
        {
            if (!File.Exists(preferencesPath)) return null;
            foreach (string line in File.ReadAllLines(preferencesPath, Encoding.UTF8))
            {
                if (LocaleLine.IsMatch(line)) return line;
            }
            return null;
        }

        private static void SetPreference(string path, string locale)
        {
            List<string> lines = new List<string>();
            if (File.Exists(path))
            {
                lines.AddRange(File.ReadAllLines(path, Encoding.UTF8));
            }
            else
            {
                string parent = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                lines.Add(".encoding = \"UTF-8\"");
            }
            bool replaced = false;
            for (int i = 0; i < lines.Count; i++)
            {
                if (LocaleLine.IsMatch(lines[i]))
                {
                    lines[i] = "pref.locale = \"" + locale + "\"";
                    replaced = true;
                }
            }
            if (!replaced) lines.Add("pref.locale = \"" + locale + "\"");
            File.WriteAllLines(path, lines.ToArray(), Utf8NoBom);
        }

        private static void CopyDirectory(string source, string destination)
        {
            if (!Directory.Exists(source)) throw new PatchException("备份目录不完整：" + source);
            Directory.CreateDirectory(destination);
            foreach (string file in Directory.GetFiles(source))
            {
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);
            }
            foreach (string directory in Directory.GetDirectories(source))
            {
                CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
            }
        }

        private static void ReplaceFileWithTemporary(string target, string temporary)
        {
            try
            {
                File.Replace(temporary, target, null);
            }
            catch
            {
                File.Copy(temporary, target, true);
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }

        private Dictionary<string, object> LoadTrayPatch()
        {
            Dictionary<string, object> patch = Deserialize(ReadResource(TrayPatchResourceName));
            if (StringValue(patch, "target") != "vmware-tray.exe")
            {
                throw new PatchException("托盘补丁资源的目标文件无效。");
            }
            return patch;
        }

        private static void ThrowIfTrayHashUnsupported(string actual, string originalSha, string patchedSha)
        {
            if (string.Equals(actual, originalSha, StringComparison.OrdinalIgnoreCase)) return;
            if (string.Equals(actual, patchedSha, StringComparison.OrdinalIgnoreCase)) return;
            throw new PatchException("vmware-tray.exe 的版本或 SHA-256 与托盘汉化补丁不匹配。此补丁仅支持 VMware Workstation 26H2 26.5.0 build-25993741 的原版托盘程序。");
        }

        private void ValidateTrayForDryRun(InstallInfo info)
        {
            Dictionary<string, object> patch = LoadTrayPatch();
            string trayPath = Path.Combine(info.InstallPath, "vmware-tray.exe");
            if (!File.Exists(trayPath)) throw new PatchException("未找到 VMware 托盘程序：vmware-tray.exe");
            ThrowIfTrayHashUnsupported(Sha256File(trayPath), StringValue(patch, "original_sha256"), StringValue(patch, "patched_sha256"));
        }

        private static void ApplyTrayResourceUpdates(string path, Dictionary<string, object> patch)
        {
            IntPtr handle = BeginUpdateResourceW(path, false);
            if (handle == IntPtr.Zero)
            {
                throw new PatchException("无法打开 vmware-tray.exe 的更新资源句柄（Win32 错误 " + Marshal.GetLastWin32Error().ToString() + "）。");
            }
            bool committed = false;
            try
            {
                foreach (object entry in ArrayValue(patch, "resources"))
                {
                    Dictionary<string, object> resource = entry as Dictionary<string, object>;
                    if (resource == null) throw new PatchException("托盘补丁资源格式无效。");
                    byte[] data = Convert.FromBase64String(StringValue(resource, "data_base64"));
                    int type = Convert.ToInt32(resource["type"]);
                    int name = Convert.ToInt32(resource["name"]);
                    ushort language = Convert.ToUInt16(resource["language"]);
                    if (!UpdateResourceW(handle, new IntPtr(type), new IntPtr(name), language, data, (uint)data.Length))
                    {
                        throw new PatchException("写入托盘本地化资源失败（Win32 错误 " + Marshal.GetLastWin32Error().ToString() + "）。");
                    }
                }
                if (!EndUpdateResourceW(handle, false))
                {
                    throw new PatchException("提交 vmware-tray.exe 资源更新失败（Win32 错误 " + Marshal.GetLastWin32Error().ToString() + "）。");
                }
                committed = true;
            }
            finally
            {
                if (!committed)
                {
                    try { EndUpdateResourceW(handle, true); } catch { }
                }
            }
        }

        private void PrepareTrayForInstall(InstallInfo info, Dictionary<string, object> patch, BackupSession backup)
        {
            string trayPath = Path.Combine(info.InstallPath, "vmware-tray.exe");
            if (!File.Exists(trayPath)) throw new PatchException("未找到 VMware 托盘程序：vmware-tray.exe");
            string originalSha = StringValue(patch, "original_sha256").ToLowerInvariant();
            string patchedSha = StringValue(patch, "patched_sha256").ToLowerInvariant();
            string actual = Sha256File(trayPath);
            ThrowIfTrayHashUnsupported(actual, originalSha, patchedSha);
            string backupPath = Path.Combine(ResolveBackupRoot(), TrayOriginalBackupName);
            bool alreadyPatched = actual == patchedSha;
            if (alreadyPatched)
            {
                if (!File.Exists(backupPath)) throw new PatchException("vmware-tray.exe 已是修改版，但找不到原版备份，无法安全更新。");
                AssertHash(Sha256File(backupPath), originalSha, "托盘原版备份");
            }
            else
            {
                if (File.Exists(backupPath))
                {
                    AssertHash(Sha256File(backupPath), originalSha, "已有托盘原版备份");
                }
                else
                {
                    File.Copy(trayPath, backupPath, false);
                    AssertHash(Sha256File(backupPath), originalSha, "新建托盘原版备份");
                }
            }

            backup.TrayPath = trayPath;
            backup.TrayOriginalSha256 = originalSha;
            backup.TrayPatchedSha256 = patchedSha;
            backup.TrayPatchApplied = !alreadyPatched;
            Dictionary<string, object> tray = new Dictionary<string, object>();
            tray["path"] = trayPath;
            tray["original_sha256"] = originalSha;
            tray["patched_sha256"] = patchedSha;
            tray["backup_file"] = TrayOriginalBackupName;
            tray["patched"] = true;
            backup.Record["tray"] = tray;
            File.WriteAllText(Path.Combine(backup.BackupDir, "manifest.json"), serializer.Serialize(backup.Record), Utf8NoBom);
        }

        private void ApplyTrayPatch(BackupSession backup, Dictionary<string, object> patch)
        {
            if (!backup.TrayPatchApplied) return;
            if (!File.Exists(backup.TrayPath)) throw new PatchException("托盘程序在安装过程中消失：" + backup.TrayPath);
            string temporary = backup.TrayPath + ".l10n-tray-" + Guid.NewGuid().ToString("N");
            try
            {
                File.Copy(backup.TrayPath, temporary, true);
                ApplyTrayResourceUpdates(temporary, patch);
                AssertHash(Sha256File(temporary), backup.TrayPatchedSha256, "本地化后的 vmware-tray.exe");
                ReplaceFileWithTemporary(backup.TrayPath, temporary);
                AssertHash(Sha256File(backup.TrayPath), backup.TrayPatchedSha256, "已安装的 vmware-tray.exe");
                backup.TrayModified = true;
            }
            finally
            {
                try { if (File.Exists(temporary)) File.Delete(temporary); } catch { }
            }
        }

        private void RestoreTrayOriginalAt(string trayPath, string originalSha)
        {
            string backupPath = Path.Combine(GetBackupRoot(), TrayOriginalBackupName);
            if (!File.Exists(backupPath)) throw new PatchException("备份目录中缺少托盘原版程序，无法恢复托盘菜单。");
            AssertHash(Sha256File(backupPath), originalSha, "托盘原版备份");
            string temporary = trayPath + ".l10n-restore-" + Guid.NewGuid().ToString("N");
            try
            {
                File.Copy(backupPath, temporary, true);
                AssertHash(Sha256File(temporary), originalSha, "待恢复的托盘程序");
                ReplaceFileWithTemporary(trayPath, temporary);
                AssertHash(Sha256File(trayPath), originalSha, "已恢复的 vmware-tray.exe");
            }
            finally
            {
                try { if (File.Exists(temporary)) File.Delete(temporary); } catch { }
            }
        }

        private sealed class BackupSession
        {
            public string BackupDir;
            public string TargetDir;
            public string PreferencesPath;
            public bool PreviousLocaleExisted;
            public bool PreferencesExisted;
            public string TrayPath;
            public string TrayOriginalSha256;
            public string TrayPatchedSha256;
            public bool TrayPatchApplied;
            public bool TrayModified;
            public Dictionary<string, object> Record;
        }

        private BackupSession CreateBackup(InstallInfo info, string targetDir, string preferencesPath, List<string> installedFileNames, Dictionary<string, byte[]> fileContents, BuiltCatalog catalog)
        {
            string root = ResolveBackupRoot();
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            string name = stamp + "-" + options.Locale + "-" + options.Release;
            string backupDir = Path.Combine(root, name);
            int suffix = 2;
            while (Directory.Exists(backupDir))
            {
                backupDir = Path.Combine(root, name + "-" + suffix.ToString());
                suffix++;
            }
            Directory.CreateDirectory(backupDir);
            BackupSession backup = new BackupSession();
            backup.BackupDir = backupDir;
            backup.TargetDir = targetDir;
            backup.PreferencesPath = preferencesPath;
            backup.PreviousLocaleExisted = Directory.Exists(targetDir);
            if (backup.PreviousLocaleExisted) CopyDirectory(targetDir, Path.Combine(backupDir, "previous-locale"));
            backup.PreferencesExisted = File.Exists(preferencesPath);
            string previousLine = PrefLine(preferencesPath);
            if (backup.PreferencesExisted) File.Copy(preferencesPath, Path.Combine(backupDir, "preferences.ini"), true);

            Dictionary<string, object> hashes = new Dictionary<string, object>();
            foreach (string fileName in installedFileNames)
            {
                byte[] data = fileContents[fileName];
                hashes[fileName] = fileName == "vmware.vmsg" ? catalog.Sha256 : Sha256Hex(data);
            }
            Dictionary<string, object> prefs = new Dictionary<string, object>();
            prefs["path"] = preferencesPath;
            prefs["existed"] = backup.PreferencesExisted;
            prefs["previous_locale_line"] = backup.PreferencesExisted ? previousLine : null;
            prefs["backup_file"] = backup.PreferencesExisted ? "preferences.ini" : null;

            Dictionary<string, object> record = new Dictionary<string, object>();
            record["schema"] = 1;
            record["created"] = DateTime.Now.ToString("o");
            record["locale"] = options.Locale;
            record["release"] = options.Release;
            record["vmware_version"] = info.FileVersion;
            record["install_path"] = info.InstallPath;
            record["target_dir"] = targetDir;
            record["installed_files"] = installedFileNames.ToArray();
            record["installed_hashes"] = hashes;
            record["previous_locale_existed"] = backup.PreviousLocaleExisted;
            record["preferences"] = prefs;
            backup.Record = record;
            File.WriteAllText(Path.Combine(backupDir, "manifest.json"), serializer.Serialize(record), Utf8NoBom);
            return backup;
        }

        private static void WriteFileAtomic(string directory, string fileName, byte[] data)
        {
            Directory.CreateDirectory(directory);
            string destination = Path.Combine(directory, fileName);
            string temporary = destination + ".l10n-tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllBytes(temporary, data);
                if (File.Exists(destination)) File.Delete(destination);
                File.Move(temporary, destination);
            }
            catch
            {
                try { if (File.Exists(temporary)) File.Delete(temporary); } catch { }
                throw;
            }
        }

        private static void VerifyInstalled(string targetDir, List<string> installedFileNames, Dictionary<string, byte[]> fileContents)
        {
            foreach (string fileName in installedFileNames)
            {
                string path = Path.Combine(targetDir, fileName);
                if (!File.Exists(path)) throw new PatchException("已安装文件缺失：" + fileName);
                string actual = Sha256File(path);
                string expected = Sha256Hex(fileContents[fileName]);
                AssertHash(actual, expected, "已安装的 " + fileName);
            }
        }

        private static void RestorePreferencesFromBackup(BackupSession backup)
        {
            if (backup.PreferencesExisted)
            {
                string saved = Path.Combine(backup.BackupDir, "preferences.ini");
                if (!File.Exists(saved)) throw new PatchException("备份中缺少 preferences.ini，无法恢复。");
                string parent = Path.GetDirectoryName(backup.PreferencesPath);
                if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent)) Directory.CreateDirectory(parent);
                File.Copy(saved, backup.PreferencesPath, true);
            }
            else
            {
                RemoveLocalePreferenceOnly(backup.PreferencesPath);
            }
        }

        private static void RemoveLocalePreferenceOnly(string preferencesPath)
        {
            if (!File.Exists(preferencesPath)) return;
            List<string> kept = new List<string>();
            foreach (string line in File.ReadAllLines(preferencesPath, Encoding.UTF8))
            {
                if (LocaleLine.IsMatch(line)) continue;
                kept.Add(line);
            }
            bool hasMeaningful = kept.Any(delegate(string line)
            {
                return !string.IsNullOrWhiteSpace(line) && !Regex.IsMatch(line, @"^\s*\.encoding\s*=");
            });
            if (!hasMeaningful)
            {
                File.Delete(preferencesPath);
            }
            else
            {
                File.WriteAllLines(preferencesPath, kept.ToArray(), Utf8NoBom);
            }
        }

        private void RollbackBackup(BackupSession backup, List<string> installedFileNames)
        {
            if (backup.TrayModified)
            {
                if (File.Exists(backup.TrayPath) && string.Equals(Sha256File(backup.TrayPath), backup.TrayPatchedSha256, StringComparison.OrdinalIgnoreCase))
                {
                    RestoreTrayOriginalAt(backup.TrayPath, backup.TrayOriginalSha256);
                    backup.TrayModified = false;
                }
            }
            if (backup.PreviousLocaleExisted)
            {
                if (Directory.Exists(backup.TargetDir)) Directory.Delete(backup.TargetDir, true);
                CopyDirectory(Path.Combine(backup.BackupDir, "previous-locale"), backup.TargetDir);
            }
            else
            {
                foreach (string fileName in installedFileNames)
                {
                    string path = Path.Combine(backup.TargetDir, fileName);
                    if (File.Exists(path)) File.Delete(path);
                }
                if (Directory.Exists(backup.TargetDir) && Directory.GetFileSystemEntries(backup.TargetDir).Length == 0)
                {
                    Directory.Delete(backup.TargetDir);
                }
            }
            RestorePreferencesFromBackup(backup);
        }

        public PatchOutcome DryRun()
        {
            try
            {
                InstallInfo info = ValidateInstall();
                Metadata meta = LoadMetadata();
                if (options.Locale != StringValue(meta.Manifest, "locale")) throw new PatchException("语言目录与清单不匹配。");
                if (options.Release != StringValue(meta.Target, "release")) throw new PatchException("版本目录与清单不匹配。");
                Report("正在准备并校验基础语言资源...", 8);
                Dictionary<string, string> cache = EnsureBaseFiles(meta.Base);
                Report("正在合并并校验中文目录...", 70);
                BuildCatalog(info, meta, cache);
                ValidateTrayForDryRun(info);
                Report("检查通过（未写入任何文件）", 100);
                return new PatchOutcome
                {
                    Action = "dry-run",
                    Headline = "检查通过",
                    Message = "环境、基础资源、26H2 合并结果和托盘汉化目标均校验通过。未写入 VMware 或偏好设置。",
                    InstallPath = info.InstallPath,
                    FilesWritten = 0
                };
            }
            catch (PatchException ex)
            {
                Log("FAILED dry-run: " + ex.Message);
                throw;
            }
            catch (Exception ex)
            {
                Log("UNEXPECTED dry-run: " + ex);
                throw new PatchException("检查过程出现异常。详细信息已写入诊断日志：" + GetLogPath(), ex);
            }
        }

        public PatchOutcome Install()
        {
            BackupSession backup = null;
            List<string> installedFileNames = null;
            try
            {
                InstallInfo info = ValidateInstall();
                Metadata meta = LoadMetadata();
                if (options.Locale != StringValue(meta.Manifest, "locale")) throw new PatchException("语言目录与清单不匹配。");
                if (options.Release != StringValue(meta.Target, "release")) throw new PatchException("版本目录与清单不匹配。");
                PrepareWorkstationProcesses();

                Dictionary<string, string> cache = EnsureBaseFiles(meta.Base);
                Report("正在合并并校验中文目录...", 68);
                BuiltCatalog catalog = BuildCatalog(info, meta, cache);

                Dictionary<string, byte[]> fileContents = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
                foreach (string fileName in meta.InstalledFileNames)
                {
                    fileContents[fileName] = fileName == "vmware.vmsg" ? catalog.Bytes : File.ReadAllBytes(cache[fileName]);
                }
                installedFileNames = meta.InstalledFileNames;
                string targetDir = Path.Combine(info.InstallPath, "messages", options.Locale);
                string preferencesPath = GetPreferencesPath();
                Dictionary<string, object> trayPatch = LoadTrayPatch();

                Report("正在备份现有语言目录和设置...", 78);
                backup = CreateBackup(info, targetDir, preferencesPath, installedFileNames, fileContents, catalog);

                try
                {
                    PrepareTrayForInstall(info, trayPatch, backup);
                    if (backup.TrayPatchApplied)
                    {
                        Report("正在本地化 VMware 托盘菜单和悬浮提示...", 84);
                        ApplyTrayPatch(backup, trayPatch);
                        Report("已本地化 VMware 托盘菜单和悬浮提示", 86);
                    }
                    Report("正在写入中文语言资源...", 86);
                    foreach (string fileName in installedFileNames)
                    {
                        WriteFileAtomic(targetDir, fileName, fileContents[fileName]);
                        string friendly = fileName == "vmware.vmsg" ? "界面文案" : (fileName.StartsWith("vmui-", StringComparison.OrdinalIgnoreCase) ? "界面资源 DLL" : "应用资源 DLL");
                        Report("已写入" + friendly + "：" + fileName, fileName == "vmware.vmsg" ? 89 : (fileName.StartsWith("vmui-", StringComparison.OrdinalIgnoreCase) ? 92 : 95));
                    }
                    Report("正在应用中文界面设置...", 97);
                    SetPreference(preferencesPath, options.Locale);
                    if (PrefLine(preferencesPath) != "pref.locale = \"" + options.Locale + "\"")
                    {
                        throw new PatchException("语言设置写入后校验失败。");
                    }
                    VerifyInstalled(targetDir, installedFileNames, fileContents);
                    File.WriteAllBytes(Path.Combine(backup.BackupDir, "installed-vmware.vmsg"), catalog.Bytes);
                }
                catch (Exception writeError)
                {
                    Log("写入失败，开始自动回滚：" + writeError.Message);
                    try
                    {
                        RollbackBackup(backup, installedFileNames);
                    }
                    catch (Exception rollbackError)
                    {
                        Log("自动回滚失败：" + rollbackError);
                        throw new PatchException("安装失败，且自动回滚未完成。请使用备份目录手动恢复：" + backup.BackupDir, writeError);
                    }
                    if (writeError is PatchException) throw;
                    throw new PatchException("写入语言包时失败，已自动恢复原状。详细信息已写入诊断日志。", writeError);
                }

                Report("补丁安装完成", 100);
                Log("INSTALL OK backup=" + backup.BackupDir);
                return new PatchOutcome
                {
                    Action = "install",
                    Headline = "补丁安装完成",
                    Message = "重新打开 VMware Workstation，即可看到简体中文界面和中文托盘菜单。",
                    InstallPath = info.InstallPath,
                    BackupDir = backup.BackupDir,
                    FilesWritten = installedFileNames.Count + (backup.TrayModified ? 1 : 0)
                };
            }
            catch (PatchException ex)
            {
                Log("FAILED install: " + ex.Message);
                throw;
            }
            catch (Exception ex)
            {
                Log("UNEXPECTED install: " + ex);
                throw new PatchException("安装未完成。详细信息已写入诊断日志：" + GetLogPath(), ex);
            }
        }

        private static string FindLatestBackup(string backupRoot, string locale, string release)
        {
            if (string.IsNullOrEmpty(backupRoot) || !Directory.Exists(backupRoot)) return null;
            string[] dirs = Directory.GetDirectories(backupRoot);
            Array.Sort(dirs, StringComparer.OrdinalIgnoreCase);
            for (int i = dirs.Length - 1; i >= 0; i--)
            {
                string dir = dirs[i];
                string manifest = Path.Combine(dir, "manifest.json");
                if (!File.Exists(manifest) || File.Exists(Path.Combine(dir, "RESTORED.txt"))) continue;
                try
                {
                    Dictionary<string, object> record = Deserialize(File.ReadAllBytes(manifest));
                    if (Convert.ToString(record["locale"]) == locale && Convert.ToString(record["release"]) == release) return dir;
                }
                catch
                {
                }
            }
            return null;
        }

        public static bool HasRestorableBackup(string backupRoot)
        {
            return FindLatestBackup(string.IsNullOrEmpty(backupRoot) ? DefaultBackupRoot() : backupRoot, "zh_CN", "26H2") != null;
        }

        public PatchOutcome Restore()
        {
            try
            {
                Report("正在查找可恢复的安装备份...", 3);
                string backupDir = FindLatestBackup(GetBackupRoot(), options.Locale, options.Release);
                if (string.IsNullOrEmpty(backupDir)) throw new PatchException("没有找到可恢复的备份。当前可能未安装本补丁，或已经恢复过。");
                Dictionary<string, object> record = Deserialize(File.ReadAllBytes(Path.Combine(backupDir, "manifest.json")));
                string targetDir = StringValue(record, "target_dir");
                List<string> installedFiles = new List<string>();
                foreach (object item in ArrayValue(record, "installed_files")) installedFiles.Add(Convert.ToString(item));
                Dictionary<string, object> expectedHashes = ObjectValue(record, "installed_hashes");
                Dictionary<string, object> preferences = ObjectValue(record, "preferences");
                string preferencesPath = StringValue(preferences, "path");
                bool preferencesExisted = Convert.ToBoolean(preferences["existed"]);
                bool previousExisted = Convert.ToBoolean(record["previous_locale_existed"]);
                Dictionary<string, object> tray = null;
                object trayObject;
                if (record.TryGetValue("tray", out trayObject)) tray = trayObject as Dictionary<string, object>;

                if (installedFiles.Count == 0) throw new PatchException("备份记录的安装文件清单为空。");
                foreach (string fileName in installedFiles)
                {
                    if (Path.GetFileName(fileName) != fileName) throw new PatchException("备份记录包含非法文件名。");
                }

                PrepareWorkstationProcesses();
                Report("正在核对当前已安装的语言文件...", 28);
                string firstMismatch = null;
                foreach (string fileName in installedFiles)
                {
                    string path = Path.Combine(targetDir, fileName);
                    if (!File.Exists(path))
                    {
                        firstMismatch = fileName + "（缺失）";
                        break;
                    }
                    string expected = Convert.ToString(expectedHashes[fileName]);
                    if (!string.Equals(Sha256File(path), expected, StringComparison.OrdinalIgnoreCase))
                    {
                        firstMismatch = fileName + "（内容已变化）";
                        break;
                    }
                }
                if (firstMismatch != null && !options.ForceRestore)
                {
                    throw new PatchException("检测到已安装的语言文件在之后被修改：" + firstMismatch + "。为避免覆盖其他语言包，已停止恢复。");
                }

                string trayPath = null;
                string trayOriginalSha = null;
                string trayCurrentHash = null;
                if (tray != null)
                {
                    trayPath = StringValue(tray, "path");
                    trayOriginalSha = StringValue(tray, "original_sha256").ToLowerInvariant();
                    string trayPatchedSha = StringValue(tray, "patched_sha256").ToLowerInvariant();
                    if (!File.Exists(trayPath))
                    {
                        if (!options.ForceRestore) throw new PatchException("托盘程序缺失：" + trayPath + "。请重新安装 VMware Workstation 托盘组件后重试。");
                    }
                    else
                    {
                        trayCurrentHash = Sha256File(trayPath);
                        if (trayCurrentHash != trayOriginalSha && trayCurrentHash != trayPatchedSha && !options.ForceRestore)
                        {
                            throw new PatchException("检测到 vmware-tray.exe 已被其他程序修改，已停止恢复。");
                        }
                        if (trayCurrentHash == trayPatchedSha)
                        {
                            string trayBackup = Path.Combine(GetBackupRoot(), TrayOriginalBackupName);
                            if (!File.Exists(trayBackup)) throw new PatchException("备份目录中缺少托盘原版程序，无法恢复托盘菜单。");
                            AssertHash(Sha256File(trayBackup), trayOriginalSha, "托盘原版备份");
                        }
                    }
                }

                Report("正在恢复原语言目录和偏好设置...", 55);
                if (tray != null && trayCurrentHash != null && trayCurrentHash != trayOriginalSha)
                {
                    RestoreTrayOriginalAt(trayPath, trayOriginalSha);
                }
                if (previousExisted)
                {
                    string previous = Path.Combine(backupDir, "previous-locale");
                    if (!Directory.Exists(previous)) throw new PatchException("备份中缺少原语言目录，无法恢复。");
                    if (Directory.Exists(targetDir)) Directory.Delete(targetDir, true);
                    CopyDirectory(previous, targetDir);
                }
                else
                {
                    foreach (string fileName in installedFiles)
                    {
                        string path = Path.Combine(targetDir, fileName);
                        if (File.Exists(path)) File.Delete(path);
                    }
                    if (Directory.Exists(targetDir) && Directory.GetFileSystemEntries(targetDir).Length == 0) Directory.Delete(targetDir);
                }

                if (preferencesExisted)
                {
                    string savedPrefs = Path.Combine(backupDir, Convert.ToString(preferences["backup_file"]));
                    if (!File.Exists(savedPrefs)) throw new PatchException("备份中缺少 preferences.ini，无法恢复。");
                    string parent = Path.GetDirectoryName(preferencesPath);
                    if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent)) Directory.CreateDirectory(parent);
                    File.Copy(savedPrefs, preferencesPath, true);
                }
                else
                {
                    RemoveLocalePreferenceOnly(preferencesPath);
                }

                Report("正在完成恢复...", 95);
                File.WriteAllText(Path.Combine(backupDir, "RESTORED.txt"), "Restored at " + DateTime.Now.ToString("o") + Environment.NewLine, Utf8NoBom);
                if (tray != null && trayCurrentHash != null && trayCurrentHash != trayOriginalSha)
                {
                    try
                    {
                        string trayBackup = Path.Combine(GetBackupRoot(), TrayOriginalBackupName);
                        if (File.Exists(trayBackup)) File.Delete(trayBackup);
                    }
                    catch
                    {
                    }
                }
                Report("已恢复为原版", 100);
                Log("RESTORE OK backup=" + backupDir);
                return new PatchOutcome
                {
                    Action = "uninstall",
                    Headline = "已恢复为原版",
                    Message = "原语言目录、托盘菜单和偏好设置已恢复。重新打开 VMware Workstation 即可。",
                    BackupDir = backupDir,
                    FilesWritten = 0
                };
            }
            catch (PatchException ex)
            {
                Log("FAILED restore: " + ex.Message);
                throw;
            }
            catch (Exception ex)
            {
                Log("UNEXPECTED restore: " + ex);
                throw new PatchException("恢复未完成。详细信息已写入诊断日志：" + GetLogPath(), ex);
            }
        }
    }
}
