using log4net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace IdCard.Hanel
{
    internal static class HisClient
    {
        private const string AuthenticatePath = "/api/authenticate";
        private const string SendIdentificationPath = "/api/webhook/send-identification";
        private const string Nationality = "VNM";
        private const int SuccessStatus = 0;
        private const string InvalidResponseMessage = "Phản hồi từ HIS không hợp lệ.";

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
        private static readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(30) };
        private static readonly ILog _log = LogManager.GetLogger("App");

        public static async Task<BaseApiResponse<HisAuthData>> AuthenticateAsync(string hisUrl, string hisUser, string hisPassword)
        {
            var auth = await SendApiAsync<HisAuthData>(GetBaseUrl(hisUrl) + AuthenticatePath,
                new AuthenticateRequest(hisUser, hisPassword), null);
            if (string.IsNullOrEmpty(auth.Data?.AccessToken))
                throw new ApiException("HIS không trả về accessToken đăng nhập.");
            return auth;
        }

        public static Task<BaseApiResponse<object>> SendIdentificationAsync(string hisUrl, string accessToken,
            string transactionId, string sessionId, WebhookCardData d)
        {
            if (string.IsNullOrEmpty(accessToken))
                throw new ApiException("Không có accessToken đăng nhập HIS.");
            return SendApiAsync<object>(GetBaseUrl(hisUrl) + SendIdentificationPath,
                BuildHisNfcInfoRequest(transactionId, sessionId, d), accessToken, transactionId);
        }

        private static string GetBaseUrl(string hisUrl)
        {
            string baseUrl = hisUrl.TrimEnd('/');
            return baseUrl.EndsWith(SendIdentificationPath, StringComparison.OrdinalIgnoreCase)
                ? baseUrl[..^SendIdentificationPath.Length]
                : baseUrl;
        }

        public static string DescribeSendError(Exception ex) => ex switch
        {
            ApiException => ex.Message,
            HttpRequestException { StatusCode: System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden } => "Sai tài khoản hoặc mật khẩu HIS.",
            HttpRequestException { StatusCode: System.Net.HttpStatusCode.NotFound } => "Không tìm thấy địa chỉ API, vui lòng kiểm tra lại Webhook URL HIS.",
            HttpRequestException { StatusCode: not null } h => $"HIS trả về lỗi {(int)h.StatusCode.Value}.",
            TaskCanceledException => "Hết thời gian chờ phản hồi từ HIS.",
            _ => "Không kết nối được tới HIS."
        };

        private static HisNfcInfoRequest BuildHisNfcInfoRequest(string transactionId, string sessionId, WebhookCardData d)
        {
            var dg13 = d.Card.Dg13File!;
            return new HisNfcInfoRequest
            {
                TransactionId = transactionId,
                SessionId = sessionId,
                FaceImg = d.CamFace != null ? Convert.ToBase64String(d.CamFace) : null,
                Identification = dg13.DocumentNumber,
                PreviousNumber = dg13.PreviousNumber,
                Name = dg13.Name,
                Dob = dg13.DateOfBirth,
                Sex = ToSexCode(dg13.Sex),
                Nationality = Nationality,
                Nation = dg13.Nation,
                Doe = dg13.ExpiredDate,
                Por = dg13.Address,
                Poo = dg13.Hometown,
                Religion = dg13.Religion,
                RegisterDate = dg13.IssueDate,
                Symbol = dg13.Character,
                Father = dg13.FatherName,
                Mother = dg13.MotherName,
                Couple = dg13.PartnerName,
                Mrz = d.Card.Dg1File?.Mrz,
                NfcImg = Convert.ToBase64String(d.ChipFace)
            };
        }

        private static async Task<BaseApiResponse<TData>> SendApiAsync<TData>(string url, object body, string? token,
            string? sentTransactionId = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = JsonContent.Create(body, body.GetType(), options: JsonOptions)
            };
            if (token != null)
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using var response = await _http.SendAsync(request);
            string text = await response.Content.ReadAsStringAsync();
            BaseApiResponse<JsonElement>? res;
            try
            {
                res = JsonSerializer.Deserialize<BaseApiResponse<JsonElement>>(text, JsonOptions);
            }
            catch (JsonException)
            {
                res = null;
            }

            LogResponse(url, response, res, sentTransactionId);

            if (res?.Status != SuccessStatus)
            {
                if (res == null)
                    throw new ApiException(InvalidResponseMessage);
                string? serverMsg = res.GetServerMessage();
                throw new ApiException(!string.IsNullOrWhiteSpace(serverMsg) ? serverMsg : "HIS trả về trạng thái thất bại.");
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

        private static void LogResponse(string url, HttpResponseMessage response, BaseApiResponse<JsonElement>? res, string? sentTransactionId)
        {
            var sb = new StringBuilder($"[HIS] POST {url} ->{(int)response.StatusCode}");
            if (res != null)
            {
                sb.Append($" status={res.Status}");
                if (!string.IsNullOrEmpty(res.Msg))
                    sb.Append($" msg={res.Msg}");
                if (!string.IsNullOrEmpty(res.ErrorCode))
                    sb.Append($" errorCode={res.ErrorCode}");
            }
            if (sentTransactionId != null)
                sb.Append($" | transactionId gửi={sentTransactionId}");
            if (res == null)
                sb.Append(" (phản hồi không phải JSON)");
            _log.Info(sb.ToString());
        }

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
