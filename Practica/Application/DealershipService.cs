using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text.RegularExpressions;
using MySql.Data.MySqlClient;

namespace Practica
{
    public sealed class DealershipService
    {
        public Database Db { get; }
        public ConnectionSettings Settings => Db.Settings;
        public DealershipService(ConnectionSettings settings) { Db = new Database(settings); }
        public DataTable Load(TableSpec spec) => Db.Query(spec.SelectSql);

        public AccountService Accounts => new AccountService(Db);

        public static Dictionary<string, object> Args(params object[] pairs)
        {
            var result = new Dictionary<string, object>();
            for (int i = 0; i < pairs.Length; i += 2) result[(string)pairs[i]] = pairs[i + 1];
            return result;
        }

        private static void RequireSpec(TableSpec spec)
        {
            if (!Catalog.All.Contains(spec)) throw new ArgumentException("Неизвестный справочник.");
        }

        public int Save(TableSpec spec, int? id, Dictionary<string, object> input, byte[] photo = null, string password = null)
        {
            RequireSpec(spec);
            var values = new Dictionary<string, object>();

            foreach (var field in spec.Fields)
            {
                if (!input.ContainsKey(field.Column) || input[field.Column] == null || input[field.Column] == DBNull.Value)
                    throw new InvalidOperationException("Заполните поле «" + field.Caption + "».");

                object value = input[field.Column];
                if (field.Kind == FieldKind.Money)
                {
                    decimal amount = Convert.ToDecimal(value);
                    if (amount <= 0 || amount > Catalog.MaxMoney || decimal.Round(amount, 2) != amount)
                        throw new InvalidOperationException("«" + field.Caption + "»: положительное число, до 99 999 999,99, не более двух знаков после запятой.");
                    value = amount;
                }
                else if (field.Kind == FieldKind.Lookup)
                {
                    value = Convert.ToInt32(value);
                    if ((int)value <= 0) throw new InvalidOperationException("Выберите «" + field.Caption + "».");
                }
                else
                {
                    string text = Convert.ToString(value).Trim();
                    if (text.Length == 0 || text.Length > 45 || text.Any(char.IsControl))
                        throw new InvalidOperationException("«" + field.Caption + "»: от 1 до 45 символов, без переносов строк.");
                    if (field.Kind == FieldKind.Choice && !field.Choices.Contains(text))

                        throw new InvalidOperationException("Выберите значение «" + field.Caption + "» из списка.");
                    if (field.Column == "phone" && !Regex.IsMatch(text, @"\A[+\d()\s-]{5,45}\z"))
                        throw new InvalidOperationException("Телефон: цифры, пробелы, +, скобки и дефис; минимум 5 символов.");

                    if (spec == Catalog.Employees && field.Column == "full_name")
                    {
                        if (!Regex.IsMatch(text, @"\A[А-Яа-яЁё]+(?:-[А-Яа-яЁё]+)*(?: +[А-Яа-яЁё]+(?:-[А-Яа-яЁё]+)*){1,2}\z"))
                            throw new InvalidOperationException("Введите фамилию и имя сотрудника, затем отчество при наличии.");

                        text = Input.FioText(string.Join(" ", text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)));
                    }
                    if (field.Column == "vin-code")
                    {
                        text = text.ToUpperInvariant();
                        if (!Regex.IsMatch(text, @"\A[A-HJ-NPR-Z0-9]{17}\z"))
                            throw new InvalidOperationException("VIN должен содержать 17 латинских букв и цифр, без I, O, Q.");
                    }
                    value = text;
                }
                values[field.Column] = value;
            }

