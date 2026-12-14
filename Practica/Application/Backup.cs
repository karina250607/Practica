using System;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using MySql.Data.MySqlClient;

namespace Practica
{
    public static class Backup
    {
        public const string AutoPrefix = "auto_";
        public const string ManualPrefix = "manual_";
        public static readonly TimeSpan AutoInterval = TimeSpan.FromHours(24);

        public static string DefaultFolder =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AutocarAIS", "backups");

        public static bool IsAutomaticDue(string folder, DateTime now)
        {
            if (!Directory.Exists(folder)) return true;
            var files = Directory.GetFiles(folder, AutoPrefix + "*.sql");
            if (files.Length == 0) return true;
            return now - files.Max(f => File.GetLastWriteTime(f)) > AutoInterval;
        }

        public static string NewPath(string folder, string prefix) =>
            Path.Combine(folder, prefix + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".sql");

        public static void Rotate(string folder, string prefix, int keep)
        {
            if (!Directory.Exists(folder)) return;
            foreach (var file in Directory.GetFiles(folder, prefix + "*.sql").OrderByDescending(f => f).Skip(keep))
                File.Delete(file);
        }

        public static void Create(DealershipService service, string path)
        {
            string folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
            string temp = path + ".tmp";
            using (var connection = service.Db.Open())
            using (var writer = new StreamWriter(temp, false, new UTF8Encoding(false)))
            {
                writer.WriteLine("-- AUTOCAR: резервная копия от " + DateTime.Now.ToString("dd.MM.yyyy HH:mm:ss"));
                writer.WriteLine("SET NAMES utf8mb4;");
                writer.WriteLine("SET FOREIGN_KEY_CHECKS=0;");
                foreach (DataRow t in Database.Query(connection, "SHOW TABLES").Rows)
                {
                    string table = Convert.ToString(t[0]);
                    var create = Database.Query(connection, "SHOW CREATE TABLE `" + table + "`");
                    writer.WriteLine("DROP TABLE IF EXISTS `" + table + "`;");
                    writer.WriteLine(Convert.ToString(create.Rows[0][1]) + ";");
                    WriteRows(writer, connection, table);
                }
                writer.WriteLine("SET FOREIGN_KEY_CHECKS=1;");
            }
            if (File.Exists(path)) File.Delete(path);
            File.Move(temp, path);
        }

        private static void WriteRows(StreamWriter writer, MySqlConnection connection, string table)
        {
            var data = Database.Query(connection, "SELECT * FROM `" + table + "`");
            if (data.Rows.Count == 0) return;
            string columns = string.Join(",", data.Columns.Cast<DataColumn>().Select(c => "`" + c.ColumnName + "`"));
            var batch = new StringBuilder();
            int count = 0;
            foreach (DataRow row in data.Rows)
            {
                if (count == 0) batch.Append("INSERT INTO `" + table + "` (" + columns + ") VALUES ");
                else batch.Append(",");
                batch.Append("(" + string.Join(",", row.ItemArray.Select(Literal)) + ")");
                count++;
                if (count == 200)
                {
                    batch.Append(";");
                    writer.WriteLine(batch.ToString());
                    batch.Clear();
                    count = 0;
                }
            }
            if (count > 0)
            {
                batch.Append(";");
                writer.WriteLine(batch.ToString());
            }
        }

        private static string Literal(object value)
        {
            if (value == null || value == DBNull.Value) return "NULL";
            if (value is string) return "'" + MySqlHelper.EscapeString((string)value) + "'";
            if (value is DateTime) return "'" + ((DateTime)value).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "'";
            if (value is byte[]) return "X'" + BitConverter.ToString((byte[])value).Replace("-", "") + "'";
            if (value is bool) return (bool)value ? "1" : "0";
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }
    }
}
