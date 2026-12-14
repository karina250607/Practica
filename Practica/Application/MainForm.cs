using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Practica
{
    public sealed class MainForm : Form, IMessageFilter
    {
        private const int DefaultPageSize = 25;
        private ConnectionSettings settings;
        private DealershipService service;
        private readonly Panel content = new Panel { Dock = DockStyle.Fill };
        private readonly MenuStrip menu = new MenuStrip();
        private readonly ToolStripMenuItem directories = new ToolStripMenuItem("Справочники");
        private readonly ToolStripMenuItem databaseMenu = new ToolStripMenuItem("База данных");
        private readonly ToolStripMenuItem backupItem = new ToolStripMenuItem("Резервная копия…");
        private readonly ToolStripMenuItem demoItem = new ToolStripMenuItem("Демонстрационные данные…");
        private readonly ToolStripStatusLabel connectionStatus = new ToolStripStatusLabel { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
        private readonly ToolStripStatusLabel operationStatus = new ToolStripStatusLabel("Ожидание подключения");
        private readonly Dictionary<string, ToolStripMenuItem> navigation = new Dictionary<string, ToolStripMenuItem>();
        private readonly System.Windows.Forms.Timer idleTimer = new System.Windows.Forms.Timer { Interval = 5000 };
        private readonly System.Windows.Forms.Timer backupTimer = new System.Windows.Forms.Timer { Interval = 600000 };
        private readonly Dictionary<Control, float> baseFonts = new Dictionary<Control, float>();
        private readonly Size baseSize;
        private float fontScale = 1f;
        private string page = "home", loadWarning, connectionSummary = "MySQL не подключен";
        private bool busy, locked, exitRequested, backupBusy;
        private DateTime lastActivity = DateTime.UtcNow;
        private TableSpec currentSpec;
        private bool currentReport, maskPersonal;
        private DataTable source;
        private DataGridView grid;
        private TextBox search;
        private ComboBox stockFilter, periodFilter, brandFilter, modelFilter, roleFilter, pageSizeBox;
        private NumericUpDown pageBox;
        private Label pageLabel, rowCount;
        private Button firstPage, prevPage, nextPage, lastPage;
        private string sortColumn;
        private bool sortDescending, renderingPager;
        private int pageNumber = 1, pageSize = DefaultPageSize, lastPages = 1;
        private DateTime reportFrom = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1), reportTo = DateTime.Today;

        public MainForm(bool connectAtStartup = true)
        {
            Ui.Style(this, "АИС автосалона", new Size(1040, 640));
            MinimumSize = new Size(930, 590);
            var area = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(ClientSize.Width, Math.Max(914, area.Width - 40)),
                Math.Min(ClientSize.Height, Math.Max(551, area.Height - 60)));
            baseSize = ClientSize;
            StartPosition = FormStartPosition.CenterScreen;
            content.BackColor = Ui.Background;
            settings = ConnectionSettings.Load(out loadWarning);

            var connect = new ToolStripMenuItem("Параметры подключения…");
            connect.Click += async (s, e) => await OpenConnection();
            backupItem.Click += async (s, e) => await ManualBackup();
            demoItem.Click += async (s, e) => await LoadDemo();
            var logout = new ToolStripMenuItem("Выйти из учетной записи");
            logout.Click += async (s, e) => await Lock();
            var refresh = new ToolStripMenuItem("Обновить раздел") { ShortcutKeys = Keys.F5 };
            refresh.Click += async (s, e) => { if (Session.IsAuthenticated && service != null) await Navigate(page); };
            var exit = new ToolStripMenuItem("Выход");
            exit.Click += (s, e) => Quit();
            databaseMenu.DropDownItems.AddRange(new ToolStripItem[] {
                connect, backupItem, demoItem, new ToolStripSeparator(), logout, refresh, new ToolStripSeparator(), exit });
            var about = new ToolStripMenuItem("О программе");
            about.Click += (s, e) => MessageBox.Show(this,
                "AUTOCAR — АИС автосалона\nАвтомобили, поставки, клиенты и продажи.\n\n" +
                "Отчеты: Microsoft Word 2010 и новее (.docx), Microsoft Excel 2010 и новее (.xlsx).\n" +
                "Схема данных соответствует предоставленной EER. Права доступа определяются ролью.",
                "О программе", MessageBoxButtons.OK, MessageBoxIcon.Information);

            AddNavigation(menu.Items, "home", "Главная");
            AddNavigation(menu.Items, "Cars", "Автомобили");
            AddNavigation(menu.Items, "orders", "Заказы");
            AddNavigation(menu.Items, "Clients", "Клиенты");
            AddNavigation(menu.Items, "Deliveries", "Поставки");
            AddNavigation(directories.DropDownItems, "Suppliers", "Поставщики");
            AddNavigation(directories.DropDownItems, "Models", "Марки и модели");
            AddNavigation(directories.DropDownItems, "Employees", "Сотрудники");
            AddNavigation(directories.DropDownItems, "Role", "Роли");
            menu.Items.Add(directories);
            AddNavigation(menu.Items, "reports", "Отчеты");
            menu.Items.Add(databaseMenu);
            menu.Items.Add(about);
            MainMenuStrip = menu;

            var status = new StatusStrip { SizingGrip = false };
            status.Items.AddRange(new ToolStripItem[] { connectionStatus, operationStatus });
            Controls.Add(content);
            Controls.Add(status);
            Controls.Add(menu);
            ApplyAccess();
            PreviewHome();
            idleTimer.Tick += async (s, e) => { if (!busy && !locked && OwnedForms.Length == 0 && IsIdle(DateTime.UtcNow)) await Lock(); };
            backupTimer.Tick += async (s, e) => await AutoBackup();
            if (connectAtStartup) Shown += async (s, e) => await ConnectAuto();
            FormClosing += (s, e) =>
            {
                if (busy && !exitRequested) { e.Cancel = true; return; }
                if (!exitRequested && e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    MessageBox.Show(this, "Закрыть программу можно через меню «База данных → Выход».", "AUTOCAR", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };
            Application.AddMessageFilter(this);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Application.RemoveMessageFilter(this);
                idleTimer.Dispose();
                backupTimer.Dispose();
            }
            base.Dispose(disposing);
        }

        public bool PreFilterMessage(ref Message m)
        {
            bool input = m.Msg == 0x100 || m.Msg == 0x101 || m.Msg == 0x104 || m.Msg == 0x105 || (m.Msg >= 0x200 && m.Msg <= 0x20A);
            if (input) lastActivity = DateTime.UtcNow;
            return false;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (baseSize.IsEmpty || WindowState == FormWindowState.Minimized) return;
            float factor = Math.Min(ClientSize.Width / (float)baseSize.Width, ClientSize.Height / (float)baseSize.Height);
            factor = Math.Max(0.9f, Math.Min(1.25f, factor));
            if (Math.Abs(factor - fontScale) < 0.01f) return;
            fontScale = factor;
            ScaleFonts(content);
        }

        private void ScaleFonts(Control root)
        {
            foreach (Control child in root.Controls)
            {
                float size;
                if (!baseFonts.TryGetValue(child, out size))
                {
                    size = child.Font.Size;
                    baseFonts[child] = size;
                }
                float target = size * fontScale;
                if (Math.Abs(child.Font.Size - target) > 0.05f) child.Font = new Font(child.Font.FontFamily, target, child.Font.Style);
                ScaleFonts(child);
            }
        }

        private bool IsIdle(DateTime nowUtc) => Session.IsAuthenticated && nowUtc - lastActivity > Session.IdleLimit;

        private void Quit()
        {
            exitRequested = true;
            Close();
        }

        private void AddNavigation(ToolStripItemCollection items, string key, string text)
        {
            var item = new ToolStripMenuItem(text);
            item.Click += async (s, e) => await Navigate(key);
            navigation[key] = item;
            items.Add(item);
        }

        private void ApplyAccess()
        {
            foreach (var item in navigation) item.Value.Available = Access.Can(item.Key);
            directories.Available = directories.DropDownItems.Cast<ToolStripItem>().Any(i => i.Available);
            bool admin = Session.IsAuthenticated && Session.RoleName == Access.Admin;
            backupItem.Visible = admin;
            demoItem.Visible = admin;
            connectionStatus.Text = Session.IsAuthenticated
                ? connectionSummary + "   •   " + Session.UserName + " (" + Session.RoleName + ")"
                : connectionSummary;
        }

        private string autoConnectProblem;

        // Пробное подключение без интерфейса: применяется при запуске.
        private async Task<bool> TryAutoConnect()
        {
            try
            {
                await Task.Run(() => { var probe = new DealershipService(settings); probe.Db.CheckSchema(); });
                return true;
            }
            catch (Exception ex)
            {
                autoConnectProblem = ex.Message;
                return false;
            }
        }

        private async Task ConnectAuto()
        {
            if (busy || locked) return;
            busy = true; content.Enabled = false; menu.Enabled = false; UseWaitCursor = true;
            operationStatus.Text = "Подключение к MySQL…";
            try
            {
                if (!await TryAutoConnect())
                {
                    string warning = "Не удалось подключиться по сохраненным или стандартным параметрам:\n" + autoConnectProblem +
                        "\nПроверьте параметры подключения." + (loadWarning != null ? "\n\n" + loadWarning : "");
                    using (var dialog = new ConnectionForm(settings, warning))
                    {
                        if (dialog.ShowDialog(this) != DialogResult.OK) { Quit(); return; }
                        settings = dialog.Result;
                    }
                }
                await StartSession();
            }
            finally { busy = false; content.Enabled = true; menu.Enabled = true; UseWaitCursor = false; }
        }

        private async Task OpenConnection()
        {
            if (busy || locked) return;
            using (var dialog = new ConnectionForm(settings))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                settings = dialog.Result;
            }
            await StartSession();
        }

        // Подготовка сеанса после успешного подключения: новая учетная запись входа, вход, рабочий стол.
        private async Task StartSession()
        {
            service = new DealershipService(settings);
            connectionSummary = "MySQL • " + settings.Summary;
            idleTimer.Stop();
            backupTimer.Stop();
            Session.End();
            ClearContent();
            ApplyAccess();
            PreviewHome();
            try
            {
                if (await Task.Run(() => service.Accounts.EnsureDefaultAdministrator()))
                    MessageBox.Show(this,
                        "Учетных записей сотрудников в этой базе еще не было.\nСоздана запись администратора для первого входа:\n\n" +
                        "Логин: admin\nПароль: " + AccountService.DefaultAdminPassword +
                        "\n\nСмените пароль через раздел «Справочники → Сотрудники».",
                        "AUTOCAR", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                Ui.Error(this, ex);
                Quit();
                return;
            }
            if (!SignIn()) { Quit(); return; }
            await Navigate("home");
        }

        private bool SignIn()
        {
            using (var dialog = new LoginForm(service))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return false;
                if (dialog.Connected != null)
                {
                    settings = dialog.Connected;
                    connectionSummary = "MySQL • " + settings.Summary;
                    service = new DealershipService(settings);
                }
            }
            ApplyAccess();
            lastActivity = DateTime.UtcNow;
            idleTimer.Start();
            backupTimer.Start();
            _ = AutoBackup();
            return true;
        }

        private async Task Lock()
        {
            if (locked || busy || service == null) return;
            locked = true;
            idleTimer.Stop();
            Session.End();
            ClearContent();
            ApplyAccess();
            PreviewHome();
            try
            {
                if (!SignIn()) { Quit(); return; }
                await Navigate("home");
            }
            finally { locked = false; }
        }

        private void PreviewHome()
        {
            if (content.Controls.Count > 0) return;
            ShowHome();
            Ui.Tint(content);
        }

        private void ClearContent()
        {
            while (content.Controls.Count > 0) content.Controls[0].Dispose();
            baseFonts.Clear();
            source = null;
            grid = null;
            search = null;
            stockFilter = null;
            periodFilter = null;
            brandFilter = modelFilter = roleFilter = null;
            pageSizeBox = null;
            pageBox = null;
            pageLabel = null;
            rowCount = null;
            firstPage = prevPage = nextPage = lastPage = null;
        }

        private async Task Run(Func<Task> action, string completed = "Данные актуальны")
        {
            if (busy) return;
            busy = true; content.Enabled = false; menu.Enabled = false; UseWaitCursor = true;
            operationStatus.Text = "Выполняется…";
            try { await action(); operationStatus.Text = completed; }
            catch (Exception ex) { operationStatus.Text = "Ошибка • F5 — повторить"; Ui.Error(this, ex); }
            finally { busy = false; content.Enabled = true; menu.Enabled = true; UseWaitCursor = false; }
        }

        private async Task Navigate(string key)
        {
            if (busy || service == null || !Access.Can(key)) return;
            string oldSearch = key == page && search != null ? search.Text : "";
            page = key;
            await Run(async () =>
            {
                ClearContent();
                foreach (var item in navigation) item.Value.Checked = item.Key == key;
                if (key == "home") ShowHome();
                else
                {
                    currentSpec = Catalog.All.FirstOrDefault(s => s.Table == key);
                    currentReport = key == "reports";
                    maskPersonal = currentSpec == Catalog.Clients && Session.RoleName != Access.Admin;
                    sortColumn = null;
                    sortDescending = false;
                    pageNumber = 1;
                    BuildTable(oldSearch);
                    await LoadTable();
                }
                Ui.Tint(content);
                ScaleFonts(content);
            });
        }

        private void ShowHome()
        {
            var panel = new Panel { Dock = DockStyle.Fill, BackColor = Ui.Blue };
            var home = new TableLayoutPanel { Size = new Size(420, 350), ColumnCount = 1, RowCount = 5 };
            home.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            home.RowStyles.Add(new RowStyle(SizeType.Absolute, 145));
            home.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            home.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            home.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            var title = Ui.Label("Автосалон", 18, true);
            title.AutoSize = false; title.Dock = DockStyle.Fill; title.TextAlign = ContentAlignment.MiddleCenter;
            home.Controls.Add(title, 0, 0);
            home.Controls.Add(new PictureBox { Image = Properties.Resources.Снимок2, SizeMode = PictureBoxSizeMode.Zoom, Dock = DockStyle.Fill }, 0, 1);
            string[] keys = { "Cars", "orders", "Clients" };
            string[] captions = { "Автомобили", "Заказы", "Клиенты" };
            for (int i = 0; i < keys.Length; i++)
            {
                string key = keys[i];
                var button = Ui.Button(captions[i]);
                button.AutoSize = false; button.Size = new Size(200, 36); button.Anchor = AnchorStyles.None;
                button.Visible = !Session.IsAuthenticated || Access.Can(key);
                button.Click += async (s, e) => await Navigate(key);
                home.Controls.Add(button, 0, i + 2);
            }
            panel.Controls.Add(home);
            panel.Resize += (s, e) => home.Location = new Point(Math.Max(8, (panel.Width - home.Width) / 2), Math.Max(8, (panel.Height - home.Height) / 2));
            content.Controls.Add(panel);
            home.Location = new Point(Math.Max(8, (panel.Width - home.Width) / 2), Math.Max(8, (panel.Height - home.Height) / 2));
        }

        private string TitleOf() => currentReport ? "Отчет по продажам" : currentSpec == null ? "Заказы и продажи" : currentSpec.Caption;

        private void BuildTable(string oldSearch)
        {
            bool orders = currentSpec == null;
            bool report = currentReport;
            bool editable = !report && Access.CanEdit(page);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = report ? 6 : 5 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            if (report) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            content.Controls.Add(layout);
            layout.Controls.Add(Ui.Label(TitleOf(), 14, true), 0, 0);
            int index = 1;
            if (report)
            {
                var dates = Ui.Toolbar();
                var from = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy", Value = reportFrom, Width = 130 };
                var to = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy", Value = reportTo, Width = 130 };
                var apply = Ui.Button("Показать", true);
                dates.Controls.Add(Ui.Label("С   ")); dates.Controls.Add(from);
                dates.Controls.Add(Ui.Label("   по   ")); dates.Controls.Add(to); dates.Controls.Add(apply);
                apply.Click += async (s, e) =>
                {
                    if (from.Value.Date > to.Value.Date) { MessageBox.Show(this, "Начало периода должно быть не позже окончания.", "Период отчета"); return; }
                    reportFrom = from.Value.Date;
                    reportTo = to.Value.Date;
                    await Run(LoadTable);
                };
                layout.Controls.Add(dates, 0, index++);
            }
            var actions = Ui.Toolbar();
            if (editable)
            {
                var add = Ui.Button(orders ? "Новый заказ" : "Добавить", true);
                var edit = Ui.Button("Изменить");
                var delete = Ui.Button(orders ? "Отменить заказ" : "Удалить");
                add.Click += async (s, e) => { if (orders) await EditOrder(null); else await EditRecord(null); };
                edit.Click += async (s, e) => await EditSelected();
                delete.Click += async (s, e) => await DeleteSelected();
                actions.Controls.AddRange(new Control[] { add, edit, delete });
                if (Importer.Supports(currentSpec))
                {
                    var import = Ui.Button("Импорт CSV…");
                    import.Click += async (s, e) => await ImportCsv();
                    actions.Controls.Add(import);
                }
            }
            var reload = Ui.Button("Обновить");
            reload.Click += async (s, e) => await Run(LoadTable);
            var csv = Ui.Button("CSV");
            csv.Click += (s, e) => { try { ExportCsv(); } catch (Exception ex) { Ui.Error(this, ex); } };
            var excel = Ui.Button("Excel (.xlsx)");
            excel.Click += (s, e) => { try { ExportExcel(); } catch (Exception ex) { Ui.Error(this, ex); } };
            var word = Ui.Button("Word (.docx)");
            word.Click += (s, e) => { try { ExportWord(); } catch (Exception ex) { Ui.Error(this, ex); } };
            actions.Controls.AddRange(new Control[] { reload, csv, excel, word });
            if (report)
            {
                var print = Ui.Button("Просмотр / печать");
                print.Click += (s, e) => PrintReport();
                actions.Controls.Add(print);
            }
            if (orders && !report)
            {
                var document = Ui.Button("Документ (Word)");
                document.Click += async (s, e) => await OrderDocument();
                actions.Controls.Add(document);
            }
            layout.Controls.Add(actions, 0, index++);

            var filters = Ui.Toolbar();
            filters.Controls.Add(Ui.Label(currentSpec == Catalog.Employees ? "Поиск по ФИО:   " : "Поиск:   "));
            search = new TextBox { Width = currentSpec == Catalog.Cars ? 190 : 240, Text = oldSearch };
            search.TextChanged += (s, e) => { pageNumber = 1; Render(); };
            filters.Controls.Add(search);
            if (currentSpec == Catalog.Cars)
            {
                stockFilter = Ui.Combo();
                stockFilter.Dock = DockStyle.None;
                stockFilter.Width = 160;
                stockFilter.Items.AddRange(new object[] { "Все статусы", Catalog.Available, Catalog.Reserved, Catalog.Sold });
                stockFilter.SelectedIndex = 0;
                stockFilter.SelectedIndexChanged += (s, e) => { pageNumber = 1; Render(); };
                filters.Controls.Add(stockFilter);
                brandFilter = AddFilter(filters, "Все марки", 130);
                modelFilter = AddFilter(filters, "Все модели", 150);
                brandFilter.SelectedIndexChanged += (s, e) => RefreshModels(null);
            }
            if (currentSpec == Catalog.Employees)
                roleFilter = AddFilter(filters, "Все роли", 155);
            if (orders && !report)
            {
                periodFilter = Ui.Combo();
                periodFilter.Dock = DockStyle.None;
                periodFilter.Width = 170;
                periodFilter.Items.AddRange(new object[] { "Все даты", "Сегодня", "Последние 7 дней", "Последние 30 дней", "Этот месяц" });
                periodFilter.SelectedIndex = 0;
                periodFilter.SelectedIndexChanged += (s, e) => { pageNumber = 1; Render(); };
                filters.Controls.Add(periodFilter);
            }
            var clear = Ui.Button("Сбросить фильтр");
            clear.Click += (s, e) =>
            {
                search.Clear();
                if (stockFilter != null) stockFilter.SelectedIndex = 0;
                if (periodFilter != null) periodFilter.SelectedIndex = 0;
                if (brandFilter != null) brandFilter.SelectedIndex = 0;
                if (modelFilter != null) modelFilter.SelectedIndex = 0;
                if (roleFilter != null) roleFilter.SelectedIndex = 0;
                pageNumber = 1;
                Render();
            };
            filters.Controls.Add(clear);
            layout.Controls.Add(filters, 0, index++);

            grid = Ui.Grid();
            grid.CellDoubleClick += async (s, e) => { if (e.RowIndex >= 0 && !report) await EditSelected(); };
            grid.ColumnHeaderMouseClick += SortByColumn;
            grid.CellFormatting += FormatCell;
            layout.Controls.Add(grid, 0, index++);

            var footer = Ui.Toolbar();
            firstPage = Ui.Button("«");
            prevPage = Ui.Button("‹ Назад");
            nextPage = Ui.Button("Вперед ›");
            lastPage = Ui.Button("»");
            pageBox = new NumericUpDown { Minimum = 1, Maximum = 1, Value = 1, Width = 62, Dock = DockStyle.None };
            pageLabel = Ui.Label("из 1");
            pageSizeBox = Ui.Combo();
            pageSizeBox.Dock = DockStyle.None;
            pageSizeBox.Width = 70;
            pageSizeBox.Items.AddRange(new object[] { "10", "25", "50", "100" });
            pageSizeBox.SelectedItem = pageSize.ToString();
            rowCount = Ui.Label("Загрузка…");
            rowCount.Margin = new Padding(18, 6, 0, 0);
            firstPage.Click += (s, e) => { pageNumber = 1; Render(); };
            prevPage.Click += (s, e) => { pageNumber--; Render(); };
            nextPage.Click += (s, e) => { pageNumber++; Render(); };
            lastPage.Click += (s, e) => { pageNumber = lastPages; Render(); };
            pageBox.ValueChanged += (s, e) => { if (!renderingPager) { pageNumber = (int)pageBox.Value; Render(); } };
            pageSizeBox.SelectedIndexChanged += (s, e) => { pageSize = int.Parse(pageSizeBox.Text); pageNumber = 1; Render(); };
            footer.Controls.AddRange(new Control[] { firstPage, prevPage, pageBox, pageLabel, nextPage, lastPage,
                Ui.Label("   На странице:  "), pageSizeBox, rowCount });
            layout.Controls.Add(footer, 0, index);
        }

        private ComboBox AddFilter(FlowLayoutPanel filters, string title, int width)
        {
            var combo = Ui.Combo();
            combo.Dock = DockStyle.None;
            combo.Width = width;
            combo.Items.Add(title);
            combo.SelectedIndex = 0;
            combo.SelectedIndexChanged += (s, e) => { pageNumber = 1; Render(); };
            filters.Controls.Add(combo);
            return combo;
        }

        private static string SelectedFilter(ComboBox combo) => combo?.SelectedIndex > 0 ? combo.Text : null;

        private static void FillFilter(ComboBox combo, IEnumerable<string> values, string previous)
        {
            combo.BeginUpdate();
            try
            {
                while (combo.Items.Count > 1) combo.Items.RemoveAt(combo.Items.Count - 1);
                combo.Items.AddRange(values.Distinct().OrderBy(value => value).ToArray());
                int index = previous == null ? 0 : combo.Items.IndexOf(previous);
                combo.SelectedIndex = Math.Max(0, index);
            }
            finally { combo.EndUpdate(); }
        }

        private void RefreshModels(string previous)
        {
            if (source == null) return;
            string brand = SelectedFilter(brandFilter);
            FillFilter(modelFilter, source.Rows.Cast<DataRow>()
                .Where(row => brand == null || (string)row["model_idBrand"] == brand)
                .Select(row => (string)row["model_idName"]), previous);
        }

        private async Task LoadTable()
        {
            if (grid == null) return;
            var spec = currentSpec;
            bool report = currentReport;
            DateTime from = reportFrom, to = reportTo;
            rowCount.Text = "Загрузка…";
            var data = await Task.Run(() => spec != null ? service.Load(spec) : report ? service.Orders(from, to) : service.Orders());
            source?.Dispose();
            source = data;
            if (brandFilter != null)
            {
                string previousModel = SelectedFilter(modelFilter);
                FillFilter(brandFilter, data.Rows.Cast<DataRow>().Select(row => (string)row["model_idBrand"]), SelectedFilter(brandFilter));
                RefreshModels(previousModel);
            }
            if (roleFilter != null)
                FillFilter(roleFilter, data.Rows.Cast<DataRow>().Select(row => (string)row["Роль"]), SelectedFilter(roleFilter));
            Render();
        }

        private IEnumerable<DataRow> Filtered()
        {
            string text = search == null ? "" : search.Text.Trim();
            string status = SelectedFilter(stockFilter);
            string brand = SelectedFilter(brandFilter), model = SelectedFilter(modelFilter);
            string role = SelectedFilter(roleFilter);
            DateTime? from = PeriodStart();
            var visible = source.Columns.Cast<DataColumn>().Where(c => Ui.Visible(c.ColumnName)).ToList();
            foreach (DataRow row in source.Rows)
            {
                if (status != null && Convert.ToString(row["status"]) != status) continue;
                if (brand != null && (string)row["model_idBrand"] != brand) continue;
                if (model != null && (string)row["model_idName"] != model) continue;
                if (role != null && (string)row["Роль"] != role) continue;
                if (from.HasValue && !(row["Дата продажи"] is DateTime && (DateTime)row["Дата продажи"] >= from.Value)) continue;
                if (text.Length > 0 && (currentSpec == Catalog.Employees
                    ? !Matches(row["full_name"], text)
                    : !visible.Any(c => Matches(row[c], text)))) continue;
                yield return row;
            }
        }

        private DateTime? PeriodStart()
        {
            if (periodFilter == null || periodFilter.SelectedIndex <= 0) return null;
            switch (periodFilter.SelectedIndex)
            {
                case 1: return DateTime.Today;
                case 2: return DateTime.Today.AddDays(-6);
                case 3: return DateTime.Today.AddDays(-29);
                default: return new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            }
        }

        private static bool Matches(object value, string text)
        {
            string s = value is DateTime ? ((DateTime)value).ToString("dd.MM.yyyy") : Convert.ToString(value);
            return s != null && s.IndexOf(text, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        private IEnumerable<DataRow> Sorted(IEnumerable<DataRow> rows)
        {
            if (sortColumn == null) return rows;
            var comparer = Comparer<object>.Create(CompareValues);
            string column = sortColumn;
            return sortDescending
                ? rows.OrderByDescending(r => r[column], comparer)
                : rows.OrderBy(r => r[column], comparer);
        }

        private static int CompareValues(object a, object b)
        {
            bool an = a == null || a == DBNull.Value, bn = b == null || b == DBNull.Value;
            if (an || bn) return an && bn ? 0 : an ? -1 : 1;
            if (a is string && b is string) return string.Compare((string)a, (string)b, StringComparison.CurrentCultureIgnoreCase);
            if (a.GetType() == b.GetType() && a is IComparable) return ((IComparable)a).CompareTo(b);
            return string.Compare(Convert.ToString(a), Convert.ToString(b), StringComparison.CurrentCultureIgnoreCase);
        }

        private DataTable FilteredTable()
        {
            var table = source.Clone();
            foreach (var row in Sorted(Filtered())) table.ImportRow(row);
            return table;
        }

        private void Render()
        {
            if (source == null || grid == null) return;
            var rows = Sorted(Filtered()).ToList();
            lastPages = Math.Max(1, (rows.Count + pageSize - 1) / pageSize);
            pageNumber = Math.Min(Math.Max(1, pageNumber), lastPages);
            var slice = rows.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToList();
            var table = source.Clone();
            foreach (var row in slice) table.ImportRow(row);
            var old = grid.DataSource as DataTable;
            grid.DataSource = table;
            old?.Dispose();
            Ui.FormatGrid(grid, currentSpec);
            ShowSortGlyph();
            renderingPager = true;
            pageBox.Maximum = lastPages;
            pageBox.Value = pageNumber;
            renderingPager = false;
            pageLabel.Text = "из " + lastPages;
            firstPage.Enabled = prevPage.Enabled = pageNumber > 1;
            nextPage.Enabled = lastPage.Enabled = pageNumber < lastPages;
            rowCount.Text = "Показано " + slice.Count + " из " + rows.Count + " (всего " + source.Rows.Count + ")";
            if (currentReport)
                rowCount.Text += "   •   Выручка за период: " + rows.Sum(r => Money(r["Сумма, ₽"])).ToString("N2") + " ₽";
        }

        private void ShowSortGlyph()
        {
            foreach (DataGridViewColumn column in grid.Columns)
                column.HeaderCell.SortGlyphDirection = column.DataPropertyName != sortColumn ? SortOrder.None
                    : sortDescending ? SortOrder.Descending : SortOrder.Ascending;
        }

        private void SortByColumn(object sender, DataGridViewCellMouseEventArgs e)
        {
            string name = grid.Columns[e.ColumnIndex].DataPropertyName;
            if (sortColumn != name) { sortColumn = name; sortDescending = false; }
            else if (!sortDescending) sortDescending = true;
            else { sortColumn = null; sortDescending = false; }
            pageNumber = 1;
            Render();
        }

        private void FormatCell(object sender, DataGridViewCellFormattingEventArgs e)
        {
            var view = (DataGridView)sender;
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            string column = view.Columns[e.ColumnIndex].DataPropertyName;
            if (column == "status")
            {
                var color = Ui.StatusColor(Convert.ToString(e.Value));
                if (color.HasValue) e.CellStyle.BackColor = color.Value;
            }
            else if (column == "Сумма, ₽" && e.Value is decimal && (decimal)e.Value >= Ui.BigSale)
            {
                e.CellStyle.BackColor = Ui.Gold;
                e.CellStyle.Font = Ui.Bold;
            }
            if (maskPersonal && (column == "passport" || column == "phone") && e.Value is string)
            {
                e.Value = Ui.MaskPersonal((string)e.Value);
                e.FormattingApplied = true;
            }
        }

        private static decimal Money(object value) => value is decimal ? (decimal)value : 0m;

        private DataRow Selected()
        {
            var view = grid?.CurrentRow?.DataBoundItem as DataRowView;
            if (view == null) MessageBox.Show(this, "Выберите запись в таблице.", "AUTOCAR", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return view?.Row;
        }

        private async Task ReloadKeepingView() => await Run(LoadTable);

        private async Task EditSelected()
        {
            if (!Access.CanEdit(page)) return;
            var row = Selected();
            if (row == null) return;
            if (currentSpec == null) await EditOrder(Convert.ToInt32(row["id"]));
            else await EditRecord(row);
        }

        private async Task EditRecord(DataRow row)
        {
            if (busy || !Access.CanEdit(page)) return;
            if (currentSpec == Catalog.Cars && row != null && row["Orders_idOrders"] != DBNull.Value)
            {
                MessageBox.Show(this, "Проданный автомобиль нельзя изменять. Сначала отмените заказ.", "AUTOCAR");
                return;
            }
            using (var dialog = new RecordForm(service, currentSpec, row))
                if (dialog.ShowDialog(this) == DialogResult.OK) await ReloadKeepingView();
        }

        private async Task EditOrder(int? id)
        {
            if (busy || !Access.CanEdit(page)) return;
            int savedOrder;
            using (var dialog = new OrderForm(service, id))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                savedOrder = dialog.SavedOrderId;
            }
            await ReloadKeepingView();
            if (!id.HasValue) await SaveOrderDocument(savedOrder);
        }

        private async Task DeleteSelected()
        {
            if (busy || !Access.CanEdit(page)) return;
            var row = Selected();
            if (row == null) return;
            int id = Convert.ToInt32(row["id"]);
            if (!Ui.Confirm(this, currentSpec == null
                ? "Отменить заказ №" + id + "?\nЗаказ будет удален, все его автомобили вернутся в наличие."
                : "Удалить запись №" + id + " из раздела «" + currentSpec.Caption + "»?\nЭто действие нельзя отменить.")) return;
            await Run(async () =>
            {
                await Task.Run(() => { if (currentSpec == null) service.CancelOrder(id); else service.Delete(currentSpec, id); });
                await LoadTable();
            }, "Запись удалена");
        }

        private void ExportCsv() => Export.Csv(this, FilteredTable(), currentSpec, TitleOf(), maskPersonal);

        private void ExportExcel() => Export.Excel(this, FilteredTable(), currentSpec, TitleOf(), maskPersonal, SumColumns());

        private void ExportWord() => Export.Word(this, FilteredTable(), currentSpec, TitleOf(), maskPersonal, Subtitle(), SumColumns());

        private string[] SumColumns() => currentSpec == null ? new[] { "Сумма, ₽" } : new string[0];

        private List<string> Subtitle()
        {
            var lines = new List<string>();
            if (currentReport) lines.Add("Период: " + reportFrom.ToString("dd.MM.yyyy") + " — " + reportTo.ToString("dd.MM.yyyy"));
            lines.Add("Раздел: " + TitleOf() + ". Записей: " + Filtered().Count());
            return lines;
        }

        private void PrintReport()
        {
            var table = FilteredTable();
            decimal amount = table.Rows.Cast<DataRow>().Sum(r => Money(r["Сумма, ₽"]));
            string text = "AUTOCAR • ОТЧЕТ ПО ПРОДАЖАМ\nПериод: " + reportFrom.ToString("dd.MM.yyyy") + " — " + reportTo.ToString("dd.MM.yyyy") +
                "\nВсего заказов: " + table.Rows.Count + "\nВыручка: " + amount.ToString("N2") + " ₽\n\n";
            foreach (DataRow row in table.Rows)
                text += "№" + row["id"] + " • " + Convert.ToDateTime(row["Дата продажи"]).ToString("dd.MM.yyyy") +
                    " • " + row["Клиент"] + " • " + Money(row["Сумма, ₽"]).ToString("N2") + " ₽\n";
            Export.Document(this, text, "Отчет по продажам");
        }

        private async Task OrderDocument()
        {
            var row = Selected();
            if (row == null || busy) return;
            await SaveOrderDocument(Convert.ToInt32(row["id"]));
        }

        private async Task SaveOrderDocument(int id)
        {
            string text = null;
            await Run(async () => text = await Task.Run(() => service.Contract(id)));
            if (text == null) return;
            try { Export.WordText(this, text, "Договор по заказу №" + id); }
            catch (Exception ex) { Ui.Error(this, ex); }
        }

        private async Task ImportCsv()
        {
            if (busy || !Access.CanEdit(page) || !Importer.Supports(currentSpec)) return;
            using (var dialog = new OpenFileDialog { Filter = "CSV (*.csv)|*.csv|Все файлы (*.*)|*.*", Title = "Импорт: " + currentSpec.Caption })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                if (!Ui.Confirm(this, "Добавить записи из файла «" + Path.GetFileName(dialog.FileName) + "» в раздел «" + currentSpec.Caption + "»?\n" +
                    "Существующие записи не изменяются, строки с ошибками пропускаются.")) return;
                string path = dialog.FileName;
                TableSpec spec = currentSpec;
                ImportResult result = null;
                await Run(async () =>
                {
                    result = await Task.Run(() => Importer.Import(service, spec, path));
                    await LoadTable();
                }, "Импорт завершен");
                if (result != null) ShowImportResult(result);
            }
        }

        private void ShowImportResult(ImportResult result)
        {
            string text = "Добавлено записей: " + result.Added + ".";
            if (result.Errors.Count > 0)
                text += "\nПропущено строк с ошибками: " + result.Errors.Count + ".\n\n" + string.Join("\n", result.Errors.Take(8));
            MessageBox.Show(this, text, "Импорт CSV", MessageBoxButtons.OK, result.Errors.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }

        private async Task ManualBackup()
        {
            if (busy || service == null || Session.RoleName != Access.Admin) return;
            Directory.CreateDirectory(Backup.DefaultFolder);
            using (var dialog = new SaveFileDialog
            {
                Filter = "Резервная копия MySQL (*.sql)|*.sql",
                InitialDirectory = Backup.DefaultFolder,
                FileName = Backup.ManualPrefix + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".sql",
                AddExtension = true
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string path = dialog.FileName;
                await Run(async () => await Task.Run(() => Backup.Create(service, path)), "Резервная копия сохранена");
                if (File.Exists(path))
                    MessageBox.Show(this, "Резервная копия сохранена:\n" + path, "AUTOCAR", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private async Task AutoBackup()
        {
            if (backupBusy || service == null || !Session.IsAuthenticated || Session.RoleName != Access.Admin) return;
            string folder = Backup.DefaultFolder;
            if (!Backup.IsAutomaticDue(folder, DateTime.Now)) return;
            backupBusy = true;
            try
            {
                string path = Backup.NewPath(folder, Backup.AutoPrefix);
                await Task.Run(() => Backup.Create(service, path));
                Backup.Rotate(folder, Backup.AutoPrefix, 10);
                operationStatus.Text = "Автокопия сохранена: " + Path.GetFileName(path);
            }
            catch (Exception)
            {
                operationStatus.Text = "Автокопия не создана: проверьте подключение к MySQL";
            }
            finally { backupBusy = false; }
        }

        private async Task LoadDemo()
        {
            if (busy || service == null || Session.RoleName != Access.Admin) return;
            if (!Ui.Confirm(this, "Добавить демонстрационные данные: клиенты, модели, поставки, автомобили, около 60 продаж, " +
                "а также учетные записи продавца и товароведа для показа разных прав доступа?\n\n" +
                "Это тестовые записи. Их можно удалить вручную в разделах программы.")) return;
            DemoData.Result result = null;
            await Run(async () => result = await Task.Run(() => DemoData.Seed(service, 60)), "Демонстрационные данные добавлены");
            if (result == null) return;
            MessageBox.Show(this, "Добавлено продаж: " + result.Orders + ", автомобилей в заказах: " + result.Cars + "." +
                "\nЧетыре автомобиля оставлены в наличии для оформления новых заказов." +
                (result.Users.Count > 0
                    ? "\n\nПользователи для входа:\n" + string.Join("\n", result.Users) +
                      "\n\nУ них разные разделы меню — можно показать разграничение прав."
                    : ""),
                "AUTOCAR", MessageBoxButtons.OK, MessageBoxIcon.Information);
            await Navigate(page);
        }

    }
}
