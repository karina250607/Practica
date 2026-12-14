using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace Practica
{
    public static class Input
    {
        private const string VinChars = "ABCDEFGHJKLMNPRSTUVWXYZ0123456789";
        private static readonly CultureInfo Russian = new CultureInfo("ru-RU");

        public static bool IsRussianLetter(char c) => (c >= 'А' && c <= 'я') || c == 'Ё' || c == 'ё';

        public static string FioText(string text)
        {
            var result = new StringBuilder();
            bool wordStart = true;
            foreach (char c in text ?? "")
            {
                if (c == ' ' || c == '-')
                {
                    if (result.Length == 0) continue;
                    result.Append(c);
                    wordStart = true;
                    continue;
                }
                if (!IsRussianLetter(c)) continue;
                result.Append(wordStart ? char.ToUpper(c, Russian) : c);
                wordStart = false;
            }
            return result.ToString();
        }

        public static string PassportText(string text)
        {
            string digits = new string((text ?? "").Where(char.IsDigit).Take(10).ToArray());
            return digits.Length > 4 ? digits.Substring(0, 4) + " " + digits.Substring(4) : digits;
        }

        public static void Attach(TextBox box, string column)
        {
            switch (column)
            {
                case "full_name":
                    box.KeyPress += (s, e) =>
                    {
                        if (!char.IsControl(e.KeyChar) && !(IsRussianLetter(e.KeyChar) || e.KeyChar == '-' || e.KeyChar == ' ')) e.Handled = true;
                    };
                    box.TextChanged += (s, e) => Replace(box, FioText(box.Text));
                    break;
                case "passport":
                    box.KeyPress += (s, e) =>
                    {
                        if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true;
                    };
                    box.TextChanged += (s, e) => Replace(box, PassportText(box.Text));
                    break;
                case "phone":
                    box.KeyPress += (s, e) =>
                    {
                        if (!char.IsControl(e.KeyChar) && !(char.IsDigit(e.KeyChar) || "+()- ".Contains(e.KeyChar))) e.Handled = true;
                    };
                    break;
                case "vin-code":
                    box.CharacterCasing = CharacterCasing.Upper;
                    box.KeyPress += (s, e) =>
                    {
                        if (!char.IsControl(e.KeyChar) && !VinChars.Contains(char.ToUpperInvariant(e.KeyChar))) e.Handled = true;
                    };
                    box.TextChanged += (s, e) => box.BackColor = box.Text.Length == 0 || box.Text.Length == 17 ? Ui.Surface : Ui.Bad;
                    break;
                case "color":
                    box.KeyPress += (s, e) =>
                    {
                        if (!char.IsControl(e.KeyChar) && !(char.IsLetter(e.KeyChar) || e.KeyChar == '-' || e.KeyChar == ' ')) e.Handled = true;
                    };
                    break;
            }
        }

        private static void Replace(TextBox box, string clean)
        {
            if (box.Text == clean) return;
            int caret = box.SelectionStart;
            bool atEnd = caret >= box.Text.Length;
            box.Text = clean;
            box.SelectionStart = atEnd ? clean.Length : Math.Min(caret, clean.Length);
        }
    }
}
