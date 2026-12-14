using System;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace Practica
{
    public sealed class DiscountForm : Form
    {
        private readonly DataRow[] cars;
        private readonly CheckedListBox selection = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true };

        public DataRow[] SelectedCars => selection.CheckedIndices.Cast<int>().Select(index => cars[index]).ToArray();

        public DiscountForm(string customer, DataRow[] cars, Func<DataRow[], SaleQuote> calculate)
        {
            this.cars = cars;
            Ui.Style(this, "Расчет скидки", new Size(620, 370));
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = MaximizeBox = false;
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill, Padding = new Padding(18), ColumnCount = 1, RowCount = 7
            };
            foreach (int height in new[] { 34, 0, 27, 27, 34, 31, 43 })
                layout.RowStyles.Add(height == 0 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.Absolute, height));
            Controls.Add(layout);
            layout.Controls.Add(Ui.Label("Клиент: " + customer, 12, true));
            foreach (DataRow car in cars)
                selection.Items.Add(car["Модель"] + " • " + car["VIN"] + " • " + Convert.ToDecimal(car["Цена, ₽"]).ToString("N2") + " ₽", true);
            layout.Controls.Add(selection);
            var basePrice = Ui.Label("");
            var discount = Ui.Label("");
            var total = Ui.Label("", 14, true);
            var rule = Ui.Label("");
            layout.Controls.Add(basePrice);
            layout.Controls.Add(discount);
            layout.Controls.Add(total);
            layout.Controls.Add(rule);
            var actions = Ui.Toolbar();
            var confirm = Ui.Button("Подтвердить", true);
            var cancel = Ui.Button("Назад");
            confirm.DialogResult = DialogResult.OK;
            cancel.DialogResult = DialogResult.Cancel;
            actions.Controls.AddRange(new Control[] { confirm, cancel });
            layout.Controls.Add(actions);
            AcceptButton = confirm;
            CancelButton = cancel;

            void ShowQuote(SaleQuote quote)
            {
                basePrice.Text = "Базовая стоимость: " + quote.BasePrice.ToString("N2") + " ₽";
                discount.Text = "Сумма скидки: " + quote.Discount.ToString("N2") + " ₽";
                total.Text = "К оплате: " + quote.Total.ToString("N2") + " ₽";
                rule.Text = quote.UsesSavedTotal ? "Сохранена ранее согласованная стоимость заказа."
                    : "Скидка 10% применяется к каждому автомобилю дороже 2 000 000 ₽.";
                confirm.Enabled = quote.Total > 0 && quote.Total <= Catalog.MaxMoney;
            }

            selection.ItemCheck += (s, e) => ShowQuote(calculate(cars.Where((car, index) =>
                index == e.Index ? e.NewValue == CheckState.Checked : selection.GetItemChecked(index)).ToArray()));
            ShowQuote(calculate(cars));
            Ui.Tint(this);
        }
    }
}
