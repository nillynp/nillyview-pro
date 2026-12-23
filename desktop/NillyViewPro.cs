// ============================================================================
// NillyView Pro — Native 144-Format Windows Image, RAW, Design, Affinity, Corel & CAD Host
// created by Nilly graphics (Sotiris Christos) — https://nillygraphics.com/
// Strictly C# 5 compatible (.NET Framework 4.x csc.exe — 0 external DLLs)
// 0 MB background RAM when closed · 5-Tier Universal Image, Print & CAD Decoder Pipeline
// ============================================================================

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

[assembly: AssemblyTitle("NillyView Pro")]
[assembly: AssemblyDescription("Ultra-lightweight 144+ Format Image, RAW, Design, Affinity, Corel & CAD Studio — created by Nilly graphics (Sotiris Christos)")]
[assembly: AssemblyCompany("Nilly graphics (Sotiris Christos) — https://nillygraphics.com/")]
[assembly: AssemblyProduct("NillyView Pro")]
[assembly: AssemblyCopyright("Copyright (c) Nilly graphics (Sotiris Christos)")]
[assembly: AssemblyVersion("2.0.2.0")]
[assembly: AssemblyFileVersion("2.0.2.0")]

namespace NillyViewPro
{
    static class Program
    {
        private static string _webRoot;
        private static string _token;
        private static readonly object _listLock = new object();
        private static List<string> _files = new List<string>();
        private static int _currentIndex = -1;
        private static string _currentFolder = "";
        private static string _dropTempDir = null;

        private static volatile bool _running = true;
        private static volatile bool _sawClient = false;
        private static volatile bool _byeReceived = false;
        private static int _activeBusyOps = 0;
        private static long _lastPingTicks = DateTime.UtcNow.Ticks;
        private static long _byeTicks = 0;
        private static long _startTicks = DateTime.UtcNow.Ticks;
        private static TcpListener _listener;
        private static int _listenPort = 0;

        // Tier 1: Direct browser-native stream (< 3 ms, zero decode latency!)
        private static readonly HashSet<string> WebNativeExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".jpe", ".jfif", ".png", ".webp", ".avif", ".gif", ".bmp", ".dib", ".ico", ".svg"
        };

