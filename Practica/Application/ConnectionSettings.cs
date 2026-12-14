using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using MySql.Data.MySqlClient;

namespace Practica
{
    public sealed class ConnectionSettings
    {
        public string Host { get; set; } = "127.0.0.1";
        public uint Port { get; set; } = 3306;
        public string Database { get; set; } = "autocar";
        public string User { get; set; } = "root";
        public string Password { get; set; } = "root";

        public static string SettingsFile => Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData), "AutocarAIS", "connection.xml");

        public string Summary => Host + ":" + Port + " / " + Database + " • " + User;

        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(Host) || string.IsNullOrWhiteSpace(User))
                throw new InvalidOperationException("Укажите сервер и пользователя MySQL.");
            if (Port < 1 || Port > 65535) throw new InvalidOperationException("Порт: от 1 до 65535.");
            if (!Regex.IsMatch(Database ?? "", @"\A[A-Za-z0-9_]{1,64}\z"))
                throw new InvalidOperationException("Имя БД: латинские буквы, цифры и подчеркивание, до 64 символов.");
        }

        public string ConnectionString(bool withDatabase = true)
        {
            Validate();
            var builder = new MySqlConnectionStringBuilder
            {
                Server = Host, Port = Port, UserID = User, Password = Password,
                Database = withDatabase ? Database : "", CharacterSet = "utf8mb4",
                ConnectionTimeout = 6, DefaultCommandTimeout = 20,
                SslMode = MySqlSslMode.Preferred,
                Pooling = false, PersistSecurityInfo = false
            };
            return builder.ConnectionString;
        }

        public ConnectionSettings Copy() => (ConnectionSettings)MemberwiseClone();

        public void Save(string filePath = null)
        {
            string path = filePath ?? SettingsFile;
            string encrypted = Convert.ToBase64String(ProtectedData.Protect(
                Encoding.UTF8.GetBytes(Password ?? ""), null, DataProtectionScope.CurrentUser));
            var document = new XDocument(new XElement("connection",
                new XElement("host", Host), new XElement("port", Port),
                new XElement("database", Database), new XElement("user", User),
                new XElement("password", encrypted)));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            document.Save(temp);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }

        public static ConnectionSettings Load(out string warning, string filePath = null)
        {
            string path = filePath ?? SettingsFile;
            warning = null;
            var settings = new ConnectionSettings();
            if (!File.Exists(path)) return settings;
            try
            {
                var root = XDocument.Load(path).Root;
                settings.Host = (string)root.Element("host");
                settings.Port = (uint)root.Element("port");
                settings.Database = (string)root.Element("database");
                settings.User = (string)root.Element("user");
                string stored = (string)root.Element("password") ?? "";
                if (stored.Length > 0)
                    settings.Password = Encoding.UTF8.GetString(ProtectedData.Unprotect(
                        Convert.FromBase64String(stored), null, DataProtectionScope.CurrentUser));
                settings.Validate();
                return settings;
            }
            catch (Exception)
            {
                warning = "Не удалось прочитать сохраненные настройки. Введите параметры подключения заново.";
                return new ConnectionSettings();
            }
        }
    }
}
