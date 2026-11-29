namespace AiProductivityCoach.Api.AiPublishing.Review
{
    /// <summary>
    /// What kind of account already exists for an invited email. Company accounts and regular user accounts are
    /// different roles on the same login, so an invitation has to know which one it is dealing with.
    /// </summary>
    public static class InviteAccounts
    {
        public const string None = "none";
        public const string Publisher = "publisher";
        public const string User = "user";
        public const string Admin = "admin";
        public const string Disabled = "disabled";

        public static string KindOf(bool exists, bool disabled, string? roleClaim, bool configuredAdmin, bool canPublish = false)
        {
            if (!exists) return None;
            if (disabled) return Disabled;
            if (configuredAdmin || string.Equals(roleClaim, "admin", StringComparison.OrdinalIgnoreCase)) return Admin;
            if (string.Equals(roleClaim, "publisher", StringComparison.OrdinalIgnoreCase) || canPublish) return Publisher;

            return User;
        }

        /// <summary>
        /// Only a plain user account can be given company access through an invitation. Never an administrator, and
        /// never an account that already is a company account (those accept normally). An account that already has the
        /// flag may accept again, for example after its access was removed.
        /// </summary>
        public static bool CanGetCompanyAccess(string? backendRole) => backendRole == "user";
    }
}