            using (var connection = Db.Open())
            using (var transaction = connection.BeginTransaction())
            {
                if (id.HasValue)
                {
                    var existing = Database.Query(connection, "SELECT * FROM `" + spec.Table + "` WHERE `" + spec.Key + "`=@id FOR UPDATE", Args("id", id.Value), transaction);
                    if (existing.Rows.Count == 0) throw new InvalidOperationException("Запись уже удалена. Обновите таблицу.");
                    if (spec == Catalog.Cars && existing.Rows[0]["Orders_idOrders"] != DBNull.Value)
                        throw new InvalidOperationException("Нельзя изменять проданный автомобиль. Сначала отмените соответствующий заказ.");
                }
                string[] unique = spec == Catalog.Cars ? new[] { "vin-code" } : spec == Catalog.Clients ? new[] { "passport" } :
                    spec == Catalog.Employees ? new[] { "login" } : spec == Catalog.Roles ? new[] { "role_name" } :
                    spec == Catalog.Models ? new[] { "brand", "model" } : new string[0];
                if (unique.Length > 0)
                {
                    var check = new Dictionary<string, object>(values) { ["exclude"] = id ?? 0 };
                    var duplicate = Database.Query(connection, "SELECT `" + spec.Key + "` FROM `" + spec.Table + "` WHERE " +
                        string.Join(" AND ", unique.Select(c => "`" + c + "`=@" + c.Replace('-', '_'))) + " AND `" + spec.Key + "`<>@exclude LIMIT 1",
                        ParameterNames(check), transaction);
                    if (duplicate.Rows.Count > 0) throw new InvalidOperationException("Такая запись уже существует (" +
                        string.Join(", ", unique.Select(c => spec.Fields.First(f => f.Column == c).Caption)) + ").");
                }
                var args = ParameterNames(values);
                string sql;
                if (id.HasValue)
                {
                    args["id"] = id.Value;
                    sql = "UPDATE `" + spec.Table + "` SET " + string.Join(",", spec.Fields.Select(f =>
                        "`" + f.Column + "`=@" + f.Column.Replace('-', '_'))) + " WHERE `" + spec.Key + "`=@id";
                }
                else sql = "INSERT INTO `" + spec.Table + "` (" + string.Join(",", spec.Fields.Select(f => "`" + f.Column + "`")) +
                    ") VALUES (" + string.Join(",", spec.Fields.Select(f => "@" + f.Column.Replace('-', '_'))) + ")";
                using (var command = Database.Command(connection, sql, args, transaction))
                {
                    command.ExecuteNonQuery();
                    int result = id ?? checked((int)command.LastInsertedId);
                    if (photo != null && spec == Catalog.Cars) StorePhoto(connection, transaction, result, photo);
                    if (spec == Catalog.Employees && !string.IsNullOrEmpty(password))
                        AccountService.StorePassword(connection, transaction, result, (string)values["login"], password);
                    transaction.Commit();
                    return result;
                }
            }
        }

        private static void StorePhoto(MySqlConnection connection, MySqlTransaction transaction, int carId, byte[] photo)
        {
            string sql = photo.Length == 0
                ? "DELETE FROM CarPhotos WHERE Cars_idCar=@id"
                : "INSERT INTO CarPhotos (Cars_idCar, photo) VALUES (@id, @photo) ON DUPLICATE KEY UPDATE photo=@photo";
            using (var command = Database.Command(connection, sql, Args("id", carId, "photo", photo), transaction))
                command.ExecuteNonQuery();
        }

        public byte[] CarPhoto(int id)
        {
            var table = Db.Query("SELECT photo FROM CarPhotos WHERE Cars_idCar=@id", Args("id", id));
            return table.Rows.Count == 0 ? null : (byte[])table.Rows[0][0];
        }

        private static Dictionary<string, object> ParameterNames(Dictionary<string, object> values) =>
            values.ToDictionary(v => v.Key.Replace('-', '_'), v => v.Value);

