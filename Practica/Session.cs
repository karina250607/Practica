using System;

namespace Practica
{
    public static class Session
    {
        public static int UserId { get; private set; }
        public static string UserName { get; private set; }
        public static int RoleId { get; private set; }
        public static string RoleName { get; private set; }
        public static bool IsAuthenticated => UserId > 0;
        public static TimeSpan IdleLimit { get; set; } = TimeSpan.FromMinutes(10);

        public static void Start(int userId, string userName, int roleId, string roleName)
        {
            UserId = userId;
            UserName = userName;
            RoleId = roleId;
            RoleName = roleName;
        }

        public static void End() => Start(0, null, 0, null);
    }
}
