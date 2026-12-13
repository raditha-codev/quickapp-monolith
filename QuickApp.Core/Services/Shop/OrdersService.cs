// ---------------------------------------
// Email: quickapp@ebenmonney.com
// Templates: www.ebenmonney.com/templates
// (c) 2024 www.ebenmonney.com/mit-license
// ---------------------------------------

using Microsoft.EntityFrameworkCore;
using QuickApp.Core.Infrastructure;
using Shared.Contracts.DTOs.Orders;

namespace QuickApp.Core.Services.Shop
{
    /// <summary>
    /// Validates orders against monolith-owned data (customers, products) and delegates
    /// persistence to the standalone order-service over HTTP.
    /// </summary>
    public class OrdersService(ApplicationDbContext dbContext, IOrderServiceClient orderServiceClient) : IOrdersService
    {
        public Task<IReadOnlyList<OrderDto>> GetOrdersAsync(int? customerId = null,
            CancellationToken cancellationToken = default) =>
            orderServiceClient.GetOrdersAsync(customerId, cancellationToken: cancellationToken);

        public Task<OrderDto?> GetOrderAsync(int id, CancellationToken cancellationToken = default) =>
            orderServiceClient.GetOrderAsync(id, cancellationToken);

        public async Task<OrderDto> CreateOrderAsync(int customerId, string cashierId, decimal discount,
            string? comments, IReadOnlyCollection<OrderLine> lines, CancellationToken cancellationToken = default)
        {
            if (lines.Count == 0)
                throw new OrderValidationException("An order must contain at least one line.");

            if (!await dbContext.Customers.AnyAsync(c => c.Id == customerId, cancellationToken))
                throw new OrderValidationException($"Customer {customerId} was not found.");

            var productIds = lines.Select(l => l.ProductId).Distinct().ToList();
            var products = await dbContext.Products
                .AsNoTracking()
                .Where(p => productIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, cancellationToken);

            var details = new List<CreateOrderDetailRequest>();

            foreach (var line in lines)
            {
                if (!products.TryGetValue(line.ProductId, out var product))
                    throw new OrderValidationException($"Product {line.ProductId} was not found.");

                if (!product.IsActive || product.IsDiscontinued)
                    throw new OrderValidationException($"Product {line.ProductId} is not available for sale.");

                details.Add(new CreateOrderDetailRequest
                {
                    ProductId = product.Id,
                    UnitPrice = product.SellingPrice,
                    Quantity = line.Quantity,
                    Discount = line.Discount
                });
            }

            return await orderServiceClient.CreateOrderAsync(new CreateOrderRequest
            {
                CustomerId = customerId,
                CashierId = cashierId,
                Discount = discount,
                Comments = comments,
                Details = details
            }, cancellationToken);
        }

        public Task<OrderDto?> UpdateOrderAsync(int id, decimal discount, string? comments,
            CancellationToken cancellationToken = default) =>
            orderServiceClient.UpdateOrderAsync(id, new UpdateOrderRequest { Discount = discount, Comments = comments },
                cancellationToken);

        public Task<bool> DeleteOrderAsync(int id, CancellationToken cancellationToken = default) =>
            orderServiceClient.DeleteOrderAsync(id, cancellationToken);
    }
}
