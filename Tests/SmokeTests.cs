using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml.Linq;
using MySql.Data.MySqlClient;

namespace Practica.Tests
{
    internal static class SmokeTests
    {
        private static int checks;
        private static ConnectionSettings settings;
        private static DealershipService service;
        private static int modelId, deliveryId, clientId, supplierId;
        private static string tempFolder;
        private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        [STAThread]
        private static int Main(string[] args)
        {
            Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo("ru-RU");
            Console.OutputEncoding = Encoding.UTF8;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            settings = new ConnectionSettings { Database = "autocar_test_" + Guid.NewGuid().ToString("N") };
            if (uint.TryParse(Environment.GetEnvironmentVariable("AUTOCAR_TEST_PORT"), out uint testPort))
                settings.Port = testPort;
            settings.Password = Environment.GetEnvironmentVariable("AUTOCAR_TEST_PASSWORD") ?? settings.Password;
            service = new DealershipService(settings);
            tempFolder = Path.Combine(Path.GetTempPath(), "autocar_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempFolder);
            try
            {
                RunOnUi(() =>
                {
                    Integration();
                    Accounts();
                    Features();
                    SettingsAndCsv();
                    UiSmoke(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "screenshots"));
                });
                Console.WriteLine("PASS: " + checks + " checks");
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
            finally
            {
                using (var connection = service.Db.Open(false))
                using (var command = Database.Command(connection, "DROP DATABASE IF EXISTS `" + settings.Database + "`"))
                    command.ExecuteNonQuery();
                if (Directory.Exists(tempFolder)) Directory.Delete(tempFolder, true);
            }
        }

        private static void RunOnUi(Action body)
        {
            Exception failure = null;
            var context = new ApplicationContext();
            var start = new System.Windows.Forms.Timer { Interval = 1 };
            start.Tick += (s, e) =>
            {
                start.Stop();
                try { body(); }
                catch (Exception ex) { failure = ex; }
                finally { context.ExitThread(); }
            };
            start.Start();
            Application.Run(context);
            start.Dispose();
            if (failure != null) throw failure;
        }

        private static void Check(bool condition, string name)
        {
            if (!condition) throw new Exception("FAIL: " + name);
            checks++; Console.WriteLine("OK: " + name);
        }

        private static void Reject(Action action, string name)
        {
            try { action(); }
            catch (InvalidOperationException) { Check(true, name); return; }
            throw new Exception("FAIL: expected validation error: " + name);
        }

        private static int Add(TableSpec spec, params object[] values)
        {
            var data = new Dictionary<string, object>();
            for (int i = 0; i < values.Length; i++) data[spec.Fields[i].Column] = values[i];
            return service.Save(spec, null, data);
        }

        private static int Car(int number, int model, int delivery) => Add(Catalog.Cars,
            "XTA210990Y" + number.ToString("D7"), "Черный", 1500000m + number, Catalog.Available, model, delivery);

        private static int RoleId(string name) =>
            Convert.ToInt32(service.Load(Catalog.Roles).Rows.Cast<DataRow>().Single(r => Convert.ToString(r["role_name"]) == name)["id"]);

        private static int EmployeeId(string login) =>
            Convert.ToInt32(service.Db.Query("SELECT idEmployee FROM Employees WHERE login=@login", DealershipService.Args("login", login)).Rows[0][0]);

        private static Dictionary<string, object> CarValues(string vin) => DealershipService.Args(
            "vin-code", vin, "color", "Синий", "price", 1300000m, "status", Catalog.Available,
            "Models_idModel", modelId, "Deliveries_idDeliveries", deliveryId);

        private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, Members).GetValue(target);

        private static void SetField(object target, string name, object value) => target.GetType().GetField(name, Members).SetValue(target, value);

        private static object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, Members).Invoke(target, args);

