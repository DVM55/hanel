using log4net;
using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace IdCard.Hanel
{
    internal static class EasyCAClient
    {
        private const string AuthenticatePath = "/api/authenticate";
        private const string RegisterNfcInfoPath = "/api/certificate-orders/register-certificate-order-with-nfc-info";
        private const string GetCertificateRegisterPath = "/api/certificate-orders/get-certificate-register";
        private const string SendSignImagePath = "/api/certificate-orders/send-sign-image";

        //Api nhận thông tin luồng veribox
        private const string NfcScannerSendDataPath = "/api/nfc-scanner/send-data";
        private const string Nationality = "VNM";
        /// <summary>policyStatus khi người dùng đã tích đồng ý điều khoản.</summary>
        private const string PolicyStatusAccepted = "OK";
        /// <summary>Định dạng acceptTime theo Constants.DatePattern.DateTime phía server.</summary>
        private const string AcceptTimeFormat = "yyyy-MM-dd HH:mm:ss";
        private const int SuccessStatus = 1;
        private const string InvalidResponseMessage = "Phản hồi từ máy chủ không hợp lệ.";

        /// <summary>camelCase, đọc số từ chuỗi, không phân biệt hoa thường khi đọc.</summary>
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
        private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(30) };
        private static readonly ILog _log = LogManager.GetLogger("App");

        // Máy sau router chỉ có IP nội bộ, IP public phải hỏi dịch vụ bên ngoài; thử lần lượt để có dự phòng
        private static readonly string[] PublicIpServices =
        {
            "https://api.ipify.org",
            "https://icanhazip.com",
            "https://checkip.amazonaws.com",
            "https://ifconfig.me/ip"
        };

        // ===================== API công khai =====================

        /// <summary>
        /// Đăng nhập: POST {webhookUrl}/api/authenticate {username, password} → data.token.
        /// Ném ApiException nếu máy chủ không trả về token.
        /// </summary>
        public static async Task<BaseApiResponse<EkycAuthData>> AuthenticateAsync(string webhookUrl, string user, string password)
        {
            var auth = await SendApiAsync<EkycAuthData>(HttpMethod.Post, webhookUrl.TrimEnd('/') + AuthenticatePath,
                new AuthenticateRequest(user, password), null);
            RequireToken(auth.Data?.Token, "Máy chủ không trả về token đăng nhập.");
            return auth;
        }

        /// <summary>
        /// Gửi NFCInfo: POST {webhookUrl}/api/certificate-orders/register-certificate-order-with-nfc-info
        /// kèm token từ <see cref="AuthenticateAsync"/> → data.sessionId (dùng gọi tiếp lấy phiếu đăng ký...).
        /// </summary>
        public static async Task<BaseApiResponse<NfcInfoResponseData>> RegisterNfcInfoAsync(
            string webhookUrl, string token, string username, WebhookCardData d)
        {
            RequireToken(token, "Không có token đăng nhập.");
            var payload = await BuildEkycNfcInfoRequestAsync(username, d);
            return await SendApiAsync<NfcInfoResponseData>(HttpMethod.Post, webhookUrl.TrimEnd('/') + RegisterNfcInfoPath, payload, token);
        }

        /// <summary>
        /// Lấy phiếu đăng ký: GET {webhookUrl}/api/certificate-orders/get-certificate-register?sessionId=...,
        /// response {status: 1, data: "base64 pdf"}. Đọc file PDF bằng <see cref="DecodePdf"/>.
        /// </summary>
        public static async Task<BaseApiResponse<string>> GetCertificateRegisterAsync(string webhookUrl, string token, string sessionId)
        {
            RequireToken(token, "Không có token đăng nhập.");
            string url = webhookUrl.TrimEnd('/') + GetCertificateRegisterPath + "?sessionId=" + Uri.EscapeDataString(sessionId);
            var res = await SendApiAsync<string>(HttpMethod.Get, url, null, token, sessionId);
            if (string.IsNullOrEmpty(res.Data))
                throw new ApiException("Máy chủ không trả về phiếu đăng ký.");
            return res;
        }

        /// <summary>Giải mã data (base64) của response phiếu đăng ký thành file PDF.</summary>
        public static byte[] DecodePdf(BaseApiResponse<string> res)
        {
            try
            {
                return Convert.FromBase64String(res.Data ?? "");
            }
            catch (FormatException)
            {
                throw new ApiException("Phiếu đăng ký máy chủ trả về không hợp lệ.");
            }
        }

        /// <summary>
        /// Gửi ảnh chữ ký tay: POST {webhookUrl}/api/certificate-orders/send-sign-image
        /// với body {sessionId, signBase64} (base64 thuần của ảnh PNG, không có tiền tố data:image),
        /// response data là thông tin đơn đăng ký chứng thư số.
        /// </summary>
        public static async Task<BaseApiResponse<SignImageResponseData>> SendSignImageAsync(string webhookUrl, string token, string sessionId, byte[] signPng)
        {
            RequireToken(token, "Không có token đăng nhập.");
            string url = webhookUrl.TrimEnd('/') + SendSignImagePath;
            var body = new SignImageRequest(sessionId, Convert.ToBase64String(signPng));
            return await SendApiAsync<SignImageResponseData>(HttpMethod.Post, url, body, token, sessionId);
        }

        /// <summary>
        /// Gửi dữ liệu đầu đọc NFC: POST {webhookUrl}/api/nfc-scanner/send-data kèm token
        /// → data {requestId, sessionId}.
        /// </summary>
        public static async Task<BaseApiResponse<NfcScannerSendDataResponseData>> SendNfcScannerDataAsync(
            string webhookUrl, string token, WebhookCardData d)
        {
            RequireToken(token, "Không có token đăng nhập.");
            var payload = await BuildNfcScannerSendDataRequestAsync(d);
            return await SendApiAsync<NfcScannerSendDataResponseData>(HttpMethod.Post,
                webhookUrl.TrimEnd('/') + NfcScannerSendDataPath, payload, token);
        }

        /// <summary>Thông báo lỗi gọi API eKYC hiển thị cho người dùng.</summary>
        public static string DescribeSendError(Exception ex) => ex switch
        {
            ApiException => ex.Message,
            HttpRequestException { StatusCode: System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden } => "Sai tài khoản hoặc mật khẩu.",
            HttpRequestException { StatusCode: System.Net.HttpStatusCode.NotFound } => "Không tìm thấy địa chỉ API, vui lòng kiểm tra lại Webhook URL.",
            HttpRequestException { StatusCode: not null } h => $"Máy chủ trả về lỗi {(int)h.StatusCode.Value}.",
            TaskCanceledException => "Hết thời gian chờ phản hồi từ máy chủ.",
            _ => "Không kết nối được tới máy chủ."
        };

        // ===================== Dựng request =====================

        private static async Task<EkycNfcInfoRequest> BuildEkycNfcInfoRequestAsync(string username, WebhookCardData d)
        {
            var dg13 = d.Card.Dg13File!;
            string ip = await GetPublicIpAsync();

            return new EkycNfcInfoRequest
            {
                Username = username,
                DeviceId = d.DeviceId,
                Number = dg13.DocumentNumber,
                Name = dg13.Name,
                Dob = dg13.DateOfBirth,
                Sex = ToSexCode(dg13.Sex),
                Nationality = Nationality,
                Doe = dg13.ExpiredDate,
                RegisterDate = dg13.IssueDate,
                Por = dg13.Address,
                Poo = dg13.Hometown,
                Religion = dg13.Religion,
                Nation = dg13.Nation,
                Father = dg13.FatherName,
                Mother = dg13.MotherName,
                Couple = dg13.PartnerName,
                Identity = dg13.PreviousNumber,
                Symbol = dg13.Character,
                Mrz = d.Card.Dg1File?.Mrz ?? "",
                SodDg = ToBase64OrNull(d.Card.Sod),
                NfcImg = Convert.ToBase64String(d.ChipFace),
                FaceImg = ToBase64OrNull(d.CamFace) ?? "",
                // Gửi nguyên ảnh vân tay gốc SDK trả về
                FingerprintImg = ToBase64OrNull(d.Fingerprint),
                ExtraInfo = JsonSerializer.Serialize(new NfcExtraInfo(d.Card.DSCert, ToBase64OrNull(d.Card.Dg15)), JsonOptions),
                OcrBackImg = null,
                OcrFrontImg = null,
                PolicyAgreement = new PolicyAgreementDto(
                    PolicyStatusAccepted,
                    DateTime.Now.ToString(AcceptTimeFormat, CultureInfo.InvariantCulture),
                    Environment.MachineName,
                    ip),
                Phone = string.IsNullOrWhiteSpace(d.Phone) ? ValidationConstants.DefaultPhone : d.Phone,
                Email = string.IsNullOrWhiteSpace(d.Email) ? ValidationConstants.DefaultEmail : d.Email
            };
        }

        private static async Task<NfcScannerSendDataRequest> BuildNfcScannerSendDataRequestAsync(WebhookCardData d)
        {
            var dg13 = d.Card.Dg13File!;
            string ip = await GetPublicIpAsync();
            var policy = new PolicyAgreementDto(
                PolicyStatusAccepted,
                DateTime.Now.ToString(AcceptTimeFormat, CultureInfo.InvariantCulture),
                Environment.MachineName,
                ip);

            return new NfcScannerSendDataRequest
            {
                Id = Guid.NewGuid().ToString(),
                DeviceId = d.DeviceId,
                Mrz = d.Card.Dg1File?.Mrz,
                NfcImg = Convert.ToBase64String(d.ChipFace),
                OcrBackImg = null,
                OcrFrontImg = null,
                FaceImg = ToBase64OrNull(d.CamFace),
                PolicyAgreement = JsonSerializer.Serialize(policy, JsonOptions),
                ExtraInfo = JsonSerializer.Serialize(new NfcExtraInfo(d.Card.DSCert, ToBase64OrNull(d.Card.Dg15)), JsonOptions),
                Type = null,
                // number và identity đều truyền số CCCD
                Number = dg13.DocumentNumber,
                Identity = dg13.DocumentNumber,
                Name = dg13.Name,
                Dob = dg13.DateOfBirth,
                Sex = ToSexCode(dg13.Sex),
                Nationality = Nationality,
                Doe = dg13.ExpiredDate,
                Por = dg13.Address,
                Poo = dg13.Hometown,
                Religion = dg13.Religion,
                Nation = dg13.Nation,
                RegisterDate = dg13.IssueDate,
                Symbol = dg13.Character,
                Father = dg13.FatherName,
                Mother = dg13.MotherName,
                Couple = dg13.PartnerName,
                SodDg = ToBase64OrNull(d.Card.Sod)
            };
        }

        // ===================== Gửi request =====================

        /// <summary>
        /// Gọi API, status = 1 thì trả về cả response (data đọc thành <typeparamref name="TData"/>),
        /// ngược lại ném ApiException kèm msg máy chủ trả về.
        /// </summary>
        private static async Task<BaseApiResponse<TData>> SendApiAsync<TData>(HttpMethod method, string url, object? body, string? token,
            string? sentSessionId = null)
        {
            using var request = new HttpRequestMessage(method, url)
            {
                Content = body != null ? JsonContent.Create(body, body.GetType(), options: JsonOptions) : null
            };
            if (token != null)
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using var response = await _http.SendAsync(request);
            string text = await response.Content.ReadAsStringAsync();
            var res = TryParseResponse(text);

            LogResponse(method, url, response, res, sentSessionId);

            if (res?.Status != SuccessStatus)
            {
                // Thất bại thì hiển thị nguyên văn thông báo máy chủ trả về, không có thì dùng thông báo mặc định
                if (res == null)
                    throw new ApiException(InvalidResponseMessage);
                string? serverMsg = res.GetServerMessage();
                throw new ApiException(!string.IsNullOrWhiteSpace(serverMsg) ? serverMsg : "Có lỗi xảy ra vui lòng thử lại.");
            }

            if (res.Data.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
                return res.WithData<TData>(default);
            try
            {
                return res.WithData(res.Data.Deserialize<TData>(JsonOptions));
            }
            catch (JsonException)
            {
                throw new ApiException(InvalidResponseMessage);
            }
        }

        private static BaseApiResponse<JsonElement>? TryParseResponse(string text)
        {
            try
            {
                return JsonSerializer.Deserialize<BaseApiResponse<JsonElement>>(text, JsonOptions);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static void LogResponse(HttpMethod method, string url, HttpResponseMessage response, BaseApiResponse<JsonElement>? res,
            string? sentSessionId)
        {
            string sentPart = sentSessionId != null ? $" | sessionId gửi={sentSessionId}" : "";
            int q = url.IndexOf('?');
            var sb = new StringBuilder($"[EasyCA] {method} {(q >= 0 ? url[..q] : url)} ->{(int)response.StatusCode}");
            if (res != null)
            {
                sb.Append($" status={res.Status}");
                if (!string.IsNullOrEmpty(res.Msg))
                    sb.Append($" msg={res.Msg}");
                if (!string.IsNullOrEmpty(res.ErrorCode))
                    sb.Append($" errorCode={res.ErrorCode}");
                sb.Append(sentPart);
                if (res.Data.ValueKind == JsonValueKind.Object && res.Data.TryGetProperty("sessionId", out var sid)
                    && sid.ValueKind == JsonValueKind.String)
                    sb.Append($" | sessionId trả về={sid.GetString()}");
            }
            else
            {
                sb.Append(sentPart);
                sb.Append(" (phản hồi không phải JSON)");
            }
            _log.Info(sb.ToString());
        }

        // ===================== Tiện ích =====================

        private static string RequireToken(string? token, string errorMessage) =>
            string.IsNullOrEmpty(token) ? throw new ApiException(errorMessage) : token;

        private static string? ToBase64OrNull(byte[]? bytes) =>
            bytes is { Length: > 0 } ? Convert.ToBase64String(bytes) : null;

        /// <summary>IP public của máy, không dịch vụ nào trả lời thì dùng IP nội bộ.</summary>
        private static async Task<string> GetPublicIpAsync()
        {
            foreach (var url in PublicIpServices)
            {
                try
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                    string ip = (await _http.GetStringAsync(url, cts.Token)).Trim();
                    if (System.Net.IPAddress.TryParse(ip, out _))
                        return ip;
                }
                catch (Exception ex)
                {
                    _log.Info($"GetPublicIp {url}: {ex.Message}");
                }
            }
            try
            {
                var local = System.Net.Dns.GetHostAddresses(System.Net.Dns.GetHostName())
                    .FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork);
                return local?.ToString() ?? "";
            }
            catch (Exception)
            {
                return "";
            }
        }

        /// <summary>"Nam" → "M", "Nữ" → "F".</summary>
        private static string? ToSexCode(string? sex)
        {
            string s = (sex ?? "").Trim().Normalize(NormalizationForm.FormC).ToLowerInvariant();
            return s switch
            {
                "nam" or "m" or "male" => "M",
                "nữ" or "nu" or "f" or "female" => "F",
                _ => sex
            };
        }
    }
}
