using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Reflection;
using MySql.Data.MySqlClient;

namespace Practica
{
    public sealed class Database
    {
        private readonly ConnectionSettings settings;
        public Database(ConnectionSettings settings) { this.settings = settings.Copy(); }

        public ConnectionSettings Settings => settings.Copy();

        public MySqlConnection Open(bool withDatabase = true)
        {
            var connection = new MySqlConnection(settings.ConnectionString(withDatabase));
            try { connection.Open(); return connection; }
            catch { connection.Dispose(); throw; }
        }

        public static MySqlCommand Command(MySqlConnection connection, string sql,
            IDictionary<string, object> values = null, MySqlTransaction transaction = null)
        {
            var command = new MySqlCommand(sql, connection, transaction);
            command.CommandTimeout = 20;
            if (values != null)
                foreach (var pair in values) command.Parameters.AddWithValue("@" + pair.Key, pair.Value ?? DBNull.Value);
            return command;
        }

        public DataTable Query(string sql, IDictionary<string, object> values = null)
        {
            using (var connection = Open()) return Query(connection, sql, values);
        }

        public static DataTable Query(MySqlConnection connection, string sql,
            IDictionary<string, object> values = null, MySqlTransaction transaction = null)
        {
            using (var command = Command(connection, sql, values, transaction))
            using (var reader = command.ExecuteReader())
            {
                var table = new DataTable();
                table.Load(reader);
                return table;
            }
        }