        public void Delete(TableSpec spec, int id)
        {
            RequireSpec(spec);
            using (var connection = Db.Open())
            using (var transaction = connection.BeginTransaction())
            {
                var existing = Database.Query(connection, "SELECT * FROM `" + spec.Table + "` WHERE `" + spec.Key + "`=@id FOR UPDATE", Args("id", id), transaction);
                if (existing.Rows.Count == 0) throw new InvalidOperationException("Запись уже удалена. Обновите таблицу.");
                if (spec == Catalog.Cars && existing.Rows[0]["Orders_idOrders"] != DBNull.Value)
                    throw new InvalidOperationException("Нельзя удалить автомобиль из оформленного заказа.");
                string reference = spec == Catalog.Models ? "Cars WHERE Models_idModel=@id" :
                    spec == Catalog.Deliveries ? "Cars WHERE Deliveries_idDeliveries=@id" :
                    spec == Catalog.Suppliers ? "Deliveries WHERE Suppliers_idSupplier=@id" :
                    spec == Catalog.Roles ? "Employees WHERE Role_idRole=@id" :
                    spec == Catalog.Clients ? "Orders WHERE Clients_idClient=@id" :
                    spec == Catalog.Employees ? "Orders WHERE Employees_idEmployee=@id" : null;
                if (reference != null && Database.Query(connection, "SELECT 1 FROM " + reference + " LIMIT 1", Args("id", id), transaction).Rows.Count > 0)
                    throw new InvalidOperationException("Запись используется в других разделах. Сначала удалите или измените связанные записи.");
                using (var command = Database.Command(connection, "DELETE FROM `" + spec.Table + "` WHERE `" + spec.Key + "`=@id", Args("id", id), transaction))
                    command.ExecuteNonQuery();
                transaction.Commit();
            }
        }

        public DataTable Orders(DateTime? from = null, DateTime? to = null)
        {
            string where = from.HasValue ? " WHERE o.sale_date >= @from AND o.sale_date < @to" : "";
            return Db.Query("SELECT o.idOrders AS id, o.sale_date AS `Дата продажи`, cl.full_name AS `Клиент`, " +
                "COALESCE(e.full_name, e.login) AS `Сотрудник`, o.final_price AS `Сумма, ₽`, " +
                "(SELECT COUNT(*) FROM Cars c WHERE c.Orders_idOrders=o.idOrders) AS `Автомобилей` " +
                "FROM Orders o JOIN Clients cl ON cl.idClient=o.Clients_idClient " +
                "JOIN Employees e ON e.idEmployee=o.Employees_idEmployee" + where + " ORDER BY o.sale_date DESC, o.idOrders DESC",
                from.HasValue ? Args("from", from.Value.Date, "to", to.Value.Date.AddDays(1)) : null);
        }

        public DataTable SaleCars(int? orderId = null) => Db.Query(
            "SELECT c.idCar AS id, CONCAT(m.brand, ' ', m.model) AS `Модель`, c.`vin-code` AS `VIN`, " +
            "c.color AS `Цвет`, c.price AS `Цена, ₽`, c.Orders_idOrders AS order_id FROM Cars c " +
            "JOIN Models m ON m.idModel=c.Models_idModel WHERE (c.Orders_idOrders IS NULL AND c.status=@available) " +
            "OR c.Orders_idOrders=@orderId ORDER BY c.idCar", Args("available", Catalog.Available, "orderId", orderId ?? 0));

        public DataRow OrderDetails(int id)
        {
            var result = Db.Query("SELECT * FROM Orders WHERE idOrders=@id", Args("id", id));
            if (result.Rows.Count == 0) throw new InvalidOperationException("Заказ уже удален. Обновите таблицу.");
            return result.Rows[0];
        }

        public int SaveOrder(int? id, int clientId, int employeeId, DateTime date, decimal total, IEnumerable<int> carIds)
            => SaveOrder(id, clientId, employeeId, date, total, carIds, false);

        public int ConfirmOrder(int? id, int clientId, int employeeId, DateTime date, decimal quotedTotal, IEnumerable<int> carIds)
            => SaveOrder(id, clientId, employeeId, date, quotedTotal, carIds, true);

