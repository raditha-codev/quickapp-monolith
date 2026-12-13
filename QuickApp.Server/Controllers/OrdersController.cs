// ---------------------------------------
// Email: quickapp@ebenmonney.com
// Templates: www.ebenmonney.com/templates
// (c) 2024 www.ebenmonney.com/mit-license
// ---------------------------------------

using System.Net;
using AutoMapper;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QuickApp.Core.Services.Shop;
using QuickApp.Server.ViewModels.Shop;

namespace QuickApp.Server.Controllers
{
    [Route("api/orders")]
    [Authorize]
    public class OrdersController(ILogger<OrdersController> logger, IMapper mapper, IOrdersService ordersService)
        : BaseApiController(logger, mapper)
    {
        [HttpGet]
        [ProducesResponseType(200, Type = typeof(IEnumerable<OrderVM>))]
        public async Task<IActionResult> GetOrders([FromQuery] int? customerId, CancellationToken cancellationToken)
        {
            return await CallOrderServiceAsync(async () =>
                Ok(_mapper.Map<IEnumerable<OrderVM>>(await ordersService.GetOrdersAsync(customerId, cancellationToken))));
        }

        [HttpGet("{id:int}", Name = GetOrderActionName)]
        [ProducesResponseType(200, Type = typeof(OrderVM))]
        [ProducesResponseType(404)]
        public async Task<IActionResult> GetOrder(int id, CancellationToken cancellationToken)
        {
            return await CallOrderServiceAsync(async () =>
            {
                var order = await ordersService.GetOrderAsync(id, cancellationToken);
                return order == null ? NotFound(id) : Ok(_mapper.Map<OrderVM>(order));
            });
        }

        [HttpPost]
        [ProducesResponseType(201, Type = typeof(OrderVM))]
        [ProducesResponseType(400)]
        public async Task<IActionResult> CreateOrder([FromBody] OrderCreateVM order, CancellationToken cancellationToken)
        {
            var cashierId = GetCurrentUserId();
            var lines = order.OrderDetails.Select(d => new OrderLine(d.ProductId, d.Quantity, d.Discount)).ToList();

            return await CallOrderServiceAsync(async () =>
            {
                var created = await ordersService.CreateOrderAsync(order.CustomerId, cashierId, order.Discount,
                    order.Comments, lines, cancellationToken);

                _logger.LogInformation("Order {OrderId} created in order-service for customer {CustomerId}",
                    created.Id, created.CustomerId);

                return CreatedAtRoute(GetOrderActionName, new { id = created.Id }, _mapper.Map<OrderVM>(created));
            });
        }

        [HttpPut("{id:int}")]
        [ProducesResponseType(200, Type = typeof(OrderVM))]
        [ProducesResponseType(404)]
        public async Task<IActionResult> UpdateOrder(int id, [FromBody] OrderUpdateVM order,
            CancellationToken cancellationToken)
        {
            return await CallOrderServiceAsync(async () =>
            {
                var updated = await ordersService.UpdateOrderAsync(id, order.Discount, order.Comments, cancellationToken);
                return updated == null ? NotFound(id) : Ok(_mapper.Map<OrderVM>(updated));
            });
        }

        [HttpDelete("{id:int}")]
        [ProducesResponseType(204)]
        [ProducesResponseType(404)]
        public async Task<IActionResult> DeleteOrder(int id, CancellationToken cancellationToken)
        {
            return await CallOrderServiceAsync(async () =>
                await ordersService.DeleteOrderAsync(id, cancellationToken) ? NoContent() : NotFound(id));
        }

        private const string GetOrderActionName = "GetOrder";

        private async Task<IActionResult> CallOrderServiceAsync(Func<Task<IActionResult>> action)
        {
            try
            {
                return await action();
            }
            catch (OrderValidationException ex)
            {
                AddModelError(ex.Message);
                return BadRequest(ModelState);
            }
            catch (OrderServiceException ex) when (ex.StatusCode == HttpStatusCode.BadRequest)
            {
                return BadRequest(ex.ResponseBody);
            }
            catch (OrderServiceException ex)
            {
                _logger.LogError(ex, "Order service call failed");
                return Problem("The order service request failed.", statusCode: StatusCodes.Status502BadGateway);
            }
        }
    }
}
