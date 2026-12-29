using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using BladeControl.Models;

namespace BladeControl.Hardware
{
    public class RazerChromaSdkClient : IDisposable
    {
        public const string BaseUrl = "http://localhost:54235/razer/chromasdk";

        private readonly Action<string, string, bool> _logger;
        private readonly JavaScriptSerializer _json = new JavaScriptSerializer();
        private readonly object _lock = new object();
        private bool _connected;
        private string _sessionUri;
        private Timer _heartbeatTimer;
        private Timer _animTimer;
        private ChromaEffectMode _effect = ChromaEffectMode.Static;
        private byte _r = 68;
        private byte _g = 214;
        private byte _b = 44;
        private int _brightnessPct = 100;
        private double _animPhase;

        public bool IsConnected
        {
            get { return _connected && !string.IsNullOrEmpty(_sessionUri); }
        }

        public RazerChromaSdkClient(Action<string, string, bool> logger)
        {
            _logger = logger;
        }

        private void Log(string msg, bool warn)
        {
            if (_logger != null) _logger("CHROMA-SDK", msg, warn);
        }

        public bool IsSdkServiceAvailable()
        {
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(BaseUrl);
                req.Method = "GET";
                req.Timeout = 700;
                req.ReadWriteTimeout = 700;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    int code = (int)resp.StatusCode;
                    return code >= 200 && code < 300;
                }
            }
            catch { return false; }
        }

        public bool EnsureConnected()
        {
            lock (_lock)
            {
                if (_connected && !string.IsNullOrEmpty(_sessionUri)) return true;
                try
                {
                    string initBody = "{\"title\":\"BladeControl\",\"description\":\"Razer Blade Control Suite\",\"author\":{\"name\":\"BladeControl\",\"contact\":\"https://localhost\"},\"device_supported\":[\"keyboard\"],\"category\":\"application\"}";
                    string resp = SendJson("POST", BaseUrl, initBody, 1500);
                    if (string.IsNullOrWhiteSpace(resp)) return false;

                    Dictionary<string, object> dict = _json.Deserialize<Dictionary<string, object>>(resp);
                    if (dict != null && dict.ContainsKey("uri") && dict["uri"] != null)
                    {
                        _sessionUri = dict["uri"].ToString();
                        _connected = true;
                        if (_heartbeatTimer != null) _heartbeatTimer.Dispose();
                        _heartbeatTimer = new Timer(OnHeartbeatTick, null, 1500, 1500);
                        Log("Connected to Razer Chroma SDK session: " + _sessionUri, false);
                        Thread.Sleep(250);
                        return true;
                    }
                }
                catch (Exception ex)
                {
                    Log("Chroma SDK not active: " + ex.Message, false);
                }
                return false;
            }
        }

        public bool ApplyLighting(ChromaEffectMode effect, byte r, byte g, byte b, int brightnessPct)
        {
            _effect = effect;
            _r = r;
            _g = g;
            _b = b;
            _brightnessPct = Math.Max(0, Math.Min(100, brightnessPct));

            if (!EnsureConnected()) return false;
            StopAnimationLoop();

            if (_effect == ChromaEffectMode.Off || _brightnessPct == 0)
            {
                return SendStaticColor(0, 0, 0);
            }
            if (_effect == ChromaEffectMode.Static || _effect == ChromaEffectMode.Reactive)
            {
                return SendStaticColor(
                    ScaleByte(_r, _brightnessPct),
                    ScaleByte(_g, _brightnessPct),
                    ScaleByte(_b, _brightnessPct));
            }

            _animPhase = 0;
            RenderAnimationFrame();
            _animTimer = new Timer(delegate { RenderAnimationFrame(); }, null, 65, 65);
            return true;
        }

        public bool ApplyCustomMatrix(byte[, ,] rgb6x16, int brightnessPct)
        {
            if (rgb6x16 == null) return false;
            _brightnessPct = Math.Max(0, Math.Min(100, brightnessPct));
            if (!EnsureConnected()) return false;
            StopAnimationLoop();

            const int rows = 6;
            const int cols = 22;
            double scale = _brightnessPct / 100.0;
            StringBuilder sb = new StringBuilder(2048);
            sb.Append("{\"effect\":\"CHROMA_CUSTOM\",\"param\":[");
            for (int r = 0; r < rows; r++)
            {
                if (r > 0) sb.Append(',');
                sb.Append('[');
                for (int c = 0; c < cols; c++)
                {
                    if (c > 0) sb.Append(',');
                    int srcCol = c;
                    if (r == 4 && c >= 16) srcCol = 14;
                    else if (r == 5 && c >= 15) srcCol = 12;
                    else if (r == 5 && c >= 16) srcCol = 13;
                    else if (r == 5 && c >= 17) srcCol = 14;
                    srcCol = Math.Min(15, srcCol);
                    byte cr = (byte)Math.Round(rgb6x16[r, srcCol, 0] * scale);
                    byte cg = (byte)Math.Round(rgb6x16[r, srcCol, 1] * scale);
                    byte cb = (byte)Math.Round(rgb6x16[r, srcCol, 2] * scale);
                    int bgr = (cb << 16) | (cg << 8) | cr;
                    sb.Append(bgr);
                }
                sb.Append(']');
            }
            sb.Append("]}");
            string resp = SendJson("PUT", _sessionUri + "/keyboard", sb.ToString(), 1200);
            return !string.IsNullOrEmpty(resp);
        }

        private bool SendStaticColor(byte r, byte g, byte b)
        {
            int bgr = (b << 16) | (g << 8) | r;
            string body = string.Format("{{\"effect\":\"CHROMA_STATIC\",\"param\":{{\"color\":{0}}}}}", bgr);
            string resp = SendJson("PUT", _sessionUri + "/keyboard", body, 1200);
            return !string.IsNullOrEmpty(resp);
        }

        private void RenderAnimationFrame()
        {
            if (!_connected || string.IsNullOrEmpty(_sessionUri)) return;
            _animPhase += 0.08;
            const int rows = 6;
            const int cols = 22;
            double scale = _brightnessPct / 100.0;
            StringBuilder sb = new StringBuilder(2048);
            sb.Append("{\"effect\":\"CHROMA_CUSTOM\",\"param\":[");
            for (int r = 0; r < rows; r++)
            {
                if (r > 0) sb.Append(',');
                sb.Append('[');
                for (int c = 0; c < cols; c++)
                {
                    if (c > 0) sb.Append(',');
                    sb.Append(ComputePixelBgr(r, c, cols, scale));
                }
                sb.Append(']');
            }
            sb.Append("]}");
            SendJson("PUT", _sessionUri + "/keyboard", sb.ToString(), 800);
        }

        private int ComputePixelBgr(int row, int col, int cols, double scale)
        {
            byte r = _r, g = _g, b = _b;
            if (_effect == ChromaEffectMode.Breathing)
            {
                double k = (0.15 + 0.85 * (0.5 + 0.5 * Math.Sin(_animPhase))) * scale;
                r = (byte)(_r * k);
                g = (byte)(_g * k);
                b = (byte)(_b * k);
            }
            else if (_effect == ChromaEffectMode.Spectrum)
            {
                double hue = (_animPhase * 28.0) % 360.0;
                HsvToRgb(hue, 1.0, scale, out r, out g, out b);
            }
            else if (_effect == ChromaEffectMode.WaveLeft || _effect == ChromaEffectMode.WaveRight)
            {
                double dir = _effect == ChromaEffectMode.WaveRight ? -1.0 : 1.0;
                double hue = ((col * 360.0 / cols) + dir * _animPhase * 70.0) % 360.0;
                if (hue < 0) hue += 360.0;
                HsvToRgb(hue, 1.0, scale, out r, out g, out b);
            }
            else if (_effect == ChromaEffectMode.Starlight)
            {
                double s = 0.5 + 0.5 * Math.Sin(_animPhase * 1.4 + row * 1.7 + col * 2.3);
                double k = (0.25 + 0.75 * Math.Pow(s, 3.0)) * scale;
                r = (byte)(_r * k);
                g = (byte)(_g * k);
                b = (byte)(_b * k);
            }
            else
            {
                r = (byte)(_r * scale);
                g = (byte)(_g * scale);
                b = (byte)(_b * scale);
            }
            return (b << 16) | (g << 8) | r;
        }

        private static void HsvToRgb(double h, double s, double v, out byte r, out byte g, out byte b)
        {
            double c = v * s;
            double x = c * (1.0 - Math.Abs((h / 60.0) % 2.0 - 1.0));
            double m = v - c;
            double r1 = 0, g1 = 0, b1 = 0;
            if (h < 60) { r1 = c; g1 = x; }
            else if (h < 120) { r1 = x; g1 = c; }
            else if (h < 180) { g1 = c; b1 = x; }
            else if (h < 240) { g1 = x; b1 = c; }
            else if (h < 300) { r1 = x; b1 = c; }
            else { r1 = c; b1 = x; }

            r = (byte)Math.Max(0, Math.Min(255, (int)Math.Round((r1 + m) * 255.0)));
            g = (byte)Math.Max(0, Math.Min(255, (int)Math.Round((g1 + m) * 255.0)));
            b = (byte)Math.Max(0, Math.Min(255, (int)Math.Round((b1 + m) * 255.0)));
        }

        private static byte ScaleByte(byte val, int pct)
        {
            return (byte)Math.Max(0, Math.Min(255, (val * pct) / 100));
        }

        private void OnHeartbeatTick(object state)
        {
            if (!_connected || string.IsNullOrEmpty(_sessionUri)) return;
            try
            {
                string resp = SendJson("PUT", _sessionUri + "/heartbeat", "{}", 1000);
                if (string.IsNullOrEmpty(resp)) Disconnect();
            }
            catch
            {
                Disconnect();
            }
        }

        private static string SendJson(string method, string url, string body, int timeoutMs)
        {
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
                req.Method = method;
                req.ContentType = "application/json";
                req.Timeout = timeoutMs;
                req.ReadWriteTimeout = timeoutMs;

                if (!string.IsNullOrEmpty(body) && (method == "POST" || method == "PUT"))
                {
                    byte[] data = Encoding.UTF8.GetBytes(body);
                    req.ContentLength = data.Length;
                    using (Stream s = req.GetRequestStream())
                    {
                        s.Write(data, 0, data.Length);
                    }
                }
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream()))
                {
                    return sr.ReadToEnd();
                }
            }
            catch { return null; }
        }

        private void StopAnimationLoop()
        {
            if (_animTimer != null)
            {
                _animTimer.Dispose();
                _animTimer = null;
            }
        }

        public void Disconnect()
        {
            lock (_lock)
            {
                StopAnimationLoop();
                if (_heartbeatTimer != null)
                {
                    _heartbeatTimer.Dispose();
                    _heartbeatTimer = null;
                }
                if (_connected && !string.IsNullOrEmpty(_sessionUri))
                {
                    SendJson("DELETE", _sessionUri, null, 600);
                }
                _sessionUri = null;
                _connected = false;
            }
        }

        public void Dispose()
        {
            Disconnect();
        }
    }
}
