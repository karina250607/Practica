using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace Practica
{
    public static class Export
    {
        public static string CsvCell(object value)
        {
            string text = value is DateTime ? ((DateTime)value).ToString("dd.MM.yyyy") : Convert.ToString(value);
            if (value is string && text.Length > 0 && "=+-@\t\r\n".Contains(text.TrimStart().FirstOrDefault())) text = "'" + text;
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        }

        public static void Csv(IWin32Window owner, DataTable table, TableSpec spec, string name, bool mask)
        {
            using (var dialog = new SaveFileDialog { Filter = "CSV (для Excel)|*.csv", FileName = name + ".csv", AddExtension = true, DefaultExt = "csv" })
            {
                if (dialog.ShowDialog(owner) != DialogResult.OK) return;
                WriteCsv(dialog.FileName, table, spec, mask);
                MessageBox.Show(owner, "Файл CSV сохранен. Его можно открыть в Excel или загрузить через «Импорт CSV».", "AUTOCAR", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        public static void WriteCsv(string path, DataTable table, TableSpec spec, bool mask)
        {
            var columns = Columns(table);
            using (var writer = new StreamWriter(path, false, new UTF8Encoding(true)))
            {
                writer.WriteLine(string.Join(";", columns.Select(c => CsvCell(Ui.Caption(c.ColumnName, spec)))));
                foreach (DataRow row in table.Rows)
                    writer.WriteLine(string.Join(";", columns.Select(c => CsvCell(Text(row[c], c.ColumnName, mask, true)))));
            }
        }

        public static void Excel(IWin32Window owner, DataTable table, TableSpec spec, string name, bool mask, params string[] sumColumns)
        {
            using (var dialog = new SaveFileDialog { Filter = "Книга Excel 2010 и новее (*.xlsx)|*.xlsx", FileName = name + ".xlsx", AddExtension = true, DefaultExt = "xlsx" })
            {
                if (dialog.ShowDialog(owner) != DialogResult.OK) return;
                WriteExcel(dialog.FileName, name, table, spec, mask, sumColumns);
                MessageBox.Show(owner, "Файл Excel сохранен (формат .xlsx, Excel 2010 и новее).", "AUTOCAR", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        public static void WriteExcel(string path, string sheetName, DataTable table, TableSpec spec, bool mask, params string[] sumColumns)
        {
            var columns = Columns(table);
            var rows = new List<XlsxCell[]>();
            rows.Add(columns.Select(c => new XlsxCell(Ui.Caption(c.ColumnName, spec), OfficeFiles.StyleHeader)).ToArray());
            foreach (DataRow row in table.Rows)
                rows.Add(columns.Select(c => ExcelCell(row[c], c.ColumnName, mask)).ToArray());
            if (sumColumns.Length > 0 && table.Rows.Count > 0)
            {
                var total = new XlsxCell[columns.Count];
                for (int i = 0; i < columns.Count; i++)
                {
                    string column = columns[i].ColumnName;
                    if (i == 0) total[i] = new XlsxCell("Итого", OfficeFiles.StyleTotalText);
                    else if (sumColumns.Contains(column)) total[i] = new XlsxCell(SumOf(table, column), OfficeFiles.StyleTotal);
                    else total[i] = new XlsxCell(null, OfficeFiles.StyleTotalText);
                }
                rows.Add(total);
            }
            var widths = columns.Select(c => Width(c, table, Ui.Caption(c.ColumnName, spec))).ToList();
            OfficeFiles.SaveExcel(path, sheetName, rows, widths);
        }

        public static void Word(IWin32Window owner, DataTable table, TableSpec spec, string title, bool mask, IList<string> subtitle, params string[] sumColumns)
        {
            using (var dialog = new SaveFileDialog { Filter = "Документ Word 2010 и новее (*.docx)|*.docx", FileName = title + ".docx", AddExtension = true, DefaultExt = "docx" })
            {
                if (dialog.ShowDialog(owner) != DialogResult.OK) return;
                WriteWord(dialog.FileName, title, subtitle, table, spec, mask, sumColumns);
                MessageBox.Show(owner, "Документ Word сохранен (формат .docx, Word 2010 и новее).", "AUTOCAR", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        public static void WriteWord(string path, string title, IList<string> subtitle, DataTable table, TableSpec spec, bool mask, params string[] sumColumns)
        {
            var columns = Columns(table);
            var blocks = new List<WordBlock> { new WordBlock { Text = title, Bold = true, Size = 32, Center = true } };
            foreach (string line in subtitle) blocks.Add(new WordBlock { Text = line, Muted = true });
            var grid = new List<string[]> { columns.Select(c => Ui.Caption(c.ColumnName, spec)).ToArray() };
            foreach (DataRow row in table.Rows)
                grid.Add(columns.Select(c => Text(row[c], c.ColumnName, mask, false)).ToArray());
            if (sumColumns.Length > 0 && table.Rows.Count > 0)
                grid.Add(columns.Select((c, i) => i == 0 ? "Итого" : sumColumns.Contains(c.ColumnName) ? SumOf(table, c.ColumnName).ToString("N2") : "").ToArray());
            blocks.Add(new WordBlock { Table = grid.ToArray() });
            blocks.Add(new WordBlock { Text = "Записей: " + table.Rows.Count + ". Сформировано программой AUTOCAR " + DateTime.Now.ToString("dd.MM.yyyy HH:mm") + ".", Muted = true, Size = 18 });
            OfficeFiles.SaveWord(path, columns.Count > 5, blocks);
        }

        public static void WordText(IWin32Window owner, string text, string name)
        {
            using (var dialog = new SaveFileDialog { Filter = "Документ Word 2010 и новее (*.docx)|*.docx", FileName = name + ".docx", AddExtension = true, DefaultExt = "docx" })
            {
                if (dialog.ShowDialog(owner) != DialogResult.OK) return;
                WriteWordText(dialog.FileName, text);
                MessageBox.Show(owner, "Документ Word сохранен (формат .docx, Word 2010 и новее).", "AUTOCAR", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        public static void WriteWordText(string path, string text)
        {
            var blocks = new List<WordBlock>();
            var lines = text.Replace("\r", "").Split('\n');
            for (int i = 0; i < lines.Length; i++)
                blocks.Add(new WordBlock { Text = lines[i], Bold = i == 0, Size = i == 0 ? 28 : 22 });
            OfficeFiles.SaveWord(path, false, blocks);
        }

        public static void Document(IWin32Window owner, string text, string name)
        {
            using (var form = new Form())
            {
                Ui.Style(form, name, new Size(820, 680));
                form.MinimumSize = new Size(650, 500);
                var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, Padding = new Padding(18) };
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
                var view = new TextBox
                {
                    Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill,
                    Text = text.Replace("\n", Environment.NewLine), BackColor = Ui.Surface, Font = Ui.Body
                };
                var buttons = Ui.Toolbar();
                var print = Ui.Button("Печать / просмотр", true);
                var close = Ui.Button("Закрыть");
                close.Click += (s, e) => form.Close();
                print.Click += (s, e) => { try { Print(form, text, name); } catch (Exception ex) { Ui.Error(form, ex); } };
                buttons.Controls.AddRange(new Control[] { print, close });
                layout.Controls.Add(view, 0, 0);
                layout.Controls.Add(buttons, 0, 1);
                form.Controls.Add(layout);
                Ui.Tint(form);
                form.ShowDialog(owner);
            }
        }

        private static void Print(IWin32Window owner, string text, string name)
        {
            using (var document = new PrintDocument { DocumentName = name })
            using (var font = new Font("Segoe UI", 11))
            using (var preview = new PrintPreviewDialog { Document = document, Width = 1000, Height = 780 })
            {
                int offset = 0;
                document.DefaultPageSettings.Margins = new Margins(55, 55, 55, 55);
                document.BeginPrint += (s, e) => offset = 0;
                document.PrintPage += (s, e) =>
                {
                    string remainder = text.Substring(offset);
                    int chars, lines;
                    e.Graphics.MeasureString(remainder, font, e.MarginBounds.Size, StringFormat.GenericDefault, out chars, out lines);
                    if (chars == 0) throw new InvalidOperationException("Недостаточно места на странице. Измените параметры принтера.");
                    e.Graphics.DrawString(remainder.Substring(0, chars), font, Brushes.Black, e.MarginBounds);
                    offset += chars;
                    e.HasMorePages = offset < text.Length;
                };
                preview.ShowDialog(owner);
            }
        }

        private static List<DataColumn> Columns(DataTable table) =>
            table.Columns.Cast<DataColumn>().Where(c => Ui.Visible(c.ColumnName)).ToList();

        private static bool IsPersonal(string column) => column == "passport" || column == "phone";

        public static string Text(object value, string column, bool mask, bool plain)
        {
            if (value == null || value == DBNull.Value) return "";
            if (value is DateTime) return ((DateTime)value).ToString("dd.MM.yyyy");
            if (value is decimal) return plain ? ((decimal)value).ToString("0.00") : ((decimal)value).ToString("N2");
            string text = Convert.ToString(value);
            return mask && IsPersonal(column) ? Ui.MaskPersonal(text) : text;
        }

        private static XlsxCell ExcelCell(object value, string column, bool mask)
        {
            if (value == null || value == DBNull.Value) return new XlsxCell(null, OfficeFiles.StyleText);
            if (value is DateTime) return new XlsxCell(((DateTime)value).Date, OfficeFiles.StyleDate);
            if (value is decimal) return new XlsxCell(value, OfficeFiles.StyleMoney);
            if (column == "status")
            {
                string status = Convert.ToString(value);
                int style = status == Catalog.Available ? OfficeFiles.StyleGood
                    : status == Catalog.Reserved ? OfficeFiles.StyleWarn
                    : status == Catalog.Sold ? OfficeFiles.StyleBad : OfficeFiles.StyleText;
                return new XlsxCell(status, style);
            }
            if (value is int || value is long) return new XlsxCell(value, OfficeFiles.StyleText);
            return new XlsxCell(mask && IsPersonal(column) ? Ui.MaskPersonal(Convert.ToString(value)) : Convert.ToString(value), OfficeFiles.StyleText);
        }

        private static decimal SumOf(DataTable table, string column) =>
            table.Rows.Cast<DataRow>().Sum(r => r[column] is decimal ? (decimal)r[column] : 0m);

        private static int Width(DataColumn column, DataTable table, string caption)
        {
            int longest = caption.Length;
            foreach (DataRow row in table.Rows.Cast<DataRow>().Take(60))
                longest = Math.Max(longest, Text(row[column], column.ColumnName, false, true).Length);
            return Math.Min(46, Math.Max(10, longest + 3));
        }
    }
}