        private static void Integration()
        {
            service.Db.Initialize();
            Check(!string.IsNullOrEmpty(service.Db.CheckSchema()), "schema created and validated via MySql.Data.dll");
            Check(service.Accounts.EnsureDefaultAdministrator(), "first connection creates the default administrator account");
            Check(!service.Accounts.EnsureDefaultAdministrator(), "the next connection keeps the existing administrator");
            Check(service.Accounts.Authenticate(AccountService.DefaultAdminLogin, AccountService.DefaultAdminPassword).Status == AuthStatus.Success,
                "default administrator signs in");
            using (var connection = service.Db.Open())
            using (var command = Database.Command(connection, "ALTER TABLE Employees DROP COLUMN full_name")) command.ExecuteNonQuery();
            service.Db.CheckSchema();
            Check(service.Load(Catalog.Employees).Rows[0]["full_name"] == DBNull.Value &&
                service.Accounts.Authenticate(AccountService.DefaultAdminLogin, AccountService.DefaultAdminPassword).Status == AuthStatus.Success,
                "first-version database is upgraded and keeps the existing account");
            service.Db.CheckSchema();
            using (var connection = service.Db.Open())
            using (var command = Database.Command(connection, "ALTER TABLE Cars DROP FOREIGN KEY fk_car_order")) command.ExecuteNonQuery();
            Reject(() => service.Db.CheckSchema(), "missing foreign key detected");
            using (var connection = service.Db.Open())
            using (var command = Database.Command(connection, "ALTER TABLE Cars ADD CONSTRAINT fk_car_order FOREIGN KEY (Orders_idOrders) REFERENCES Orders(idOrders)")) command.ExecuteNonQuery();
            Reject(() => new ConnectionSettings { Database = "db`;DROP DATABASE mysql" }.Validate(), "database identifier validation");
            Reject(() => new ConnectionSettings { Port = 0 }.Validate(), "port validation");
            int role = RoleId("Продавец");
            int employee = Add(Catalog.Employees, "Иванова Карина Сергеевна", "karina", "Менеджер", role);
            var badEmployee = DealershipService.Args("full_name", "Тестова Анна", "login", "bad.test", "post", "Продавец", "Role_idRole", role);
            Reject(() => service.Save(Catalog.Employees, null, badEmployee, password: "invalid"), "employee password and record are validated together");
            Check(!service.Load(Catalog.Employees).Rows.Cast<DataRow>().Any(r => (string)r["login"] == "bad.test"), "invalid password leaves no employee behind");
            supplierId = Add(Catalog.Suppliers, "ООО Авто", "+7 (999) 123-45-67");
            deliveryId = Add(Catalog.Deliveries, "Поставка №1 / 16.10.2026", 4500000m, supplierId);
            modelId = Add(Catalog.Models, "LADA", "Vesta");
            clientId = Add(Catalog.Clients, "Иванова Карина Сергеевна", "1234 567890", "+7 (999) 111-22-33");
            int model = modelId, delivery = deliveryId, client = clientId, supplier = supplierId;
            int first = Car(1, model, delivery), second = Car(2, model, delivery), third = Car(3, model, delivery);
            Check(Catalog.All.All(s => service.Load(s).Rows.Count > 0), "all seven catalogs read with joins");
            service.Db.Initialize();
            Check(service.Load(Catalog.Cars).Rows.Count == 3, "reinitialization preserves data");
            Check(service.Load(Catalog.Roles).Rows.Count == 3, "reinitialization does not duplicate seeded roles");
            Reject(() => Add(Catalog.Cars, "INVALID", "Белый", 10m, Catalog.Available, model, delivery), "VIN validation");
            Reject(() => Add(Catalog.Models, "LADA", "Vesta"), "duplicate model rejected");
            Reject(() => Add(Catalog.Clients, "Клиент", "1234 567890", "12345"), "duplicate passport rejected");
            Reject(() => Add(Catalog.Deliveries, "Поставка", -1m, supplier), "negative price rejected");
            Reject(() => Add(Catalog.Deliveries, "Поставка", 1.001m, supplier), "fractional kopecks rejected");
            Reject(() => service.Delete(Catalog.Suppliers, supplier), "referenced supplier protected");
            Reject(() => service.Delete(Catalog.Roles, role), "referenced role protected");
            Reject(() => service.SaveOrder(null, client, employee, DateTime.Today.AddDays(1), 100m, new[] { first }), "future sale rejected");
            Reject(() => service.SaveOrder(null, client, employee, DateTime.Today, 100m, new int[0]), "empty order rejected");
            int order = service.SaveOrder(null, client, employee, DateTime.Today, 2900000m, new[] { first, second });
            Check(service.Orders().Rows.Count == 1 && service.SaleCars().Rows.Count == 1, "multi-car sale changes stock");
            Check(Convert.ToInt32(service.OrderDetails(order)["Clients_idClient"]) == client, "order links client");
            Check(service.Contract(order).Contains("Иванова Карина") && service.Contract(order).Contains("XTA210990Y0000001"), "order document contains client and VIN");
            Reject(() => service.SaveOrder(null, client, employee, DateTime.Today, 100m, new[] { first }), "double sale rejected");
            Reject(() => service.Delete(Catalog.Cars, first), "sold car deletion blocked");
            Reject(() => service.Delete(Catalog.Clients, client), "order client deletion blocked");
            var existing = service.Load(Catalog.Cars).Rows.Cast<DataRow>().First(r => Convert.ToInt32(r["id"]) == first);
            Reject(() => service.Save(Catalog.Cars, first, Catalog.Cars.Fields.ToDictionary(f => f.Column, f => existing[f.Column])), "sold car editing blocked");
            Reject(() => service.SaveOrder(null, client, employee, DateTime.Today, 100m, new[] { first, third }), "partial order rolls back");
            Check(service.Orders().Rows.Count == 1 && service.SaleCars().Rows.Count == 1, "failed sale leaves order count and stock unchanged");
            service.SaveOrder(order, client, employee, DateTime.Today, 1400000m, new[] { second });
            Check(service.SaleCars().Rows.Count == 2, "order edit releases removed car");
            Check(service.Orders(DateTime.Today, DateTime.Today).Rows.Count == 1 && service.Orders(DateTime.Today.AddDays(-2), DateTime.Today.AddDays(-1)).Rows.Count == 0, "report date boundaries inclusive");
            Check(Convert.ToDecimal(service.Summary()["revenue"]) == 1400000m, "dashboard revenue");
            service.CancelOrder(order);
            Check(service.SaleCars().Rows.Count == 3 && service.Orders().Rows.Count == 0, "cancellation restores all cars");

            var simultaneous = new[] { Task.Run(() => TrySale(first, client, employee)), Task.Run(() => TrySale(first, client, employee)) };
            Task.WaitAll(simultaneous);
            Check(simultaneous.Count(t => t.Result) == 1, "concurrent sale: exactly one winner");
            foreach (DataRow row in service.Orders().Rows) service.CancelOrder(Convert.ToInt32(row["id"]));
            Check(service.SaleCars().Rows.Count == 3, "stock consistent after concurrent sale");
            int removable = Add(Catalog.Models, "Тест", "Удаление");
            service.Save(Catalog.Models, removable, DealershipService.Args("brand", "Тест", "model", "Изменено"));
            Check(service.Load(Catalog.Models).Rows.Cast<DataRow>().Any(r => Convert.ToString(r["model"]) == "Изменено"), "catalog update");
            service.Delete(Catalog.Models, removable);
            Check(service.Load(Catalog.Models).Rows.Count == 1, "catalog delete");
            int injection = Add(Catalog.Suppliers, "Тест '; DROP TABLE Clients; --", "12345");
            Check(service.Load(Catalog.Clients).Rows.Count == 1, "parameterized text is not executed");
            service.Delete(Catalog.Suppliers, injection);
            int finalOrder = service.SaveOrder(null, client, employee, DateTime.Today, 1490000m, new[] { first });
            Check(finalOrder > 0, "sample order ready for UI smoke test");
            var quote = new SaleQuote(new[] { 2000000m, 2450000m });
            Check(quote.BasePrice == 4450000m && quote.Discount == 245000m && quote.Total == 4205000m,
                "automatic discount applies per car above the strict price threshold");
            Reject(() => service.ConfirmOrder(null, client, employee, DateTime.Today, 1m, new[] { second }), "invalid quote is rejected before saving");
            service.ConfirmOrder(finalOrder, client, employee, DateTime.Today.AddDays(-1), 1490000m, new[] { first });
            Check(Convert.ToDecimal(service.OrderDetails(finalOrder)["final_price"]) == 1490000m, "editing a first-version sale keeps its price");
            service.ConfirmOrder(finalOrder, client, employee, DateTime.Today, 1490000m, new[] { first });
        }

