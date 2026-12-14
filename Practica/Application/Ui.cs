using System;
using System.Data;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MySql.Data.MySqlClient;

namespace Practica
{
    public static class Ui
    {
        public static readonly Color Blue = Color.FromArgb(153, 180, 209);
        public static readonly Color Background = Color.FromArgb(218, 231, 242);
        public static readonly Color Surface = Color.White;
        public static readonly Color Stripe = Color.FromArgb(244, 248, 252);
        public static readonly Color Selection = Color.FromArgb(176, 203, 227);
        public static readonly Color Dark = Color.FromArgb(30, 30, 30);
        public static readonly Color Accent = Color.FromArgb(142, 27, 31);
        public static readonly Color Muted = Color.FromArgb(70, 88, 108);
        public static readonly Color Good = Color.FromArgb(218, 240, 222);
        public static readonly Color Warn = Color.FromArgb(255, 240, 196);
        public static readonly Color Bad = Color.FromArgb(246, 214, 214);
        public static readonly Color Gold = Color.FromArgb(255, 232, 160);
        public static readonly Font Body = new Font("Segoe UI", 9F);
        public static readonly Font Bold = new Font("Segoe UI", 9F, FontStyle.Bold);
        public const decimal BigSale = 3000000m;

        private static Icon appIcon;
        public static Icon AppIcon
        {
            get
            {
                if (appIcon != null) return appIcon;
                try
                {
                    using (var stream = typeof(Ui).Assembly.GetManifestResourceStream("autocar.ico"))
                        if (stream != null) appIcon = new Icon(stream);
                }
                catch { appIcon = null; }
                return appIcon ?? SystemIcons.Application;
            }
        }

        public static Color? StatusColor(string status) =>
            status == Catalog.Available ? Good : status == Catalog.Reserved ? Warn : status == Catalog.Sold ? Bad : (Color?)null;

        public static void Style(Form form, string title, Size size)
        {
            form.Text = title + " — AUTOCAR";
            form.Font = Body;
            form.BackColor = Background;
            form.ForeColor = Dark;
            form.ClientSize = size;
            form.Icon = AppIcon;
            form.StartPosition = FormStartPosition.CenterParent;
            form.AutoScaleMode = AutoScaleMode.Dpi;
        }

        public static void Tint(Control root)
        {
            foreach (Control child in root.Controls)
            {
                if (child is Label || child is CheckBox || child is RadioButton) child.BackColor = Color.Transparent;
                else if ((child is Panel || child is FlowLayoutPanel || child is TableLayoutPanel) && child.BackColor == SystemColors.Control)
                    child.BackColor = Background;
                Tint(child);
            }
        }

        public static Label Label(string text, float size = 9, bool bold = false) => new Label
        {
            Text = text, AutoSize = true, ForeColor = Dark, BackColor = Color.Transparent,
            Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
            Margin = new Padding(0, 0, 0, 6)
        };

        public static Button Button(string text, bool primary = false)
        {
            var button = new Button
            {
                Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(92, 30), Padding = new Padding(10, 2, 10, 2),
                FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, Font = Body,
                BackColor = primary ? Accent : Surface, ForeColor = primary ? Color.White : Dark,
                Margin = new Padding(0, 0, 6, 6), UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderColor = primary ? Accent : Blue;
            button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(170, 46, 50) : Selection;
            button.FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(110, 18, 22) : Blue;
            return button;
        }

        public static FlowLayoutPanel Toolbar() => new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, WrapContents = false, AutoScroll = true,
            Padding = new Padding(0, 3, 0, 3), BackColor = Background
        };

