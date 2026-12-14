using System;
using System.Collections.Generic;
using System.Linq;

namespace Practica
{
    public sealed class SaleQuote
    {
        public const decimal DiscountThreshold = 2000000m;
        public const decimal DiscountRate = 0.10m;

        public decimal BasePrice { get; }
        public decimal Discount { get; }
        public decimal Total => BasePrice - Discount;
        public bool UsesSavedTotal { get; }

        public SaleQuote(IEnumerable<decimal> prices, decimal? savedTotal = null)
        {
            var amounts = prices.ToArray();

            BasePrice = amounts.Sum();

            UsesSavedTotal = savedTotal.HasValue;
            Discount = savedTotal.HasValue

                ? BasePrice - savedTotal.Value
                : amounts.Where(price => price > DiscountThreshold)

                    .Sum(price => Math.Round(price * DiscountRate, 2, MidpointRounding.AwayFromZero));
        }
    }
}
