using Microsoft.EntityFrameworkCore;
using ProductApp.Models;

namespace ProductApp.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

        public DbSet<Product> Products => Set<Product>();
        public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<RefreshToken>(entity =>
            {
                // Without an explicit length these map to nvarchar(max), and
                // SQL Server refuses a unique index on an unbounded column
                // (max key size is 900 bytes) — so cap them, matching schema.sql.
                entity.Property(rt => rt.Token).HasMaxLength(200);
                entity.Property(rt => rt.Username).HasMaxLength(256);
                entity.Property(rt => rt.ReplacedByToken).HasMaxLength(200);
                entity.HasIndex(rt => rt.Token).IsUnique();
                entity.HasIndex(rt => rt.Username);
            });

            modelBuilder.Entity<Product>().HasData(
                new Product { Id = 1, Name = "Wireless Mouse", Price = 19.99m, Stock = 120 },
                new Product { Id = 2, Name = "Mechanical Keyboard", Price = 79.50m, Stock = 45 },
                new Product { Id = 3, Name = "USB-C Hub", Price = 34.00m, Stock = 60 }
            );
        }
    }
}
