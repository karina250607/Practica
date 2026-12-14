using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Practica
{
    public sealed class ConnectionForm : Form
    {
        private readonly TextBox host = new TextBox(), database = new TextBox(), user = new TextBox(), password = new TextBox();
        private readonly NumericUpDown port = new NumericUpDown { Minimum = 1, Maximum = 65535 };
        private readonly Label status = Ui.Label("Введите параметры MySQL. Данные подключения не являются учетной записью сотрудника.");
        private readonly TableLayoutPanel layout = new TableLayoutPanel();
        private bool busy;
        public ConnectionSettings Result { get; private set; }

        public ConnectionForm(ConnectionSettings settings, string warning = null)
        {
            Ui.Style(this, "Подключение к MySQL", new Size(680, 454));
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            layout.Dock = DockStyle.Fill;
            layout.Padding = new Padding(18);
            layout.ColumnCount = 2;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 135));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            Controls.Add(layout);
            AddWide(Ui.Label("Подключение к MySQL", 14, true), 38);
            AddField("Сервер", host);
            AddField("Порт", port);
            AddField("База данных", database);
            AddField("Пользователь", user);
            var passwordPanel = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = Padding.Empty };
            passwordPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            passwordPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 105));
            password.UseSystemPasswordChar = true;
            password.Dock = DockStyle.Fill;
            var show = new CheckBox { Text = "Показать", AutoSize = true, Margin = new Padding(12, 2, 0, 0) };
            show.CheckedChanged += (s, e) => password.UseSystemPasswordChar = !show.Checked;
            passwordPanel.Controls.Add(password, 0, 0);
            passwordPanel.Controls.Add(show, 1, 0);
            AddField("Пароль", passwordPanel);
            status.ForeColor = Ui.Muted;
            status.AutoSize = false;
            status.Dock = DockStyle.Fill;
            AddWide(status, 52);
            var actions = Ui.Toolbar();
            var test = Ui.Button("Проверить сервер");
            var create = Ui.Button("Создать таблицы");
            var connect = Ui.Button("Подключиться", true);
            var cancel = Ui.Button("Отмена");
            cancel.DialogResult = DialogResult.Cancel;
            actions.Controls.AddRange(new Control[] { test, create, connect, cancel });
            AddWide(actions, 44);
            AcceptButton = connect;
            CancelButton = cancel;
            host.Text = settings.Host;
            port.Value = settings.Port;
            database.Text = settings.Database;
            user.Text = settings.User;
            password.Text = settings.Password;
            if (warning != null) status.Text = warning;
            test.Click += async (s, e) => await Run(async () => {
                var candidate = ReadSettings();
                string version = await Task.Run(() => { using (var c = new Database(candidate).Open(false)) return c.ServerVersion; });
                status.Text = "Сервер MySQL " + version + " доступен. Кнопка «Подключиться» также проверит таблицы выбранной БД.";
            });
            create.Click += async (s, e) => {
                if (!Ui.Confirm(this, "Создать БД (если ее нет) и недостающие таблицы по EER?\n\nСуществующие записи не удаляются. Структура существующих таблиц не изменяется. При несовместимости будет показана ошибка.")) return;
                await Run(async () => {
                    var candidate = ReadSettings();
                    await Task.Run(() => new Database(candidate).Initialize());
                    status.Text = "Таблицы готовы. Нажмите «Подключиться». Справочники заполняются в программе.";
                });
            };
            connect.Click += async (s, e) => await Run(async () => {
                var candidate = ReadSettings();
                await Task.Run(() => { new Database(candidate).CheckSchema(); candidate.Save(); });
                Result = candidate;
                DialogResult = DialogResult.OK;
            });
            FormClosing += (s, e) => { if (busy && DialogResult != DialogResult.OK) e.Cancel = true; };
            Ui.Tint(this);
        }

        private void AddWide(Control control, int height)
        {
            int row = layout.RowCount++;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            layout.Controls.Add(control, 0, row);
            layout.SetColumnSpan(control, 2);
        }

        private void AddField(string caption, Control control)
        {
            int row = layout.RowCount++;
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            layout.Controls.Add(Ui.Label(caption), 0, row);
            control.Dock = DockStyle.Top;
            layout.Controls.Add(control, 1, row);
        }

        private ConnectionSettings ReadSettings()
        {
            var result = new ConnectionSettings {
                Host = host.Text.Trim(), Port = (uint)port.Value, Database = database.Text.Trim(),
                User = user.Text.Trim(), Password = password.Text
            };
            result.Validate();
            return result;
        }

        private async Task Run(Func<Task> action)
        {
            if (busy) return;
            busy = true;
            layout.Enabled = false;
            UseWaitCursor = true;
            try { await action(); }
            catch (Exception ex) { Ui.Error(this, ex); }
            finally { busy = false; layout.Enabled = true; UseWaitCursor = false; }
        }
    }
}
