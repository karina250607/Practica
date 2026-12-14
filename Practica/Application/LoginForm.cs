using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Practica
{
    public sealed class LoginForm : Form
    {
        private DealershipService service;
        private AccountService accounts;
        private readonly TextBox login = new TextBox { MaxLength = 45, Width = 300 };
        private readonly TextBox password = new TextBox { MaxLength = 64, Width = 300, UseSystemPasswordChar = true };
        private readonly TextBox code = new TextBox { MaxLength = 5, Width = 300, CharacterCasing = CharacterCasing.Upper };
        private readonly PictureBox image = new PictureBox { Size = new Size(180, 60), BorderStyle = BorderStyle.FixedSingle, SizeMode = PictureBoxSizeMode.StretchImage };
        private readonly FlowLayoutPanel captchaBox = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Visible = false, Margin = new Padding(0, 0, 0, 8) };
        private readonly Label message = Ui.Label("");
        private readonly Button enter = Ui.Button("Войти", true);
        private readonly Button exit = Ui.Button("Выход");
        private readonly Button connection = Ui.Button("Параметры подключения…");
        private readonly Button refresh = Ui.Button("Новый код");
        private readonly System.Windows.Forms.Timer blockTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        private string captchaText, blockReason;
        private int failedAttempts, blockLeft;
        private bool busy;

        public ConnectionSettings Connected { get; private set; }

        public LoginForm(DealershipService service)
        {
            this.service = service;
            accounts = service.Accounts;
            Ui.Style(this, "Вход в систему", new Size(420, 420));
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            MinimumSize = new Size(420, 0);
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            var stack = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Padding = new Padding(24, 18, 24, 16) };
            captchaBox.Controls.Add(Ui.Label("Введите код с картинки"));
            captchaBox.Controls.Add(image);
            captchaBox.Controls.Add(code);
            captchaBox.Controls.Add(refresh);
            stack.Controls.Add(Ui.Label("Вход в AUTOCAR", 14, true));
            stack.Controls.Add(Ui.Label("Логин"));
            stack.Controls.Add(login);
            stack.Controls.Add(Ui.Label("Пароль"));
            stack.Controls.Add(password);
            stack.Controls.Add(captchaBox);
            message.MaximumSize = new Size(330, 0);
            stack.Controls.Add(message);
            var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 8, 0, 0) };
            buttons.Controls.AddRange(new Control[] { enter, exit });
            stack.Controls.Add(buttons);
            stack.Controls.Add(connection);
            Controls.Add(stack);
            AcceptButton = enter; CancelButton = exit;
            enter.Click += async (s, e) => await TryEnter();
            connection.Click += (s, e) => ChangeConnection();
            refresh.Click += (s, e) => NewCode();
            exit.Click += (s, e) => { DialogResult = DialogResult.Cancel; };
            blockTimer.Tick += (s, e) => BlockTick();
            Shown += ShowHint;
            FormClosing += (s, e) => { if (busy) e.Cancel = true; };
            Ui.Tint(this);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                blockTimer.Dispose();
                image.Image?.Dispose();
            }
            base.Dispose(disposing);
        }

        private void ShowHint(object sender, EventArgs e)
        {
            Say("Подключено к базе «" + service.Settings.Database + "» на сервере " + service.Settings.Host + ".");
            login.Focus();
        }

        public async Task<bool> TryEnter()
        {
            if (busy || blockLeft > 0) return false;
            string name = login.Text.Trim(), secret = password.Text;
            if (name.Length == 0 || secret.Length == 0) { Say("Введите логин и пароль.", true); return false; }
            if (captchaBox.Visible)
            {
                string typed = code.Text.Trim();
                if (typed.Length == 0) { Say("Введите код с картинки.", true); return false; }
                if (!string.Equals(typed, captchaText, StringComparison.OrdinalIgnoreCase))
                {
                    try { await Work(() => { accounts.BlockLogin(name, Auth.CaptchaBlockSeconds); return true; }); }
                    catch (Exception ex) { Ui.Error(this, ex); return false; }
                    NewCode();
                    StartBlock("Неверный код с картинки.", Auth.CaptchaBlockSeconds);
                    return false;
                }
            }
            AuthResult result;
            try { result = await Work(() => accounts.Authenticate(name, secret)); }
            catch (Exception ex) { Ui.Error(this, ex); return false; }
            if (result.Status == AuthStatus.Success)
            {
                Session.Start(result.UserId, result.Login, result.RoleId, result.RoleName);
                DialogResult = DialogResult.OK;
                return true;
            }
            password.Clear();
            failedAttempts++;
            ShowCaptcha();
            if (result.Status == AuthStatus.Blocked)
            {
                StartBlock("Вход временно заблокирован.", result.Seconds);
                return false;
            }
            Say(failedAttempts == 1
                ? "Неуспешная авторизация: проверьте логин и пароль. При следующей попытке потребуется код с картинки."
                : "Неуспешная авторизация. Введите логин, пароль и код с картинки.", true);
            password.Focus();
            return false;
        }

        private async Task<T> Work<T>(Func<T> work)
        {
            busy = true;
            SetInputs(false);
            try { return await Task.Run(work); }
            finally
            {
                busy = false;
                SetInputs(blockLeft == 0);
            }
        }

        private void StartBlock(string reason, int seconds)
        {
            blockReason = reason;
            blockLeft = seconds;
            SetInputs(false);
            Say(reason + " Повторите вход через " + blockLeft + " с.", true);
            blockTimer.Start();
        }

        private void BlockTick()
        {
            blockLeft--;
            if (blockLeft > 0)
            {
                Say(blockReason + " Повторите вход через " + blockLeft + " с.", true);
                return;
            }
            blockTimer.Stop();
            SetInputs(true);
            Say("Можно повторить вход.");
            login.Focus();
        }

        private void ShowCaptcha()
        {
            captchaBox.Visible = true;
            NewCode();
        }

        private void NewCode()
        {
            captchaText = Auth.NewCaptcha();
            var previous = image.Image;
            image.Image = Auth.CaptchaImage(captchaText);
            previous?.Dispose();
            code.Clear();
        }

        private void SetInputs(bool enabled)
        {
            login.Enabled = password.Enabled = code.Enabled = refresh.Enabled = enter.Enabled = connection.Enabled = enabled;
        }

        private void Say(string text, bool error = false)
        {
            message.Text = text;
            message.ForeColor = error ? Ui.Accent : Ui.Muted;
        }

        private void ChangeConnection()
        {
            using (var dialog = new ConnectionForm(service.Settings))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                service = new DealershipService(dialog.Result);
                accounts = service.Accounts;
                Connected = dialog.Result;
                Say("Подключено к базе «" + dialog.Result.Database + "» на сервере " + dialog.Result.Host + ".");
            }
        }
    }
}
