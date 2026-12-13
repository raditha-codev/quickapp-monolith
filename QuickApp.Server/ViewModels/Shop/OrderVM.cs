// ---------------------------------------
// Email: quickapp@ebenmonney.com
// Templates: www.ebenmonney.com/templates
// (c) 2024 www.ebenmonney.com/mit-license
// ---------------------------------------

using System.ComponentModel.DataAnnotations;

namespace QuickApp.Server.ViewModels.Shop
{
    public class OrderVM
    {
        public int Id { get; set; }
        public int CustomerId { get; set; }
        public string? CashierId { get; set; }
        public decimal Discount { get; set; }
        public string? Comments { get; set; }
        public decimal Subtotal { get; set; }
        public decimal Total { get; set; }
        public DateTime CreatedDate { get; set; }
        public ICollection<OrderDetailVM>? OrderDetails { get; set; }
    }

    public class OrderDetailVM
    {
        public int Id { get; set; }
        public int ProductId { get; set; }
        public decimal UnitPrice { get; set; }
        public int Quantity { get; set; }
        public decimal Discount { get; set; }
        public decimal LineTotal { get; set; }
    }

    public class OrderCreateVM
    {
        [Range(1, int.MaxValue)]
        public int CustomerId { get; set; }

        [Range(0, double.MaxValue)]
        public decimal Discount { get; set; }

        [StringLength(500)]
        public string? Comments { get; set; }

        [Required]
        [MinLength(1, ErrorMessage = "An order must contain at least one line.")]
        public List<OrderLineVM> OrderDetails { get; set; } = [];
    }

    public class OrderLineVM
    {
        [Range(1, int.MaxValue)]
        public int ProductId { get; set; }

        [Range(1, int.MaxValue)]
        public int Quantity { get; set; }

        [Range(0, double.MaxValue)]
        public decimal Discount { get; set; }
    }

    public class OrderUpdateVM
    {
        [Range(0, double.MaxValue)]
        public decimal Discount { get; set; }

        [StringLength(500)]
        public string? Comments { get; set; }
    }
}
