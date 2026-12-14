using System;
using System.Data;
using System.Linq;
using System.Text.RegularExpressions;
using MySql.Data.MySqlClient;

namespace Practica
{
    public enum AuthStatus { Success, Invalid, Blocked }

    public sealed class AuthResult
    {
        public AuthStatus Status { get; set; }
        public int Seconds { get; set; }
        public int UserId { get; set; }
        public string Login { get; set; }
        public int RoleId { get; set; }
        public string RoleName { get; set; }
    }

    public sealed class AccountService
    {
        private readonly Database db;

        public AccountService(Database db) { this.db = db; }

        public DataTable Roles() => db.Query(Catalog.RoleLookup);

        public const string DefaultAdminLogin = "admin";
        public const string DefaultAdminPost = "Директор";
        public const string DefaultAdminPassword = "Autocar2026";

        public bool EnsureDefaultAdministrator()
        {
            using (var connection = db.Open())
            using (var transaction = connection.BeginTransaction())
            {
                var existing = Database.Query(connection, "SELECT COUNT(*) accounts FROM UserAccounts", null, transaction);
                if (Convert.ToInt32(existing.Rows[0]["accounts"]) > 0) return false;
                var role = Database.Query(connection, "SELECT idRole FROM Role WHERE role_name=@role",
                    DealershipService.Args("role", Access.Admin), transaction);
                if (role.Rows.Count == 0)
                    throw new InvalidOperationException("В справочнике ролей нет роли «" + Access.Admin + "». Нажмите «Создать таблицы» в окне подключения.");
                int roleId = Convert.ToInt32(role.Rows[0]["idRole"]);
                int employeeId;
                using (var command = Database.Command(connection,
                    "INSERT INTO Employees (login, post, Role_idRole) VALUES (@login, @post, @role)",
                    DealershipService.Args("login", DefaultAdminLogin, "post", DefaultAdminPost, "role", roleId), transaction))
                {
                    command.ExecuteNonQuery();
                    employeeId = checked((int)command.LastInsertedId);
                }
                using (var command = Database.Command(connection,
                    "INSERT INTO UserAccounts (Employees_idEmployee, password_hash) VALUES (@id, @hash)",
                    DealershipService.Args("id", employeeId, "hash", Auth.HashPassword(DefaultAdminPassword)), transaction))
                    command.ExecuteNonQuery();
                transaction.Commit();
                return true;
            }
        }

        public bool AdminExists()
        {
            using (var connection = db.Open()) return AdminExists(connection, null);
        }

        private static bool AdminExists(MySqlConnection connection, MySqlTransaction transaction) =>
            Database.Query(connection, "SELECT 1 FROM UserAccounts a JOIN Employees e ON e.idEmployee=a.Employees_idEmployee " +
                "JOIN Role r ON r.idRole=e.Role_idRole WHERE r.role_name=@role LIMIT 1",
                DealershipService.Args("role", Access.Admin), transaction).Rows.Count > 0;

        public void Register(string login, string post, int roleId, string password, string fullName = null)
        {
            login = (login ?? "").Trim();
            post = (post ?? "").Trim();
            if (!Regex.IsMatch(login, @"\A[A-Za-z][A-Za-z0-9_.]{2,44}\z"))
                throw new InvalidOperationException("Логин: латинские буквы, цифры, «_» и «.», от 3 до 45 символов, начинается с буквы.");
            if (post.Length == 0 || post.Length > 45 || post.Any(char.IsControl))
                throw new InvalidOperationException("Должность: от 1 до 45 символов.");
            string problem = Auth.PasswordProblem(password, login);
            if (problem != null) throw new InvalidOperationException(problem);
            using (var connection = db.Open())
            using (var transaction = connection.BeginTransaction())
            {
                var role = Database.Query(connection, "SELECT role_name FROM Role WHERE idRole=@id",
                    DealershipService.Args("id", roleId), transaction);
                if (role.Rows.Count == 0) throw new InvalidOperationException("Выберите роль из списка.");
                if (Convert.ToString(role.Rows[0]["role_name"]) == Access.Admin && AdminExists(connection, transaction))
                    throw new InvalidOperationException("Администратора назначает действующий администратор в разделе «Сотрудники».");
                if (Database.Query(connection, "SELECT idEmployee FROM Employees WHERE login=@login",
                    DealershipService.Args("login", login), transaction).Rows.Count > 0)
                    throw new InvalidOperationException("Логин уже занят.");
                int employeeId;
                using (var command = Database.Command(connection, "INSERT INTO Employees (login, post, Role_idRole, full_name) VALUES (@login, @post, @role, @fullName)",
                    DealershipService.Args("login", login, "post", post, "role", roleId, "fullName", fullName), transaction))
                {
                    command.ExecuteNonQuery();
                    employeeId = checked((int)command.LastInsertedId);
                }
                using (var command = Database.Command(connection, "INSERT INTO UserAccounts (Employees_idEmployee, password_hash) VALUES (@id, @hash)",
                    DealershipService.Args("id", employeeId, "hash", Auth.HashPassword(password)), transaction))
                    command.ExecuteNonQuery();
                transaction.Commit();
            }
        }

