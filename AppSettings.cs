using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace IdCard.Hanel
{
    /// <summary>
    /// Cấu hình người dùng (webhook nhận dữ liệu, so khớp khuôn mặt), lưu tại %AppData%\HanelEKYC\settings.json.
    /// Mật khẩu được mã hóa bằng DPAPI theo tài khoản Windows hiện tại.
    /// </summary>
    internal class AppSettings
    {
        public string WebhookUrl { get; set; } = "";
        public string WebhookUser { get; set; } = "";
        public string WebhookPasswordProtected { get; set; } = "";
        /// <summary>Tự động so khớp ảnh chụp với ảnh trong chip ngay sau khi chụp/đọc thẻ.</summary>
        public bool AutoCompareFace { get; set; } = true;
        /// <summary>Tỷ lệ so khớp khuôn mặt tối thiểu (%) để coi là cùng một người.</summary>
        public int FaceMatchThreshold { get; set; } = 70;
        /// <summary>Tự động chụp khi phát hiện khuôn mặt thật (tắt thì bấm nút Chụp thủ công).</summary>
        public bool AutoCaptureFace { get; set; } = false;
        /// <summary>Thời gian tối thiểu (ms) phải giữ khuôn mặt thật trước khi tự động chụp.</summary>
        public int AutoCaptureFaceMinimumMs { get; set; } = 200;
        /// <summary>Phát hiện khuôn mặt khi chụp.</summary>
        public bool CaptureFaceDetectFace { get; set; } = true;
        /// <summary>Hiển thị đếm ngược thời gian chờ trên màn hình chụp.</summary>
        public bool CaptureFaceShowTimeout { get; set; } = true;
        /// <summary>Thời gian chờ chụp ảnh khuôn mặt (ms).</summary>
        public int CaptureFaceTimeoutMs { get; set; } = 10000;
        /// <summary>Đăng ký chứng thư số (chụp ảnh, so khớp, ký). Tắt thì chỉ thu thập thông tin thẻ: không chụp ảnh, không thu vân tay, không ký.</summary>
        public bool RegisterCertificate { get; set; } = true;
        /// <summary>Thu thập vân tay khi đăng ký chứng thư số (chỉ có tác dụng khi RegisterCertificate bật).</summary>
        public bool CollectFingerprint { get; set; } = true;
        /// <summary>Gửi thông tin dữ liệu về HIS (Webhook v2) sau khi gửi eKYC thành công.</summary>
        public bool SendToHis { get; set; } = true;
        /// <summary>Hoàn tất (đăng ký chứng thư số / thu thập thông tin thành công) thì tự đóng tool; tắt thì reset thông tin để quét người tiếp theo.</summary>
        public bool AutoCloseTool { get; set; } = true;
        /// <summary>Đường dẫn exe đã được tạo shortcut ngoài Desktop (xem DesktopShortcut).</summary>
        public string DesktopShortcutExePath { get; set; } = "";
        /// <summary>Webhook v2 gửi thông tin CCCD về HIS (/api/webhook/send-identification).</summary>
        public string WebhookUrlV2 { get; set; } = "";
        /// <summary>Tài khoản HIS cấp cho Gateway Service (đăng nhập {HIS}/api/authenticate).</summary>
        public string HisUser { get; set; } = "";
        public string HisPasswordProtected { get; set; } = "";
        /// <summary>Người dùng đã lưu cấu hình qua màn Cài đặt: khi đó settings.json được ưu tiên hơn .env.</summary>
        public bool UserConfigured { get; set; }
        /// <summary>Username tài khoản đại lý cấp cho bệnh viện gửi trong NFCInfo, chỉ lấy từ .env.</summary>
        [System.Text.Json.Serialization.JsonIgnore]
        public string Username { get; private set; } = "";

        private static string FilePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HanelEKYC", "settings.json");

        /// <summary>Mật khẩu dạng chữ thường lấy từ .env (không ghi lại vào settings.json).</summary>
        private string _defaultPassword = "";
        private string _defaultHisPassword = "";

        public string GetWebhookPassword() =>
            !string.IsNullOrEmpty(_defaultPassword) ? _defaultPassword : Unprotect(WebhookPasswordProtected);

        public void SetWebhookPassword(string password)
        {
            _defaultPassword = "";
            WebhookPasswordProtected = Protect(password);
        }

        public string GetHisPassword() =>
            !string.IsNullOrEmpty(_defaultHisPassword) ? _defaultHisPassword : Unprotect(HisPasswordProtected);

        public void SetHisPassword(string password)
        {
            _defaultHisPassword = "";
            HisPasswordProtected = Protect(password);
        }

        private static string Protect(string password) => string.IsNullOrEmpty(password)
            ? ""
            : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(password), null, DataProtectionScope.CurrentUser));

        private static string Unprotect(string protectedValue)
        {
            if (string.IsNullOrEmpty(protectedValue))
                return "";
            try
            {
                var data = ProtectedData.Unprotect(Convert.FromBase64String(protectedValue), null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(data);
            }
            catch (Exception)
            {
                return "";
            }
        }

        public static AppSettings Load()
        {
            var settings = new AppSettings();
            try
            {
                if (File.Exists(FilePath))
                    settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
            }
            catch (Exception) { }
            settings.ApplyDefaultConfig();
            return settings;
        }

        private static string DefaultFilePath => Path.Combine(AppContext.BaseDirectory, ".env");

        /// <summary>
        /// Đọc file .env (KEY=VALUE, mỗi dòng một biến; dòng bắt đầu bằng # là chú thích; giá trị có thể bọc trong "" hoặc '').
        /// </summary>
        private static Dictionary<string, string> ReadEnvFile(string path)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rawLine in File.ReadAllLines(path))
            {
                var line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith('#'))
                    continue;
                if (line.StartsWith("export ", StringComparison.Ordinal))
                    line = line.Substring(7).TrimStart();
                var eq = line.IndexOf('=');
                if (eq <= 0)
                    continue;
                var key = line.Substring(0, eq).Trim();
                var value = line.Substring(eq + 1).Trim();
                if (value.Length >= 2 && (value[0] == '"' || value[0] == '\'') && value[^1] == value[0])
                    value = value.Substring(1, value.Length - 2);
                result[key] = value;
            }
            return result;
        }

        /// <summary>
        /// Cấu hình mặc định trong .env cạnh exe (đóng gói cùng app), được ưu tiên hơn settings.json
        /// cho tới khi người dùng lưu cấu hình qua màn Cài đặt (khi đó chỉ còn lấy USERNAME từ .env).
        /// </summary>
        private void ApplyDefaultConfig()
        {
            try
            {
                if (!File.Exists(DefaultFilePath))
                    return;
                var env = ReadEnvFile(DefaultFilePath);
                if (env.TryGetValue("USERNAME", out var username)) Username = username;
                if (UserConfigured)
                    return;
                if (env.TryGetValue("WEBHOOK_URL", out var url)) WebhookUrl = url;
                if (env.TryGetValue("WEBHOOK_USER", out var user)) WebhookUser = user;
                if (env.TryGetValue("WEBHOOK_PASSWORD", out var pwd) && pwd.Length > 0) _defaultPassword = pwd;
                if (env.TryGetValue("WEBHOOK_URL_V2", out var urlV2)) WebhookUrlV2 = urlV2;
                if (env.TryGetValue("HIS_USER", out var hisUser)) HisUser = hisUser;
                if (env.TryGetValue("HIS_PASSWORD", out var hisPwd) && hisPwd.Length > 0) _defaultHisPassword = hisPwd;
                if (env.TryGetValue("AUTO_COMPARE_FACE", out var auto) && bool.TryParse(auto, out var autoVal)) AutoCompareFace = autoVal;
                if (env.TryGetValue("FACE_MATCH_THRESHOLD", out var th) && int.TryParse(th, out var thVal)) FaceMatchThreshold = thVal;
                if (env.TryGetValue("AUTO_CAPTURE_FACE", out var ac) && bool.TryParse(ac, out var acVal)) AutoCaptureFace = acVal;
                if (env.TryGetValue("AUTO_CAPTURE_FACE_MIN_MS", out var acMs) && int.TryParse(acMs, out var acMsVal)) AutoCaptureFaceMinimumMs = acMsVal;
                if (env.TryGetValue("CAPTURE_FACE_DETECT_FACE", out var df) && bool.TryParse(df, out var dfVal)) CaptureFaceDetectFace = dfVal;
                if (env.TryGetValue("CAPTURE_FACE_SHOW_TIMEOUT", out var st) && bool.TryParse(st, out var stVal)) CaptureFaceShowTimeout = stVal;
                if (env.TryGetValue("CAPTURE_FACE_TIMEOUT_MS", out var to) && int.TryParse(to, out var toVal)) CaptureFaceTimeoutMs = toVal;
                if (env.TryGetValue("REGISTER_CERTIFICATE", out var rc) && bool.TryParse(rc, out var rcVal)) RegisterCertificate = rcVal;
                if (env.TryGetValue("COLLECT_FINGERPRINT", out var cf) && bool.TryParse(cf, out var cfVal)) CollectFingerprint = cfVal;
                if (env.TryGetValue("SEND_TO_HIS", out var sh) && bool.TryParse(sh, out var shVal)) SendToHis = shVal;
                if (env.TryGetValue("AUTO_CLOSE_TOOL", out var acl) && bool.TryParse(acl, out var aclVal)) AutoCloseTool = aclVal;
            }
            catch (Exception) { }
        }

        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
    }
}