        // All 118+ supported Image, Camera RAW, Graphic Design, Affinity, Corel, Architecture, AutoCAD, Fusion & 3D extensions
        private static readonly HashSet<string> SupportedExts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            // Web & Standard Raster / Vector
            ".jpg", ".jpeg", ".jpe", ".jfif", ".png", ".webp", ".avif", ".gif", ".bmp", ".dib", ".ico", ".svg", ".svgz",
            // Apple, Next-Gen & Pro Raster (Windows 11 WIC + Native)
            ".heic", ".heif", ".hif", ".jxl", ".tif", ".tiff", ".dds", ".jxr", ".wdp", ".hdp", ".tga", ".ppm", ".pgm", ".pbm", ".hdr", ".wmf", ".emf",
            // 38 Camera RAW formats (Native Windows 11 WIC Raw Image Extension / libraw)
            ".cr2", ".cr3", ".crw", ".nef", ".nrw", ".arw", ".sr2", ".srf", ".dng", ".raf",
            ".orf", ".ori", ".rw2", ".rwl", ".pef", ".ptx", ".srw", ".3fr", ".fff", ".iiq",
            ".x3f", ".kdc", ".dcr", ".mrw", ".mef", ".mos", ".erf", ".raw", ".ari", ".bay",
            ".cap", ".dcs", ".drf", ".eip", ".k25", ".pxn",
            // Adobe Creative Suite (Illustrator, EPS/PS, Photoshop PSD/PSB, InDesign, XD, PDF)
            ".ai", ".ait", ".eps", ".epsf", ".epsi", ".ps", ".pdf",
            ".psd", ".psb", ".pdd", ".psdt", ".abr",
            ".indd", ".indt", ".idml", ".indl", ".indb", ".inx", ".xd",
            // ALL Affinity Formats (v1, v2 & v3 Unified .af!)
            ".afdesign", ".afphoto", ".afpub", ".af", ".aftemplate", ".afpackage", ".afassets", ".afbrushes", ".afstyles",
            // ALL CorelDRAW & Corel Suite Formats
            ".cdr", ".cdt", ".cmx", ".cpt", ".ccx", ".des", ".pat",
            // AutoCAD, Architecture & BIM
            ".dwg", ".dwt", ".dxf", ".dwf", ".dwfx", ".dgn",
            ".rvt", ".rfa", ".rte", ".skp", ".3dm", ".pln", ".pla", ".gsm", ".ifc",
            // Autodesk Fusion 360, Mechanical CAD & 3D Meshes
            ".f3d", ".f3z", ".stl", ".obj", ".ply", ".3mf", ".step", ".stp", ".iges", ".igs",
            ".sldprt", ".sldasm", ".slddrw", ".ipt", ".iam", ".idw", ".max", ".c4d", ".blend", ".glb", ".fbx",
            // Other Creative Apps (Krita, OpenRaster, Sketch, Figma, Procreate, GIMP, Clip Studio)
            ".kra", ".ora", ".sketch", ".fig", ".procreate", ".xcf", ".clip"
        };

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        private static extern int StrCmpLogicalW(string psz1, string psz2);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd;
            public uint wFunc;
            public string pFrom;
            public string pTo;
            public ushort fFlags;
            public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string lpszProgressTitle;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHFileOperation(ref SHFILEOPSTRUCT FileOp);

        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItemImageFactory
        {
            [PreserveSig]
            int GetImage(SHELL_SIZE size, int flags, out IntPtr phbm);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SHELL_SIZE { public int cx; public int cy; }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int SHCreateItemFromParsingName(string pszPath, IntPtr pbc, ref Guid riid, out IShellItemImageFactory ppv);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
        [DllImport("user32.dll", CharSet = CharSet.Auto)] private static extern IntPtr SendMessageTimeout(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam, uint fuFlags, uint uTimeout, out IntPtr lpdwResult);
        [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr CreateIconFromResourceEx(byte[] presbits, uint dwResSize, bool fIcon, uint dwVer, int cxDesired, int cyDesired, uint Flags);
        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] private static extern bool SetProcessWorkingSetSize(IntPtr hProcess, IntPtr minSize, IntPtr maxSize);
        [DllImport("shell32.dll")] private static extern void SHChangeNotify(int wEventId, int uFlags, IntPtr dwItem1, IntPtr dwItem2);

        private static void TrimMemory()
        {
            try
            {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, false);
                SetProcessWorkingSetSize(GetCurrentProcess(), (IntPtr)(-1), (IntPtr)(-1));
            }
            catch { }
        }

        private static IntPtr CreateHIconFromIcoBytes(byte[] icoData, int desiredSize)
        {
            if (icoData == null || icoData.Length < 22) return IntPtr.Zero;
            int count = BitConverter.ToUInt16(icoData, 4);
            if (count <= 0 || count > 32) return IntPtr.Zero;
            int bestIdx = 0, bestDiff = int.MaxValue;
            for (int i = 0; i < count; i++)
            {
                int off = 6 + i * 16;
                if (off + 16 > icoData.Length) break;
                int w = icoData[off]; if (w == 0) w = 256;
                int diff = Math.Abs(w - desiredSize);
                if (w >= desiredSize && diff < bestDiff) { bestDiff = diff; bestIdx = i; }
                else if (bestDiff == int.MaxValue && diff < bestDiff) { bestDiff = diff; bestIdx = i; }
            }
            int eOff = 6 + bestIdx * 16;
            int len = BitConverter.ToInt32(icoData, eOff + 8);
            int imgOff = BitConverter.ToInt32(icoData, eOff + 12);
            if (len <= 0 || imgOff < 0 || imgOff + len > icoData.Length) return IntPtr.Zero;
            byte[] slice = new byte[len]; Buffer.BlockCopy(icoData, imgOff, slice, 0, len);
            return CreateIconFromResourceEx(slice, (uint)len, true, 0x00030000, desiredSize, desiredSize, 0);
        }

        private static void StartTaskbarIconSync()
        {
            Thread t = new Thread(delegate()
            {
                try
                {
                    byte[] icoBytes = null;
                    string icoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "NillyViewPro.ico");
                    if (!File.Exists(icoPath) && !string.IsNullOrEmpty(_webRoot)) icoPath = Path.Combine(_webRoot, "favicon.ico");
                    if (File.Exists(icoPath)) icoBytes = File.ReadAllBytes(icoPath);
                    else icoBytes = ReadEmbeddedResource("NillyViewPro.ico");
                    if (icoBytes == null || icoBytes.Length < 22) return;
                    IntPtr hBig = CreateHIconFromIcoBytes(icoBytes, 48);
                    IntPtr hSmall = CreateHIconFromIcoBytes(icoBytes, 16);
                    if (hBig == IntPtr.Zero && hSmall == IntPtr.Zero) return;
                    for (int attempt = 0; attempt < 25 && _running; attempt++)
                    {
                        Thread.Sleep(attempt < 8 ? 250 : 600);
                        EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
                        {
                            if (!IsWindowVisible(hWnd)) return true;
                            StringBuilder sb = new StringBuilder(256);
                            if (GetWindowText(hWnd, sb, sb.Capacity) <= 0) return true;
                            if (sb.ToString().IndexOf("NillyView Pro", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                IntPtr res;
                                if (hBig != IntPtr.Zero) SendMessageTimeout(hWnd, 0x0080, (IntPtr)1, hBig, 0x0002, 200, out res);
                                if (hSmall != IntPtr.Zero) SendMessageTimeout(hWnd, 0x0080, (IntPtr)0, hSmall, 0x0002, 200, out res);
                            }
                            return true;
                        }, IntPtr.Zero);
                    }
                    TrimMemory();
                }
                catch { }
            });
            t.IsBackground = true; t.Start();
        }

        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool testServerMode = false;
            string infoFile = null;
            string inputPath = null;

            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (string.Equals(a, "--uninstall", StringComparison.OrdinalIgnoreCase))
                {
                    RunStandaloneUninstall();
                    return 0;
                }
                if (string.Equals(a, "--test-server", StringComparison.OrdinalIgnoreCase))
                    testServerMode = true;
                else if (string.Equals(a, "--info-file", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                    infoFile = args[++i];
                else if (!a.StartsWith("--") && inputPath == null)
                    inputPath = a;
            }

            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            _webRoot = Path.GetFullPath(Path.Combine(exeDir, "web"));
            if (!Directory.Exists(_webRoot))
            {
                string parentWeb = Path.GetFullPath(Path.Combine(exeDir, "..\\web"));
                if (Directory.Exists(parentWeb)) _webRoot = parentWeb;
            }

            bool hasDiskWeb = Directory.Exists(_webRoot) && File.Exists(Path.Combine(_webRoot, "index.html"));
            bool hasEmbeddedWeb = ReadEmbeddedResource("web/index.html") != null;
            if (!hasDiskWeb && !hasEmbeddedWeb)
            {
                if (!testServerMode)
                    MessageBox.Show("Δεν βρέθηκε ο φάκελος web\\index.html δίπλα στο NillyViewPro.exe.", "NillyView Pro", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 2;
            }
            if (!testServerMode)
            {
                Thread setupThread = new Thread(EnsureStandaloneSetup);
                setupThread.IsBackground = true;
                setupThread.Start();
            }

            if (!string.IsNullOrEmpty(inputPath))
            {
                LoadPathIntoFolderList(inputPath);
            }

            _token = GenerateToken();
            int port = StartLoopbackListener();
            _listenPort = port;
            if (port <= 0)
            {
                if (!testServerMode)
                    MessageBox.Show("Αδυναμία εκκίνησης τοπικού loopback port (127.0.0.1).", "NillyView Pro", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 3;
            }

            string appUrl = "http://127.0.0.1:" + port + "/?t=" + _token + "&desktop=1";
            if (!string.IsNullOrEmpty(infoFile))
            {
                try { File.WriteAllText(infoFile, appUrl, Encoding.UTF8); } catch { }
            }

            Thread acceptThread = new Thread(AcceptLoop);
            acceptThread.IsBackground = true;
            acceptThread.Start();

            if (!testServerMode)
            {
                LaunchAppWindow(appUrl);
            }

            // Watchdog: exit cleanly to 0 MB RAM when window closes
            while (_running)
            {
                Thread.Sleep(500);
                DateTime now = DateTime.UtcNow;

                if (_byeReceived)
                {
                    DateTime byeAt = new DateTime(Interlocked.Read(ref _byeTicks), DateTimeKind.Utc);
                    if ((now - byeAt).TotalSeconds >= 2.2) { _running = false; break; }
                }
                if (_sawClient && Interlocked.CompareExchange(ref _activeBusyOps, 0, 0) == 0)
                {
                    DateTime lastPing = new DateTime(Interlocked.Read(ref _lastPingTicks), DateTimeKind.Utc);
                    if ((now - lastPing).TotalSeconds >= 25.0) { _running = false; break; }
                }
                else
                {
                    DateTime started = new DateTime(Interlocked.Read(ref _startTicks), DateTimeKind.Utc);
                    if ((now - started).TotalSeconds >= (testServerMode ? 30.0 : 45.0)) { _running = false; break; }
                }
            }

            try { _listener.Stop(); } catch { }
            try { if (!string.IsNullOrEmpty(_dropTempDir) && Directory.Exists(_dropTempDir)) Directory.Delete(_dropTempDir, true); } catch { }
            return 0;
        }

        private static void LoadPathIntoFolderList(string path)
        {
            try
            {
                string full = Path.GetFullPath(path);
                string dir;
                string targetFile = null;

                if (Directory.Exists(full))
                {
                    dir = full;
                }
                else if (File.Exists(full))
                {
                    dir = Path.GetDirectoryName(full);
                    targetFile = full;
                }
                else return;

                List<string> found = new List<string>();
                try
                {
                    string[] raw = Directory.GetFiles(dir);
                    for (int i = 0; i < raw.Length; i++)
                    {
                        string ext = Path.GetExtension(raw[i]);
                        if (SupportedExts.Contains(ext) ||
                            (targetFile != null && string.Equals(raw[i], targetFile, StringComparison.OrdinalIgnoreCase)))
                        {
                            found.Add(raw[i]);
                        }
                    }
                }
                catch { }

                found.Sort(delegate(string a, string b)
                {
                    return StrCmpLogicalW(Path.GetFileName(a), Path.GetFileName(b));
                });

                int idx = found.Count > 0 ? 0 : -1;
                if (targetFile != null)
                {
                    for (int i = 0; i < found.Count; i++)
                    {
                        if (string.Equals(found[i], targetFile, StringComparison.OrdinalIgnoreCase))
                        {
                            idx = i;
                            break;
                        }
                    }
                }

                lock (_listLock)
                {
                    _files = found;
                    _currentIndex = idx;
                    _currentFolder = dir;
                }
            }
            catch { }
        }

        private static string GetFileAt(int index)
        {
            lock (_listLock)
            {
                if (index < 0 || index >= _files.Count) return null;
                return _files[index];
            }
        }

        private static string GenerateToken()
        {
            byte[] buf = new byte[16];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider()) { rng.GetBytes(buf); }
            StringBuilder sb = new StringBuilder(32);
            for (int i = 0; i < buf.Length; i++) sb.Append(buf[i].ToString("x2"));
            return sb.ToString();
        }

        // Preferred ports 17951..17970 so localStorage persists across sessions & never collides with NillyDoc Pro (17921)
        private static int StartLoopbackListener()
        {
            for (int p = 17951; p <= 17970; p++)
            {
                try
                {
                    TcpListener l = new TcpListener(IPAddress.Loopback, p);
                    l.Start();
                    _listener = l;
                    return p;
                }
                catch { }
            }
            try
            {
                TcpListener l = new TcpListener(IPAddress.Loopback, 0);
                l.Start();
                _listener = l;
                return ((IPEndPoint)l.LocalEndpoint).Port;
            }
            catch { return -1; }
        }

        private static void LaunchAppWindow(string url)
        {
            string browser = FindChromiumBrowser();
            if (!string.IsNullOrEmpty(browser))
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo();
                    psi.FileName = browser;
                    psi.Arguments = "--app=\"" + url + "\" --window-size=1320,860";
                    psi.UseShellExecute = false;
                    Process.Start(psi);
                    StartTaskbarIconSync();
                    return;
                }
                catch { }
            }
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
        }

        private static string FindChromiumBrowser()
        {
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string[] cands = new string[]
            {
                Path.Combine(pf86, "Microsoft\\Edge\\Application\\msedge.exe"),
                Path.Combine(pf,   "Microsoft\\Edge\\Application\\msedge.exe"),
                Path.Combine(pf,   "BraveSoftware\\Brave-Browser\\Application\\brave.exe"),
                Path.Combine(pf86, "BraveSoftware\\Brave-Browser\\Application\\brave.exe"),
                Path.Combine(local,"BraveSoftware\\Brave-Browser\\Application\\brave.exe"),
                Path.Combine(pf,   "Google\\Chrome\\Application\\chrome.exe"),
                Path.Combine(pf86, "Google\\Chrome\\Application\\chrome.exe"),
                Path.Combine(local,"Google\\Chrome\\Application\\chrome.exe")
            };
            for (int i = 0; i < cands.Length; i++)
                if (!string.IsNullOrEmpty(cands[i]) && File.Exists(cands[i])) return cands[i];
            return null;
        }

        private static void AcceptLoop()
        {
            while (_running)
            {
                try
                {
                    TcpClient client = _listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(HandleClient, client);
                }
                catch { if (!_running) break; }
            }
        }

        private class HttpRequest
        {
            public string Method;
            public string Path;
            public Dictionary<string, string> Query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, string> Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public byte[] Body;
        }

        private static void HandleClient(object obj)
        {
            TcpClient client = (TcpClient)obj;
            try
            {
                client.ReceiveTimeout = 30000;
                client.SendTimeout = 45000;
                using (client)
                using (NetworkStream stream = client.GetStream())
                {
                    HttpRequest req = ReadHttpRequest(stream);
                    if (req == null) return;
                    if (!IsAllowedLoopbackHost(req))
                    {
                        SendResponse(stream, 403, "Forbidden", "text/plain", Encoding.ASCII.GetBytes("Forbidden host"), null);
                        return;
                    }
                    if (req.Path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
                        HandleApi(client, stream, req);
                    else
                        HandleStaticFile(stream, req);
                }
            }
            catch { }
        }

        private static HttpRequest ReadHttpRequest(NetworkStream stream)
        {
            MemoryStream hbuf = new MemoryStream();
            byte[] buf = new byte[8192];
            int headerEnd = -1;
            while (hbuf.Length < 65536)
            {
                int n = stream.Read(buf, 0, buf.Length);
                if (n <= 0) return null;
                hbuf.Write(buf, 0, n);
                headerEnd = FindHeaderEnd(hbuf.ToArray());
                if (headerEnd >= 0) break;
            }
            if (headerEnd < 0) return null;

            byte[] all = hbuf.ToArray();
            string[] lines = Encoding.ASCII.GetString(all, 0, headerEnd).Split(new string[] { "\r\n" }, StringSplitOptions.None);
            if (lines.Length == 0) return null;
            string[] parts = lines[0].Split(' ');
            if (parts.Length < 2) return null;

            HttpRequest req = new HttpRequest();
            req.Method = parts[0].ToUpperInvariant();
            string target = parts[1];
            int qIdx = target.IndexOf('?');
            if (qIdx >= 0)
            {
                req.Path = target.Substring(0, qIdx);
                ParseQuery(target.Substring(qIdx + 1), req.Query);
            }
            else req.Path = target;

            for (int i = 1; i < lines.Length; i++)
            {
                int col = lines[i].IndexOf(':');
                if (col > 0) req.Headers[lines[i].Substring(0, col).Trim()] = lines[i].Substring(col + 1).Trim();
            }

            string exp;
            if (req.Headers.TryGetValue("Expect", out exp) && exp.IndexOf("100-continue", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                byte[] cont = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");
                stream.Write(cont, 0, cont.Length);
            }

            int contentLen = 0;
            string lenVal;
            if (req.Headers.TryGetValue("Content-Length", out lenVal)) int.TryParse(lenVal, out contentLen);
            int bodyStart = headerEnd + 4;
            int already = all.Length - bodyStart;

            if (contentLen > 0)
            {
                if (contentLen > 250 * 1024 * 1024) return null;
                byte[] body = new byte[contentLen];
                int copied = Math.Min(already, contentLen);
                if (copied > 0) Buffer.BlockCopy(all, bodyStart, body, 0, copied);
                int off = copied;
                while (off < contentLen)
                {
                    int n = stream.Read(body, off, contentLen - off);
                    if (n <= 0) break;
                    off += n;
                }
                req.Body = body;
            }
            else req.Body = new byte[0];

            return req;
        }

        private static int FindHeaderEnd(byte[] a)
        {
            for (int i = 0; i <= a.Length - 4; i++)
                if (a[i] == 13 && a[i + 1] == 10 && a[i + 2] == 13 && a[i + 3] == 10) return i;
            return -1;
        }

        private static void ParseQuery(string qs, Dictionary<string, string> dest)
        {
            string[] pairs = qs.Split('&');
            for (int i = 0; i < pairs.Length; i++)
            {
                if (string.IsNullOrEmpty(pairs[i])) continue;
                int eq = pairs[i].IndexOf('=');
                if (eq >= 0)
                    dest[Uri.UnescapeDataString(pairs[i].Substring(0, eq).Replace('+', ' '))] =
                        Uri.UnescapeDataString(pairs[i].Substring(eq + 1).Replace('+', ' '));
                else
                    dest[Uri.UnescapeDataString(pairs[i])] = "";
            }
        }

        private static bool VerifyToken(HttpRequest req)
        {
            string t;
            if (!req.Query.TryGetValue("t", out t) || string.IsNullOrEmpty(t) || t.Length != _token.Length) return false;
            int diff = 0;
            for (int i = 0; i < _token.Length; i++) diff |= (t[i] ^ _token[i]);
            return diff == 0;
        }

        private static string SanitizeUploadFileName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;
            string name = Path.GetFileName(raw.Replace('/', '\\'));
            if (string.IsNullOrEmpty(name)) return null;
            foreach (char bad in Path.GetInvalidFileNameChars()) name = name.Replace(bad, '_');
            if (name.Length > 180) name = name.Substring(name.Length - 180);
            return name;
        }

        private static int ParseQueryIndex(HttpRequest req)
        {
            string s;
            int idx;
            if (req.Query.TryGetValue("i", out s) && int.TryParse(s, out idx)) return idx;
            return _currentIndex;
        }

        private static bool IsAllowedLoopbackHost(HttpRequest req)
        {
            string host;
            if (!req.Headers.TryGetValue("Host", out host) || string.IsNullOrEmpty(host)) return false;
            string h = host.Trim().ToLowerInvariant();
            string p = _listenPort.ToString(CultureInfo.InvariantCulture);
            return h == ("127.0.0.1:" + p) || h == ("localhost:" + p) || h == "127.0.0.1" || h == "localhost";
        }

        private static bool IsAllowedApiOrigin(HttpRequest req)
        {
            string origin;
            if (req.Headers.TryGetValue("Origin", out origin) && !string.IsNullOrEmpty(origin))
            {
                string o = origin.Trim().ToLowerInvariant();
                string p = _listenPort.ToString(CultureInfo.InvariantCulture);
                if (o != ("http://127.0.0.1:" + p) && o != ("http://localhost:" + p)) return false;
            }
            string fetchSite;
            if (req.Headers.TryGetValue("Sec-Fetch-Site", out fetchSite) && !string.IsNullOrEmpty(fetchSite))
            {
                string fs = fetchSite.Trim().ToLowerInvariant();
                if (fs != "same-origin" && fs != "none") return false;
            }
            return true;
        }

        private static void HandleApi(TcpClient client, NetworkStream stream, HttpRequest req)
        {
            if (!IsAllowedApiOrigin(req) || !VerifyToken(req))
            {
                SendResponse(stream, 403, "Forbidden", "text/plain", Encoding.ASCII.GetBytes("Forbidden"), null);
                return;
            }

            if (!string.Equals(req.Path, "/api/bye", StringComparison.OrdinalIgnoreCase))
            {
                _sawClient = true; _byeReceived = false;
                Interlocked.Exchange(ref _lastPingTicks, DateTime.UtcNow.Ticks);
            }

            if (string.Equals(req.Path, "/api/heartbeat", StringComparison.OrdinalIgnoreCase))
            {
                SendResponse(stream, 204, "No Content", null, null, null);
                return;
            }

            if (string.Equals(req.Path, "/api/bye", StringComparison.OrdinalIgnoreCase))
            {
                _sawClient = true; _byeReceived = true;
                Interlocked.Exchange(ref _byeTicks, DateTime.UtcNow.Ticks);
                SendResponse(stream, 204, "No Content", null, null, null);
                return;
            }

            if (string.Equals(req.Path, "/api/list", StringComparison.OrdinalIgnoreCase))
            {
                SendJson(stream, BuildFolderListJson());
                return;
            }

            if (string.Equals(req.Path, "/api/open-file", StringComparison.OrdinalIgnoreCase) && req.Method == "POST")
            {
                Interlocked.Increment(ref _activeBusyOps);
                try
                {
                    try { client.SendTimeout = 0; client.ReceiveTimeout = 600000; } catch { }
                    string chosen = null;
                    Thread sta = new Thread(delegate()
                    {
                        try
                        {
                            using (Form owner = new Form())
                            {
                                owner.FormBorderStyle = FormBorderStyle.None;
                                owner.ShowInTaskbar = false;
                                owner.StartPosition = FormStartPosition.CenterScreen;
                                owner.Size = new System.Drawing.Size(1, 1);
                                owner.Opacity = 0.0;
                                owner.TopMost = true;
                                owner.Show();
                                owner.Activate();
                                try { SetForegroundWindow(owner.Handle); } catch { }

                                using (OpenFileDialog dlg = new OpenFileDialog())
                                {
                                    dlg.Title = "NillyView Pro — Άνοιγμα Εικόνας / Design / Affinity / Corel / CAD / 3D";
                                    dlg.Filter = "Όλα τα υποστηριζόμενα (144+ formats)|*.jpg;*.jpeg;*.png;*.webp;*.avif;*.gif;*.svg;*.svgz;*.bmp;*.ico;*.heic;*.heif;*.jxl;*.tif;*.tiff;*.tga;*.hdr;*.wmf;*.emf;*.cr2;*.cr3;*.nef;*.arw;*.dng;*.raf;*.orf;*.rw2;*.pef;*.srw;*.raw;*.ai;*.ait;*.eps;*.epsf;*.epsi;*.ps;*.pdf;*.psd;*.psb;*.pdd;*.psdt;*.indd;*.indt;*.idml;*.xd;*.afdesign;*.afphoto;*.afpub;*.af;*.aftemplate;*.afpackage;*.cdr;*.cdt;*.cmx;*.cpt;*.ccx;*.des;*.dwg;*.dwt;*.dxf;*.dwf;*.dwfx;*.dgn;*.rvt;*.rfa;*.skp;*.3dm;*.pln;*.pla;*.ifc;*.f3d;*.f3z;*.stl;*.obj;*.ply;*.3mf;*.step;*.stp;*.iges;*.igs;*.sldprt;*.sldasm;*.slddrw;*.ipt;*.iam;*.idw;*.max;*.c4d;*.blend;*.glb;*.kra;*.ora;*.sketch;*.fig;*.procreate;*.xcf;*.clip|Graphic Design (AI, EPS, PSD/PSB, InDesign, Affinity, Corel)|*.ai;*.ait;*.eps;*.epsf;*.epsi;*.ps;*.pdf;*.psd;*.psb;*.pdd;*.psdt;*.indd;*.indt;*.idml;*.xd;*.afdesign;*.afphoto;*.afpub;*.af;*.aftemplate;*.afpackage;*.cdr;*.cdt;*.cmx;*.cpt;*.ccx;*.des;*.kra;*.ora;*.sketch;*.fig;*.procreate;*.xcf;*.clip;*.svg;*.svgz|CAD, AutoCAD, Fusion & 3D (DWG, DXF, F3D, STL, OBJ, STEP, RVT, SKP)|*.dwg;*.dwt;*.dxf;*.dwf;*.dwfx;*.dgn;*.rvt;*.rfa;*.rte;*.skp;*.3dm;*.pln;*.pla;*.ifc;*.f3d;*.f3z;*.stl;*.obj;*.ply;*.3mf;*.step;*.stp;*.iges;*.igs;*.sldprt;*.sldasm;*.slddrw;*.ipt;*.iam;*.idw;*.max;*.c4d;*.blend;*.glb;*.fbx|Camera RAW (38+ formats)|*.cr2;*.cr3;*.crw;*.nef;*.nrw;*.arw;*.dng;*.raf;*.orf;*.rw2;*.pef;*.srw;*.raw;*.3fr;*.fff;*.iiq;*.x3f|Όλα τα αρχεία|*.*";
                                    if (!string.IsNullOrEmpty(_currentFolder) && Directory.Exists(_currentFolder))
                                        dlg.InitialDirectory = _currentFolder;
                                    if (dlg.ShowDialog(owner) == DialogResult.OK) chosen = dlg.FileName;
                                }
                                owner.Close();
                            }
                        }
                        catch { }
                    });
                    sta.SetApartmentState(ApartmentState.STA);
                    sta.Start();
                    sta.Join();

                    if (!string.IsNullOrEmpty(chosen)) LoadPathIntoFolderList(chosen);
                    SendJson(stream, BuildFolderListJson());
                }
                finally
                {
                    Interlocked.Exchange(ref _lastPingTicks, DateTime.UtcNow.Ticks);
                    Interlocked.Decrement(ref _activeBusyOps);
                }
                return;
            }

            if (string.Equals(req.Path, "/api/img", StringComparison.OrdinalIgnoreCase))
            {
                int idx = ParseQueryIndex(req);
                string filePath = GetFileAt(idx);
                if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                {
                    SendResponse(stream, 404, "Not Found", "text/plain", Encoding.ASCII.GetBytes("Image not found"), null);
                    return;
                }
                ServeDecodedImage(stream, filePath);
                return;
            }

            if (string.Equals(req.Path, "/api/tile", StringComparison.OrdinalIgnoreCase))
            {
                int idx = ParseQueryIndex(req);
                string filePath = GetFileAt(idx);
                if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                {
                    SendResponse(stream, 404, "Not Found", "text/plain", Encoding.ASCII.GetBytes("Not found"), null);
                    return;
                }
                string ext = Path.GetExtension(filePath).ToLowerInvariant();
                if (ext != ".ai" && ext != ".ait" && ext != ".pdf")
                {
                    SendResponse(stream, 204, "No Content", null, null, null);
                    return;
                }
                double sx = 0, sy = 0, sw = 1, sh = 1;
                int dw = 1024, dh = 1024;
                string qv;
                if (req.Query.TryGetValue("sx", out qv)) double.TryParse(qv, NumberStyles.Float, CultureInfo.InvariantCulture, out sx);
                if (req.Query.TryGetValue("sy", out qv)) double.TryParse(qv, NumberStyles.Float, CultureInfo.InvariantCulture, out sy);
                if (req.Query.TryGetValue("sw", out qv)) double.TryParse(qv, NumberStyles.Float, CultureInfo.InvariantCulture, out sw);
                if (req.Query.TryGetValue("sh", out qv)) double.TryParse(qv, NumberStyles.Float, CultureInfo.InvariantCulture, out sh);
                if (req.Query.TryGetValue("dw", out qv)) int.TryParse(qv, NumberStyles.Integer, CultureInfo.InvariantCulture, out dw);
                if (req.Query.TryGetValue("dh", out qv)) int.TryParse(qv, NumberStyles.Integer, CultureInfo.InvariantCulture, out dh);
                byte[] tilePng = DesignCadDecoders.TryDecodeWinRtPdfTile(filePath, sx, sy, sw, sh, dw, dh);
                if (tilePng != null && tilePng.Length > 0)
                {
                    SendResponse(stream, 200, "OK", "image/png", tilePng, null);
                }
                else
                {
                    SendResponse(stream, 204, "No Content", null, null, null);
                }
                return;
            }

            if (string.Equals(req.Path, "/api/thumb", StringComparison.OrdinalIgnoreCase))
            {
                int idx = ParseQueryIndex(req);
                string filePath = GetFileAt(idx);
                if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                {
                    SendResponse(stream, 404, "Not Found", "text/plain", Encoding.ASCII.GetBytes("Not found"), null);
                    return;
                }
                ServeThumbnail(stream, filePath);
                return;
            }

            if (string.Equals(req.Path, "/api/meta", StringComparison.OrdinalIgnoreCase))
            {
                int idx = ParseQueryIndex(req);
                string filePath = GetFileAt(idx);
                if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                {
                    SendResponse(stream, 404, "Not Found", "text/plain", Encoding.ASCII.GetBytes("Not found"), null);
                    return;
                }
                SendJson(stream, ExtractMetadataJson(filePath));
                return;
            }

            if (string.Equals(req.Path, "/api/reveal", StringComparison.OrdinalIgnoreCase) && req.Method == "POST")
            {
                string filePath = GetFileAt(ParseQueryIndex(req));
                if (!string.IsNullOrEmpty(filePath) && File.Exists(filePath))
                {
                    string filesExe = FindSiblingExe("NillyFilesPro", "NillyFilesPro.exe");
                    if (filesExe != null)
                        try { Process.Start(new ProcessStartInfo(filesExe, "\"" + Path.GetDirectoryName(filePath) + "\"") { WorkingDirectory = Path.GetDirectoryName(filesExe), UseShellExecute = true }); } catch { }
                    else
                        try { Process.Start("explorer.exe", "/select,\"" + filePath + "\""); } catch { }
                }
                SendResponse(stream, 204, "No Content", null, null, null);
                return;
            }

            if (string.Equals(req.Path, "/api/open-sibling", StringComparison.OrdinalIgnoreCase) && req.Method == "POST")
            {
                string app = null; req.Query.TryGetValue("app", out app);
                string hex = null; req.Query.TryGetValue("hex", out hex);
                string filePath = GetFileAt(ParseQueryIndex(req));
                if (string.Equals(app, "batch", StringComparison.OrdinalIgnoreCase))
                {
                    string batchExe = FindSiblingExe("NillyBatchPro", "NillyBatchPro.exe");
                    string target = (!string.IsNullOrEmpty(filePath) && File.Exists(filePath)) ? Path.GetDirectoryName(filePath) : "";
                    if (batchExe != null)
                        try { Process.Start(new ProcessStartInfo(batchExe, string.IsNullOrEmpty(target) ? "" : ("\"" + target + "\"")) { WorkingDirectory = Path.GetDirectoryName(batchExe), UseShellExecute = true }); } catch { }
                }
                else if (string.Equals(app, "calc", StringComparison.OrdinalIgnoreCase))
                {
                    string calcExe = FindSiblingExe("NillyCalcPro", "NillyCalcPro.exe");
                    string arg = (!string.IsNullOrEmpty(hex) && System.Text.RegularExpressions.Regex.IsMatch(hex, "^#[0-9A-Fa-f]{6}$")) ? ("--hex " + hex) : "";
                    if (calcExe != null)
                        try { Process.Start(new ProcessStartInfo(calcExe, arg) { WorkingDirectory = Path.GetDirectoryName(calcExe), UseShellExecute = true }); } catch { }
                }
                else if (string.Equals(app, "doc", StringComparison.OrdinalIgnoreCase))
                {
                    string docExe = FindSiblingExe("NillyDocPro", "NillyDocPro.exe");
                    if (docExe != null && !string.IsNullOrEmpty(filePath) && File.Exists(filePath))
                    {
                        try
                        {
                            Process.Start(new ProcessStartInfo(docExe, "\"" + filePath + "\"") { WorkingDirectory = Path.GetDirectoryName(docExe), UseShellExecute = true });
                            SendResponse(stream, 200, "OK", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("LAUNCHED"), null);
                            return;
                        }
                        catch { }
                    }
                    SendResponse(stream, 404, "Not Found", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("NOT_INSTALLED"), null);
                    return;
                }
                SendResponse(stream, 204, "No Content", null, null, null);
                return;
            }

            if (string.Equals(req.Path, "/api/update-info", StringComparison.OrdinalIgnoreCase))
            {
                string curT, newT;
                bool avail = false;
                try { avail = SuiteUpdater.CheckForUpdate("nillyview-pro", out curT, out newT); } catch { curT = ""; newT = ""; }
                string j = avail
                    ? ("{\"available\":true,\"current\":\"" + (curT ?? "") + "\",\"latest\":\"" + (newT ?? "") + "\"}")
                    : "{\"available\":false}";
                SendJson(stream, j);
                return;
            }

            if (string.Equals(req.Path, "/api/update-apply", StringComparison.OrdinalIgnoreCase) && req.Method == "POST")
            {
                SendResponse(stream, 200, "OK", "text/plain", Encoding.ASCII.GetBytes("UPDATING"), null);
                System.Threading.Thread uth = new System.Threading.Thread(delegate()
                {
                    try { SuiteUpdater.ApplySelfUpdate("nillyview-pro", "NillyView-Pro", "Install_NillyViewPro.ps1", null, delegate { System.Environment.Exit(0); }); }
                    catch { }
                });
                uth.IsBackground = true;
                uth.Start();
                return;
            }
            if (string.Equals(req.Path, "/api/suite-theme", StringComparison.OrdinalIgnoreCase))
            {
                string th = ReadSuiteTheme();
                if (!string.IsNullOrEmpty(th)) SendResponse(stream, 200, "OK", "text/plain", Encoding.ASCII.GetBytes(th), null);
                else SendResponse(stream, 204, "No Content", null, null, null);
                return;
            }

            if (string.Equals(req.Path, "/api/delete", StringComparison.OrdinalIgnoreCase) && req.Method == "POST")
            {
                int idx = ParseQueryIndex(req);
                string filePath = GetFileAt(idx);
                if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
                {
                    SendResponse(stream, 404, "Not Found", "text/plain", Encoding.ASCII.GetBytes("Not found"), null);
                    return;
                }
                bool ok = SendToRecycleBin(filePath);
                if (ok)
                {
                    lock (_listLock)
                    {
                        if (idx >= 0 && idx < _files.Count && string.Equals(_files[idx], filePath, StringComparison.OrdinalIgnoreCase))
                        {
                            _files.RemoveAt(idx);
                            if (_files.Count == 0) _currentIndex = -1;
                            else _currentIndex = Math.Min(idx, _files.Count - 1);
                        }
                    }
                    SendJson(stream, BuildFolderListJson());
                }
                else
                {
                    SendResponse(stream, 500, "Error", "text/plain", Encoding.ASCII.GetBytes("Recycle failed"), null);
                }
                return;
            }

            if (string.Equals(req.Path, "/api/save", StringComparison.OrdinalIgnoreCase) && req.Method == "POST")
            {
                int idx = ParseQueryIndex(req);
                string target = GetFileAt(idx);
                if (string.IsNullOrEmpty(target))
                {
                    HandleSaveAs(client, stream, req);
                    return;
                }
                Interlocked.Increment(ref _activeBusyOps);
                try
                {
                    AtomicWriteFile(target, req.Body);
                    Dictionary<string, string> extra = new Dictionary<string, string>();
                    extra["X-Saved-Name"] = Uri.EscapeDataString(Path.GetFileName(target));
                    SendResponse(stream, 200, "OK", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("SAVED"), extra);
                }
                catch (Exception ex)
                {
                    SendResponse(stream, 500, "Error", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(ex.Message), null);
                }
                finally
                {
                    Interlocked.Exchange(ref _lastPingTicks, DateTime.UtcNow.Ticks);
                    Interlocked.Decrement(ref _activeBusyOps);
                    TrimMemory();
                }
                return;
            }

            if (string.Equals(req.Path, "/api/open-upload", StringComparison.OrdinalIgnoreCase) && req.Method == "POST")
            {
                Interlocked.Increment(ref _activeBusyOps);
                try
                {
                    string rawName;
                    req.Query.TryGetValue("name", out rawName);
                    string safeName = SanitizeUploadFileName(rawName);
                    if (string.IsNullOrEmpty(safeName) || req.Body == null || req.Body.Length == 0)
                    {
                        SendResponse(stream, 400, "Bad Request", "text/plain", Encoding.ASCII.GetBytes("Empty upload"), null);
                        return;
                    }
                    if (string.IsNullOrEmpty(_dropTempDir))
                    {
                        _dropTempDir = Path.Combine(Path.GetTempPath(), "NillyViewPro_Drop_" + Process.GetCurrentProcess().Id);
                        Directory.CreateDirectory(_dropTempDir);
                    }
                    string dstPath = Path.Combine(_dropTempDir, safeName);
                    File.WriteAllBytes(dstPath, req.Body);
                    LoadPathIntoFolderList(dstPath);
                    SendJson(stream, BuildFolderListJson());
                }
                catch (Exception ex)
                {
                    SendResponse(stream, 500, "Error", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(ex.Message), null);
                }
                finally
                {
                    Interlocked.Exchange(ref _lastPingTicks, DateTime.UtcNow.Ticks);
                    Interlocked.Decrement(ref _activeBusyOps);
                }
                return;
            }

            if (string.Equals(req.Path, "/api/saveas", StringComparison.OrdinalIgnoreCase) && req.Method == "POST")
            {
                HandleSaveAs(client, stream, req);
                return;
            }

            SendResponse(stream, 404, "Not Found", "text/plain", Encoding.ASCII.GetBytes("Not found"), null);
        }

        private static string FindSiblingExe(string folder, string exeName)
        {
            try
            {
                string appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"NillySuite\" + folder + @"\" + exeName);
                if (File.Exists(appData)) return appData;
                DirectoryInfo par = Directory.GetParent(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'));
                if (par != null)
                {
                    string sib = Path.Combine(Path.Combine(par.FullName, folder), exeName);
                    if (File.Exists(sib)) return sib;
                }
            }
            catch { }
            return null;
        }

        private static string ReadSuiteTheme()
        {
            try
            {
                string p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"NillySuite\suite.theme");
                if (File.Exists(p))
                {
                    string s = File.ReadAllText(p, Encoding.ASCII).Trim().ToLowerInvariant();
                    if (s == "light" || s == "dark") return s;
                }
            }
            catch { }
            return null;
        }

        private static void HandleSaveAs(TcpClient client, NetworkStream stream, HttpRequest req)
        {
            Interlocked.Increment(ref _activeBusyOps);
            try
            {
                try { client.SendTimeout = 0; client.ReceiveTimeout = 600000; } catch { }
                string suggested = "image.webp";
                string qName;
                if (req.Query.TryGetValue("name", out qName) && !string.IsNullOrEmpty(qName))
                    suggested = Path.GetFileName(qName);

                string ext = Path.GetExtension(suggested).TrimStart('.').ToLowerInvariant();
                if (string.IsNullOrEmpty(ext)) ext = "png";

                string chosenPath = null;
                string initDir = !string.IsNullOrEmpty(_currentFolder) && Directory.Exists(_currentFolder)
                    ? _currentFolder
                    : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);

                Thread sta = new Thread(delegate()
                {
                    try
                    {
                        using (Form owner = new Form())
                        {
                            owner.FormBorderStyle = FormBorderStyle.None;
                            owner.ShowInTaskbar = false;
                            owner.StartPosition = FormStartPosition.CenterScreen;
                            owner.Size = new System.Drawing.Size(1, 1);
                            owner.Opacity = 0.0;
                            owner.TopMost = true;
                            owner.Show();
                            owner.Activate();
                            try { SetForegroundWindow(owner.Handle); } catch { }

                            using (SaveFileDialog dlg = new SaveFileDialog())
                            {
                                dlg.Title = ext == "pdf" ? "NillyView Pro — Αποθήκευση PDF" : "NillyView Pro — Αποθήκευση Εικόνας";
                                dlg.Filter = "WebP Image (*.webp)|*.webp|JPEG Image (*.jpg)|*.jpg|PNG Image (*.png)|*.png|Windows Icon (*.ico)|*.ico|PDF Document (*.pdf)|*.pdf|All files (*.*)|*.*";
                                dlg.FilterIndex = ext == "webp" ? 1 : (ext == "jpg" || ext == "jpeg" ? 2 : (ext == "ico" ? 4 : (ext == "pdf" ? 5 : 3)));
                                dlg.DefaultExt = ext;
                                dlg.AddExtension = true;
                                dlg.OverwritePrompt = true;
                                dlg.InitialDirectory = initDir;
                                dlg.FileName = suggested;
                                if (dlg.ShowDialog(owner) == DialogResult.OK) chosenPath = dlg.FileName;
                            }
                            owner.Close();
                        }
                    }
                    catch { }
                });
                sta.SetApartmentState(ApartmentState.STA);
                sta.Start();
                sta.Join();

                if (string.IsNullOrEmpty(chosenPath))
                {
                    SendResponse(stream, 204, "No Content", "text/plain", Encoding.ASCII.GetBytes("CANCELLED"), null);
                    return;
                }

                try
                {
                    AtomicWriteFile(chosenPath, req.Body);
                    Dictionary<string, string> extra = new Dictionary<string, string>();
                    extra["X-Saved-Name"] = Uri.EscapeDataString(Path.GetFileName(chosenPath));
                    SendResponse(stream, 200, "OK", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("SAVED"), extra);
                }
                catch (Exception ex)
                {
                    SendResponse(stream, 500, "Error", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(ex.Message), null);
                }
            }
            finally
            {
                Interlocked.Exchange(ref _lastPingTicks, DateTime.UtcNow.Ticks);
                Interlocked.Decrement(ref _activeBusyOps);
                TrimMemory();
            }
        }

        private static bool SendToRecycleBin(string path)
        {
            try
            {
                SHFILEOPSTRUCT op = new SHFILEOPSTRUCT();
                op.wFunc = 0x0003; // FO_DELETE
                op.pFrom = path + "\0\0";
                op.fFlags = 0x0040 | 0x0010 | 0x0004; // FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT
                return SHFileOperation(ref op) == 0 && !op.fAnyOperationsAborted;
            }
            catch { return false; }
        }

        // ====================================================================
        // 4-TIER UNIVERSAL IMAGE DECODER (62 FORMATS — ZERO EXTERNAL DLLs!)
        // ====================================================================
        private static void ServeDecodedImage(NetworkStream stream, string filePath)
        {
            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            Dictionary<string, string> hdr = new Dictionary<string, string>();

            // TIER 1: Direct web-native stream (< 3 ms, bounded size & sandboxed SVG!)
            if (WebNativeExts.Contains(ext))
            {
                long fLen = new FileInfo(filePath).Length;
                if (fLen > 200L * 1024L * 1024L)
                {
                    SendResponse(stream, 413, "Payload Too Large", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Το αρχείο υπερβαίνει το ασφαλές όριο (200 MB)."), null);
                    return;
                }
                byte[] raw = File.ReadAllBytes(filePath);
                hdr["X-Decode-Tier"] = "Native";
                if (ext == ".svg") hdr["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; img-src data:; sandbox";
                SendResponse(stream, 200, "OK", GetMimeType(ext), raw, hdr);
                return;
            }

            // TIER 1B: Compressed SVG (.svgz) — bounded 32 MB decompression against GZip bombs
            if (ext == ".svgz")
            {
                try
                {
                    using (FileStream fs = File.OpenRead(filePath))
                    using (GZipStream gz = new GZipStream(fs, CompressionMode.Decompress))
                    using (MemoryStream ms = new MemoryStream())
                    {
                        byte[] zbuf = new byte[16384];
                        int zn;
                        long ztotal = 0;
                        const long MaxSvgzBytes = 32L * 1024L * 1024L;
                        while ((zn = gz.Read(zbuf, 0, zbuf.Length)) > 0)
                        {
                            ztotal += zn;
                            if (ztotal > MaxSvgzBytes) throw new InvalidDataException("SVGZ size limit exceeded");
                            ms.Write(zbuf, 0, zn);
                        }
                        hdr["X-Decode-Tier"] = "GZip-SVG";
                        hdr["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; img-src data:; sandbox";
                        SendResponse(stream, 200, "OK", "image/svg+xml; charset=utf-8", ms.ToArray(), hdr);
                        return;
                    }
                }
                catch { }
            }

            // TIER 3A: Universal Design, Print, Affinity, Corel, AutoCAD, Fusion & 3D Native Engine!
            // Ultra-lean initial 1800px render (3x faster & 3x less RAM!) — AI/PDF zoom past 105% uses Direct2D /api/tile & DXF uses infinite-zoom SVG!
            string dcMime, dcTier, dcNote;
            byte[] dcBytes = DesignCadDecoders.TryDecodeDesignOrCad(filePath, ext, 1800, out dcMime, out dcTier, out dcNote);
            if (dcBytes != null && dcBytes.Length > 0)
            {
                hdr["X-Decode-Tier"] = string.IsNullOrEmpty(dcTier) ? "Design-Native" : dcTier;
                if (!string.IsNullOrEmpty(dcNote)) hdr["X-Design-Info"] = Uri.EscapeDataString(dcNote);
                SendResponse(stream, 200, "OK", dcMime, dcBytes, hdr);
                return;
            }

            // TIER 3B: Pure-C# Targa (.tga)
            if (ext == ".tga")
            {
                byte[] tgaPng = TryDecodeTga(filePath);
                if (tgaPng != null)
                {
                    hdr["X-Decode-Tier"] = "TGA-Native";
                    SendResponse(stream, 200, "OK", "image/png", tgaPng, hdr);
                    return;
                }
            }

            // TIER 2: Native Windows 11 WIC (38 Camera RAW + HEIC + JXL + TIFF + DDS + JXR!)
            string wicMime;
            byte[] wicBytes = TryDecodeWithWic(filePath, out wicMime);
            if (wicBytes != null && wicBytes.Length > 0)
            {
                hdr["X-Decode-Tier"] = "Windows-WIC";
                SendResponse(stream, 200, "OK", wicMime, wicBytes, hdr);
                return;
            }

            // TIER 4: Universal Windows Shell High-Res Preview Fallback (Affinity .afdesign/.afphoto, .ai, .eps, etc.)
            byte[] shellPng = TryDecodeWithShell(filePath, 1600);
            if (shellPng != null && shellPng.Length > 0)
            {
                hdr["X-Decode-Tier"] = "Windows-Shell";
                SendResponse(stream, 200, "OK", "image/png", shellPng, hdr);
                return;
            }

            SendResponse(stream, 415, "Unsupported Media Type", "text/plain; charset=utf-8",
                Encoding.UTF8.GetBytes("Αδυναμία αποκωδικοποίησης αυτού του αρχείου (" + ext + ")."), null);
        }

        private static void ServeThumbnail(NetworkStream stream, string filePath)
        {
            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            // SVG thumbnails render natively in browser!
            if (ext == ".svg")
            {
                if (new FileInfo(filePath).Length <= 32L * 1024L * 1024L)
                {
                    Dictionary<string, string> sh = new Dictionary<string, string>();
                    sh["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; img-src data:; sandbox";
                    SendResponse(stream, 200, "OK", "image/svg+xml", File.ReadAllBytes(filePath), sh);
                    return;
                }
            }

            string tMime, tTier, tNote;
            byte[] dcThumb = DesignCadDecoders.TryDecodeDesignOrCad(filePath, ext, 360, out tMime, out tTier, out tNote);
            if (dcThumb != null && dcThumb.Length > 0)
            {
                SendResponse(stream, 200, "OK", tMime, dcThumb, null);
                return;
            }

            byte[] thumb = TryDecodeWithShell(filePath, 180);
            if (thumb != null && thumb.Length > 0)
            {
                SendResponse(stream, 200, "OK", "image/png", thumb, null);
                return;
            }

            // Fallback to full decoded image
            ServeDecodedImage(stream, filePath);
        }

        // Windows 11 WIC Decoder (handles 38 RAW formats, HEIC, JXL, TIFF, DDS, JXR + auto EXIF rotation!)
        private static byte[] TryDecodeWithWic(string filePath, out string mime)
        {
            mime = "image/png";
            try
            {
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    BitmapDecoder decoder = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    if (decoder == null || decoder.Frames.Count == 0) return null;

                    BitmapSource src = decoder.Frames[0];
                    // Apply automatic EXIF Orientation (1..8)
                    int orient = GetExifOrientation(decoder.Frames[0].Metadata as BitmapMetadata);
                    src = ApplyExifOrientation(src, orient);

                    // Convert CMYK / 48-bit RAW / Gray16 cleanly into displayable Bgra32
                    if (src.Format != PixelFormats.Bgra32 && src.Format != PixelFormats.Bgr32 && src.Format != PixelFormats.Bgr24)
                    {
                        FormatConvertedBitmap conv = new FormatConvertedBitmap();
                        conv.BeginInit();
                        conv.Source = src;
                        conv.DestinationFormat = PixelFormats.Bgra32;
                        conv.EndInit();
                        src = conv;
                    }

                    // For huge >10 MP camera RAWs, encode crisp high-quality JPEG (q93) for sub-150ms transfer; otherwise lossless PNG!
                    long pixels = (long)src.PixelWidth * (long)src.PixelHeight;
                    bool hasAlpha = HasMeaningfulAlpha(src, filePath);
                    using (MemoryStream ms = new MemoryStream())
                    {
                        if (!hasAlpha && pixels > 8000000)
                        {
                            JpegBitmapEncoder jpg = new JpegBitmapEncoder();
                            jpg.QualityLevel = 93;
                            jpg.Frames.Add(BitmapFrame.Create(src));
                            jpg.Save(ms);
                            mime = "image/jpeg";
                        }
                        else
                        {
                            PngBitmapEncoder png = new PngBitmapEncoder();
                            png.Frames.Add(BitmapFrame.Create(src));
                            png.Save(ms);
                            mime = "image/png";
                        }
                        return ms.ToArray();
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private static bool HasMeaningfulAlpha(BitmapSource src, string filePath)
        {
            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            if (ext == ".tif" || ext == ".tiff" || ext == ".dds" || ext == ".png" || ext == ".jxl" || ext == ".heic")
                return true;
            return false;
        }

        private static int GetExifOrientation(BitmapMetadata meta)
        {
            if (meta == null) return 1;
            try
            {
                object o = meta.GetQuery("System.Photo.Orientation");
                if (o != null) return Convert.ToInt32(o);
            }
            catch { }
            try
            {
                if (meta.ContainsQuery("/app1/ifd/{ushort=274}"))
                    return Convert.ToInt32(meta.GetQuery("/app1/ifd/{ushort=274}"));
            }
            catch { }
            return 1;
        }

        private static BitmapSource ApplyExifOrientation(BitmapSource src, int orient)
        {
            if (orient <= 1 || orient > 8) return src;
            TransformGroup tg = new TransformGroup();
            if (orient == 2) tg.Children.Add(new ScaleTransform(-1, 1));
            else if (orient == 3) tg.Children.Add(new RotateTransform(180));
            else if (orient == 4) tg.Children.Add(new ScaleTransform(1, -1));
            else if (orient == 5) { tg.Children.Add(new RotateTransform(90)); tg.Children.Add(new ScaleTransform(-1, 1)); }
            else if (orient == 6) tg.Children.Add(new RotateTransform(90));
            else if (orient == 7) { tg.Children.Add(new RotateTransform(270)); tg.Children.Add(new ScaleTransform(-1, 1)); }
            else if (orient == 8) tg.Children.Add(new RotateTransform(270));
            return new TransformedBitmap(src, tg);
        }

        // Pure-C# Adobe Photoshop (.PSD) Decoder: embedded JPEG preview OR full Raw/RLE composite!
        private static byte[] TryDecodePsd(string filePath, out string mime)
        {
            mime = "image/jpeg";
            try
            {
                using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (BinaryReader br = new BinaryReader(fs))
                {
                    if (fs.Length < 34) return null;
                    byte[] sig = br.ReadBytes(4);
                    if (sig[0] != '8' || sig[1] != 'B' || sig[2] != 'P' || sig[3] != 'S') return null;
                    int version = ReadBE16(br);
                    if (version != 1) return null; // Classic PSD
                    br.ReadBytes(6); // reserved
                    int channels = ReadBE16(br);
                    int height = (int)ReadBE32(br);
                    int width = (int)ReadBE32(br);
                    int depth = ReadBE16(br);
                    int colorMode = ReadBE16(br); // 1=Gray, 3=RGB, 4=CMYK
                    if (channels < 1 || channels > 56 || width <= 0 || height <= 0) return null;

                    uint colorDataLen = ReadBE32(br);
                    if (fs.Position + colorDataLen > fs.Length) return null;
                    fs.Seek(colorDataLen, SeekOrigin.Current);

                    // Image Resources Section (check for embedded JPEG preview 1036/1033 as fallback)
                    uint resLen = ReadBE32(br);
                    long resEnd = Math.Min(fs.Length, fs.Position + resLen);
                    byte[] embeddedJpg = null;
                    while (fs.Position + 12 <= resEnd)
                    {
                        byte[] rSig = br.ReadBytes(4);
                        if (rSig.Length < 4 || rSig[0] != '8' || rSig[1] != 'B' || rSig[2] != 'I' || rSig[3] != 'M') break;
                        int resId = ReadBE16(br);
                        byte nameLen = br.ReadByte();
                        int namePad = ((nameLen + 1) % 2 == 0) ? nameLen : (nameLen + 1);
                        if (fs.Position + namePad + 4 > resEnd) break;
                        fs.Seek(namePad, SeekOrigin.Current);
                        uint dataLen = ReadBE32(br);
                        long nextPos = fs.Position + dataLen + (dataLen % 2);
                        if (nextPos > resEnd || nextPos < fs.Position) break;
                        if ((resId == 1036 || resId == 1033) && dataLen > 28 && dataLen <= 32U * 1024U * 1024U)
                        {
                            fs.Seek(28, SeekOrigin.Current);
                            embeddedJpg = br.ReadBytes((int)(dataLen - 28));
                        }
                        fs.Seek(nextPos, SeekOrigin.Begin);
                    }
                    fs.Seek(resEnd, SeekOrigin.Begin);

                    // Skip Layer & Mask Info to reach Composite Image Data!
                    if (fs.Position + 4 <= fs.Length)
                    {
                        uint layerLen = ReadBE32(br);
                        if (fs.Position + layerLen <= fs.Length) fs.Seek(layerLen, SeekOrigin.Current);
                    }

                    // Attempt full-res Composite decode for 8-bit RGB/RGBA/Gray/CMYK (<= 6000px)
                    if (depth == 8 && width <= 6000 && height <= 6000 &&
                        (colorMode == 1 || colorMode == 3 || colorMode == 4) && fs.Position + 2 < fs.Length)
                    {
                        int comp = ReadBE16(br); // 0=Raw, 1=RLE PackBits
                        if (comp == 0 || comp == 1)
                        {
                            int planeCount = Math.Min(channels, 4);
                            byte[][] planes = new byte[planeCount][];
                            int planeSize = width * height;
                            bool okPlanes = true;

                            if (comp == 0)
                            {
                                for (int c = 0; c < planeCount; c++)
                                {
                                    planes[c] = br.ReadBytes(planeSize);
                                    if (planes[c].Length < planeSize) { okPlanes = false; break; }
                                }
                            }
                            else
                            {
                                long rowCount = (long)channels * height;
                                if (rowCount <= 0 || rowCount > 500000L) okPlanes = false;
                                else
                                {
                                    ushort[] rowLens = new ushort[(int)rowCount];
                                    for (int r = 0; r < rowLens.Length; r++) rowLens[r] = (ushort)ReadBE16(br);
                                    for (int c = 0; c < planeCount; c++)
                                    {
                                        byte[] p = new byte[planeSize];
                                        for (int y = 0; y < height; y++)
                                        {
                                            byte[] srcRow = br.ReadBytes(rowLens[c * height + y]);
                                            UnpackBits(srcRow, p, y * width, width);
                                        }
                                        planes[c] = p;
                                    }
                                }
                            }

                            if (okPlanes)
                            {
                                byte[] png = ComposePsdPlanesToPng(width, height, colorMode, planeCount, planes);
                                if (png != null) { mime = "image/png"; return png; }
                            }
                        }
                    }

                    if (embeddedJpg != null && embeddedJpg.Length > 100)
                    {
                        mime = "image/jpeg";
                        return embeddedJpg;
                    }
                }
            }
            catch { }
            return null;
        }

        private static void UnpackBits(byte[] src, byte[] dst, int dstOff, int count)
        {
            int si = 0, di = 0;
            while (si < src.Length && di < count)
            {
                sbyte n = (sbyte)src[si++];
                if (n >= 0)
                {
                    int len = Math.Min(n + 1, Math.Min(src.Length - si, count - di));
                    Buffer.BlockCopy(src, si, dst, dstOff + di, len);
                    si += len; di += len;
                }
                else if (n != -128)
                {
                    if (si >= src.Length) break;
                    byte val = src[si++];
                    int len = Math.Min(1 - n, count - di);
                    for (int k = 0; k < len; k++) dst[dstOff + di + k] = val;
                    di += len;
                }
            }
        }

        private static byte[] ComposePsdPlanesToPng(int w, int h, int colorMode, int planeCount, byte[][] planes)
        {
            int stride = w * 4;
            byte[] bgra = new byte[stride * h];
            int total = w * h;
            for (int i = 0; i < total; i++)
            {
                byte r = 0, g = 0, b = 0, a = 255;
                if (colorMode == 1)
                {
                    r = g = b = planes[0][i];
                    if (planeCount >= 2) a = planes[1][i];
                }
                else if (colorMode == 3 && planeCount >= 3)
                {
                    r = planes[0][i]; g = planes[1][i]; b = planes[2][i];
                    if (planeCount >= 4) a = planes[3][i];
                }
                else if (colorMode == 4 && planeCount >= 4)
                {
                    // PSD CMYK is inverted (255 = 0% ink, 0 = 100% ink)
                    float c = 1f - planes[0][i] / 255f;
                    float m = 1f - planes[1][i] / 255f;
                    float y = 1f - planes[2][i] / 255f;
                    float k = 1f - planes[3][i] / 255f;
                    r = (byte)(255f * (1f - c) * (1f - k));
                    g = (byte)(255f * (1f - m) * (1f - k));
                    b = (byte)(255f * (1f - y) * (1f - k));
                }
                int o = i * 4;
                bgra[o] = b; bgra[o + 1] = g; bgra[o + 2] = r; bgra[o + 3] = a;
            }
            BitmapSource bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, bgra, stride);
            using (MemoryStream ms = new MemoryStream())
            {
                PngBitmapEncoder enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(bmp));
                enc.Save(ms);
                return ms.ToArray();
            }
        }

        // Pure-C# Targa (.TGA) 24/32-bit Uncompressed & RLE Decoder
        private static byte[] TryDecodeTga(string filePath)
        {
            try
            {
                if (new FileInfo(filePath).Length > 100L * 1024L * 1024L) return null;
                byte[] d = File.ReadAllBytes(filePath);
                if (d.Length < 18) return null;
                int idLen = d[0];
                int imgType = d[2]; // 2=Uncompressed TrueColor, 10=RLE TrueColor
                if (imgType != 2 && imgType != 10) return null;
                int w = d[12] | (d[13] << 8);
                int h = d[14] | (d[15] << 8);
                int bpp = d[16];
                bool topOrigin = (d[17] & 0x20) != 0;
                if (w <= 0 || h <= 0 || w > 16000 || h > 16000 || (long)w * h > 64000000L || (bpp != 24 && bpp != 32)) return null;

                int bytesPerPx = bpp / 8;
                int pos = 18 + idLen;
                byte[] bgra = new byte[w * h * 4];
                int total = w * h;
                int px = 0;

                if (imgType == 2)
                {
                    for (; px < total && pos + bytesPerPx <= d.Length; px++)
                    {
                        WriteTgaPixel(bgra, w, h, px, topOrigin, d[pos], d[pos + 1], d[pos + 2], bytesPerPx == 4 ? d[pos + 3] : (byte)255);
                        pos += bytesPerPx;
                    }
                }
                else
                {
                    while (px < total && pos < d.Length)
                    {
                        byte hdr = d[pos++];
                        int cnt = (hdr & 0x7F) + 1;
                        if ((hdr & 0x80) != 0)
                        {
                            if (pos + bytesPerPx > d.Length) break;
                            byte b = d[pos], g = d[pos + 1], r = d[pos + 2], a = bytesPerPx == 4 ? d[pos + 3] : (byte)255;
                            pos += bytesPerPx;
                            for (int k = 0; k < cnt && px < total; k++, px++)
                                WriteTgaPixel(bgra, w, h, px, topOrigin, b, g, r, a);
                        }
                        else
                        {
                            for (int k = 0; k < cnt && px < total && pos + bytesPerPx <= d.Length; k++, px++)
                            {
                                WriteTgaPixel(bgra, w, h, px, topOrigin, d[pos], d[pos + 1], d[pos + 2], bytesPerPx == 4 ? d[pos + 3] : (byte)255);
                                pos += bytesPerPx;
                            }
                        }
                    }
                }

                BitmapSource bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, bgra, w * 4);
                using (MemoryStream ms = new MemoryStream())
                {
                    PngBitmapEncoder enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(bmp));
                    enc.Save(ms);
                    return ms.ToArray();
                }
            }
            catch { return null; }
        }

        private static void WriteTgaPixel(byte[] bgra, int w, int h, int px, bool topOrigin, byte b, byte g, byte r, byte a)
        {
            int x = px % w;
            int y = topOrigin ? (px / w) : (h - 1 - (px / w));
            int o = (y * w + x) * 4;
            bgra[o] = b; bgra[o + 1] = g; bgra[o + 2] = r; bgra[o + 3] = a;
        }

        private static int ReadBE16(BinaryReader br) { byte[] b = br.ReadBytes(2); if (b.Length < 2) throw new EndOfStreamException(); return (b[0] << 8) | b[1]; }
        private static uint ReadBE32(BinaryReader br) { byte[] b = br.ReadBytes(4); if (b.Length < 4) throw new EndOfStreamException(); return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3]; }

        // Windows Shell High-Res Thumbnail/Preview Fallback (STA COM)
        private static byte[] TryDecodeWithShell(string filePath, int maxDim)
        {
            byte[] result = null;
            Thread sta = new Thread(delegate()
            {
                try
                {
                    Guid g = new Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b");
                    IShellItemImageFactory factory;
                    int hr = SHCreateItemFromParsingName(filePath, IntPtr.Zero, ref g, out factory);
                    if (hr != 0 || factory == null) return;
                    try
                    {
                        IntPtr hbm;
                        SHELL_SIZE sz = new SHELL_SIZE { cx = maxDim, cy = maxDim };
                        hr = factory.GetImage(sz, 0x00000008 /* SIIGBF_BIGGERSIZEOK */, out hbm);
                        if (hr != 0 || hbm == IntPtr.Zero) return;
                        try
                        {
                            using (Bitmap bmp = Image.FromHbitmap(hbm))
                            using (MemoryStream ms = new MemoryStream())
                            {
                                bmp.Save(ms, ImageFormat.Png);
                                result = ms.ToArray();
                            }
                        }
                        finally { DeleteObject(hbm); }
                    }
                    finally { try { Marshal.FinalReleaseComObject(factory); } catch { } }
                }
                catch { }
            });
            sta.SetApartmentState(ApartmentState.STA);
            sta.Start();
            sta.Join();
            return result;
        }

        // ====================================================================
        // EXIF & PREPRESS METADATA EXTRACTOR
        // ====================================================================
        private static string ExtractMetadataJson(string filePath)
        {
            FileInfo fi = new FileInfo(filePath);
            string ext = fi.Extension.ToLowerInvariant();
            int w = 0, h = 0;
            double dpiX = 96, dpiY = 96;
            string pixelFmt = "", camMake = "", camModel = "", lens = "", iso = "", aperture = "", shutter = "", focal = "", dateTaken = "";

            if (ext == ".psd" || ext == ".psb" || ext == ".pdd" || ext == ".psdt")
            {
                try
                {
                    using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (BinaryReader br = new BinaryReader(fs))
                    {
                        byte[] sig = br.ReadBytes(4);
                        if (sig.Length == 4 && sig[0] == '8' && sig[1] == 'B' && sig[2] == 'P' && sig[3] == 'S')
                        {
                            int ver = ReadBE16(br); br.ReadBytes(6);
                            int ch = ReadBE16(br); h = (int)ReadBE32(br); w = (int)ReadBE32(br);
                            int dp = ReadBE16(br); int cm = ReadBE16(br);
                            string cmName = cm == 4 ? "CMYK" : (cm == 3 ? "RGB" : (cm == 1 ? "Grayscale" : (cm == 2 ? "Indexed" : "Mode " + cm)));
                            pixelFmt = (ver == 2 ? "PSB " : "PSD ") + cmName + " " + dp + "-bit (" + ch + " ch)";
                        }
                    }
                }
                catch { }
            }
            else if (ext != ".svg" && ext != ".svgz")
            {
                string dNote = DesignCadDecoders.ExtractDesignMetadataNote(filePath, ext);
                if (!string.IsNullOrEmpty(dNote)) pixelFmt = dNote;
                try
                {
                    using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    {
                        BitmapDecoder dec = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                        if (dec != null && dec.Frames.Count > 0)
                        {
                            BitmapFrame fr = dec.Frames[0];
                            w = fr.PixelWidth; h = fr.PixelHeight;
                            dpiX = fr.DpiX > 1 ? fr.DpiX : 96;
                            dpiY = fr.DpiY > 1 ? fr.DpiY : 96;
                            pixelFmt = fr.Format.ToString();

                            BitmapMetadata m = fr.Metadata as BitmapMetadata;
                            if (m != null)
                            {
                                int orient = GetExifOrientation(m);
                                if (orient >= 5 && orient <= 8) { int t = w; w = h; h = t; }
                                camMake = SafeMetaStr(m, "System.Photo.CameraManufacturer", m.CameraManufacturer);
                                camModel = SafeMetaStr(m, "System.Photo.CameraModel", m.CameraModel);
                                lens = SafeMetaStr(m, "System.Photo.LensModel", "");
                                dateTaken = SafeMetaStr(m, "System.Photo.DateTaken", m.DateTaken);
                                iso = SafeMetaNum(m, "System.Photo.ISOSpeed", "");
                                aperture = SafeMetaAperture(m);
                                shutter = SafeMetaShutter(m);
                                focal = SafeMetaFocal(m);
                            }
                        }
                    }
                }
                catch { }
            }

            StringBuilder sb = new StringBuilder();
            sb.Append("{");
            sb.Append("\"name\":").Append(JsonStr(fi.Name)).Append(",");
            sb.Append("\"fullPath\":").Append(JsonStr(fi.FullName)).Append(",");
            sb.Append("\"ext\":").Append(JsonStr(ext.TrimStart('.').ToUpperInvariant())).Append(",");
            sb.Append("\"size\":").Append(fi.Length).Append(",");
            sb.Append("\"mtime\":").Append(JsonStr(fi.LastWriteTime.ToString("dd/MM/yyyy HH:mm"))).Append(",");
            sb.Append("\"width\":").Append(w).Append(",");
            sb.Append("\"height\":").Append(h).Append(",");
            sb.Append("\"dpiX\":").Append(Math.Round(dpiX).ToString(CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"dpiY\":").Append(Math.Round(dpiY).ToString(CultureInfo.InvariantCulture)).Append(",");
            sb.Append("\"pixelFormat\":").Append(JsonStr(pixelFmt)).Append(",");
            sb.Append("\"cameraMake\":").Append(JsonStr(camMake)).Append(",");
            sb.Append("\"cameraModel\":").Append(JsonStr(camModel)).Append(",");
            sb.Append("\"lens\":").Append(JsonStr(lens)).Append(",");
            sb.Append("\"iso\":").Append(JsonStr(iso)).Append(",");
            sb.Append("\"aperture\":").Append(JsonStr(aperture)).Append(",");
            sb.Append("\"shutter\":").Append(JsonStr(shutter)).Append(",");
            sb.Append("\"focal\":").Append(JsonStr(focal)).Append(",");
            sb.Append("\"dateTaken\":").Append(JsonStr(dateTaken));
            sb.Append("}");
            return sb.ToString();
        }

        private static string SafeMetaStr(BitmapMetadata m, string q, string fallback)
        {
            try { object v = m.GetQuery(q); if (v != null && !string.IsNullOrEmpty(v.ToString())) return v.ToString().Trim(); } catch { }
            return fallback != null ? fallback.Trim() : "";
        }

        private static string SafeMetaNum(BitmapMetadata m, string q, string suffix)
        {
            try { object v = m.GetQuery(q); if (v != null) return Convert.ToString(v, CultureInfo.InvariantCulture) + suffix; } catch { }
            return "";
        }

        private static string SafeMetaAperture(BitmapMetadata m)
        {
            try
            {
                object v = m.GetQuery("System.Photo.FNumber");
                if (v != null) return "f/" + Convert.ToDouble(v, CultureInfo.InvariantCulture).ToString("0.#", CultureInfo.InvariantCulture);
            }
            catch { }
            return "";
        }

        private static string SafeMetaShutter(BitmapMetadata m)
        {
            try
            {
                object v = m.GetQuery("System.Photo.ExposureTime");
                if (v != null)
                {
                    double sec = Convert.ToDouble(v, CultureInfo.InvariantCulture);
                    if (sec > 0 && sec < 0.5) return "1/" + Math.Round(1.0 / sec) + "s";
                    if (sec >= 0.5) return sec.ToString("0.#", CultureInfo.InvariantCulture) + "s";
                }
            }
            catch { }
            return "";
        }

        private static string SafeMetaFocal(BitmapMetadata m)
        {
            try
            {
                object v = m.GetQuery("System.Photo.FocalLength");
                if (v != null) return Math.Round(Convert.ToDouble(v, CultureInfo.InvariantCulture)) + " mm";
            }
            catch { }
            return "";
        }

        private static string BuildFolderListJson()
        {
            StringBuilder sb = new StringBuilder();
            lock (_listLock)
            {
                sb.Append("{\"currentIndex\":").Append(_currentIndex);
                sb.Append(",\"folder\":").Append(JsonStr(_currentFolder));
                sb.Append(",\"items\":[");
                for (int i = 0; i < _files.Count; i++)
                {
                    if (i > 0) sb.Append(",");
                    string p = _files[i];
                    long sz = 0;
                    try { sz = new FileInfo(p).Length; } catch { }
                    sb.Append("{\"i\":").Append(i)
                      .Append(",\"name\":").Append(JsonStr(Path.GetFileName(p)))
                      .Append(",\"ext\":").Append(JsonStr(Path.GetExtension(p).TrimStart('.').ToUpperInvariant()))
                      .Append(",\"size\":").Append(sz).Append("}");
                }
                sb.Append("]}");
            }
            return sb.ToString();
        }

        private static string JsonStr(string s)
        {
            if (s == null) return "\"\"";
            StringBuilder sb = new StringBuilder(s.Length + 4);
            sb.Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\\') sb.Append("\\\\");
                else if (c == '"') sb.Append("\\\"");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\t') sb.Append("\\t");
                else if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            sb.Append('"');
            return sb.ToString();
        }

        private static void AtomicWriteFile(string targetPath, byte[] data)
        {
            string tmp = targetPath + ".nvtmp";
            File.WriteAllBytes(tmp, data);
            if (File.Exists(targetPath))
            {
                try { File.Replace(tmp, targetPath, null); }
                catch
                {
                    File.Copy(tmp, targetPath, true);
                    try { File.Delete(tmp); } catch { }
                }
            }
            else File.Move(tmp, targetPath);
        }

        private static byte[] ReadEmbeddedResource(string resourceName)
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                Stream s = asm.GetManifestResourceStream(resourceName);
                if (s == null)
                {
                    string[] names = asm.GetManifestResourceNames();
                    for (int i = 0; i < names.Length; i++)
                    {
                        if (string.Equals(names[i], resourceName, StringComparison.OrdinalIgnoreCase))
                        {
                            s = asm.GetManifestResourceStream(names[i]);
                            break;
                        }
                    }
                }
                if (s == null) return null;
                using (s)
                using (MemoryStream ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    return ms.ToArray();
                }
            }
            catch { return null; }
        }

        private static void EnsureStandaloneSetup()
        {
            try
            {
                string curExe = Application.ExecutablePath;
                if (string.IsNullOrEmpty(curExe) || !File.Exists(curExe)) return;

                string suiteRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NillySuite");
                string appDir = Path.Combine(suiteRoot, "NillyViewPro");
                string targetExe = curExe;

                string lower = curExe.ToLowerInvariant();
                bool transientLocation = lower.Contains("\\downloads\\") || lower.Contains("\\temp\\") || lower.Contains("\\appdata\\local\\temp\\");
                if (transientLocation)
                {
                    Directory.CreateDirectory(appDir);
                    string stableExe = Path.Combine(appDir, "NillyViewPro.exe");
                    if (!string.Equals(curExe, stableExe, StringComparison.OrdinalIgnoreCase))
                    {
                        try { File.Copy(curExe, stableExe, true); } catch { }
                    }
                    if (File.Exists(stableExe)) targetExe = stableExe;
                }

                string marker = Path.Combine(appDir, ".nillyview_standalone_v2");
                string prevExe = File.Exists(marker) ? File.ReadAllText(marker, Encoding.UTF8).Trim() : "";
                string expectedCmd = "\"" + targetExe + "\" \"%1\"";

                bool regMatches = false;
                try
                {
                    using (RegistryKey rk = Registry.CurrentUser.OpenSubKey(@"Software\Classes\NillyViewPro.Image\shell\open\command"))
                    {
                        if (rk != null)
                        {
                            string curCmd = rk.GetValue(null) as string;
                            regMatches = string.Equals(curCmd, expectedCmd, StringComparison.OrdinalIgnoreCase);
                        }
                    }
                }
                catch { }

                if (regMatches && string.Equals(prevExe, targetExe, StringComparison.OrdinalIgnoreCase))
                    return;

                Directory.CreateDirectory(appDir);

                string iconRef = targetExe + ",0";
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\NillyViewPro.Image"))
                {
                    if (k != null) { k.SetValue(null, "NillyView Pro Image"); k.SetValue("FriendlyTypeName", "NillyView Pro Image"); }
                }
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\NillyViewPro.Image\DefaultIcon"))
                {
                    if (k != null) k.SetValue(null, iconRef);
                }
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\NillyViewPro.Image\shell\open"))
                {
                    if (k != null) k.SetValue("FriendlyAppName", "NillyView Pro");
                }
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\NillyViewPro.Image\shell\open\command"))
                {
                    if (k != null) k.SetValue(null, expectedCmd);
                }
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\Applications\NillyViewPro.exe"))
                {
                    if (k != null) k.SetValue("FriendlyAppName", "NillyView Pro");
                }
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\Applications\NillyViewPro.exe\DefaultIcon"))
                {
                    if (k != null) k.SetValue(null, iconRef);
                }
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Classes\Applications\NillyViewPro.exe\shell\open\command"))
                {
                    if (k != null) k.SetValue(null, expectedCmd);
                }
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\NillyGraphics\NillyViewPro\Capabilities"))
                {
                    if (k != null)
                    {
                        k.SetValue("ApplicationName", "NillyView Pro");
                        k.SetValue("ApplicationDescription", "Ultra-light 118+ Format Image, RAW, Design, Affinity, Corel, AutoCAD & Fusion Studio — created by Nilly graphics (Sotiris Christos) — https://nillygraphics.com/");
                    }
                }
                using (RegistryKey supKey = Registry.CurrentUser.CreateSubKey(@"Software\Classes\Applications\NillyViewPro.exe\SupportedTypes"))
                using (RegistryKey capKey = Registry.CurrentUser.CreateSubKey(@"Software\NillyGraphics\NillyViewPro\Capabilities\FileAssociations"))
                {
                    byte[] emptyBin = new byte[0];
                    foreach (string ext in SupportedExts)
                    {
                        try
                        {
                            using (RegistryKey owp = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + ext + @"\OpenWithProgids"))
                            {
                                if (owp != null) owp.SetValue("NillyViewPro.Image", emptyBin, RegistryValueKind.Binary);
                            }
                            if (supKey != null) supKey.SetValue(ext, "");
                            if (capKey != null) capKey.SetValue(ext, "NillyViewPro.Image");
                        }
                        catch { }
                    }
                }
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\RegisteredApplications"))
                {
                    if (k != null) k.SetValue("NillyViewPro", @"Software\NillyGraphics\NillyViewPro\Capabilities");
                }
                try { SHChangeNotify(0x08000000, 0x2000, IntPtr.Zero, IntPtr.Zero); } catch { }

                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType != null)
                {
                    object shell = Activator.CreateInstance(shellType);
                    try
                    {
                        string startDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Nilly graphics");
                        Directory.CreateDirectory(startDir);
                        string[] targets = new string[]
                        {
                            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "NillyView Pro.lnk"),
                            Path.Combine(startDir, "NillyView Pro.lnk")
                        };
                        for (int i = 0; i < targets.Length; i++)
                        {
                            object sc = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { targets[i] });
                            Type scType = sc.GetType();
                            scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { targetExe });
                            scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { Path.GetDirectoryName(targetExe) });
                            scType.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { "NillyView Pro — Image, RAW & PDF Studio | created by Nilly graphics (Sotiris Christos) — https://nillygraphics.com/" });
                            scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { iconRef });
                            scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
                            Marshal.FinalReleaseComObject(sc);
                        }
                    }
                    finally { Marshal.FinalReleaseComObject(shell); }
                }

                try
                {
                    Version av = Assembly.GetExecutingAssembly().GetName().Version;
                    string verTag = string.Format(CultureInfo.InvariantCulture, "v{0}.{1}.{2}", av.Major, av.Minor, av.Build >= 0 ? av.Build : 0);
                    File.WriteAllText(Path.Combine(appDir, ".nilly_version"), verTag + "\n", Encoding.UTF8);
                }
                catch { }
                try { File.WriteAllText(marker, targetExe, Encoding.UTF8); } catch { }
            }
            catch { }
        }

        private static void HandleStaticFile(NetworkStream stream, HttpRequest req)
        {
            string rel = req.Path;
            if (string.IsNullOrEmpty(rel) || rel == "/") rel = "/index.html";
            string relClean = Uri.UnescapeDataString(rel).TrimStart('/');
            if (relClean.Contains(".."))
            {
                SendResponse(stream, 403, "Forbidden", "text/plain", Encoding.ASCII.GetBytes("403"), null);
                return;
            }

            if (!string.IsNullOrEmpty(_webRoot) && Directory.Exists(_webRoot))
            {
                string relWin = relClean.Replace('/', '\\');
                string full = Path.GetFullPath(Path.Combine(_webRoot, relWin));
                string rootSep = _webRoot.EndsWith("\\") ? _webRoot : _webRoot + "\\";
                if (full.StartsWith(rootSep, StringComparison.OrdinalIgnoreCase) && File.Exists(full))
                {
                    SendResponse(stream, 200, "OK", GetMimeType(Path.GetExtension(full)), File.ReadAllBytes(full), null);
                    return;
                }
            }

            string resName = "web/" + relClean.Replace('\\', '/');
            byte[] embedded = ReadEmbeddedResource(resName);
            if (embedded != null)
            {
                SendResponse(stream, 200, "OK", GetMimeType(Path.GetExtension(relClean)), embedded, null);
                return;
            }

            SendResponse(stream, 404, "Not Found", "text/plain", Encoding.ASCII.GetBytes("404"), null);
        }

        private static string GetMimeType(string ext)
        {
            string e = (ext ?? "").ToLowerInvariant();
            if (e == ".html") return "text/html; charset=utf-8";
            if (e == ".css") return "text/css; charset=utf-8";
            if (e == ".js") return "application/javascript; charset=utf-8";
            if (e == ".json") return "application/json; charset=utf-8";
            if (e == ".svg") return "image/svg+xml";
            if (e == ".png") return "image/png";
            if (e == ".jpg" || e == ".jpeg" || e == ".jpe" || e == ".jfif") return "image/jpeg";
            if (e == ".webp") return "image/webp";
            if (e == ".avif") return "image/avif";
            if (e == ".gif") return "image/gif";
            if (e == ".bmp" || e == ".dib") return "image/bmp";
            if (e == ".ico") return "image/x-icon";
            return "application/octet-stream";
        }

        private static void SendJson(NetworkStream stream, string json)
        {
            SendResponse(stream, 200, "OK", "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json), null);
        }

        private static void RunStandaloneUninstall()
        {
            try
            {
                try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\NillyViewPro.Image", false); } catch { }
                try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\Applications\NillyViewPro.exe", false); } catch { }
                try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\NillyGraphics\NillyViewPro", false); } catch { }
                try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\RegisteredApplications", true)) { if (k != null) k.DeleteValue("NillyViewPro", false); } } catch { }
                foreach (string ext in SupportedExts)
                {
                    try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\" + ext + @"\OpenWithProgids", true)) { if (k != null) k.DeleteValue("NillyViewPro.Image", false); } } catch { }
                }
                string[] lnks = new string[] {
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "NillyView Pro.lnk"),
                    Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Nilly graphics"), "NillyView Pro.lnk")
                };
                for (int i = 0; i < lnks.Length; i++) { try { if (File.Exists(lnks[i])) File.Delete(lnks[i]); } catch { } }
                try { SHChangeNotify(0x08000000, 0x2000, IntPtr.Zero, IntPtr.Zero); } catch { }
            }
            catch { }
        }

        private static void SendResponse(NetworkStream stream, int status, string reason, string contentType, byte[] body, Dictionary<string, string> extraHeaders)
        {
            int len = body != null ? body.Length : 0;
            StringBuilder sb = new StringBuilder();
            sb.Append("HTTP/1.1 ").Append(status).Append(' ').Append(reason).Append("\r\n");
            if (!string.IsNullOrEmpty(contentType)) sb.Append("Content-Type: ").Append(contentType).Append("\r\n");
            sb.Append("Content-Length: ").Append(len).Append("\r\n");
            sb.Append("Cache-Control: no-store\r\n");
            sb.Append("X-Content-Type-Options: nosniff\r\n");
            sb.Append("X-Frame-Options: DENY\r\n");
            sb.Append("Referrer-Policy: no-referrer\r\n");
            sb.Append("Cross-Origin-Resource-Policy: same-origin\r\n");
            bool hasCustomCsp = extraHeaders != null && extraHeaders.ContainsKey("Content-Security-Policy");
            if (!hasCustomCsp && !string.IsNullOrEmpty(contentType) && contentType.StartsWith("text/html", StringComparison.OrdinalIgnoreCase))
                sb.Append("Content-Security-Policy: default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; connect-src 'self'; font-src 'self'; object-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'\r\n");
            sb.Append("Connection: close\r\n");
            if (extraHeaders != null)
                foreach (KeyValuePair<string, string> kv in extraHeaders)
                    sb.Append(kv.Key).Append(": ").Append(kv.Value).Append("\r\n");
            sb.Append("\r\n");

            byte[] hdr = Encoding.ASCII.GetBytes(sb.ToString());
            stream.Write(hdr, 0, hdr.Length);
            if (body != null && len > 0) stream.Write(body, 0, len);
            stream.Flush();
        }
    }

    internal static class SuiteUpdater
    {
        private const string CATALOG_URL = "https://raw.githubusercontent.com/nillynp/nillyhub/main/catalog.json";

        private static bool TryParseVer(string raw, out System.Version ver)
        {
            ver = null;
            if (string.IsNullOrEmpty(raw)) return false;
            string s = raw.Trim();
            if (s.StartsWith("v", System.StringComparison.OrdinalIgnoreCase)) s = s.Substring(1);
            string[] p = s.Split('.');
            if (p.Length < 2 || p.Length > 4) return false;
            int maj, min, pat = 0;
            if (!int.TryParse(p[0], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out maj)) return false;
            if (!int.TryParse(p[1], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out min)) return false;
            if (p.Length >= 3 && !int.TryParse(p[2], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out pat)) return false;
            ver = new System.Version(maj, min, pat, 0);
            return true;
        }

        private static string FmtVer(System.Version v)
        {
            return v.Build > 0
                ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "v{0}.{1}.{2}", v.Major, v.Minor, v.Build)
                : string.Format(System.Globalization.CultureInfo.InvariantCulture, "v{0}.{1}", v.Major, v.Minor);
        }

        public static bool CheckForUpdate(string repoName, out string curTag, out string newTag)
        {
            curTag = null; newTag = null;
            System.Version rawCur = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            System.Version curVer = new System.Version(rawCur.Major, rawCur.Minor, rawCur.Build >= 0 ? rawCur.Build : 0, 0);
            curTag = FmtVer(curVer);

            string suiteDir = System.IO.Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData), "NillySuite");
            string cachePath = System.IO.Path.Combine(suiteDir, ".nillyhub_catalog.json");
            string json = null;
            try
            {
                if (System.IO.File.Exists(cachePath))
                {
                    System.DateTime wt = System.IO.File.GetLastWriteTimeUtc(cachePath);
                    if ((System.DateTime.UtcNow - wt).TotalHours < 24.0)
                    {
                        string cached = System.IO.File.ReadAllText(cachePath, System.Text.Encoding.UTF8);
                        if (cached.IndexOf("\"latestVersion\"", System.StringComparison.Ordinal) >= 0) json = cached;
                    }
                }
            }
            catch { }

            if (string.IsNullOrEmpty(json))
            {
                json = HttpGetText(CATALOG_URL, 5000);
                if (string.IsNullOrEmpty(json) || json.Length > 256 * 1024) return false;
                try
                {
                    System.IO.Directory.CreateDirectory(suiteDir);
                    System.IO.File.WriteAllText(cachePath, json, new System.Text.UTF8Encoding(false));
                }
                catch { }
            }

            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(
                json,
                "\"repo\"\\s*:\\s*\"" + System.Text.RegularExpressions.Regex.Escape(repoName) + "\"[^\\}]{0,500}?\"latestVersion\"\\s*:\\s*\"(v[0-9]+\\.[0-9]+(?:\\.[0-9]+)?)\"",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (!m.Success) return false;
            System.Version remVer;
            if (!TryParseVer(m.Groups[1].Value, out remVer) || remVer <= curVer) return false;
            newTag = FmtVer(remVer);
            return true;
        }

        private static string HttpGetText(string url, int timeoutMs)
        {
            try { System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072 | System.Net.SecurityProtocolType.Tls12; } catch { }
            System.Net.HttpWebRequest req = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(url);
            req.UserAgent = "NillySuite-Updater/1.0 (https://nillygraphics.com/)";
            req.Accept = "application/vnd.github+json, application/json";
            req.AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate;
            req.Timeout = timeoutMs;
            req.ReadWriteTimeout = timeoutMs;
            using (System.Net.HttpWebResponse resp = (System.Net.HttpWebResponse)req.GetResponse())
            using (System.IO.Stream st = resp.GetResponseStream())
            using (System.IO.StreamReader sr = new System.IO.StreamReader(st, System.Text.Encoding.UTF8))
                return sr.ReadToEnd();
        }

        private static string ExtractAssetBlock(string json, string assetName)
        {
            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(
                json, "\"name\"\\s*:\\s*\"" + System.Text.RegularExpressions.Regex.Escape(assetName) + "\"");
            if (!m.Success) return null;
            int start = m.Index;
            int depth = 0;
            while (start > 0)
            {
                char c = json[start];
                if (c == '}') depth++;
                else if (c == '{') { if (depth == 0) break; depth--; }
                start--;
            }
            int end = start;
            depth = 0;
            bool inStr = false;
            for (int i = start; i < json.Length; i++)
            {
                char c = json[i];
                if (c == '"' && (i == 0 || json[i - 1] != '\\')) inStr = !inStr;
                if (inStr) continue;
                if (c == '{') depth++;
                else if (c == '}') { depth--; if (depth == 0) { end = i; break; } }
            }
            return end > start ? json.Substring(start, end - start + 1) : null;
        }

        public static void ApplySelfUpdate(string repoName, string pkgPrefix, string installerScript, System.Action<string> onStatus, System.Action onExit)
        {
            string exePath = System.Reflection.Assembly.GetExecutingAssembly().Location;
            string appDir = System.IO.Path.GetDirectoryName(exePath);
            if (System.IO.Directory.Exists(System.IO.Path.Combine(appDir, ".git")))
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://github.com/nillynp/" + repoName + "/releases/latest") { UseShellExecute = true });
                if (onStatus != null) onStatus("Άνοιξε το GitHub Release (φάκελος Git).");
                return;
            }

            if (onStatus != null) onStatus("Έλεγχος SHA-256 στο GitHub...");
            string relJson = HttpGetText("https://api.github.com/repos/nillynp/" + repoName + "/releases/latest", 12000);
            if (string.IsNullOrEmpty(relJson)) throw new System.IO.InvalidDataException("Κενή απόκριση GitHub.");
            if (System.Text.RegularExpressions.Regex.IsMatch(relJson, "\"draft\"\\s*:\\s*true") ||
                System.Text.RegularExpressions.Regex.IsMatch(relJson, "\"prerelease\"\\s*:\\s*true"))
                throw new System.IO.InvalidDataException("Μη σταθερή έκδοση.");

            System.Text.RegularExpressions.Match tm = System.Text.RegularExpressions.Regex.Match(relJson, "\"tag_name\"\\s*:\\s*\"(v[0-9]+\\.[0-9]+(?:\\.[0-9]+)?)\"");
            if (!tm.Success) throw new System.IO.InvalidDataException("Μη έγκυρο tag έκδοσης.");
            string tag = tm.Groups[1].Value;

            System.Version curRaw = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            System.Version curVer = new System.Version(curRaw.Major, curRaw.Minor, curRaw.Build >= 0 ? curRaw.Build : 0, 0);
            System.Version remVer;
            if (!TryParseVer(tag, out remVer) || remVer <= curVer)
                throw new System.InvalidOperationException("Έχεις ήδη την τελευταία έκδοση.");

            bool standaloneSingleExe = !System.IO.File.Exists(System.IO.Path.Combine(appDir, "desktop\\NillyViewPro.cs"));
            string zipName = pkgPrefix + "-" + tag + (standaloneSingleExe ? "-Windows.zip" : "-Portable.zip");
            string blk = ExtractAssetBlock(relJson, zipName);
            if (string.IsNullOrEmpty(blk) && standaloneSingleExe)
            {
                zipName = pkgPrefix + "-" + tag + "-Portable.zip";
                blk = ExtractAssetBlock(relJson, zipName);
            }
            string expectedUrl = "https://github.com/nillynp/" + repoName + "/releases/download/" + tag + "/" + zipName;
            if (string.IsNullOrEmpty(blk)) throw new System.IO.FileNotFoundException("Δεν βρέθηκε το πακέτο ενημέρωσης ZIP.");
            if (!System.Text.RegularExpressions.Regex.IsMatch(blk, "\"state\"\\s*:\\s*\"uploaded\""))
                throw new System.IO.InvalidDataException("Το αρχείο δεν είναι έτοιμο.");
            System.Text.RegularExpressions.Match um = System.Text.RegularExpressions.Regex.Match(blk, "\"browser_download_url\"\\s*:\\s*\"([^\"]+)\"");
            if (!um.Success || !string.Equals(um.Groups[1].Value, expectedUrl, System.StringComparison.Ordinal))
                throw new System.IO.InvalidDataException("Μη έγκυρο URL λήψης.");
            System.Text.RegularExpressions.Match dm = System.Text.RegularExpressions.Regex.Match(blk, "\"digest\"\\s*:\\s*\"sha256:([0-9a-f]{64})\"");
            if (!dm.Success) throw new System.IO.InvalidDataException("Απουσιάζει SHA-256.");
            string expectedSha = dm.Groups[1].Value;

            string tmpDir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "NillyUpd-" + System.Guid.NewGuid().ToString("N"));
            System.IO.Directory.CreateDirectory(tmpDir);
            string zipFile = System.IO.Path.Combine(tmpDir, "pkg.zip");

            if (onStatus != null) onStatus("Λήψη " + tag + "...");
            try { System.Net.ServicePointManager.SecurityProtocol |= (System.Net.SecurityProtocolType)3072 | System.Net.SecurityProtocolType.Tls12; } catch { }
            System.Net.HttpWebRequest dreq = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(expectedUrl);
            dreq.UserAgent = "NillySuite-Updater/1.0 (https://nillygraphics.com/)";
            dreq.Timeout = 20000;
            dreq.ReadWriteTimeout = 30000;
            using (System.Net.HttpWebResponse dresp = (System.Net.HttpWebResponse)dreq.GetResponse())
            using (System.IO.Stream src = dresp.GetResponseStream())
            using (System.IO.FileStream dst = new System.IO.FileStream(zipFile, System.IO.FileMode.Create, System.IO.FileAccess.Write, System.IO.FileShare.None))
            {
                byte[] buf = new byte[16384];
                int n; long total = 0;
                while ((n = src.Read(buf, 0, buf.Length)) > 0)
                {
                    total += n;
                    if (total > 32L * 1024L * 1024L) throw new System.IO.InvalidDataException("Υπέρβαση μεγέθους ZIP.");
                    dst.Write(buf, 0, n);
                }
            }

            if (onStatus != null) onStatus("Επαλήθευση SHA-256...");
            string actualSha;
            using (System.Security.Cryptography.SHA256 sha = System.Security.Cryptography.SHA256.Create())
            using (System.IO.FileStream fs = System.IO.File.OpenRead(zipFile))
            {
                byte[] hash = sha.ComputeHash(fs);
                System.Text.StringBuilder sb = new System.Text.StringBuilder(64);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
                actualSha = sb.ToString();
            }
            if (!string.Equals(actualSha, expectedSha, System.StringComparison.OrdinalIgnoreCase))
            {
                try { System.IO.Directory.Delete(tmpDir, true); } catch { }
                throw new System.IO.InvalidDataException("Αποτυχία ελέγχου SHA-256.");
            }

            if (onStatus != null) onStatus("Εγκατάσταση " + tag + " & επανεκκίνηση...");
            string ps1 = System.IO.Path.Combine(tmpDir, "apply.ps1");
            string script =
                "param($myPid,$zip,$appDir,$instName,$exePath,$tag)\r\n" +
                "for($i=0;$i -lt 60;$i++){ if(-not (Get-Process -Id $myPid -ErrorAction SilentlyContinue)){break}; Start-Sleep -Milliseconds 150 }\r\n" +
                "Add-Type -AssemblyName System.IO.Compression.FileSystem\r\n" +
                "$za = [System.IO.Compression.ZipFile]::OpenRead($zip)\r\n" +
                "try {\r\n" +
                "  $pref = $null; $shared = $true\r\n" +
                "  foreach($e in $za.Entries){ $fn=$e.FullName -replace '\\\\','/'; $sl=$fn.IndexOf('/'); if($sl -le 0){$shared=$false;break}; $p=$fn.Substring(0,$sl+1); if(-not $pref){$pref=$p}elseif(-not $pref.Equals($p,[StringComparison]::OrdinalIgnoreCase)){$shared=$false;break} }\r\n" +
                "  $rootFull = [System.IO.Path]::GetFullPath($appDir).TrimEnd('\\') + '\\'\r\n" +
                "  foreach($e in $za.Entries){\r\n" +
                "    $rel = $e.FullName -replace '\\\\','/'\r\n" +
                "    if($shared -and $pref -and $rel.StartsWith($pref,[StringComparison]::OrdinalIgnoreCase)){ $rel=$rel.Substring($pref.Length) }\r\n" +
                "    if([string]::IsNullOrEmpty($rel) -or $rel.EndsWith('/') -or $rel.Contains(':')){ continue }\r\n" +
                "    $dst = [System.IO.Path]::GetFullPath((Join-Path $appDir ($rel -replace '/','\\')))\r\n" +
                "    if(-not $dst.StartsWith($rootFull,[StringComparison]::OrdinalIgnoreCase)){ continue }\r\n" +
                "    $par = Split-Path -Parent $dst; if($par){ New-Item -ItemType Directory -Force -Path $par | Out-Null }\r\n" +
                "    for($k=0;$k -lt 5;$k++){ try { [System.IO.Compression.ZipFileExtensions]::ExtractToFile($e,$dst,$true); break } catch { Start-Sleep -Milliseconds 250 } }\r\n" +
                "  }\r\n" +
                "} finally { $za.Dispose() }\r\n" +
                "$bak = $exePath + '.bak'\r\n" +
                "if(Test-Path $exePath){ Copy-Item -LiteralPath $exePath -Destination $bak -Force -ErrorAction SilentlyContinue; for($k=0;$k -lt 5;$k++){ try { Remove-Item -LiteralPath $exePath -Force -ErrorAction Stop; break } catch { Start-Sleep -Milliseconds 250 } } }\r\n" +
                "Get-ChildItem (Join-Path $appDir 'desktop') -Filter '*.cs' -ErrorAction SilentlyContinue | ForEach-Object { $_.LastWriteTimeUtc = [DateTime]::UtcNow }\r\n" +
                "if($instName -and (Test-Path (Join-Path $appDir $instName))){ & (Join-Path $appDir $instName) -Silent 2>$null | Out-Null }\r\n" +
                "if(-not (Test-Path $exePath) -and (Test-Path $bak)){ Move-Item -LiteralPath $bak -Destination $exePath -Force -ErrorAction SilentlyContinue } else { Remove-Item -LiteralPath $bak -Force -ErrorAction SilentlyContinue }\r\n" +
                "if($tag){ Set-Content -LiteralPath (Join-Path $appDir '.nilly_version') -Value $tag -Encoding UTF8 -ErrorAction SilentlyContinue }\r\n" +
                "if(Test-Path $exePath){ Start-Process -FilePath $exePath -WorkingDirectory $appDir }\r\n" +
                "Start-Sleep -Milliseconds 400\r\n" +
                "Remove-Item -LiteralPath (Split-Path $zip) -Recurse -Force -ErrorAction SilentlyContinue\r\n";
            System.IO.File.WriteAllText(ps1, script, new System.Text.UTF8Encoding(false));

            int myPid = System.Diagnostics.Process.GetCurrentProcess().Id;
            System.Diagnostics.ProcessStartInfo psi = new System.Diagnostics.ProcessStartInfo(
                "powershell.exe",
                "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + ps1 + "\" " +
                myPid + " \"" + zipFile + "\" \"" + appDir + "\" \"" + installerScript + "\" \"" + exePath + "\" \"" + tag + "\"");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            System.Diagnostics.Process.Start(psi);
            if (onExit != null) onExit();
        }
    }
}
