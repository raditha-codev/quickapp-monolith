// ---------------------------------------
// Email: quickapp@ebenmonney.com
// Templates: www.ebenmonney.com/templates
// (c) 2024 www.ebenmonney.com/mit-license
// ---------------------------------------

using Shared.Contracts.DTOs.Orders;

namespace QuickApp.Core.Services.Shop
{
    public record OrderLine(int ProductId, int Quantity, decimal Discount = 0);

    public interface IOrdersService
    {
        Task<IReadOnlyList<OrderDto>> GetOrdersAsync(int? customerId = null, CancellationToken cancellationToken = default);
        Task<OrderDto?> GetOrderAsync(int id, CancellationToken cancellationToken = default);
        Task<OrderDto> CreateOrderAsync(int customerId, string cashierId, decimal discount, string? comments,
            IReadOnlyCollection<OrderLine> lines, CancellationToken cancellationToken = default);
        Task<OrderDto?> UpdateOrderAsync(int id, decimal discount, string? comments,
            CancellationToken cancellationToken = default);
        Task<bool> DeleteOrderAsync(int id, CancellationToken cancellationToken = default);
    }
}
