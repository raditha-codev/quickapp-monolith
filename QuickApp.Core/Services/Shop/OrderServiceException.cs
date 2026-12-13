using System.Net;

namespace QuickApp.Core.Services.Shop
{
    public class OrderServiceException : Exception
    {
        public OrderServiceException(string message, Exception? innerException = null)
            : base(message, innerException) { }

        public OrderServiceException(string message, HttpStatusCode statusCode, string? responseBody)
            : base(message)
        {
            StatusCode = statusCode;
            ResponseBody = responseBody;
        }

        public HttpStatusCode? StatusCode { get; }

        public string? ResponseBody { get; }
    }

    public class OrderValidationException(string message) : Exception(message);
}
