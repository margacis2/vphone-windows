using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Web.Script.Serialization;

namespace VPhoneLauncher {
    internal sealed class VphonedClient {
        private readonly int _port;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };

        public VphonedClient(int port) {
            _port = port;
        }

        public string HttpRaw(string method, string path, string body, int timeoutMs) {
            using (var client = new TcpClient()) {
                client.NoDelay = true;
                IAsyncResult ar = client.BeginConnect("127.0.0.1", _port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(Math.Min(timeoutMs, 3000))) {
                    throw new TimeoutException("vsock connect timed out");
                }
                client.EndConnect(ar);
                client.ReceiveTimeout = timeoutMs;
                client.SendTimeout = timeoutMs;

                NetworkStream s = client.GetStream();
                byte[] hello = Encoding.ASCII.GetBytes("CONNECT 1339\n");
                s.Write(hello, 0, hello.Length);

                var line = new List<byte>();
                while (true) {
                    int b = s.ReadByte();
                    if (b < 0) throw new IOException("the guest did not accept the connection (vphoned not up yet?)");
                    if (b == '\n') break;
                    line.Add((byte)b);
                }
                string ok = Encoding.ASCII.GetString(line.ToArray());
                if (!ok.StartsWith("OK")) throw new IOException("bridge said: " + ok);

                var head = new StringBuilder();
                head.Append(method).Append(' ').Append(path).Append(" HTTP/1.1\r\nHost: localhost\r\nConnection: close\r\n");
                byte[] data = new byte[0];
                if (!string.IsNullOrEmpty(body)) {
                    data = Encoding.UTF8.GetBytes(body);
                    head.Append("Content-Type: application/json\r\nContent-Length: ").Append(data.Length).Append("\r\n");
                }
                head.Append("\r\n");

                byte[] headBytes = Encoding.ASCII.GetBytes(head.ToString());
                byte[] fullReq = new byte[headBytes.Length + data.Length];
                Buffer.BlockCopy(headBytes, 0, fullReq, 0, headBytes.Length);
                if (data.Length > 0) Buffer.BlockCopy(data, 0, fullReq, headBytes.Length, data.Length);
                // Single write without half-close because vphoned drops half-closed connections.
                s.Write(fullReq, 0, fullReq.Length);
                s.Flush();

                using (var ms = new MemoryStream()) {
                    byte[] buf = new byte[65536];
                    int contentLen = -1;
                    int headerEnd = -1;
                    while (true) {
                        int n = 0;
                        try {
                            n = s.Read(buf, 0, buf.Length);
                        } catch (IOException) {
                            if (ms.Length > 0) break;
                            throw;
                        }
                        if (n <= 0) break;
                        ms.Write(buf, 0, n);
                        if (headerEnd < 0) {
                            string hdrScan = Encoding.ASCII.GetString(ms.GetBuffer(), 0, (int)ms.Length);
                            headerEnd = hdrScan.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                            if (headerEnd >= 0) {
                                contentLen = ParseContentLength(hdrScan.Substring(0, headerEnd));
                            }
                        }
                        if (headerEnd >= 0 && contentLen >= 0 && ms.Length >= headerEnd + 4 + contentLen) {
                            break;
                        }
                    }

                    string text = Encoding.UTF8.GetString(ms.ToArray());
                    int sep = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                    if (sep < 0) throw new IOException("incomplete HTTP reply");
                    return text.Substring(sep + 4);
                }
            }
        }

        private static int ParseContentLength(string headers) {
            foreach (string line in headers.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries)) {
                if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase)) {
                    int val;
                    if (int.TryParse(line.Substring(15).Trim(), out val)) return val;
                }
            }
            return -1;
        }

        public Dictionary<string, object> Rpc(string method, Dictionary<string, object> parameters, int timeoutMs) {
            var payload = new Dictionary<string, object> {
                { "method", method },
                { "params", parameters ?? new Dictionary<string, object>() },
                { "id", 1 }
            };
            string raw = HttpRaw("POST", "/v1/rpc", _json.Serialize(payload), timeoutMs);
            var root = _json.Deserialize<Dictionary<string, object>>(raw);
            if (root == null) throw new IOException("empty RPC reply");
            if (root.ContainsKey("error") && root["error"] is Dictionary<string, object>) {
                var err = (Dictionary<string, object>)root["error"];
                object msg = err.ContainsKey("message") ? err["message"] : "unknown error";
                throw new InvalidOperationException(method + ": " + msg);
            }
            return root.ContainsKey("result") && root["result"] is Dictionary<string, object>
                ? (Dictionary<string, object>)root["result"]
                : new Dictionary<string, object>();
        }

        public bool TestReady(int timeoutMs) {
            try {
                string raw = HttpRaw("GET", "/v1/health", null, timeoutMs);
                var obj = _json.Deserialize<Dictionary<string, object>>(raw);
                return obj != null && obj.ContainsKey("status") && string.Equals(Convert.ToString(obj["status"]), "ok");
            } catch {
                return false;
            }
        }

        public void SyncClock() {
            double unixNow = (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            Rpc("time.clock", new Dictionary<string, object> { { "time", unixNow } }, 15000);
        }

        public bool TryUnlock() {
            Dictionary<string, object> r = Rpc("screen.unlock", null, 5000);
            return r.ContainsKey("locked") && !Convert.ToBoolean(r["locked"]);
        }

        public bool Shutdown() {
            try {
                Rpc("system.shutdown", new Dictionary<string, object> { { "force", true } }, 15000);
                return true;
            } catch {
                return false;
            }
        }

        public void SaveScreenshot(string outPath) {
            Dictionary<string, object> r = Rpc("screen.screenshot", null, 25000);
            byte[] bytes = Convert.FromBase64String(Convert.ToString(r["data"]));
            File.WriteAllBytes(outPath, bytes);
        }
    }
}
