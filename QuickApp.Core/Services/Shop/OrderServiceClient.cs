using System.Net;
using System.Net.Http.Json;
using Shared.Contracts.DTOs.Orders;

namespace QuickApp.Core.Services.Shop
{
    public class OrderServiceClient(HttpClient httpClient) : IOrderServiceClient
    {
        private const string OrdersPath = "api/orders";

        public async Task<IReadOnlyList<OrderDto>> GetOrdersAsync(int? customerId = null, string? cashierId = null,
            CancellationToken cancellationToken = default)
        {
            var query = new List<string>();

            if (customerId.HasValue)
                query.Add($"customerId={customerId.Value}");

            if (!string.IsNullOrWhiteSpace(cashierId))
                query.Add($"cashierId={Uri.EscapeDataString(cashierId)}");

            var uri = query.Count == 0 ? OrdersPath : $"{OrdersPath}?{string.Join('&', query)}";

            using var response = await SendAsync(() => httpClient.GetAsync(uri, cancellationToken));
            await EnsureSuccessAsync(response, cancellationToken);
            return await response.Content.ReadFromJsonAsync<List<OrderDto>>(cancellationToken) ?? [];
        }

        public async Task<OrderDto?> GetOrderAsync(int id, CancellationToken cancellationToken = default)
        {
            using var response = await SendAsync(() => httpClient.GetAsync($"{OrdersPath}/{id}", cancellationToken));
            return await ReadAsync<OrderDto>(response, cancellationToken);
        }

        public async Task<OrderDto> CreateOrderAsync(CreateOrderRequest request,
            CancellationToken cancellationToken = default)
        {
            using var response = await SendAsync(() =>
                httpClient.PostAsJsonAsync(OrdersPath, request, cancellationToken));

            return await ReadAsync<OrderDto>(response, cancellationToken)
                ?? throw new OrderServiceException("The order service returned an empty response.");
        }

        public async Task<OrderDto?> UpdateOrderAsync(int id, UpdateOrderRequest request,
            CancellationToken cancellationToken = default)
        {
            using var response = await SendAsync(() =>
                httpClient.PutAsJsonAsync($"{OrdersPath}/{id}", request, cancellationToken));

            return await ReadAsync<OrderDto>(response, cancellationToken);
        }

        public async Task<bool> DeleteOrderAsync(int id, CancellationToken cancellationToken = default)
        {
            using var response = await SendAsync(() => httpClient.DeleteAsync($"{OrdersPath}/{id}", cancellationToken));

            if (response.StatusCode == HttpStatusCode.NotFound)
                return false;

            await EnsureSuccessAsync(response, cancellationToken);
            return true;
        }

        private static async Task<HttpResponseMessage> SendAsync(Func<Task<HttpResponseMessage>> send)
        {
            try
            {
                return await send();
            }
            catch (HttpRequestException ex)
            {
                throw new OrderServiceException("The order service is unavailable.", ex);
            }
            catch (TaskCanceledException ex) when (!ex.CancellationToken.IsCancellationRequested)
            {
                throw new OrderServiceException("The order service did not respond in time.", ex);
            }
        }

        private static async Task<T?> ReadAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
            where T : class
        {
            if (response.StatusCode == HttpStatusCode.NotFound)
                return null;

            await EnsureSuccessAsync(response, cancellationToken);
            return await response.Content.ReadFromJsonAsync<T>(cancellationToken);
        }

        private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
        {
            if (response.IsSuccessStatusCode)
                return;

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new OrderServiceException(
                $"The order service returned {(int)response.StatusCode} ({response.ReasonPhrase}).", response.StatusCode, body);
        }
    }
}
