namespace ECommerce.Application.DTOs.Common
{
    public class CommonResponseDto
    {
        public bool Success { get; set; }
        public string Message { get; set; } = string.Empty;
        public object? Data { get; set; }
        public IEnumerable<string>? Errors { get; set; }
    }
}
