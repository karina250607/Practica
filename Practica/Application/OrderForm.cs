using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Practica
{
    public sealed class OrderForm : Form
    {
        private readonly DealershipService service;
        private readonly int? orderId;
        private readonly ComboBox client = Ui.Combo(), employee = Ui.Combo(), carPicker = Ui.Combo();
        private readonly DateTimePicker date = new DateTimePicker { Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy", MaxDate = DateTime.Today, Dock = DockStyle.Top };
        private readonly DataGridView grid = Ui.Grid();
        private readonly Label sum = Ui.Label("Загрузка данных…");
        private readonly Label total = Ui.Label("", 13, true);
        private readonly TableLayoutPanel layout = new TableLayoutPanel();
        private readonly Button save = Ui.Button("Оформить заказ", true);
        private readonly HashSet<int> originalCars = new HashSet<int>();
        private DataTable cars;
        private decimal? originalTotal;
        private bool busy, loading;

        public int SavedOrderId { get; private set; }

        public OrderForm(DealershipService service, int? orderId = null)
        {
            this.service = service;
            this.orderId = orderId;
            Ui.Style(this, orderId.HasValue ? "Заказ №" + orderId : "Новый заказ", new Size(900, 590));
            MinimumSize = new Size(860, 560);
            MinimizeBox = false;
            layout.Dock = DockStyle.Fill; layout.Padding = new Padding(16); layout.ColumnCount = 1; layout.RowCount = 8;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
            Controls.Add(layout);
            layout.Controls.Add(Ui.Label(orderId.HasValue ? "Изменение заказа №" + orderId : "Оформление продажи", 14, true), 0, 0);
            layout.Controls.Add(Ui.Label("Выберите клиента, сотрудника и автомобили. Скидка 10% начисляется на автомобили дороже 2 000 000 ₽."), 0, 1);
            var fields = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2, Margin = Padding.Empty };
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 43));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
            fields.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22));
            fields.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            fields.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            fields.Controls.Add(Ui.Label("Клиент"), 0, 0); fields.Controls.Add(client, 0, 1);
            fields.Controls.Add(Ui.Label("Сотрудник"), 1, 0); fields.Controls.Add(employee, 1, 1);
            fields.Controls.Add(Ui.Label("Дата продажи"), 2, 0); fields.Controls.Add(date, 2, 1);
            layout.Controls.Add(fields, 0, 2);
            date.Value = DateTime.Today;
            date.Enabled = Session.RoleName != Access.Seller || orderId.HasValue;
            var picker = Ui.Toolbar();
            carPicker.Dock = DockStyle.None;
            carPicker.Width = 430;
            var addCar = Ui.Button("Отметить автомобиль");
            addCar.Enabled = false;
            carPicker.SelectedIndexChanged += (s, e) => addCar.Enabled = carPicker.SelectedIndex >= 0;
            addCar.Click += (s, e) =>
            {
                if (carPicker.SelectedValue == null) return;
                int id = Convert.ToInt32(carPicker.SelectedValue);
                var row = grid.Rows.Cast<DataGridViewRow>().First(r => Convert.ToInt32(r.Cells["id"].Value) == id);
                row.Cells["selected"].Value = true;
                grid.CurrentCell = row.Cells["selected"];
            };
            picker.Controls.AddRange(new Control[] { Ui.Label("Автомобиль"), carPicker, addCar });
            layout.Controls.Add(picker, 0, 3);
            layout.Controls.Add(grid, 0, 4);
            sum.Dock = DockStyle.Fill; sum.TextAlign = ContentAlignment.MiddleLeft;
            layout.Controls.Add(sum, 0, 5);
            layout.Controls.Add(total, 0, 6);
            var actions = Ui.Toolbar();
            var cancel = Ui.Button("Отмена");
            cancel.DialogResult = DialogResult.Cancel;
            actions.Controls.AddRange(new Control[] { save, cancel });
            layout.Controls.Add(actions, 0, 7);
            if (orderId.HasValue) save.Text = "Сохранить заказ";
            save.Enabled = false;
            AcceptButton = save; CancelButton = cancel;
            grid.ReadOnly = false;
            grid.CurrentCellDirtyStateChanged += (s, e) => { if (grid.IsCurrentCellDirty) grid.CommitEdit(DataGridViewDataErrorContexts.Commit); };
            grid.CellValueChanged += (s, e) =>
            {
                if (loading || e.RowIndex < 0 || e.ColumnIndex < 0 || grid.Columns[e.ColumnIndex].DataPropertyName != "selected") return;
                ((DataRowView)grid.Rows[e.RowIndex].DataBoundItem).EndEdit();
                Recalculate();
            };
            client.SelectedIndexChanged += (s, e) => { if (!loading) Recalculate(); };
            employee.SelectedIndexChanged += (s, e) => { if (!loading) Recalculate(); };
            Shown += async (s, e) => await LoadData();
            save.Click += async (s, e) => await SaveOrder();
            FormClosing += (s, e) => { if (busy) e.Cancel = true; };
            Ui.Tint(this);
        }

        private async Task LoadData()
        {
            busy = true; loading = true; layout.Enabled = false; UseWaitCursor = true;
            try
            {
                var data = await Task.Run(() => new
                {
                    Clients = service.Db.Query(Catalog.SaleClientLookup),
                    Employees = service.Db.Query(Catalog.EmployeeLookup),
                    Cars = service.SaleCars(orderId),
                    Order = orderId.HasValue ? service.OrderDetails(orderId.Value) : null
                });
                Ui.BindLookup(client, data.Clients, data.Order?["Clients_idClient"]);
                Ui.BindLookup(employee, data.Employees, data.Order?["Employees_idEmployee"] ?? Session.UserId);
                cars = data.Cars;
                cars.Columns.Add("selected", typeof(bool)).SetOrdinal(0);
                var choices = new DataTable();
                choices.Columns.Add("id", typeof(int));
                choices.Columns.Add("title", typeof(string));
                foreach (DataRow row in cars.Rows)
                {
                    int id = Convert.ToInt32(row["id"]);
                    bool selected = orderId.HasValue && row["order_id"] != DBNull.Value && Convert.ToInt32(row["order_id"]) == orderId.Value;
                    if (selected) originalCars.Add(id);
                    row["selected"] = selected;
                    choices.Rows.Add(id, row["Модель"] + " • VIN " + row["VIN"]);
                }
                Ui.BindLookup(carPicker, choices);
                grid.DataSource = cars;
                Ui.FormatGrid(grid, null);
                foreach (DataGridViewColumn col in grid.Columns) col.ReadOnly = col.DataPropertyName != "selected";
                grid.Columns["selected"].HeaderText = "Выбрать";
                grid.Columns["selected"].FillWeight = 45;
                if (data.Order != null)
                {
                    DateTime oldDate = Convert.ToDateTime(data.Order["sale_date"]);
                    date.Value = oldDate > date.MaxDate ? date.MaxDate : oldDate;
                    originalTotal = Convert.ToDecimal(data.Order["final_price"]);
                }
                Recalculate();
            }
            catch (Exception ex) { sum.Text = "Не удалось загрузить данные заказа."; Ui.Error(this, ex); }
            finally { busy = false; loading = false; layout.Enabled = true; UseWaitCursor = false; }
        }

        private DataRow[] SelectedCars() => cars.Rows.Cast<DataRow>().Where(row => (bool)row["selected"]).ToArray();

        private SaleQuote Quote(DataRow[] selected)
        {
            bool keepPrice = originalTotal.HasValue && originalCars.SetEquals(selected.Select(r => Convert.ToInt32(r["id"])));
            return new SaleQuote(selected.Select(row => Convert.ToDecimal(row["Цена, ₽"])), keepPrice ? originalTotal : null);
        }

        private void Recalculate()
        {
            if (cars == null) return;
            var selected = SelectedCars();
            var quote = Quote(selected);
            var missing = new List<string>();
            if (client.Items.Count == 0) missing.Add("добавьте клиента");
            if (employee.Items.Count == 0) missing.Add("добавьте сотрудника");
            if (cars.Rows.Count == 0) missing.Add("добавьте автомобиль со статусом «В наличии»");
            sum.Text = missing.Count > 0 ? "Для оформления заказа " + string.Join(", ", missing) + "."
                : quote.Total > Catalog.MaxMoney ? "Превышен лимит заказа 99 999 999,99 ₽. Уменьшите количество автомобилей."
                : "Выбрано: " + selected.Length + "   •   Базовая стоимость: " + quote.BasePrice.ToString("N2") +
                    " ₽   •   Скидка: " + quote.Discount.ToString("N2") + " ₽";
            total.Text = "К оплате: " + quote.Total.ToString("N2") + " ₽";
            save.Enabled = client.SelectedIndex >= 0 && employee.SelectedIndex >= 0 && quote.Total > 0 && quote.Total <= Catalog.MaxMoney;
        }

        private async Task SaveOrder()
        {
            if (busy || cars == null) return;
            busy = true; layout.Enabled = false; UseWaitCursor = true;
            try
            {
                grid.EndEdit();
                if (client.SelectedIndex < 0 || employee.SelectedIndex < 0) return;
                int clientId = Convert.ToInt32(client.SelectedValue);
                int employeeId = Convert.ToInt32(employee.SelectedValue);
                var selected = SelectedCars();
                var quote = Quote(selected);
                if (quote.Total <= 0 || quote.Total > Catalog.MaxMoney) return;
                using (var dialog = new DiscountForm(Convert.ToString(((DataRowView)client.SelectedItem)["full_name"]), selected, Quote))
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    selected = dialog.SelectedCars;
                }
                var ids = selected.Select(r => Convert.ToInt32(r["id"])).ToArray();
                DateTime saleDate = date.Value.Date;
                quote = Quote(selected);
                SavedOrderId = await Task.Run(() => service.ConfirmOrder(orderId, clientId, employeeId, saleDate, quote.Total, ids));
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Ui.Error(this, ex); }
            finally { busy = false; layout.Enabled = true; UseWaitCursor = false; }
        }
    }
}
