using Lectern.Api.Features.Articles;
using Lectern.Api.Features.Auth;
using Lectern.Api.Features.Highlights;
using Lectern.Api.Features.Imports;
using Lectern.Api.Features.Settings;
using Lectern.Api.Features.Tags;
using Lectern.Api.Features.Tokens;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace Lectern.Api.Data;

public sealed class LecternDbContext(DbContextOptions<LecternDbContext> options, ICurrentUser currentUser)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options)
{
    /// <summary>Name of the query filter that limits every <see cref="IUserOwned"/> entity to the current user.</summary>
    public const string UserIsolationFilter = "UserIsolation";

    public DbSet<Article> Articles => Set<Article>();
    public DbSet<ArticleContent> ArticleContents => Set<ArticleContent>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<ArticleTag> ArticleTags => Set<ArticleTag>();
    public DbSet<Highlight> Highlights => Set<Highlight>();
    public DbSet<ApiToken> ApiTokens => Set<ApiToken>();
    public DbSet<ImportJob> ImportJobs => Set<ImportJob>();
    public DbSet<UserSettings> UserSettings => Set<UserSettings>();

    // Read by the query filters at query time, so each query uses this context's user.
    private Guid? CurrentUserId => currentUser.UserId;

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasCharSet("utf8mb4");
        builder.ApplyConfigurationsFromAssembly(typeof(LecternDbContext).Assembly);

        OwnedByUser<Article>(builder);
        OwnedByUser<ArticleContent>(builder);
        OwnedByUser<Tag>(builder);
        OwnedByUser<ArticleTag>(builder);
        OwnedByUser<Highlight>(builder);
        OwnedByUser<ApiToken>(builder);
        OwnedByUser<ImportJob>(builder);
        OwnedByUser<UserSettings>(builder);
    }

    /// <summary>Links the entity to its user (deleted with the user) and hides other users' rows from every query.</summary>
    private void OwnedByUser<T>(ModelBuilder builder) where T : class, IUserOwned
    {
        var entity = builder.Entity<T>();
        entity.HasOne<AppUser>().WithMany().HasForeignKey(e => e.UserId).OnDelete(DeleteBehavior.Cascade);
        entity.HasQueryFilter(UserIsolationFilter, e => e.UserId == CurrentUserId);
    }
}