        private static void Accounts()
        {
            var accounts = service.Accounts;
            Check(accounts.Roles().Rows.Count >= 3, "three roles are seeded");
            int admin = RoleId(Access.Admin), seller = RoleId(Access.Seller), expert = RoleId(Access.Expert);
            Check(accounts.AdminExists(), "administrator account exists");
            Reject(() => accounts.Register("second.admin", "Директор", admin, "Secret123"), "second administrator rejected");
            accounts.Register("seller.test", "Продавец-консультант", seller, "Sale2026", "Волков Иван Олегович");
            accounts.Register("expert.test", "Товаровед", expert, "Goods2026", "Сидорова Анна Сергеевна");
            Reject(() => accounts.Register("seller.test", "Другой", seller, "Another12"), "duplicate login rejected");
            Reject(() => accounts.Register("ab", "Продавец", seller, "Sale2026"), "short login rejected");
            Reject(() => accounts.Register("кирилл", "Продавец", seller, "Sale2026"), "cyrillic login rejected");
            Reject(() => accounts.Register("weak.user", "Продавец", seller, "12345678"), "password without letters rejected");
            Reject(() => accounts.Register("name.user", "Продавец", seller, "name.user1"), "password containing login rejected");
            Reject(() => accounts.Register("short.pass", "Продавец", seller, "abc12"), "short password rejected");

            var ok = accounts.Authenticate("seller.test", "Sale2026");
            Check(ok.Status == AuthStatus.Success && ok.RoleName == Access.Seller && ok.Login == "seller.test", "correct password signs in with role");
            Check(accounts.Authenticate("seller.test", "Wrong2026").Status == AuthStatus.Invalid, "wrong password rejected");
            Check(accounts.Authenticate("nobody", "Sale2026").Status == AuthStatus.Invalid, "unknown login rejected");
            accounts.BlockLogin("seller.test", 2);
            var blocked = accounts.Authenticate("seller.test", "Sale2026");
            Check(blocked.Status == AuthStatus.Blocked && blocked.Seconds > 0, "captcha block is stored in database");
            Thread.Sleep(2500);
            Check(accounts.Authenticate("seller.test", "Sale2026").Status == AuthStatus.Success, "sign-in allowed after block expires");
            string hash = Auth.HashPassword("Sale2026");
            Check(Auth.VerifyPassword("Sale2026", hash) && !Auth.VerifyPassword("Sale2027", hash), "password hash verifies correctly");
            Check(Auth.HashPassword("Sale2026") != hash, "salt makes equal passwords differ");
            Check(Auth.NewCaptcha().All(c => "ABCDEFGHJKLMNPQRSTUVWXYZ23456789".Contains(c)), "captcha uses unambiguous alphabet");
        }

