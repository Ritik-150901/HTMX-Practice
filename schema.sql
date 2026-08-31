/*
    ProductApp — SQL Server schema
    Mirrors what EF Core's OnModelCreating / EnsureCreated would produce for
    Models/Product.cs and Models/RefreshToken.cs. Run this by hand if you'd
    rather manage the schema yourself than rely on EnsureCreated(), or use
    it as the basis for your first EF Core migration.
*/

IF DB_ID(N'ProductAppDb') IS NULL
BEGIN
    CREATE DATABASE ProductAppDb;
END
GO

USE ProductAppDb;
GO

-- ============================================================
-- Products
-- ============================================================
IF OBJECT_ID(N'dbo.Products', N'U') IS NOT NULL
    DROP TABLE dbo.Products;
GO

CREATE TABLE dbo.Products
(
    Id      INT IDENTITY(1,1) NOT NULL,
    Name    NVARCHAR(100)     NOT NULL,   -- [StringLength(100)] on the model
    Price   DECIMAL(18,2)     NOT NULL,   -- [Range(0.01, 100000)]
    Stock   INT               NOT NULL,   -- [Range(0, 100000)]

    CONSTRAINT PK_Products PRIMARY KEY CLUSTERED (Id),
    CONSTRAINT CK_Products_Price CHECK (Price >= 0),
    CONSTRAINT CK_Products_Stock CHECK (Stock >= 0)
);
GO

-- Seed data matching AppDbContext.OnModelCreating's HasData(...) calls
SET IDENTITY_INSERT dbo.Products ON;

INSERT INTO dbo.Products (Id, Name, Price, Stock) VALUES
    (1, N'Wireless Mouse',       19.99, 120),
    (2, N'Mechanical Keyboard',  79.50,  45),
    (3, N'USB-C Hub',            34.00,  60);

SET IDENTITY_INSERT dbo.Products OFF;
GO

-- ============================================================
-- RefreshTokens
-- ============================================================
IF OBJECT_ID(N'dbo.RefreshTokens', N'U') IS NOT NULL
    DROP TABLE dbo.RefreshTokens;
GO

CREATE TABLE dbo.RefreshTokens
(
    Id               INT IDENTITY(1,1)   NOT NULL,
    Token            NVARCHAR(200)       NOT NULL,   -- opaque random value, not a JWT
    Username         NVARCHAR(256)       NOT NULL,
    CreatedAt        DATETIME2           NOT NULL CONSTRAINT DF_RefreshTokens_CreatedAt DEFAULT (SYSUTCDATETIME()),
    ExpiresAt        DATETIME2           NOT NULL,
    RevokedAt        DATETIME2           NULL,        -- NULL while active
    ReplacedByToken  NVARCHAR(200)       NULL,        -- set when rotated

    CONSTRAINT PK_RefreshTokens PRIMARY KEY CLUSTERED (Id)
);
GO

-- Matches modelBuilder.Entity<RefreshToken>().HasIndex(rt => rt.Token).IsUnique();
CREATE UNIQUE INDEX UX_RefreshTokens_Token ON dbo.RefreshTokens (Token);
GO

-- Not strictly required by the EF model, but every refresh/logout lookup
-- filters by Username — worth having for anything beyond a toy dataset.
CREATE INDEX IX_RefreshTokens_Username ON dbo.RefreshTokens (Username);
GO
