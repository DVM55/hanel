namespace IdCard.Hanel
{
    /// <summary>Lỗi nghiệp vụ máy chủ trả về (status thất bại), Message là thông báo hiển thị cho người dùng.</summary>
    internal sealed class ApiException : Exception
    {
        public ApiException(string message) : base(message) { }
    }
}