        private static void Features()
        {
            Check(Input.FioText("иванов-петров 1x") == "Иванов-Петров ", "FIO: capital letters at word starts, Latin and digits removed");
            Check(Input.PassportText("12345678901") == "1234 567890", "passport: digits only, grouped, max 10 digits");
            Check(Ui.MaskPersonal("1234 567890") == "**** ****90" && Ui.MaskPersonal("+7 (999) 111-22-33") == "+* (***) ***-**-33", "personal data masking keeps last two digits");

            string clientsFile = Path.Combine(tempFolder, "clients.csv");
            File.WriteAllText(clientsFile, "ФИО;Паспорт;Телефон\r\n" +
                "Тестов Тест Тестович;9999 111111;+7 (900) 111-22-33\r\n" +
                "Дубликат Иван Иванович;1234 567890;+7 (900) 000-00-00\r\n" +
                "Плохой Телефон Петрович;9999 222222;12\r\n", new UTF8Encoding(true));
            var clientsResult = Importer.Import(service, Catalog.Clients, clientsFile);
            Check(clientsResult.Added == 1 && clientsResult.Errors.Count == 2, "client import adds valid rows and reports bad ones");

            string carsFile = Path.Combine(tempFolder, "cars.csv");
            File.WriteAllText(carsFile, "VIN;Цвет;Цена, ₽;Статус;Модель;Поставка\r\n" +
                "ABCDEF0123456789A;Синий;1 250 000,00;В наличии;LADA Vesta;Поставка №1 / 16.10.2026\r\n" +
                "ABCDEF0123456789B;Синий;1 250 000,00;В наличии;Tesla Model 3;Поставка №1 / 16.10.2026\r\n" +
                "ABCDEF0123456789C;Синий;1 250 000,00;Продан;LADA Vesta;Поставка №1 / 16.10.2026\r\n", new UTF8Encoding(true));
            var carsResult = Importer.Import(service, Catalog.Cars, carsFile);
            Check(carsResult.Added == 1 && carsResult.Errors.Count == 2, "car import resolves model and delivery names, rejects unknown values");
            Check(!Importer.Supports(Catalog.Roles) && Importer.Supports(Catalog.Cars), "import is offered only where it is supported");

            var cars = service.Load(Catalog.Cars);
            string csvPath = Path.Combine(tempFolder, "cars_export.csv");
            Export.WriteCsv(csvPath, cars, Catalog.Cars, false);
            string header = File.ReadAllLines(csvPath, Encoding.UTF8)[0];
            Check(header.StartsWith("\"№\";\"VIN\";\"Цвет\";\"Цена, ₽\""), "CSV export has readable headers");
            var reimported = Importer.ParseFile(csvPath);
            Check(reimported.Count == cars.Rows.Count + 1, "CSV export reads back row by row");

            string xlsxPath = Path.Combine(tempFolder, "cars.xlsx");
            Export.WriteExcel(xlsxPath, "Автомобили", cars, Catalog.Cars, false, "price");
            using (var zip = ZipFile.OpenRead(xlsxPath))
            {
                foreach (var entry in zip.Entries) XDocument.Load(entry.Open());
                var sheet = XDocument.Load(zip.GetEntry("xl/worksheets/sheet1.xml").Open());
                Check(sheet.Descendants().Any(e => e.Name.LocalName == "t" && e.Value == "VIN"), "Excel file has header cells");
                Check(sheet.Descendants().Any(e => e.Name.LocalName == "t" && e.Value == "Итого"), "Excel file has totals row");
                Check(zip.Entries.Any(e => e.FullName == "xl/styles.xml") && zip.Entries.Any(e => e.FullName == "[Content_Types].xml"), "xlsx package has styles and content types");
            }

            string docxPath = Path.Combine(tempFolder, "cars.docx");
            Export.WriteWord(docxPath, "Отчет по автомобилям", new List<string> { "Раздел: Автомобили" }, cars, Catalog.Cars, false, "price");
            using (var zip = ZipFile.OpenRead(docxPath))
            {
                var doc = XDocument.Load(zip.GetEntry("word/document.xml").Open());
                Check(doc.Descendants(W + "tr").Count() == cars.Rows.Count + 2, "Word report has a table with header and totals row");
            }
            int orderId = Convert.ToInt32(service.Orders().Rows.Count > 0 ? service.Orders().Rows[0]["id"] : 0);
            Check(orderId > 0 || service.Orders().Rows.Count == 0, "orders list is readable");

            string dump = Path.Combine(tempFolder, "backup_test.sql");
            Backup.Create(service, dump);
            string script = File.ReadAllText(dump);
            Check(script.IndexOf("CREATE TABLE `cars`", StringComparison.OrdinalIgnoreCase) >= 0 &&
                script.IndexOf("INSERT INTO `clients`", StringComparison.OrdinalIgnoreCase) >= 0, "backup contains structure and data");
            string restored = "autocar_restore_" + Guid.NewGuid().ToString("N");
            using (var connection = service.Db.Open(false))
            using (var command = Database.Command(connection, "CREATE DATABASE `" + restored + "`")) command.ExecuteNonQuery();
            try
            {
                var restoreSettings = settings.Copy();
                restoreSettings.Database = restored;
                using (var connection = new Database(restoreSettings).Open())
                {
                    new MySqlScript(connection, script).Execute();
                    int restoredCars = Convert.ToInt32(Database.Query(connection, "SELECT COUNT(*) FROM Cars").Rows[0][0]);
                    Check(restoredCars == service.Load(Catalog.Cars).Rows.Count, "backup restores into an empty database with the same cars");
                }
            }
            finally
            {
                using (var connection = service.Db.Open(false))
                using (var command = Database.Command(connection, "DROP DATABASE IF EXISTS `" + restored + "`")) command.ExecuteNonQuery();
            }
            string autoFolder = Path.Combine(tempFolder, "backups");
            Check(Backup.IsAutomaticDue(autoFolder, DateTime.Now), "automatic backup is due when there are no backups");
            Directory.CreateDirectory(autoFolder);
            foreach (var name in new[] { "auto_20260101_000000.sql", "auto_20260102_000000.sql", "auto_20260103_000000.sql" })
                File.WriteAllText(Path.Combine(autoFolder, name), "x");
            Backup.Rotate(autoFolder, Backup.AutoPrefix, 2);
            Check(Directory.GetFiles(autoFolder).Length == 2 && !File.Exists(Path.Combine(autoFolder, "auto_20260101_000000.sql")), "old automatic backups are rotated");
            Check(!Backup.IsAutomaticDue(autoFolder, DateTime.Now), "fresh automatic backup is not due again");

            string pngPath = Path.Combine(tempFolder, "car.png");
            using (var bitmap = new Bitmap(1600, 900))
            {
                using (var g = Graphics.FromImage(bitmap)) g.Clear(Color.SteelBlue);
                bitmap.Save(pngPath, System.Drawing.Imaging.ImageFormat.Png);
            }
            byte[] jpeg = Ui.PrepareImage(pngPath);
            Check(jpeg[0] == 0xFF && jpeg[1] == 0xD8 && jpeg.Length < 1000000, "photo is converted to a compact JPEG");
            int photoCar = service.Save(Catalog.Cars, null, CarValues("ABCDEF0123456789D"), jpeg);
            Check(service.CarPhoto(photoCar) != null, "photo is stored with the car");
            service.Save(Catalog.Cars, photoCar, CarValues("ABCDEF0123456789D"), new byte[0]);
            Check(service.CarPhoto(photoCar) == null, "photo can be removed");
            Check(Ui.Visible("vin-code") && !Ui.Visible("Models_idModel") && Ui.Caption("vin-code", null) == "VIN", "technical columns are hidden, VIN caption");
            Check(Ui.StatusColor(Catalog.Sold) == Ui.Bad && Ui.StatusColor(Catalog.Available) == Ui.Good && Ui.StatusColor("other") == null, "status colours for stock");

            Session.Start(EmployeeId("admin"), AccountService.DefaultAdminLogin, RoleId(Access.Admin), Access.Admin);
            var demo = DemoData.Seed(service, 55);
            Check(demo.Orders >= 50 && service.Orders().Rows.Count >= 50, "demo data gives at least 50 sales");
            var demoSeller = service.Accounts.Authenticate("prodavec", "Sdelka2026");
            Check(demoSeller.Status == AuthStatus.Success && demoSeller.RoleName == Access.Seller, "demo data creates a seller account with the seller role");
            var demoExpert = service.Accounts.Authenticate("tovaroved", "Sklad2026");
            Check(demoExpert.Status == AuthStatus.Success && demoExpert.RoleName == Access.Expert, "demo data creates an expert account with the expert role");
            Check(demo.Users.Count == 2, "demo load reports both created users");
            Session.End();

            using (var probe = new MainForm(false))
            {
                SetField(probe, "settings", settings);
                probe.Show(); Application.DoEvents();
                Check(Field<Panel>(probe, "content").Controls.Count == 1, "a fresh window opens the home screen by default");
                var preview = Field<Panel>(probe, "content").Controls[0];
                Check(Descendants(preview).OfType<Button>().Count(b => b.Visible) == 3, "home preview shows the section buttons before sign-in");
                Check(typeof(MainForm).Assembly.GetManifestResourceStream("autocar.ico") != null, "application icon is embedded into the program");
                Check(Ui.AppIcon != SystemIcons.Application, "window icon comes from the application icon");
                var shouldConnect = (Task<bool>)Call(probe, "TryAutoConnect");
                Pump(() => shouldConnect.IsCompleted);
                Check(shouldConnect.GetAwaiter().GetResult(), "saved settings pass the automatic connection");
                SetField(probe, "settings", new ConnectionSettings { Host = "127.0.0.1", Port = 1, Database = "autocar_test_bad", User = "root", Password = "root" });
                var shouldFail = (Task<bool>)Call(probe, "TryAutoConnect");
                Pump(() => shouldFail.IsCompleted);
                Check(!shouldFail.GetAwaiter().GetResult(), "broken settings fall back to the connection window");
            }
        }

