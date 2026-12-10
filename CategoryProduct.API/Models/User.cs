namespace CategoryProduct.API.Models
{
    public class User
    {
        public int Id { get; set; }
        public string UserName { get; set; }
        public string PasswordHash { get; set; }
        public string Role { get; set; } = "User";
        public string? Email { get; set; }

        /// <summary>UTC creation time; NULL for users created before this column existed (unknown).</summary>
        public DateTime? CreatedAtUtc { get; set; }
    }
}