        private int SaveOrder(int? id, int clientId, int employeeId, DateTime date, decimal total, IEnumerable<int> carIds, bool verifyQuote)
        {
            var ids = carIds.Distinct().OrderBy(i => i).ToArray();
            if (ids.Length == 0) throw new InvalidOperationException("Выберите хотя бы один автомобиль.");
            if (clientId <= 0 || employeeId <= 0) throw new InvalidOperationException("Выберите клиента и сотрудника.");
            if (date.Date > DateTime.Today) throw new InvalidOperationException("Дата продажи не может быть в будущем.");
            if (total <= 0 || total > Catalog.MaxMoney || decimal.Round(total, 2) != total)
                throw new InvalidOperationException("Сумма заказа: от 0,01 до 99 999 999,99 ₽, не более двух знаков после запятой.");
            using (var connection = Db.Open())
            using (var transaction = connection.BeginTransaction())
            {
                decimal? previousTotal = null;
                if (id.HasValue)
                {
                    var order = Database.Query(connection, "SELECT final_price FROM Orders WHERE idOrders=@id FOR UPDATE", Args("id", id.Value), transaction);
                    if (order.Rows.Count == 0) throw new InvalidOperationException("Заказ уже удален.");
                    previousTotal = Convert.ToDecimal(order.Rows[0]["final_price"]);
                }
                string list = string.Join(",", ids);
                var cars = Database.Query(connection, "SELECT idCar, status, price, Orders_idOrders FROM Cars WHERE idCar IN (" + list +
                    ") OR Orders_idOrders=@oldId ORDER BY idCar FOR UPDATE", Args("oldId", id ?? 0), transaction);
                var prices = new List<decimal>();
                foreach (int carId in ids)
                {
                    var row = cars.Rows.Cast<DataRow>().FirstOrDefault(r => Convert.ToInt32(r["idCar"]) == carId);
                    if (row == null) throw new InvalidOperationException("Один из автомобилей уже удален. Откройте заказ заново.");
                    bool own = row["Orders_idOrders"] != DBNull.Value && id.HasValue && Convert.ToInt32(row["Orders_idOrders"]) == id.Value;
                    if (!own && (row["Orders_idOrders"] != DBNull.Value || Convert.ToString(row["status"]) != Catalog.Available))
                        throw new InvalidOperationException("Автомобиль №" + carId + " больше не доступен для продажи. Обновите список.");
                    prices.Add(Convert.ToDecimal(row["price"]));
                }
                if (verifyQuote)
                {
                    var oldIds = cars.Rows.Cast<DataRow>().Where(row => row["Orders_idOrders"] != DBNull.Value)
                        .Select(row => Convert.ToInt32(row["idCar"]));
                    var quote = new SaleQuote(prices, ids.SequenceEqual(oldIds) ? previousTotal : null);
                    if (quote.Total != total)
                        throw new InvalidOperationException("Стоимость заказа изменилась. Откройте заказ заново и проверьте итоговую сумму.");
                }
                var args = Args("client", clientId, "employee", employeeId, "date", date.Date, "total", total, "id", id ?? 0);
                int orderId;
                using (var command = Database.Command(connection, id.HasValue ?
                    "UPDATE Orders SET sale_date=@date, final_price=@total, Employees_idEmployee=@employee, Clients_idClient=@client WHERE idOrders=@id" :
                    "INSERT INTO Orders (sale_date,final_price,Employees_idEmployee,Clients_idClient) VALUES (@date,@total,@employee,@client)", args, transaction))
                {
                    command.ExecuteNonQuery();
                    orderId = id ?? checked((int)command.LastInsertedId);
                }
                using (var command = Database.Command(connection,
                    "UPDATE Cars SET Orders_idOrders=NULL, status=@available WHERE Orders_idOrders=@id AND idCar NOT IN (" + list + ")",
                    Args("available", Catalog.Available, "id", orderId), transaction)) command.ExecuteNonQuery();
                using (var command = Database.Command(connection,
                    "UPDATE Cars SET Orders_idOrders=@id, status=@sold WHERE idCar IN (" + list + ")",
                    Args("id", orderId, "sold", Catalog.Sold), transaction)) command.ExecuteNonQuery();
                transaction.Commit();
                return orderId;
            }
        }

