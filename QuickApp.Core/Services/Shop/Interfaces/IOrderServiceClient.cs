using Shared.Contracts.DTOs.Orders;

namespace QuickApp.Core.Services.Shop
{
    /// <summary>
    /// HTTP client for the standalone order-service, which owns all order data.
    /// </summary>
    public interface IOrderServiceClient
    {
        Task<IReadOnlyList<OrderDto>> GetOrdersAsync(int? customerId = null, string? cashierId = null,
            CancellationToken cancellationToken = default);
        Task<OrderDto?> GetOrderAsync(int id, CancellationToken cancellationToken = default);
        Task<OrderDto> CreateOrderAsync(CreateOrderRequest request, CancellationToken cancellationToken = default);
        Task<OrderDto?> UpdateOrderAsync(int id, UpdateOrderRequest request, CancellationToken cancellationToken = default);
        Task<bool> DeleteOrderAsync(int id, CancellationToken cancellationToken = default);
    }
}
