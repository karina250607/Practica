using System.Collections.Generic;
using System.Linq;

namespace Practica
{
    public static class Access
    {
        public const string Admin = "Администратор";
        public const string Seller = "Продавец";
        public const string Expert = "Товаровед";

        private static readonly Dictionary<string, string[]> Viewable = new Dictionary<string, string[]>
        {
            { Admin, new[] { "home", "Cars", "orders", "Clients", "Deliveries", "Suppliers", "Models", "Employees", "Role", "reports" } },
            { Seller, new[] { "home", "Cars", "orders", "Clients", "reports" } },
            { Expert, new[] { "home", "Cars", "Deliveries", "Suppliers", "Models" } }
        };

        private static readonly Dictionary<string, string[]> Editable = new Dictionary<string, string[]>
        {
            { Admin, new[] { "Cars", "orders", "Clients", "Deliveries", "Suppliers", "Models", "Employees", "Role" } },
            { Seller, new[] { "orders", "Clients" } },
            { Expert, new[] { "Cars", "Deliveries", "Suppliers", "Models" } }
        };

        public static bool Can(string section) => Has(Viewable, section);

        public static bool CanEdit(string section) => Has(Editable, section);

        private static bool Has(Dictionary<string, string[]> map, string section)
        {
            string[] allowed;
            return Session.IsAuthenticated && map.TryGetValue(Session.RoleName ?? "", out allowed) && allowed.Contains(section);
        }
    }
}
