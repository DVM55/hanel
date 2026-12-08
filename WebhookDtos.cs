using RAR.IdCard.Sdk.Reader;
using System.Text.Json;

namespace IdCard.Hanel
{
    internal sealed record WebhookCardData(
        CardFullData Card,
        byte[] ChipFace,
        byte[]? CamFace,
        byte[]? OcrFront,
        byte[]? OcrBack,
        byte[]? Fingerprint,
        string DeviceId,
        string Phone,
        string Email);

    internal class BaseApiResponse<T>
    {
        public int? Status { get; init; }
        public T? Data { get; init; }
        /// <summary>EKYC trả về msg</summary>
        public string? Msg { get; init; }
        public string? ErrorCode { get; init; }
        /// <summary>HIS trả về message.</summary>
        public string? Message { get; init; }
        public string? Error { get; init; }

        public string? GetServerMessage() =>
            new[] { Msg, Message, Error }.FirstOrDefault(s => !string.IsNullOrWhiteSpace(s));

        public BaseApiResponse<TOut> WithData<TOut>(TOut? data) => new()
        {
            Status = Status,
            Data = data,
            Msg = Msg,
            ErrorCode = ErrorCode,
            Message = Message,
            Error = Error
        };
    }

    internal sealed record AuthenticateRequest(string Username, string Password);

    internal sealed record EkycAuthData(string? Token, long? UserId);

    internal sealed record HisAuthData(string? AccessToken, int? ExpiresIn);

    internal sealed class EkycNfcInfoRequest
    {
        public string Username { get; init; } = "";
        public string DeviceId { get; init; } = "";
        public string? Number { get; init; }
        public string? Name { get; init; }
        public string? Dob { get; init; }
        public string? Sex { get; init; }
        public string Nationality { get; init; } = "";
        public string? Doe { get; init; }
        public string? RegisterDate { get; init; }
        public string? Por { get; init; }
        public string? Poo { get; init; }
        public string? Religion { get; init; }
        public string? Nation { get; init; }
        public string? Father { get; init; }
        public string? Mother { get; init; }
        public string? Couple { get; init; }
        public string? Identity { get; init; }
        public string? Symbol { get; init; }
        public string Mrz { get; init; } = "";
        /// <summary>SOD thô đọc từ chip (base64).</summary>
        public string? SodDg { get; init; }
        public string NfcImg { get; init; } = "";
        public string FaceImg { get; init; } = "";
        /// <summary>Ảnh vân tay (base64), null nếu chưa thu.</summary>
        public string? FingerprintImg { get; init; }
        /// <summary>Chuỗi JSON của <see cref="NfcExtraInfo"/>.</summary>
        public string ExtraInfo { get; init; } = "";
        public string? OcrBackImg { get; init; }
        public string? OcrFrontImg { get; init; }
        public PolicyAgreementDto PolicyAgreement { get; init; } = null!;
        public string Phone { get; init; } = "";
        public string Email { get; init; } = "";
    }

    /// <summary>Body của POST /api/nfc-scanner/send-data.</summary>
    internal sealed class NfcScannerSendDataRequest
    {
        /// <summary>UUID sinh mới cho mỗi lần gửi.</summary>
        public string Id { get; init; } = "";
        public string DeviceId { get; init; } = "";
        public string? Mrz { get; init; }
        public string NfcImg { get; init; } = "";
        public string? OcrBackImg { get; init; }
        public string? OcrFrontImg { get; init; }
        public string? FaceImg { get; init; }
        /// <summary>Chuỗi JSON của <see cref="PolicyAgreementDto"/>.</summary>
        public string PolicyAgreement { get; init; } = "";
        /// <summary>Chuỗi JSON của <see cref="NfcExtraInfo"/>.</summary>
        public string? ExtraInfo { get; init; }
        public string? Type { get; init; }
        public string? Number { get; init; }
        public string? Name { get; init; }
        public string? Dob { get; init; }
        public string? Sex { get; init; }
        public string Nationality { get; init; } = "";
        public string? Doe { get; init; }
        public string? Por { get; init; }
        public string? Poo { get; init; }
        public string? Religion { get; init; }
        public string? Nation { get; init; }
        public string? RegisterDate { get; init; }
        public string? Symbol { get; init; }
        public string? Father { get; init; }
        public string? Mother { get; init; }
        public string? Couple { get; init; }
        public string? Identity { get; init; }
        /// <summary>SOD thô đọc từ chip (base64).</summary>
        public string? SodDg { get; init; }
    }

    internal sealed record NfcScannerSendDataResponseData(string? RequestId, string? SessionId);

    internal sealed record PolicyAgreementDto(string PolicyStatus, string AcceptTime, string Device, string Ip);

    internal sealed record NfcExtraInfo(string? DsCert, string? Dg15File);

    internal sealed record NfcInfoResponseData(string? SessionId);

    internal sealed record SignImageRequest(string SessionId, string SignBase64);

    internal sealed record SignImageResponseData(
        string? ServiceName,
        string? Expiry,
        string? TokenType,
        string? RegisterType,
        string? CertType,
        long? Price,
        string? SessionId,
        string? ApprovalStatus);

    internal sealed class HisNfcInfoRequest
    {
        public string TransactionId { get; init; } = "";
        public string SessionId { get; init; } = "";
        public string? FaceImg { get; init; }
        public string? Identification { get; init; }
        public string? PreviousNumber { get; init; }
        public string? Name { get; init; }
        public string? Dob { get; init; }
        public string? Sex { get; init; }
        public string Nationality { get; init; } = "";
        public string? Nation { get; init; }
        public string? Doe { get; init; }
        public string? Por { get; init; }
        public string? Poo { get; init; }
        public string? Religion { get; init; }
        public string? RegisterDate { get; init; }
        public string? Symbol { get; init; }
        public string? Father { get; init; }
        public string? Mother { get; init; }
        public string? Couple { get; init; }
        public string? Mrz { get; init; }
        public string NfcImg { get; init; } = "";
    }
}