        public string CheckSchema()
        {
            using (var connection = Open())
            {
                var columns = Query(connection, "SELECT TABLE_NAME, COLUMN_NAME FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE()");
                var actual = new HashSet<string>(columns.Rows.Cast<DataRow>().Select(r =>
                    r["TABLE_NAME"] + "." + r["COLUMN_NAME"]), StringComparer.OrdinalIgnoreCase);
                bool caseSensitiveTables = Convert.ToInt32(Query(connection, "SELECT @@lower_case_table_names").Rows[0][0]) == 0;
                if (caseSensitiveTables)
                {
                    var tableNames = new HashSet<string>(columns.Rows.Cast<DataRow>().Select(r => Convert.ToString(r["TABLE_NAME"])), StringComparer.Ordinal);
                    var missingTables = Catalog.All.Select(s => s.Table).Concat(new[] { "Orders", "UserAccounts", "CarPhotos" }).Where(t => !tableNames.Contains(t)).ToArray();
                    if (missingTables.Length > 0) throw new InvalidOperationException("На этом сервере регистр имен таблиц имеет значение. Нужны таблицы: " + string.Join(", ", missingTables));
                }
                var required = Catalog.All.SelectMany(s => s.Fields.Select(f => s.Table + "." + f.Column)
                    .Concat(new[] { s.Table + "." + s.Key })).Concat(new[] {
                        "Cars.Orders_idOrders", "Orders.idOrders", "Orders.sale_date", "Orders.final_price",
                        "Orders.Employees_idEmployee", "Orders.Clients_idClient",
                        "UserAccounts.idAccount", "UserAccounts.Employees_idEmployee", "UserAccounts.password_hash",
                        "UserAccounts.failed_attempts", "UserAccounts.locked_until",
                        "CarPhotos.Cars_idCar", "CarPhotos.photo" });
                const string employeeName = "Employees.full_name";
                var missing = required.Where(c => c != employeeName && !actual.Contains(c)).ToArray();
                if (missing.Length > 0) throw new InvalidOperationException(
                    "База не соответствует EER. Отсутствуют поля:\n" + string.Join(", ", missing) +
                    "\nНажмите «Создать таблицы» в окне подключения. Существующие данные автоматически не меняются.");
                var identities = Query(connection, "SELECT TABLE_NAME, COLUMN_NAME, EXTRA, COLUMN_KEY FROM information_schema.COLUMNS WHERE TABLE_SCHEMA=DATABASE()");
                var keys = Catalog.All.Select(s => s.Table + "." + s.Key).Concat(new[] { "Orders.idOrders", "UserAccounts.idAccount" });
                var autoKeys = new HashSet<string>(identities.Rows.Cast<DataRow>().Where(r =>
                    Convert.ToString(r["EXTRA"]).Contains("auto_increment") && Convert.ToString(r["COLUMN_KEY"]) == "PRI")
                    .Select(r => r["TABLE_NAME"] + "." + r["COLUMN_NAME"]), StringComparer.OrdinalIgnoreCase);
                var invalidKeys = keys.Where(k => !autoKeys.Contains(k)).ToArray();
                if (invalidKeys.Length > 0) throw new InvalidOperationException("Для добавления записей первичные ключи должны иметь AUTO_INCREMENT: " + string.Join(", ", invalidKeys) + ". Исправьте схему в MySQL Workbench.");
                var orderLink = Query(connection, "SELECT IS_NULLABLE FROM information_schema.COLUMNS " +
                    "WHERE TABLE_SCHEMA=DATABASE() AND TABLE_NAME='Cars' AND COLUMN_NAME='Orders_idOrders'");
                if (Convert.ToString(orderLink.Rows[0][0]) != "YES")
                    throw new InvalidOperationException("Cars.Orders_idOrders должен допускать NULL для непроданных автомобилей. Исправьте схему в MySQL Workbench.");
                var engines = Query(connection, "SELECT TABLE_NAME, ENGINE FROM information_schema.TABLES WHERE TABLE_SCHEMA=DATABASE()");
                var names = new HashSet<string>(Catalog.All.Select(s => s.Table).Concat(new[] { "Orders", "UserAccounts", "CarPhotos" }), StringComparer.OrdinalIgnoreCase);
                if (engines.Rows.Cast<DataRow>().Any(r => names.Contains(Convert.ToString(r[0])) && Convert.ToString(r[1]) != "InnoDB"))
                    throw new InvalidOperationException("Таблицы АИС должны использовать InnoDB: продажи требуют транзакций и блокировок.");
                var foreignKeys = Query(connection, "SELECT TABLE_NAME,COLUMN_NAME,REFERENCED_TABLE_NAME,REFERENCED_COLUMN_NAME " +
                    "FROM information_schema.KEY_COLUMN_USAGE WHERE TABLE_SCHEMA=DATABASE() AND REFERENCED_TABLE_NAME IS NOT NULL");
                var links = new HashSet<string>(foreignKeys.Rows.Cast<DataRow>().Select(r => r[0] + "." + r[1] + ">" + r[2] + "." + r[3]), StringComparer.OrdinalIgnoreCase);
                var requiredLinks = new[] { "Employees.Role_idRole>Role.idRole", "Deliveries.Suppliers_idSupplier>Suppliers.idSupplier",
                    "Orders.Employees_idEmployee>Employees.idEmployee", "Orders.Clients_idClient>Clients.idClient",
                    "Cars.Models_idModel>Models.idModel", "Cars.Deliveries_idDeliveries>Deliveries.idDeliveries", "Cars.Orders_idOrders>Orders.idOrders",
                    "UserAccounts.Employees_idEmployee>Employees.idEmployee", "CarPhotos.Cars_idCar>Cars.idCar" };
                var missingLinks = requiredLinks.Where(l => !links.Contains(l)).ToArray();
                if (missingLinks.Length > 0) throw new InvalidOperationException("В БД отсутствуют внешние ключи из EER: " + string.Join(", ", missingLinks) + ". Добавьте связи в MySQL Workbench; автоматически существующая схема не изменяется.");
                if (!actual.Contains(employeeName))
                {
                    try
                    {
                        using (var command = Command(connection, "ALTER TABLE `Employees` ADD COLUMN `full_name` VARCHAR(45) NULL AFTER `idEmployee`"))
                            command.ExecuteNonQuery();
                    }
                    catch (MySqlException ex) when (ex.Number == 1060)
                    {
                        // Другой экземпляр уже добавил колонку после проверки схемы. Требование права.
                    }
                    catch (MySqlException ex) when (ex.Number == 1142)
                    {
                        throw new InvalidOperationException("Для обновления базы первой версии требуется право ALTER на таблицу Employees.", ex);
                    }
                }
                return connection.ServerVersion;
            }
        }

        public void Initialize()
        {
            settings.Validate();
            using (var connection = Open(false))
            {
                using (var command = Command(connection, "CREATE DATABASE IF NOT EXISTS `" + settings.Database + "` CHARACTER SET utf8mb4"))
                    command.ExecuteNonQuery();
                connection.ChangeDatabase(settings.Database);
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Practica.Database.schema.sql"))
                using (var reader = new StreamReader(stream))
                using (var command = Command(connection, reader.ReadToEnd())) command.ExecuteNonQuery();
            }
            CheckSchema();
        }
    }
}