        public void SetPassword(int employeeId, string password)
        {
            var rows = db.Query("SELECT login FROM Employees WHERE idEmployee=@id", DealershipService.Args("id", employeeId));
            if (rows.Rows.Count == 0) throw new InvalidOperationException("Сотрудник не найден.");
            using (var connection = db.Open())
                StorePassword(connection, null, employeeId, Convert.ToString(rows.Rows[0]["login"]), password);
        }

        internal static void StorePassword(MySqlConnection connection, MySqlTransaction transaction, int employeeId, string login, string password)
        {
            string problem = Auth.PasswordProblem(password, login);
            if (problem != null) throw new InvalidOperationException(problem);
            using (var command = Database.Command(connection,
                "INSERT INTO UserAccounts (Employees_idEmployee, password_hash) VALUES (@id, @hash) " +
                "ON DUPLICATE KEY UPDATE password_hash=@hash, failed_attempts=0, locked_until=NULL",
                DealershipService.Args("id", employeeId, "hash", Auth.HashPassword(password)), transaction)) command.ExecuteNonQuery();
        }

        public AuthResult Authenticate(string login, string password)
        {
            using (var connection = db.Open())
            {
                var rows = Database.Query(connection,
                    "SELECT e.idEmployee, e.login, r.idRole, r.role_name, a.password_hash, " +
                    "CASE WHEN a.locked_until > NOW() THEN TIMESTAMPDIFF(SECOND, NOW(), a.locked_until) + 1 ELSE 0 END AS seconds_left " +
                    "FROM UserAccounts a JOIN Employees e ON e.idEmployee=a.Employees_idEmployee " +
                    "JOIN Role r ON r.idRole=e.Role_idRole WHERE e.login=@login",
                    DealershipService.Args("login", (login ?? "").Trim()));
                if (rows.Rows.Count == 0) return new AuthResult { Status = AuthStatus.Invalid };
                DataRow row = rows.Rows[0];
                int id = Convert.ToInt32(row["idEmployee"]);
                int secondsLeft = Convert.ToInt32(row["seconds_left"]);
                if (secondsLeft > 0) return new AuthResult { Status = AuthStatus.Blocked, Seconds = secondsLeft };
                if (!Auth.VerifyPassword(password, Convert.ToString(row["password_hash"])))
                {
                    using (var command = Database.Command(connection,
                        "UPDATE UserAccounts SET failed_attempts=failed_attempts+1 WHERE Employees_idEmployee=@id",
                        DealershipService.Args("id", id))) command.ExecuteNonQuery();
                    return new AuthResult { Status = AuthStatus.Invalid };
                }
                using (var command = Database.Command(connection,
                    "UPDATE UserAccounts SET failed_attempts=0, locked_until=NULL WHERE Employees_idEmployee=@id",
                    DealershipService.Args("id", id))) command.ExecuteNonQuery();
                return new AuthResult
                {
                    Status = AuthStatus.Success,
                    UserId = id,
                    Login = Convert.ToString(row["login"]),
                    RoleId = Convert.ToInt32(row["idRole"]),
                    RoleName = Convert.ToString(row["role_name"])
                };
            }
        }

        public void BlockLogin(string login, int seconds)
        {
            using (var connection = db.Open())
            using (var command = Database.Command(connection,
                "UPDATE UserAccounts a JOIN Employees e ON e.idEmployee=a.Employees_idEmployee " +
                "SET a.locked_until=DATE_ADD(NOW(), INTERVAL @seconds SECOND) WHERE e.login=@login",
                DealershipService.Args("seconds", seconds, "login", (login ?? "").Trim())))
                command.ExecuteNonQuery();
        }
    }
}