        public void CancelOrder(int id)
        {
            using (var connection = Db.Open())
            using (var transaction = connection.BeginTransaction())
            {
                if (Database.Query(connection, "SELECT idOrders FROM Orders WHERE idOrders=@id FOR UPDATE", Args("id", id), transaction).Rows.Count == 0)
                    throw new InvalidOperationException("Заказ уже удален.");
                using (var command = Database.Command(connection, "UPDATE Cars SET Orders_idOrders=NULL, status=@status WHERE Orders_idOrders=@id",
                    Args("status", Catalog.Available, "id", id), transaction)) command.ExecuteNonQuery();
                using (var command = Database.Command(connection, "DELETE FROM Orders WHERE idOrders=@id", Args("id", id), transaction)) command.ExecuteNonQuery();
                transaction.Commit();
            }
        }

        public DataRow Summary() => Db.Query("SELECT " +
            "(SELECT COUNT(*) FROM Cars WHERE Orders_idOrders IS NULL AND status='В наличии') AS available, " +
            "(SELECT COUNT(*) FROM Clients) AS clients, (SELECT COUNT(*) FROM Orders) AS orders, " +
            "(SELECT COALESCE(SUM(final_price),0) FROM Orders WHERE sale_date>=@month AND sale_date<@next) AS revenue",
            Args("month", new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1),
                "next", new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1).AddMonths(1))).Rows[0];

        public string Contract(int id)
        {
            using (var connection = Db.Open())
            using (var transaction = connection.BeginTransaction(IsolationLevel.RepeatableRead))
            {
                var table = Database.Query(connection, "SELECT o.*, cl.full_name, cl.passport, cl.phone, COALESCE(e.full_name, e.login) AS seller_name FROM Orders o " +
                    "JOIN Clients cl ON cl.idClient=o.Clients_idClient JOIN Employees e ON e.idEmployee=o.Employees_idEmployee " +
                    "WHERE o.idOrders=@id", Args("id", id), transaction);
                if (table.Rows.Count == 0) throw new InvalidOperationException("Заказ не найден.");
                var row = table.Rows[0];
                var cars = Database.Query(connection, "SELECT m.brand, m.model, c.`vin-code`, c.color FROM Cars c " +
                    "JOIN Models m ON m.idModel=c.Models_idModel WHERE c.Orders_idOrders=@id ORDER BY c.idCar", Args("id", id), transaction);
                string text = "AUTOCAR • АИС автосалона\n\nДОГОВОР КУПЛИ-ПРОДАЖИ №" + id + "\nДата продажи: " +
                    Convert.ToDateTime(row["sale_date"]).ToString("dd.MM.yyyy") + "\n\nПокупатель: " + row["full_name"] +
                    "\nПаспорт: " + row["passport"] + "\nТелефон: " + row["phone"] + "\nСотрудник автосалона: " + row["seller_name"] + "\n\nАвтомобили:\n";
                foreach (DataRow car in cars.Rows) text += car["brand"] + " " + car["model"] + "\nVIN: " + car["vin-code"] + " • Цвет: " + car["color"] + "\n\n";
                text += "ИТОГО: " + Convert.ToDecimal(row["final_price"]).ToString("N2") + " ₽\n\n" +
                    "Продавец передает указанные в договоре автомобили, а покупатель принимает их и оплачивает итоговую стоимость.\n\n" +
                    "Покупатель: ____________________\n\nПредставитель автосалона: ____________________";
                transaction.Commit();
                return text;
            }
        }
    }
}
