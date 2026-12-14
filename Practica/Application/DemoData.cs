using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace Practica
{
    public static class DemoData
    {
        public sealed class Result
        {
            public int Orders { get; set; }

            public int Cars { get; set; }

            public List<string> Users { get; } = new List<string>();

        }

        private static readonly string[] Surnames = { "Иванов", "Петров", "Сидорова", "Кузнецов", "Смирнова", "Попов", "Васильева", "Соколов", "Михайлова", "Новиков", "Федорова", "Морозов", "Волкова", "Алексеев", "Лебедева", "Семенов", "Егорова", "Павлов", "Козлова", "Степанов" };
        private static readonly string[] Names = { "Александр", "Мария", "Дмитрий", "Елена", "Сергей", "Анна", "Андрей", "Ольга", "Михаил", "Наталья", "Иван", "Татьяна", "Артем", "Юлия", "Николай", "Карина" };
        private static readonly string[] Patronymics = { "Александрович", "Сергеевна", "Игоревич", "Викторовна", "Олегович", "Андреевна", "Павлович", "Дмитриевна" };
        private static readonly string[] Companies = { "ООО Авто-Трейд", "АО Русские машины", "ООО Регион-Авто" };
        private static readonly string[][] Models =
        {
            new[] { "LADA", "Vesta" }, new[] { "LADA", "Granta" }, new[] { "Kia", "Rio" },
            new[] { "Hyundai", "Solaris" }, new[] { "Skoda", "Octavia" }, new[] { "Toyota", "Camry" }, new[] { "Renault", "Logan" }
        };
        private static readonly string[] Colors = { "Черный", "Белый", "Серебристый", "Красный", "Синий", "Серый" };
        private static readonly string[][] Users =
        {
            new[] { "prodavec", "Продавец-консультант", Access.Seller, "Sdelka2026", "Васильева Анна Сергеевна" },
            new[] { "tovaroved", "Товаровед", Access.Expert, "Sklad2026", "Кузнецов Андрей Павлович" }
        };

        public static Result Seed(DealershipService service, int orders)
        {
            int employee = Session.UserId;

            if (employee <= 0) throw new InvalidOperationException("Войдите в систему под учетной записью администратора.");
            var random = new Random();
            var result = new Result();
            EnsureUsers(service, result);

            EnsureSuppliers(service);
            EnsureModels(service);
            var deliveries = EnsureDeliveries(service, random);
            var models = Ids(service.Db.Query(Catalog.ModelLookup));

            var clients = AddClients(service, Math.Max(orders, 20), random);
            if (deliveries.Count == 0 || models.Count == 0 || clients.Count == 0)
                throw new InvalidOperationException("Не удалось подготовить справочники для демонстрационных данных.");

            // Оставляем автомобили в наличии, чтобы после загрузки можно было показать оформление продажи.
            decimal[] stockPrices = { 1750000m, 2000000m, 2450000m, 3100000m };
            for (int i = 0; i < stockPrices.Length; i++)
                AddCar(service, models[i % models.Count], deliveries[i % deliveries.Count], stockPrices[i], random);
            for (int i = 0; i < orders; i++)
            {
                var cars = new List<int>();
                var prices = new List<decimal>();
                int carCount = random.Next(1, 3);
                for (int c = 0; c < carCount; c++)
                {
                    decimal price = 900000m + random.Next(0, 60) * 25000m;
                    try
                    {
                        cars.Add(AddCar(service, models[random.Next(models.Count)], deliveries[random.Next(deliveries.Count)], price, random));
                        prices.Add(price);
                    }
                    catch (InvalidOperationException) { }
                }
                if (cars.Count == 0) continue;
                decimal total = new SaleQuote(prices).Total;
                DateTime date = DateTime.Today.AddDays(-random.Next(0, 180));
                try
                {
                    service.SaveOrder(null, clients[random.Next(clients.Count)], employee, date, total, cars);
                    result.Orders++;
                    result.Cars += cars.Count;
                }
                catch (InvalidOperationException) { }
            }
            return result;
        }

        private static void EnsureUsers(DealershipService service, Result result)
        {
            foreach (var user in Users)
            {
                var role = service.Db.Query("SELECT idRole AS id FROM Role WHERE role_name=@role",
                    DealershipService.Args("role", user[2]));
                if (role.Rows.Count == 0) continue;
                try { service.Accounts.Register(user[0], user[1], Convert.ToInt32(role.Rows[0]["id"]), user[3], user[4]); }
                catch (InvalidOperationException) { }
                if (!result.Users.Contains(user[0]))
                    result.Users.Add(user[0] + " / " + user[3] + " (" + user[2] + ")");
            }
        }

        private static void EnsureSuppliers(DealershipService service)
        {
            foreach (string company in Companies)
                TryAdd(service, Catalog.Suppliers, DealershipService.Args("company_name", company, "phone", "+7 (495) 555-0" + (company.Length % 90 + 10)));
        }

        private static void EnsureModels(DealershipService service)
        {
            foreach (var model in Models)
                TryAdd(service, Catalog.Models, DealershipService.Args("brand", model[0], "model", model[1]));
        }

        private static List<int> EnsureDeliveries(DealershipService service, Random random)
        {
            var suppliers = Ids(service.Db.Query(Catalog.SupplierLookup));
            int existing = service.Db.Query(Catalog.DeliveryLookup).Rows.Count;
            for (int i = existing; i < 4 && suppliers.Count > 0; i++)
            {
                TryAdd(service, Catalog.Deliveries, DealershipService.Args(
                    "delivery", "Поставка " + DateTime.Today.AddDays(-7 * i).ToString("dd.MM.yyyy"),
                    "price", 3000000m + i * 100000m,
                    "Suppliers_idSupplier", suppliers[random.Next(suppliers.Count)]));
            }
            return Ids(service.Db.Query(Catalog.DeliveryLookup));
        }

        private static List<int> AddClients(DealershipService service, int count, Random random)
        {
            for (int i = 0; i < count; i++)
            {
                string name = Surnames[random.Next(Surnames.Length)] + " " + Names[random.Next(Names.Length)] + " " + Patronymics[random.Next(Patronymics.Length)];
                string passport = random.Next(1000, 9999) + " " + random.Next(100000, 999999);
                string phone = "+7 (9" + random.Next(10, 99) + ") " + random.Next(100, 999) + "-" + random.Next(10, 99) + "-" + random.Next(10, 99);
                TryAdd(service, Catalog.Clients, DealershipService.Args("full_name", name, "passport", passport, "phone", phone));
            }
            return Ids(service.Db.Query(Catalog.ClientLookup));
        }

        private static int AddCar(DealershipService service, int model, int delivery, decimal price, Random random)
        {
            string vin = Guid.NewGuid().ToString("N").Substring(0, 17).ToUpperInvariant();
            var values = DealershipService.Args(
                "vin-code", vin, "color", Colors[random.Next(Colors.Length)], "price", price,
                "status", Catalog.Available, "Models_idModel", model, "Deliveries_idDeliveries", delivery);
            return service.Save(Catalog.Cars, null, values);
        }

        private static void TryAdd(DealershipService service, TableSpec spec, Dictionary<string, object> values)
        {
            try { service.Save(spec, null, values); }
            catch (InvalidOperationException) { }
        }

        private static List<int> Ids(DataTable table) =>
            table.Rows.Cast<DataRow>().Select(r => Convert.ToInt32(r["id"])).ToList();
    }
}