        private static void SettingsAndCsv()
        {
            string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings_test_" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                string warning;
                var candidate = new ConnectionSettings { Password = "private-test-password" };
                candidate.Save(file);
                Check(!File.ReadAllText(file).Contains(candidate.Password), "saved password is encrypted");
                var loaded = ConnectionSettings.Load(out warning, file);
                Check(loaded.Password == candidate.Password && warning == null, "DPAPI password round trip");
                File.WriteAllText(file, "<connection><host>127.0.0.1</host><port>3306</port><database>autocar</database><user>root</user><password></password></connection>");
                loaded = ConnectionSettings.Load(out warning, file);
                Check(loaded.Password == "root" && warning == null, "old settings without a stored password fall back to the default");
            }
            finally { if (File.Exists(file)) File.Delete(file); }
            Check(Export.CsvCell("=1+1") == "\"'=1+1\"", "CSV formula injection prevented");
            Check(Export.CsvCell("a\"b;c") == "\"a\"\"b;c\"", "CSV quotes escaped");
            Check(Export.CsvCell(1234.56m) == "\"1234,56\"", "CSV decimal uses Russian culture");
        }

        private static bool TrySale(int car, int client, int employee)
        {
            try { service.SaveOrder(null, client, employee, DateTime.Today, 1000000m, new[] { car }); return true; }
            catch (InvalidOperationException) { return false; }
            catch (MySqlException ex) when (ex.Number == 1213 || ex.Number == 1205) { return false; }
        }

        private static void UiSmoke(string output)
        {
            Directory.CreateDirectory(output);
            using (var form = new ConnectionForm(new ConnectionSettings()))
            {
                form.Show(); Application.DoEvents();
                Check(Descendants(form).OfType<TextBox>().Any(t => t.UseSystemPasswordChar && t.Text == "root"), "connection defaults to root and masks password");
                Render(form, output, "connection");
                Descendants(form).OfType<Button>().Single(b => b.Text == "Проверить сервер").PerformClick();
                Pump(() => form.Controls[0].Enabled && Descendants(form).OfType<Label>().Any(l => l.Text.StartsWith("Сервер MySQL")));
                Check(form.Result == null, "test server does not change active connection");
                form.Close();
            }
            using (var form = new RecordForm(service, Catalog.Cars))
            {
                form.Show(); Pump(() => Descendants(form).OfType<Button>().Any(b => b.Text == "Сохранить" && b.Enabled));
                Check(Descendants(form).OfType<ComboBox>().Count(c => c.Items.Count > 0) == 3, "record form loads model, delivery and status lists");
                Check(Descendants(form).OfType<PictureBox>().Any(), "car form has a photo area");
                Render(form, output, "record");
                var editors = Field<Dictionary<string, Control>>(form, "editors");
                editors["vin-code"].Text = "XTA210990Y0000004"; editors["color"].Text = "Белый";
                ((NumericUpDown)editors["price"]).Value = 1234567m;
                ((ComboBox)editors["Models_idModel"]).SelectedIndex = 0;
                ((ComboBox)editors["Deliveries_idDeliveries"]).SelectedIndex = 0;
                Descendants(form).OfType<Button>().Single(b => b.Text == "Сохранить").PerformClick();
                Pump(() => form.DialogResult == DialogResult.OK);
                int inserted = Convert.ToInt32(service.Load(Catalog.Cars).Rows.Cast<DataRow>().Single(r => Convert.ToString(r["vin-code"]) == "XTA210990Y0000004")["id"]);
                service.Delete(Catalog.Cars, inserted);
                form.Close();
            }
            using (var form = new RecordForm(service, Catalog.Clients))
            {
                form.Show(); Pump(() => Descendants(form).OfType<Button>().Any(b => b.Text == "Сохранить" && b.Enabled));
                var editors = Field<Dictionary<string, Control>>(form, "editors");
                editors["full_name"].Text = "иванов иван";
                editors["passport"].Text = "123456789012";
                Check(editors["full_name"].Text == "Иванов Иван" && editors["passport"].Text == "1234 567890", "client form fixes FIO capitals and passport format");
                form.Close();
            }
            Session.Start(EmployeeId("seller.test"), "seller.test", RoleId(Access.Seller), Access.Seller);
            using (var form = new OrderForm(service))
            {
                form.Show();
                var picker = Field<ComboBox>(form, "carPicker");
                Pump(() => picker.Enabled && picker.Items.Count > 0);
                var grid = Descendants(form).OfType<DataGridView>().Single();
                int available = service.SaleCars().Rows.Count;
                Check(grid.Rows.Count == available && grid.Columns["selected"] != null, "sale form loads available cars and checkboxes");
                Check(!Field<DateTimePicker>(form, "date").Enabled && Field<DateTimePicker>(form, "date").Value.Date == DateTime.Today,
                    "seller defaults to the current date");
                Check(Convert.ToInt32(Field<ComboBox>(form, "employee").SelectedValue) == Session.UserId, "seller is preselected");
                Field<ComboBox>(form, "client").SelectedValue = clientId;
                var expensive = grid.Rows.Cast<DataGridViewRow>().First(r => Convert.ToDecimal(r.Cells["Цена, ₽"].Value) > 2000000m);
                var exact = grid.Rows.Cast<DataGridViewRow>().First(r => Convert.ToDecimal(r.Cells["Цена, ₽"].Value) == 2000000m);
                picker.SelectedValue = Convert.ToInt32(expensive.Cells["id"].Value);
                Descendants(form).OfType<Button>().Single(b => b.Text == "Отметить автомобиль").PerformClick();
                exact.Cells["selected"].Value = true;
                decimal price = 2000000m + Convert.ToDecimal(expensive.Cells["Цена, ₽"].Value) * 0.9m;
                Check(Field<Label>(form, "total").Text.Contains(price.ToString("N2")), "selected cars update the payable amount");
                Render(form, output, "order");
                int before = service.Orders().Rows.Count;
                bool confirmationShown = false;
                bool recalculatedInDialog = false;
                using (var timer = new System.Windows.Forms.Timer { Interval = 30 })
                {
                    timer.Tick += (s, e) =>
                    {
                        var confirmation = Application.OpenForms.OfType<DiscountForm>().FirstOrDefault();
                        if (confirmation == null) return;
                        timer.Stop();
                        confirmationShown = Descendants(confirmation).OfType<Label>().Any(label => label.Text.Contains(price.ToString("N2")));
                        var selection = Descendants(confirmation).OfType<CheckedListBox>().Single();
                        int expensiveIndex = selection.Items.Cast<string>().ToList()
                            .FindIndex(item => item.Contains((string)expensive.Cells["VIN"].Value));
                        selection.SetItemChecked(expensiveIndex, false);
                        recalculatedInDialog = Descendants(confirmation).OfType<Label>()
                            .Any(label => label.Text == "К оплате: " + 2000000m.ToString("N2") + " ₽");
                        selection.SetItemChecked(expensiveIndex, true);
                        Render(confirmation, output, "discount");
                        confirmation.DialogResult = DialogResult.OK;
                    };
                    timer.Start();
                    Field<Button>(form, "save").PerformClick();
                }
                Pump(() => form.DialogResult == DialogResult.OK);
                Check(confirmationShown, "discount form displays the confirmed amount");
                Check(recalculatedInDialog, "discount dialog recalculates as cars are unchecked");
                Check(service.Orders().Rows.Count == before + 1 &&
                    Convert.ToDecimal(service.OrderDetails(form.SavedOrderId)["final_price"]) == price, "sale form saves the discounted total through UI");
                string contractPath = Path.Combine(tempFolder, "sale-contract.docx");
                Export.WriteWordText(contractPath, service.Contract(form.SavedOrderId));
                using (var contract = ZipFile.OpenRead(contractPath))
                using (var document = new StreamReader(contract.GetEntry("word/document.xml").Open()))
                {
                    string xml = document.ReadToEnd();
                    Check(xml.Contains("ДОГОВОР КУПЛИ-ПРОДАЖИ") && xml.Contains(price.ToString("N2")), "order contract is written to Word with the final price");
                }
                service.CancelOrder(form.SavedOrderId);
                form.Close();
            }
            LoginAndRegistration(output);
            AccessAndMasking(output);
        }

        private static void LoginAndRegistration(string output)
        {
            Session.End();
            using (var login = new LoginForm(service))
            {
                login.Show();
                Check(!Descendants(login).OfType<Button>().Any(b => b.Text == "Регистрация"), "login window has no registration");
                Check(Descendants(login).OfType<Button>().Any(b => b.Text == "Параметры подключения…"), "login window keeps connection settings at hand");
                var loginBox = Field<TextBox>(login, "login");
                var passwordBox = Field<TextBox>(login, "password");
                var codeBox = Field<TextBox>(login, "code");
                var enter = Field<Button>(login, "enter");
                loginBox.Text = "seller.test";
                passwordBox.Text = "Wrong2026";
                enter.PerformClick();
                Pump(() => !Field<bool>(login, "busy") && Field<Label>(login, "message").Text.StartsWith("Неуспешная авторизация: проверьте"));
                Check(Field<FlowLayoutPanel>(login, "captchaBox").Visible, "captcha appears after first failed sign-in");
                Render(login, output, "login");
                codeBox.Text = Field<string>(login, "captchaText") == "AAAAA" ? "BBBBB" : "AAAAA";
                passwordBox.Text = "Sale2026";
                enter.PerformClick();
                Pump(() => Field<int>(login, "blockLeft") > 0);
                Check(!enter.Enabled, "wrong captcha blocks sign-in for ten seconds");
                Check(service.Accounts.Authenticate("seller.test", "Sale2026").Status == AuthStatus.Blocked, "captcha block is stored in database");
                Pump(() => enter.Enabled);
                passwordBox.Text = "Sale2026";
                codeBox.Text = Field<string>(login, "captchaText");
                enter.PerformClick();
                Pump(() => login.DialogResult == DialogResult.OK);
                Check(Session.UserName == "seller.test" && Session.RoleName == Access.Seller, "correct password and captcha sign in with role");
                Session.End();
            }
            using (var employees = new RecordForm(service, Catalog.Employees))
            {
                employees.Show();
                Pump(() => Descendants(employees).OfType<Button>().Any(b => b.Text == "Сохранить" && b.Enabled));
                Check(Descendants(employees).OfType<ComboBox>().Count(c => c.Items.Count > 0) == 1, "employees form offers the role list and password");
                var editors = Field<Dictionary<string, Control>>(employees, "editors");
                editors["full_name"].Text = "смирнова елена игоревна";
                editors["login"].Text = "helper.test";
                editors["post"].Text = "Помощник";
                ((ComboBox)editors["Role_idRole"]).SelectedIndex = 1;
                Field<TextBox>(employees, "passwordBox").Text = "Helper2026";
                Render(employees, output, "employee");
                Descendants(employees).OfType<Button>().Single(b => b.Text == "Сохранить").PerformClick();
                Pump(() => employees.DialogResult == DialogResult.OK);
                var account = service.Accounts.Authenticate("helper.test", "Helper2026");
                Check(account.Status == AuthStatus.Success && account.RoleName == Access.Seller, "employee is created with an access password by the administrator");
                int id = EmployeeId("helper.test");
                var row = service.Load(Catalog.Employees).Rows.Cast<DataRow>().Single(r => Convert.ToInt32(r["id"]) == id);
                Check((string)row["full_name"] == "Смирнова Елена Игоревна", "employee FIO is normalized and saved");
                var values = Catalog.Employees.Fields.ToDictionary(field => field.Column, field => row[field.Column]);
                values["post"] = "Менеджер";
                service.Save(Catalog.Employees, id, values);
                Check(service.Accounts.Authenticate("helper.test", "Helper2026").Status == AuthStatus.Success &&
                    (string)service.Load(Catalog.Employees).Rows.Cast<DataRow>().Single(r => Convert.ToInt32(r["id"]) == id)["post"] == "Менеджер",
                    "editing an employee keeps the current password");
                service.Delete(Catalog.Employees, EmployeeId("helper.test"));
                employees.Close();
            }
            Session.End();
        }

        private static void AccessAndMasking(string output)
        {
            Session.Start(EmployeeId("admin"), AccountService.DefaultAdminLogin, RoleId(Access.Admin), Access.Admin);
            using (var form = new MainForm(false))
            {
                SetField(form, "service", service);
                SetField(form, "settings", settings);
                SetField(form, "connectionSummary", "MySQL • тестовая база");
                form.Show(); Application.DoEvents();
                Check(Field<ToolStripMenuItem>(form, "directories").Available &&
                    Field<Dictionary<string, ToolStripMenuItem>>(form, "navigation")["Employees"].Available,
                    "employee directory is accessible from the administrator menu");
                foreach (string page in new[] { "home", "Cars", "orders", "reports", "Clients", "Deliveries", "Suppliers", "Models", "Employees", "Role" })
                {
                    Navigate(form, page);
                    Render(form, output, page);
                    if (page == "home") continue;
                    var grid = Descendants(form).OfType<DataGridView>().Single();
                    Check(grid.Rows.Count > 0, "UI page " + page + " populated");
                    var search = Field<TextBox>(form, "search");
                    search.Text = "несуществующая запись ' [ %";
                    Check(grid.Rows.Count == 0, "literal search " + page);
                    search.Clear();
                }

                Navigate(form, "Cars");
                Check(Descendants(form).OfType<Button>().Any(b => b.Text == "Импорт CSV…"), "administrator can import cars");
                var stock = Descendants(form).OfType<ComboBox>().First(c => c.Items.Contains(Catalog.Sold));
                var carsGrid = Descendants(form).OfType<DataGridView>().Single();
                int sold = service.Load(Catalog.Cars).Rows.Cast<DataRow>().Count(r => Convert.ToString(r["status"]) == Catalog.Sold);
                stock.SelectedItem = Catalog.Sold;
                Check(carsGrid.Rows.Count == Math.Min(25, sold), "sold stock filter");
                stock.SelectedIndex = 0;
                var brand = Field<ComboBox>(form, "brandFilter");
                var model = Field<ComboBox>(form, "modelFilter");
                brand.SelectedItem = "LADA";
                model.SelectedItem = "Vesta";
                Check(model.SelectedIndex > 0 && carsGrid.Rows.Count > 0 &&
                    carsGrid.Rows.Cast<DataGridViewRow>().All(row => (string)row.Cells["Модель"].Value == "LADA Vesta"),
                    "brand and model filters compose");

                Navigate(form, "Employees");
                var employeeGrid = Descendants(form).OfType<DataGridView>().Single();
                var roles = Field<ComboBox>(form, "roleFilter");
                roles.SelectedItem = Access.Seller;
                Check(roles.SelectedIndex > 0 && employeeGrid.Rows.Cast<DataGridViewRow>().All(row => (string)row.Cells["Роль"].Value == Access.Seller),
                    "employees can be filtered by role");
                var fio = Field<TextBox>(form, "search");
                foreach (string part in new[] { "волков", "иван", "олегович" })
                {
                    fio.Text = part;
                    Check(employeeGrid.Rows.Cast<DataGridViewRow>().Any(row => Convert.ToString(row.Cells["full_name"].Value) == "Волков Иван Олегович"),
                        "employee search by " + part);
                }
                fio.Clear();
                ClickHeader(employeeGrid, "post");
                var posts = employeeGrid.Rows.Cast<DataGridViewRow>().Select(r => Convert.ToString(r.Cells["post"].Value)).ToArray();
                Check(posts.SequenceEqual(posts.OrderBy(post => post, StringComparer.CurrentCultureIgnoreCase)), "employees can be sorted by job title");

                Navigate(form, "orders");
                var orderGrid = Descendants(form).OfType<DataGridView>().Single();
                int total = service.Orders().Rows.Count;
                int pages = (total + 24) / 25;
                Check(Field<Label>(form, "pageLabel").Text == "из " + pages, "pager shows total pages");
                Check(orderGrid.Rows.Count == Math.Min(25, total), "first page holds 25 sales");
                Field<Button>(form, "nextPage").PerformClick();
                Check(Field<NumericUpDown>(form, "pageBox").Value == 2 && orderGrid.Rows.Count == Math.Min(25, total - 25), "next page button shows the second page");
                Field<Button>(form, "lastPage").PerformClick();
                Check(orderGrid.Rows.Count == total - 25 * (pages - 1), "last page holds the remaining sales");
                Field<NumericUpDown>(form, "pageBox").Value = 1;
                Check(Field<NumericUpDown>(form, "pageBox").Value == 1 && orderGrid.Rows.Count == 25, "page box jumps to chosen page");

                ClickHeader(orderGrid, "Сумма, ₽");
                ClickHeader(orderGrid, "Сумма, ₽");
                var sums = orderGrid.Rows.Cast<DataGridViewRow>().Select(r => Convert.ToDecimal(r.Cells["Сумма, ₽"].Value)).ToList();
                Check(sums.Zip(sums.Skip(1), (a, b) => a >= b).All(x => x), "second click on a header sorts descending");
                Field<TextBox>(form, "search").Text = "a";
                var sumsSearched = orderGrid.Rows.Cast<DataGridViewRow>().Select(r => Convert.ToDecimal(r.Cells["Сумма, ₽"].Value)).ToList();
                Check(sumsSearched.Zip(sumsSearched.Skip(1), (a, b) => a >= b).All(x => x), "sorting survives live search");
                Field<TextBox>(form, "search").Clear();
                ClickHeader(orderGrid, "Сумма, ₽");
                ClickHeader(orderGrid, "Сумма, ₽");

                var periodBox = Field<ComboBox>(form, "periodFilter");
                periodBox.SelectedIndex = 1;
                int today = service.Orders(DateTime.Today, DateTime.Today).Rows.Count;
                Check(orderGrid.Rows.Count == Math.Min(25, today), "period filter keeps only today's sales");
                periodBox.SelectedIndex = 0;

                Navigate(form, "reports");
                Check(Field<Label>(form, "rowCount").Text.Contains("Выручка"), "report shows revenue for the period");

                var size = form.ClientSize;
                form.ClientSize = new Size((int)(size.Width * 1.2), (int)(size.Height * 1.2));
                Application.DoEvents();
                Check(Field<float>(form, "fontScale") > 1.1f, "window resize scales fonts proportionally");
                form.ClientSize = size;
                Application.DoEvents();

                Navigate(form, "Clients");
                var adminClients = Descendants(form).OfType<DataGridView>().Single();
                var found = adminClients.Rows.Cast<DataGridViewRow>().LastOrDefault(r => Convert.ToString(r.Cells["full_name"].FormattedValue).StartsWith("Иванова Карина"));
                Check(found != null && Convert.ToString(found.Cells["passport"].FormattedValue) == "1234 567890", "administrator sees full passport");

                Session.Start(EmployeeId("seller.test"), "seller.test", RoleId(Access.Seller), Access.Seller);
                Call(form, "ApplyAccess");
                var nav = Field<Dictionary<string, ToolStripMenuItem>>(form, "navigation");
                Check(nav["Cars"].Visible && !nav["Employees"].Visible && !nav["Deliveries"].Visible && !nav["Models"].Visible, "seller sees only sales sections");
                Navigate(form, "orders");
                var newOrder = Descendants(form).OfType<Button>().Single(button => button.Text == "Новый заказ");
                bool orderFromMenu = false;
                using (var timer = new System.Windows.Forms.Timer { Interval = 30 })
                {
                    timer.Tick += (s, e) =>
                    {
                        var orderForm = form.OwnedForms.OfType<OrderForm>().FirstOrDefault();
                        if (orderForm == null || Field<bool>(orderForm, "busy")) return;
                        timer.Stop();
                        orderFromMenu = orderForm.Text.StartsWith("Новый заказ");
                        orderForm.DialogResult = DialogResult.Cancel;
                    };
                    timer.Start();
                    newOrder.PerformClick();
                }
                Check(orderFromMenu, "seller can open a new order from the normal menu");
                Navigate(form, "Cars");
                Check(!Descendants(form).OfType<Button>().Any(b => b.Text == "Добавить") && !Descendants(form).OfType<Button>().Any(b => b.Text == "Импорт CSV…"), "seller cannot add or import cars");
                Navigate(form, "Employees");
                Check(Field<string>(form, "page") == "Cars", "seller cannot open employees");
                Navigate(form, "Clients");
                var sellerClients = Descendants(form).OfType<DataGridView>().Single();
                var masked = sellerClients.Rows.Cast<DataGridViewRow>().LastOrDefault(r => Convert.ToString(r.Cells["full_name"].FormattedValue).StartsWith("Иванова Карина"));
                Check(masked != null && Convert.ToString(masked.Cells["passport"].FormattedValue) == "**** ****90", "seller sees masked passport");
                Check(masked == null || Convert.ToString(masked.Cells["phone"].FormattedValue) == "+* (***) ***-**-33", "seller sees masked phone");
                Check(!(bool)Call(form, "IsIdle", DateTime.UtcNow), "no idle lock right after activity");
                Check((bool)Call(form, "IsIdle", DateTime.UtcNow.AddMinutes(11)), "idle lock after ten minutes without activity");
                SetField(form, "exitRequested", true);
                form.Close();
            }
            Session.End();
        }

        private static void ClickHeader(DataGridView grid, string column)
        {
            var args = new DataGridViewCellMouseEventArgs(grid.Columns[column].Index, -1, 0, 0, new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0));
            typeof(DataGridView).GetMethod("OnColumnHeaderMouseClick", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(grid, new object[] { args });
        }

        private static void Navigate(Form form, string page)
        {
            var task = (Task)Call(form, "Navigate", page);
            Pump(() => task.IsCompleted);
            task.GetAwaiter().GetResult();
        }

        private static IEnumerable<Control> Descendants(Control parent)
        {
            foreach (Control child in parent.Controls)
            { yield return child; foreach (var nested in Descendants(child)) yield return nested; }
        }

        private static void Pump(Func<bool> done)
        {
            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (!done()) { Application.DoEvents(); Thread.Sleep(10); if (DateTime.UtcNow > deadline) throw new TimeoutException("UI test timeout"); }
            Application.DoEvents();
        }

        private static void Render(Form form, string output, string name)
        {
            form.CreateControl(); form.PerformLayout();
            using (var bitmap = new Bitmap(form.Width, form.Height)) { form.DrawToBitmap(bitmap, new Rectangle(0, 0, form.Width, form.Height)); bitmap.Save(Path.Combine(output, name + ".png")); }
        }
    }
}
