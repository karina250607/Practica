using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Security.Cryptography;

namespace Practica
{
    public static class Auth
    {
        public const int CaptchaBlockSeconds = 10;
        private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        private const int CaptchaLength = 5;
        private const int Iterations = 100000;
        private static readonly Random Drawer = new Random();

        public static string NewCaptcha()
        {
            var bytes = new byte[CaptchaLength];
            using (var rng = new RNGCryptoServiceProvider()) rng.GetBytes(bytes);
            return new string(bytes.Select(b => Alphabet[b % Alphabet.Length]).ToArray());
        }

        public static Bitmap CaptchaImage(string text)
        {
            var bitmap = new Bitmap(180, 60);
            for (int i = 0; i < 90; i++)
                bitmap.SetPixel(Drawer.Next(180), Drawer.Next(60), Color.FromArgb(Drawer.Next(90, 180), 90, 90));
            using (var g = Graphics.FromImage(bitmap))
            {
                g.Clear(Color.FromArgb(245, 248, 250));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                for (int i = 0; i < 6; i++)
                using (var pen = new Pen(Color.FromArgb(Drawer.Next(150, 210), Drawer.Next(150, 210), Drawer.Next(150, 210)), 2))
                    g.DrawLine(pen, Drawer.Next(180), Drawer.Next(60), Drawer.Next(180), Drawer.Next(60));
                float x = 14;
                foreach (char symbol in text)
                {
                    using (var font = new Font("Segoe UI", Drawer.Next(20, 27), FontStyle.Bold))
                    using (var brush = new SolidBrush(Color.FromArgb(Drawer.Next(20, 90), Drawer.Next(20, 90), Drawer.Next(20, 90))))
                    {
                        var state = g.Save();
                        g.TranslateTransform(x, 30);
                        g.RotateTransform(Drawer.Next(-20, 21));
                        g.DrawString(symbol.ToString(), font, brush, -10, -20);
                        g.Restore(state);
                    }
                    x += 31;
                }
            }
            return bitmap;
        }

        public static string HashPassword(string password)
        {
            var salt = new byte[16];
            using (var rng = new RNGCryptoServiceProvider()) rng.GetBytes(salt);
            byte[] hash;
            using (var kdf = new Rfc2898DeriveBytes(password ?? "", salt, Iterations)) hash = kdf.GetBytes(32);
            return "PBKDF2$" + Iterations + "$" + Convert.ToBase64String(salt) + "$" + Convert.ToBase64String(hash);
        }

        public static bool VerifyPassword(string password, string stored)
        {
            var parts = (stored ?? "").Split('$');
            int iterations;
            if (parts.Length != 4 || parts[0] != "PBKDF2" || !int.TryParse(parts[1], out iterations)) return false;
            byte[] salt = Convert.FromBase64String(parts[2]);
            byte[] expected = Convert.FromBase64String(parts[3]);
            byte[] actual;
            using (var kdf = new Rfc2898DeriveBytes(password ?? "", salt, iterations)) actual = kdf.GetBytes(expected.Length);
            int difference = 0;
            for (int i = 0; i < expected.Length; i++) difference |= expected[i] ^ actual[i];
            return difference == 0;
        }

        public static string PasswordProblem(string password, string login)
        {
            if (string.IsNullOrEmpty(password) || password.Length < 8 || password.Length > 64)
                return "Пароль: от 8 до 64 символов.";
            if (!password.Any(char.IsLetter) || !password.Any(char.IsDigit))
                return "Пароль должен содержать буквы и цифры.";
            if (password.IndexOf(login ?? "", StringComparison.OrdinalIgnoreCase) >= 0)
                return "Пароль не должен содержать логин.";
            return null;
        }
    }
}