        public static DataGridView Grid() => new DataGridView
        {
            Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false, AutoGenerateColumns = true, MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, RowHeadersVisible = false,
            BackgroundColor = Surface, BorderStyle = BorderStyle.FixedSingle,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            ColumnHeadersHeight = 32, ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            EnableHeadersVisualStyles = false, GridColor = Color.FromArgb(214, 226, 236),
            ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Blue, ForeColor = Dark, Font = Bold, SelectionBackColor = Blue, SelectionForeColor = Dark
            },
            DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = Surface, ForeColor = Dark, SelectionBackColor = Selection, SelectionForeColor = Dark,
                Padding = new Padding(4, 2, 4, 2), NullValue = "—"
            },
            AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle { BackColor = Stripe },
            RowTemplate = { Height = 27 }
        };

        public static bool Visible(string column) => !(column.Contains("_id") || column == "order_id");

        public static string Caption(string column, TableSpec spec)
        {
            switch (column)
            {
                case "id": return "№";
                case "vin-code": return "VIN";
                case "Orders_idOrders": return "Заказ №";
            }
            if (spec != null && spec.Headers.ContainsKey(column)) return spec.Headers[column];
            return column;
        }

        public static void FormatGrid(DataGridView grid, TableSpec spec)
        {
            foreach (DataGridViewColumn column in grid.Columns)
            {
                string name = column.DataPropertyName;
                column.Visible = Visible(name);
                column.HeaderText = Caption(name, spec);
                column.SortMode = DataGridViewColumnSortMode.Programmatic;
                column.MinimumWidth = 70;
                if (name == "id") { column.FillWeight = 35; column.MinimumWidth = 45; }
                if (name == "vin-code") { column.FillWeight = 155; column.MinimumWidth = 190; }
                if (name == "status") { column.MinimumWidth = 110; column.FillWeight = 85; }
                if (name == "color" || name == "Цвет") { column.MinimumWidth = 85; column.FillWeight = 65; }
                if (name == "Модель") { column.MinimumWidth = 145; column.FillWeight = 115; }
                if (name == "Поставка") { column.MinimumWidth = 145; column.FillWeight = 110; }
                if (name == "Заказ №") { column.MinimumWidth = 75; column.FillWeight = 50; }
                if (name == "full_name" || name == "Клиент") { column.MinimumWidth = 220; column.FillWeight = 170; }
                if (column.ValueType == typeof(decimal))
                {
                    column.DefaultCellStyle.Format = "N2";
                    column.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                    column.MinimumWidth = 120;
                }
                if (column.ValueType == typeof(DateTime))
                {
                    column.DefaultCellStyle.Format = "dd.MM.yyyy";
                    column.MinimumWidth = 110;
                }
            }
        }

        public static void BindLookup(ComboBox combo, DataTable source, object selected = null)
        {
            combo.DisplayMember = "title";
            combo.ValueMember = "id";
            combo.DataSource = source;
            combo.SelectedIndex = -1;
            if (selected != null && selected != DBNull.Value) combo.SelectedValue = selected;
        }

        public static ComboBox Combo() => new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Top,
            IntegralHeight = false, DropDownHeight = 220
        };

        public static NumericUpDown Money() => new NumericUpDown
        {
            DecimalPlaces = 2, Maximum = Catalog.MaxMoney, Minimum = 0,
            ThousandsSeparator = true, Dock = DockStyle.Top, Increment = 1000
        };

        public static string MaskPersonal(string value)
        {
            if (string.IsNullOrEmpty(value)) return value;
            var chars = value.ToCharArray();
            int visible = 0;
            for (int i = chars.Length - 1; i >= 0; i--)
            {
                if (!char.IsDigit(chars[i])) continue;
                visible++;
                if (visible > 2) chars[i] = '*';
            }
            return new string(chars);
        }

        public static byte[] PrepareImage(string path)
        {
            if (new FileInfo(path).Length > 10 * 1024 * 1024)
                throw new InvalidOperationException("Фото больше 10 МБ. Выберите файл меньшего размера.");
            using (var source = Image.FromFile(path))
            {
                double scale = Math.Min(1.0, 800.0 / Math.Max(source.Width, source.Height));
                int width = Math.Max(1, (int)(source.Width * scale)), height = Math.Max(1, (int)(source.Height * scale));
                using (var bitmap = new Bitmap(width, height))
                using (var graphics = Graphics.FromImage(bitmap))
                {
                    graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    graphics.DrawImage(source, 0, 0, width, height);
                    var encoder = ImageCodecInfo.GetImageEncoders().First(c => c.MimeType == "image/jpeg");
                    var parameters = new EncoderParameters(1);
                    parameters.Param[0] = new EncoderParameter(Encoder.Quality, 85L);
                    using (var stream = new MemoryStream())
                    {
                        bitmap.Save(stream, encoder, parameters);
                        return stream.ToArray();
                    }
                }
            }
        }

        public static Image ImageFrom(byte[] bytes)
        {
            using (var stream = new MemoryStream(bytes))
            using (var image = Image.FromStream(stream))
                return new Bitmap(image);
        }

        public static void Error(IWin32Window owner, Exception exception)
        {
            string message;
            var sql = exception as MySqlException;
            if (sql != null)
            {
                switch (sql.Number)
                {
                    case 1045: message = "MySQL отклонил логин или пароль. Проверьте настройки подключения."; break;
                    case 1049: message = "База данных не найдена. Укажите существующую БД или нажмите «Создать таблицы» в окне подключения."; break;
                    case 1062: message = "Запись с таким VIN, паспортом, логином или названием уже существует."; break;
                    case 1451: message = "Запись используется в других таблицах. Сначала измените связанные записи."; break;
                    case 1452: message = "Связанная запись уже удалена. Обновите данные и повторите операцию."; break;
                    case 1205:
                    case 1213: message = "Данные сейчас изменяет другой пользователь. Обновите таблицу и повторите операцию."; break;
                    case 0:
                    case 1042:
                    case 2003: message = "Не удалось подключиться к MySQL. Проверьте сервер, порт, службу MySQL и параметры TLS."; break;
                    default: message = "Ошибка MySQL (код " + sql.Number + "). Проверьте схему БД и права пользователя. Изменения текущей операции не подтверждены."; break;
                }
            }
            else if (exception is InvalidOperationException || exception is ArgumentException)
                message = exception.Message;
            else if (exception is IOException || exception is UnauthorizedAccessException)
                message = "Не удалось прочитать или сохранить файл. Проверьте доступ к папке и не открыт ли файл в другой программе.";
            else message = "Операция не выполнена (" + exception.GetType().Name + "). Проверьте подключение и наличие DLL рядом с программой.";
            MessageBox.Show(owner, message, "AUTOCAR — операция не выполнена", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        public static bool Confirm(IWin32Window owner, string text) => MessageBox.Show(owner, text,
            "Подтверждение", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }
}
