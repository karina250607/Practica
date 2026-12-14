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
    public sealed class RecordForm : Form
    {
        private readonly DealershipService service;
        private readonly TableSpec spec;
        private readonly DataRow original;
        private readonly Dictionary<string, Control> editors = new Dictionary<string, Control>();
        private readonly TableLayoutPanel layout = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Padding = new Padding(18) };
        private readonly Button save = Ui.Button("Сохранить", true);
        private readonly Button cancel = Ui.Button("Отмена");
        private readonly PictureBox photo = new PictureBox { Size = new Size(240, 170), SizeMode = PictureBoxSizeMode.Zoom, BorderStyle = BorderStyle.FixedSingle, BackColor = Ui.Surface };
        private readonly Button choosePhoto = Ui.Button("Выбрать фото…");
        private readonly Button removePhoto = Ui.Button("Убрать фото");
        private readonly Label note = Ui.Label("Все поля обязательны. Если список пуст, сначала заполните соответствующий справочник.");
        private readonly TextBox passwordBox = new TextBox { MaxLength = 64, Width = 300, UseSystemPasswordChar = true };
        private byte[] photoBytes;
        private bool photoChanged, busy;

        public RecordForm(DealershipService service, TableSpec spec, DataRow original = null)
        {
            this.service = service;
            this.spec = spec;
            this.original = original;
            Ui.Style(this, (original == null ? "Добавить — " : "Изменить — ") + spec.Caption, new Size(600, 300));
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false; MinimizeBox = false;
            AutoSize = true; AutoSizeMode = AutoSizeMode.GrowAndShrink;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 300));
            Controls.Add(layout);
            AddWide(Ui.Label((original == null ? "Новая запись" : "Запись №" + original["id"]) + " • " + spec.Caption, 12, true));
            foreach (var field in spec.Fields)
            {
                Control editor = Editor(field);
                editors[field.Column] = editor;
                if (original != null && field.Kind != FieldKind.Lookup) Fill(editor, original[field.Column]);
                AddRow(field.Caption, editor);
            }
            if (spec == Catalog.Cars) BuildPhotoRow();
            if (spec == Catalog.Employees)
            {
                AddRow("Пароль доступа", passwordBox);
                if (original != null) AddWide(Ui.Label("Оставьте пароль пустым, чтобы не менять его."));
            }
            note.MaximumSize = new Size(480, 0);
            AddWide(note);
            var buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 8, 0, 0) };
            buttons.Controls.AddRange(new Control[] { save, cancel });
            AddWide(buttons);
            cancel.DialogResult = DialogResult.Cancel;
            AcceptButton = save; CancelButton = cancel;
            save.Enabled = false;
            Shown += async (s, e) => await LoadLookups();
            save.Click += async (s, e) => await SaveRecord();
            choosePhoto.Click += (s, e) => ChoosePhoto();
            removePhoto.Click += (s, e) => { photoBytes = new byte[0]; photoChanged = true; photo.Image = null; };
            FormClosing += (s, e) => { if (busy) e.Cancel = true; };
            Ui.Tint(this);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) photo.Image?.Dispose();
            base.Dispose(disposing);
        }

        private Control Editor(FieldSpec field)
        {
            if (field.Kind == FieldKind.Money) return Ui.Money();
            if (field.Kind == FieldKind.Lookup || field.Kind == FieldKind.Choice)
            {
                var combo = Ui.Combo();
                if (field.Kind == FieldKind.Choice)
                {
                    combo.Items.AddRange(field.Choices);
                    combo.SelectedIndex = 0;
                }
                return combo;
            }
            var box = new TextBox { MaxLength = 45, Dock = DockStyle.Fill };
            Input.Attach(box, field.Column);
            return box;
        }

        private static void Fill(Control editor, object value)
        {
            if (editor is NumericUpDown) ((NumericUpDown)editor).Value = Convert.ToDecimal(value);
            else if (editor is ComboBox) ((ComboBox)editor).SelectedItem = Convert.ToString(value);
            else editor.Text = Convert.ToString(value);
        }

        private void BuildPhotoRow()
        {
            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, Padding = new Padding(6, 0, 0, 0) };
            buttons.Controls.Add(choosePhoto);
            buttons.Controls.Add(removePhoto);
            var panel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
            panel.Controls.Add(photo);
            panel.Controls.Add(buttons);
            AddWide(Ui.Label("Фото автомобиля"));
            AddWide(panel);
        }

        private void AddRow(string caption, Control control)
        {
            int row = layout.RowCount++;
            layout.Controls.Add(Ui.Label(caption), 0, row);
            layout.Controls.Add(control, 1, row);
        }

        private void AddWide(Control control)
        {
            int row = layout.RowCount++;
            layout.Controls.Add(control, 0, row);
            layout.SetColumnSpan(control, 2);
        }

        private void SetBusy(bool on)
        {
            busy = on;
            layout.Enabled = !on;
            UseWaitCursor = on;
        }

        private async Task LoadLookups()
        {
            SetBusy(true);
            try
            {
                var data = await Task.Run(() => new
                {
                    Lookups = spec.Fields.Where(f => f.Kind == FieldKind.Lookup)
                        .Select(f => new { f.Column, Table = service.Db.Query(f.LookupSql) }).ToList(),
                    Photo = original != null && spec == Catalog.Cars ? service.CarPhoto(Convert.ToInt32(original["id"])) : null
                });
                foreach (var lookup in data.Lookups)
                    Ui.BindLookup((ComboBox)editors[lookup.Column], lookup.Table, original?[lookup.Column]);
                if (data.Photo != null) photo.Image = Ui.ImageFrom(data.Photo);
                save.Enabled = true;
            }
            catch (Exception ex) { Ui.Error(this, ex); }
            finally { SetBusy(false); }
        }

        private void ChoosePhoto()
        {
            using (var dialog = new OpenFileDialog { Filter = "Фото (*.jpg;*.jpeg;*.png)|*.jpg;*.jpeg;*.png", Title = "Фото автомобиля" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    byte[] bytes = Ui.PrepareImage(dialog.FileName);
                    photo.Image = Ui.ImageFrom(bytes);
                    photoBytes = bytes;
                    photoChanged = true;
                }
                catch (InvalidOperationException ex) { MessageBox.Show(this, ex.Message, "AUTOCAR"); }
                catch (Exception ex) when (ex is OutOfMemoryException || ex is IOException || ex is ArgumentException)
                {
                    MessageBox.Show(this, "Не удалось открыть изображение. Выберите файл JPG или PNG.", "AUTOCAR", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private async Task SaveRecord()
        {
            if (busy) return;
            if (spec == Catalog.Employees && original == null && passwordBox.Text.Trim().Length == 0)
            {
                MessageBox.Show(this, "Укажите пароль доступа — без него сотрудник не сможет войти в программу.",
                    "AUTOCAR", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            var values = new Dictionary<string, object>();
            foreach (var field in spec.Fields)
            {
                var editor = editors[field.Column];
                if (field.Kind == FieldKind.Lookup) values[field.Column] = ((ComboBox)editor).SelectedValue;
                else if (editor is NumericUpDown) values[field.Column] = ((NumericUpDown)editor).Value;
                else values[field.Column] = editor.Text;
            }
            int? id = original == null ? (int?)null : Convert.ToInt32(original["id"]);
            byte[] photoToSave = spec == Catalog.Cars && photoChanged ? (photoBytes ?? new byte[0]) : null;
            string password = spec == Catalog.Employees ? passwordBox.Text.Trim() : null;
            SetBusy(true);
            try
            {
                await Task.Run(() => service.Save(spec, id, values, photoToSave, password));
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex) { Ui.Error(this, ex); }
            finally { SetBusy(false); }
        }
    }
}
