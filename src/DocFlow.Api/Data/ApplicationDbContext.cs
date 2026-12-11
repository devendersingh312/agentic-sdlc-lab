using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace DocFlow.Api.Data;

public sealed class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityUserContext<ApplicationUser, Guid>(options)
{
    private const string NormalizedKeyCollation = "Latin1_General_100_BIN2";

    public DbSet<AuthSession> AuthSessions => Set<AuthSession>();

    public DbSet<AuthSignInAttempt> AuthSignInAttempts => Set<AuthSignInAttempt>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        var users = builder.Entity<ApplicationUser>();
        users.Property(user => user.DisplayName).IsRequired().HasMaxLength(100);
        users.Property(user => user.Email).IsRequired().HasMaxLength(256);
        users.Property(user => user.UserName).IsRequired().HasMaxLength(256);
        users.Property(user => user.NormalizedEmail)
            .IsRequired().HasMaxLength(256).UseCollation(NormalizedKeyCollation);
        users.Property(user => user.NormalizedUserName)
            .IsRequired().HasMaxLength(256).UseCollation(NormalizedKeyCollation);
        users.Property(user => user.PasswordHash).IsRequired();
        users.HasIndex(user => user.NormalizedEmail).IsUnique().HasFilter(null)
            .HasDatabaseName("UX_AspNetUsers_NormalizedEmail");
        users.HasIndex(user => user.NormalizedUserName).IsUnique().HasFilter(null)
            .HasDatabaseName("UX_AspNetUsers_NormalizedUserName");

        var sessions = builder.Entity<AuthSession>();
        sessions.ToTable("AuthSessions", table => table.HasCheckConstraint(
            "CK_AuthSessions_IdleTimeoutSeconds", "[IdleTimeoutSeconds] > 0"));
        sessions.Property(session => session.Id).ValueGeneratedNever();
        sessions.HasOne<ApplicationUser>().WithMany().HasForeignKey(session => session.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        sessions.HasIndex(session => session.AbsoluteExpiresAtUtc);

        var attempts = builder.Entity<AuthSignInAttempt>();
        attempts.HasKey(attempt => attempt.EmailKey);
        attempts.Property(attempt => attempt.EmailKey).HasColumnType("binary(32)").ValueGeneratedNever();
        attempts.Property(attempt => attempt.RecentFailuresUtc).IsRequired().IsUnicode(false).HasMaxLength(160);
        attempts.HasIndex(attempt => attempt.ExpiresAtUtc);
    }
}
