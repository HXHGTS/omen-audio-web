using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace DtsBridge
{
    sealed class DtsApi
    {
        [DllImport("combase.dll", PreserveSig = true)]
        static extern int RoInitialize(int initType);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        static extern IntPtr LoadLibraryEx(string path, IntPtr file, uint flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        static extern IntPtr GetProcAddress(IntPtr module, string name);

        [DllImport("combase.dll", PreserveSig = true, CharSet = CharSet.Unicode)]
        static extern int WindowsCreateString(string src, int len, out IntPtr hstr);

        [DllImport("combase.dll")]
        static extern int WindowsDeleteString(IntPtr hstr);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int DgafFn(IntPtr cls, out IntPtr factory);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int ActivateFn(IntPtr self, out IntPtr obj);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int QiFn(IntPtr self, ref Guid iid, out IntPtr ppv);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int NoArgBoolFn(IntPtr self, out byte result);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int NoArgIntFn(IntPtr self, out int result);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetterFn(IntPtr self, int control, out int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int SetterFn(IntPtr self, int control, int value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int ModeFn(IntPtr self, int mode);

        static readonly Guid IID = new Guid("050EFD17-16B7-3453-A00C-F0AF65530C2F");

        readonly object _gate = new object();
        IntPtr _iface;
        NoArgBoolFn _initialize;
        SetterFn _setControl;
        ModeFn _setMode;
        GetterFn _getControl;
        GetterFn _getMax;
        GetterFn _getMin;
        NoArgIntFn _getMode;
        NoArgIntFn _getFormFactor;

        public bool Connected { get; private set; }
        public string LastError { get; private set; } = "";

        static IntPtr Vtbl(IntPtr obj, int index)
        {
            IntPtr vtbl = Marshal.ReadIntPtr(obj);
            return Marshal.ReadIntPtr(vtbl, index * IntPtr.Size);
        }

        static T Del<T>(IntPtr obj, int index) where T : Delegate
            => (T)Marshal.GetDelegateForFunctionPointer(Vtbl(obj, index), typeof(T));

        public DtsApi(string dllPath, string className = "DTSApo4xWinRTComponent.DtsRpcInterface")
        {
            int hr = RoInitialize(1);
            if (hr != 0 && hr != 1)
            {
                LastError = "RoInitialize 0x" + hr.ToString("X8");
                return;
            }

            IntPtr module = LoadLibraryEx(dllPath, IntPtr.Zero, 0x00000008);
            if (module == IntPtr.Zero)
            {
                LastError = "LoadLibraryEx failed, err=" + Marshal.GetLastWin32Error() + " (" + dllPath + ")";
                return;
            }

            IntPtr proc = GetProcAddress(module, "DllGetActivationFactory");
            if (proc == IntPtr.Zero)
            {
                LastError = "DllGetActivationFactory not exported";
                return;
            }

            var dgaf = (DgafFn)Marshal.GetDelegateForFunctionPointer(proc, typeof(DgafFn));
            WindowsCreateString(className, className.Length, out IntPtr hstr);
            hr = dgaf(hstr, out IntPtr factory);
            WindowsDeleteString(hstr);
            if (hr != 0 || factory == IntPtr.Zero)
            {
                LastError = "DllGetActivationFactory 0x" + hr.ToString("X8");
                return;
            }

            var activate = Del<ActivateFn>(factory, 6);
            hr = activate(factory, out IntPtr obj);
            if (hr != 0 || obj == IntPtr.Zero)
            {
                LastError = "ActivateInstance 0x" + hr.ToString("X8");
                return;
            }

            var qi = Del<QiFn>(obj, 0);
            Guid iid = IID;
            hr = qi(obj, ref iid, out _iface);
            if (hr != 0 || _iface == IntPtr.Zero)
            {
                LastError = "QueryInterface 0x" + hr.ToString("X8");
                return;
            }

            _initialize = Del<NoArgBoolFn>(_iface, 6 + 0);
            _setControl = Del<SetterFn>(_iface, 6 + 6);
            _setMode = Del<ModeFn>(_iface, 6 + 11);
            _getMax = Del<GetterFn>(_iface, 6 + 14);
            _getMin = Del<GetterFn>(_iface, 6 + 15);
            _getControl = Del<GetterFn>(_iface, 6 + 18);
            _getMode = Del<NoArgIntFn>(_iface, 6 + 22);
            _getFormFactor = Del<NoArgIntFn>(_iface, 6 + 29);

            byte ok;
            hr = _initialize(_iface, out ok);
            if (hr != 0 || ok == 0)
            {
                LastError = "InitializeConnection 0x" + hr.ToString("X8") + " result=" + ok;
                return;
            }

            Connected = true;
        }

        public bool GetControl(int id, out int value)
        {
            lock (_gate) { value = 0; return _getControl(_iface, id, out value) == 0; }
        }

        public bool GetMin(int id, out int value)
        {
            lock (_gate) { value = 0; return _getMin(_iface, id, out value) == 0; }
        }

        public bool GetMax(int id, out int value)
        {
            lock (_gate) { value = 0; return _getMax(_iface, id, out value) == 0; }
        }

        public bool SetControl(int id, int value)
        {
            lock (_gate) { return _setControl(_iface, id, value) == 0; }
        }

        public int GetMode()
        {
            lock (_gate)
            {
                int m;
                return _getMode(_iface, out m) == 0 ? m : -1;
            }
        }

        public int GetFormFactor()
        {
            lock (_gate)
            {
                int f;
                return _getFormFactor(_iface, out f) == 0 ? f : -1;
            }
        }

        public bool SetMode(int mode)
        {
            lock (_gate) { return _setMode(_iface, mode) == 0; }
        }
    }

    static class Program
    {
        // Controls exposed to the web page.
        static readonly int[] Ui =
        {
            12, 13,              // bass enable / level
            4, 5,                // dialogue enable / level
            8, 9,                // loudness enable / loudness
            2, 3,                // i3da enable / room
            78, 80, 81, 82, 83, 84, 85, 86, 87, 88, 89   // EQ enable + 10 bands
        };

        static readonly Dictionary<int, int[]> Ranges = new Dictionary<int, int[]>();
        static readonly Dictionary<int, int> Values = new Dictionary<int, int>();
        static readonly object CacheLock = new object();
        static int _mode = -1;
        static int _form = -1;

        static void Log(string message)
        {
            Console.WriteLine(message);
            try
            {
                string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine;
                File.AppendAllText(Path.Combine(AppContext.BaseDirectory, "bridge.log"), line);
            }
            catch { }
        }

        static DtsApi ConnectWithRetry(string lib, int attempts, int delayMs)
        {
            DtsApi api = null;
            for (int i = 1; i <= attempts; i++)
            {
                api = new DtsApi(lib);
                if (api.Connected) return api;
                Log("connect attempt " + i + "/" + attempts + " failed: " + api.LastError);
                if (i < attempts) Thread.Sleep(delayMs);
            }
            return api;
        }

        static void Main(string[] args)
        {
            int port = args.Length > 0 ? int.Parse(args[0]) : 17890;
            string lib = args.Length > 1 ? args[1] : FindDefaultLib();

            DtsApi api = ConnectWithRetry(lib, 30, 2000);
            if (api == null || !api.Connected)
            {
                Log("giving up: " + (api == null ? "unknown" : api.LastError));
                return;
            }

            SetRange(12, 0, 1);
            SetRange(4, 0, 1);
            SetRange(8, 0, 1);
            SetRange(2, 0, 1);
            SetRange(78, 0, 1);
            SetRange(13, 0, 50);
            SetRange(5, 0, 100);
            SetRange(3, 0, 2);

            foreach (int id in new[] { 9, 80, 81, 82, 83, 84, 85, 86, 87, 88, 89 })
            {
                int mn = 0, mx = 100;
                api.GetMin(id, out mn);
                api.GetMax(id, out mx);
                SetRange(id, mn, mx);
            }

            foreach (int id in Ui)
                if (api.GetControl(id, out int v))
                    lock (CacheLock) Values[id] = v;

            _mode = api.GetMode();
            _form = api.GetFormFactor();

            var refresher = new Thread(() => RefreshLoop(api)) { IsBackground = true };
            refresher.Start();

            Serve(port, api);
        }

        static void SetRange(int id, int min, int max)
        {
            if (max <= min) max = min + 1;
            Ranges[id] = new[] { min, max };
        }

        static void RefreshLoop(DtsApi api)
        {
            while (true)
            {
                foreach (int id in Ui)
                {
                    if (api.GetControl(id, out int v))
                        lock (CacheLock) Values[id] = v;
                }
                int m = api.GetMode();
                int f = api.GetFormFactor();
                lock (CacheLock)
                {
                    if (m >= 0) _mode = m;
                    if (f >= 0) _form = f;
                }
                Thread.Sleep(250);
            }
        }

        static string FindDefaultLib()
        {
            string baseDir = AppContext.BaseDirectory;
            string[] candidates =
            {
                Path.Combine(baseDir, "lib", "DTSApo4xWinRTComponent.dll"),
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "lib", "DTSApo4xWinRTComponent.dll"))
            };
            foreach (string candidate in candidates)
                if (File.Exists(candidate)) return candidate;
            return candidates[0];
        }

        static void Serve(int port, DtsApi api)
        {
            var listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            Log("listening http://127.0.0.1:" + port + "/");
            while (true)
            {
                TcpClient client = listener.AcceptTcpClient();
                ThreadPool.QueueUserWorkItem(_ => Handle(client, api));
            }
        }

        static string ReadRequest(NetworkStream stream, out string method, out string path)
        {
            var buffer = new byte[16384];
            var head = new MemoryStream();
            int headerEnd = -1;

            while (headerEnd < 0)
            {
                int n = stream.Read(buffer, 0, buffer.Length);
                if (n <= 0) break;
                head.Write(buffer, 0, n);
                var text = Encoding.ASCII.GetString(head.ToArray());
                headerEnd = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            }

            string all = Encoding.ASCII.GetString(head.ToArray());
            if (headerEnd < 0) { method = path = ""; return ""; }

            string header = all.Substring(0, headerEnd);
            string[] lines = header.Split(new[] { "\r\n" }, StringSplitOptions.None);
            string[] first = lines[0].Split(' ');
            method = first.Length > 0 ? first[0] : "";
            path = first.Length > 1 ? first[1] : "/";
            int qIdx = path.IndexOf('?');
            if (qIdx >= 0) path = path.Substring(0, qIdx);

            int contentLength = 0;
            foreach (var line in lines)
            {
                if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                    int.TryParse(line.Substring(15).Trim(), out contentLength);
            }

            int bodyStart = headerEnd + 4;
            var body = new MemoryStream();
            if (all.Length > bodyStart)
            {
                byte[] rest = Encoding.ASCII.GetBytes(all.Substring(bodyStart));
                body.Write(rest, 0, rest.Length);
            }
            while (body.Length < contentLength)
            {
                int n = stream.Read(buffer, 0, buffer.Length);
                if (n <= 0) break;
                body.Write(buffer, 0, n);
            }

            byte[] bodyBytes = body.ToArray();
            int take = Math.Min(bodyBytes.Length, contentLength);
            return Encoding.UTF8.GetString(bodyBytes, 0, take);
        }

        static void Respond(NetworkStream stream, int status, string contentType, string body)
        {
            RespondBytes(stream, status, contentType + "; charset=utf-8", Encoding.UTF8.GetBytes(body), "");
        }

        static void RespondBytes(NetworkStream stream, int status, string contentType, byte[] payload, string extraHeaders)
        {
            string head =
                "HTTP/1.1 " + status + " " + (status == 200 ? "OK" : (status == 404 ? "Not Found" : "ERROR")) + "\r\n" +
                "Content-Type: " + contentType + "\r\n" +
                "Content-Length: " + payload.Length + "\r\n" +
                "Access-Control-Allow-Origin: *\r\n" +
                "Access-Control-Allow-Methods: GET, POST, OPTIONS\r\n" +
                "Access-Control-Allow-Headers: Content-Type\r\n" +
                "Access-Control-Allow-Private-Network: true\r\n" +
                extraHeaders +
                "Connection: close\r\n\r\n";
            byte[] headBytes = Encoding.ASCII.GetBytes(head);
            stream.Write(headBytes, 0, headBytes.Length);
            stream.Write(payload, 0, payload.Length);
        }

        static string ResolveAsset(string rel)
        {
            string baseDir = AppContext.BaseDirectory;
            string[] roots =
            {
                Path.Combine(baseDir, "assets"),
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "assets"))
            };
            string normRel = rel.Replace('/', Path.DirectorySeparatorChar);
            foreach (string root in roots)
            {
                if (!Directory.Exists(root)) continue;
                string fullRoot = Path.GetFullPath(root);
                if (!fullRoot.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal))
                    fullRoot += Path.DirectorySeparatorChar;
                string candidate = Path.GetFullPath(Path.Combine(fullRoot, normRel));
                if (candidate.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase) && File.Exists(candidate))
                    return candidate;
            }
            return null;
        }

        static string GetMimeType(string filePath)
        {
            switch (Path.GetExtension(filePath).ToLowerInvariant())
            {
                case ".webp": return "image/webp";
                case ".png": return "image/png";
                case ".jpg":
                case ".jpeg": return "image/jpeg";
                case ".svg": return "image/svg+xml";
                case ".gif": return "image/gif";
                case ".ico": return "image/x-icon";
                case ".css": return "text/css; charset=utf-8";
                case ".js": return "application/javascript; charset=utf-8";
                default: return "application/octet-stream";
            }
        }

        static void Handle(TcpClient client, DtsApi api)
        {
            try
            {
                using (client)
                using (var stream = client.GetStream())
                {
                    string body = ReadRequest(stream, out string method, out string path);

                    if (method == "OPTIONS")
                    {
                        Respond(stream, 200, "text/plain", "");
                        return;
                    }

                    if (method == "GET" && (path == "/" || path == "/index.html"))
                    {
                        string page = Path.Combine(AppContext.BaseDirectory, "page.html");
                        if (!File.Exists(page))
                        {
                            string devPage = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "page.html"));
                            if (File.Exists(devPage)) page = devPage;
                        }
                        Respond(stream, 200, "text/html", File.Exists(page) ? File.ReadAllText(page, Encoding.UTF8) : "page.html missing");
                        return;
                    }

                    if (method == "GET" && path == "/favicon.ico")
                    {
                        string fav = ResolveAsset("komi-favicon.png");
                        if (fav != null)
                        {
                            RespondBytes(stream, 200, "image/png", File.ReadAllBytes(fav), "Cache-Control: public, max-age=3600\r\n");
                            return;
                        }
                    }

                    if (method == "GET" && path.StartsWith("/assets/", StringComparison.Ordinal))
                    {
                        string rel = Uri.UnescapeDataString(path.Substring("/assets/".Length));
                        if (rel.Length > 0 && !rel.Contains("..") && !rel.Contains("\\") && !rel.Contains("\0"))
                        {
                            string filePath = ResolveAsset(rel);
                            if (filePath != null)
                            {
                                RespondBytes(stream, 200, GetMimeType(filePath), File.ReadAllBytes(filePath), "Cache-Control: public, max-age=3600\r\n");
                                return;
                            }
                        }
                        Respond(stream, 404, "text/plain", "not found");
                        return;
                    }

                    if (method == "GET" && path == "/api/state")
                    {
                        Respond(stream, 200, "application/json", BuildState());
                        return;
                    }

                    if (method == "POST" && path == "/api/control")
                    {
                        using (var doc = JsonDocument.Parse(body))
                        {
                            int id = doc.RootElement.GetProperty("id").GetInt32();
                            int value = doc.RootElement.GetProperty("value").GetInt32();
                            bool ok = api.SetControl(id, value);
                            int back;
                            if (api.GetControl(id, out back))
                                lock (CacheLock) Values[id] = back;
                            Respond(stream, 200, "application/json",
                                "{\"ok\":" + (ok ? "true" : "false") + ",\"id\":" + id + ",\"value\":" + back + "}");
                        }
                        return;
                    }

                    if (method == "POST" && path == "/api/mode")
                    {
                        using (var doc = JsonDocument.Parse(body))
                        {
                            int mode = doc.RootElement.GetProperty("mode").GetInt32();
                            bool ok = api.SetMode(mode);
                            int now = api.GetMode();
                            lock (CacheLock) { if (now >= 0) _mode = now; }
                            Respond(stream, 200, "application/json",
                                "{\"ok\":" + (ok ? "true" : "false") + ",\"mode\":" + now + "}");
                        }
                        return;
                    }

                    Respond(stream, 404, "text/plain", "not found");
                }
            }
            catch (Exception ex)
            {
                Log("request error: " + ex.Message);
            }
        }

        static string BuildState()
        {
            int mode, form;
            var snapshot = new Dictionary<int, int>();
            lock (CacheLock)
            {
                mode = _mode;
                form = _form;
                foreach (var kv in Values) snapshot[kv.Key] = kv.Value;
            }

            var sb = new StringBuilder();
            sb.Append("{\"connected\":true,\"mode\":").Append(mode);
            sb.Append(",\"formFactor\":").Append(form);
            sb.Append(",\"controls\":{");
            bool first = true;
            foreach (int id in Ui)
            {
                if (!snapshot.TryGetValue(id, out int value)) continue;
                int[] range = Ranges[id];
                if (!first) sb.Append(',');
                first = false;
                sb.Append('"').Append(id).Append("\":{\"value\":").Append(value)
                  .Append(",\"min\":").Append(range[0])
                  .Append(",\"max\":").Append(range[1]).Append('}');
            }
            sb.Append("}}");
            return sb.ToString();
        }
    }
}
