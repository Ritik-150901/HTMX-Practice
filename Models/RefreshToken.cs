namespace ProductApp.Models
{
    // Stored server-side (unlike the access token, which is stateless) so we
    // can revoke it, detect reuse, and rotate it on every refresh.
    public class RefreshToken
    {
        public int Id { get; set; }

        public string Token { get; set; } = string.Empty; // opaque random value, not a JWT

        public string Username { get; set; } = string.Empty;

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime ExpiresAt { get; set; }

        // Null while active. Set when the token is used to refresh (rotated
        // away) or when the user logs out.
        public DateTime? RevokedAt { get; set; }

        // Points at the token that replaced this one, for auditing/reuse detection.
        public string? ReplacedByToken { get; set; }

        public bool IsActive => RevokedAt is null && DateTime.UtcNow < ExpiresAt;
    }
}
