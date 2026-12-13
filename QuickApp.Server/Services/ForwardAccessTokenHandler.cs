using System.Net.Http.Headers;

namespace QuickApp.Server.Services
{
    /// <summary>
    /// Passes the signed-in user's bearer token on to the order-service, which validates it itself.
    /// </summary>
    public class ForwardAccessTokenHandler(IHttpContextAccessor httpContextAccessor) : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var authorization = httpContextAccessor.HttpContext?.Request.Headers.Authorization.ToString();

            if (request.Headers.Authorization is null &&
                AuthenticationHeaderValue.TryParse(authorization, out var header) &&
                string.Equals(header.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase))
            {
                request.Headers.Authorization = header;
            }

            return base.SendAsync(request, cancellationToken);
        }
    }
}
