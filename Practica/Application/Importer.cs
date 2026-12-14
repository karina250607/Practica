using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MySql.Data.MySqlClient;

namespace Practica
{
    public sealed class ImportResult
    {
        public int Added { get; set; }
        public List<string> Errors { get; } = new List<string>();
    }

    public static class Importer
    {
        private static readonly CultureInfo Russian = new CultureInfo("ru-RU");

        public static bool Supports(TableSpec spec) =>
            spec == Catalog.Cars || spec == Catalog.Clients || spec == Catalog.Suppliers || spec == Catalog.Models || spec == Catalog.Deliveries;

        public static ImportResult Import(DealershipService service, TableSpec spec, string path)
        {
            if (!Supports(spec)) throw new InvalidOperationException("Импорт для этого раздела не поддерживается.");
            var rows = ParseFile(path).Where(r => r.Any(c => c.Trim().Length > 0)).ToList();
            if (rows.Count < 2) throw new InvalidOperationException("В файле нет строк с данными. Первая строка должна содержать названия колонок.");
            var header = rows[0].Select(Normalize).ToArray();
            var fields = spec.Fields;
            var columnOf = new int[fields.Length];
            for (int i = 0; i < fields.Length; i++)
            {
                columnOf[i] = Array.IndexOf(header, Normalize(fields[i].Caption));
                if (columnOf[i] < 0) throw new InvalidOperationException("В файле нет колонки «" + fields[i].Caption + "».");
            }
            var lookups = new Dictionary<string, Dictionary<string, int>>();
            foreach (var field in fields.Where(f => f.Kind == FieldKind.Lookup))
                lookups[field.Column] = LookupMap(service, field);

            var result = new ImportResult();
            for (int r = 1; r < rows.Count; r++)
            {
                var values = new Dictionary<string, object>();
                string error = null;
                for (int i = 0; i < fields.Length && error == null; i++)
                {
                    var field = fields[i];
                    string text = Clean(columnOf[i] < rows[r].Count ? rows[r][columnOf[i]] : "");
                    if (field.Kind == FieldKind.Lookup)
                    {
                        int id;
                        if (!lookups[field.Column].TryGetValue(text, out id)) error = "не найдено значение «" + text + "» в колонке «" + field.Caption + "»";
                        else values[field.Column] = id;
                    }
                    else if (field.Kind == FieldKind.Money)
                    {
                        decimal amount;
                        if (!ParseMoney(text, out amount)) error = "«" + field.Caption + "»: неверное число «" + text + "»";
                        else values[field.Column] = amount;
                    }
                    else values[field.Column] = text;
                }
                if (error != null) { result.Errors.Add("Строка " + (r + 1) + ": " + error); continue; }
                try
                {
                    service.Save(spec, null, values);
                    result.Added++;
                }
                catch (InvalidOperationException ex) { result.Errors.Add("Строка " + (r + 1) + ": " + ex.Message); }
                catch (MySqlException ex)
                {
                    result.Errors.Add("Строка " + (r + 1) + ": " + (ex.Number == 1062 ? "такая запись уже есть" : "ошибка базы данных (код " + ex.Number + ")"));
                }
            }
            return result;
        }

        public static List<List<string>> ParseFile(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            string text;
            try { text = new UTF8Encoding(false, true).GetString(bytes); }
            catch (DecoderFallbackException) { text = Encoding.GetEncoding(1251).GetString(bytes); }
            if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);
            string firstLine = text.Split('\n').FirstOrDefault() ?? "";
            char delimiter = firstLine.Count(c => c == ';') >= firstLine.Count(c => c == ',') ? ';' : ',';
            return ParseCsv(text, delimiter);
        }

        public static List<List<string>> ParseCsv(string text, char delimiter)
        {
            var rows = new List<List<string>>();
            var row = new List<string>();
            var cell = new StringBuilder();
            bool quoted = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (quoted)
                {
                    if (c == '"')
                    {
                        if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                        else quoted = false;
                    }
                    else cell.Append(c);
                }
                else if (c == '"') quoted = true;
                else if (c == delimiter) { row.Add(cell.ToString()); cell.Clear(); }
                else if (c == '\r' || c == '\n')
                {
                    if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                    row.Add(cell.ToString());
                    cell.Clear();
                    rows.Add(row);
                    row = new List<string>();
                }
                else cell.Append(c);
            }
            if (cell.Length > 0 || row.Count > 0)
            {
                row.Add(cell.ToString());
                rows.Add(row);
            }
            return rows;
        }

        private static string Normalize(string text) =>
            new string(Regex.Replace(text ?? "", @"\(.*?\)", "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

        private static string Clean(string text)
        {
            string value = (text ?? "").Trim();
            if (value.Length > 1 && value[0] == '\'' && "=+-@".IndexOf(value[1]) >= 0) value = value.Substring(1);
            return value;
        }

        private static bool ParseMoney(string text, out decimal amount)
        {
            string value = text.Replace("₽", "").Replace("\u00A0", "").Replace(" ", "").Trim();
            if (value.Contains(',')) return decimal.TryParse(value, NumberStyles.Number, Russian, out amount);
            return decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out amount);
        }

        private static Dictionary<string, int> LookupMap(DealershipService service, FieldSpec field)
        {
            var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (DataRow row in service.Db.Query(field.LookupSql).Rows)
            {
                string title = Convert.ToString(row["title"]);
                if (!map.ContainsKey(title)) map[title] = Convert.ToInt32(row["id"]);
            }
            return map;
        }
    }
}
