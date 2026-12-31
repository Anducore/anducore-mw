using MediaWorks.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace MediaWorks.Data;

/// <summary>Contexto EF Core do catálogo MediaWorks — multi-provider.</summary>
public class CatalogContext : DbContext
{
    public CatalogContext(DbContextOptions<CatalogContext> options) : base(options) { }

    public DbSet<CatalogVolume> Volumes => Set<CatalogVolume>();
    public DbSet<CatalogFolder> Folders => Set<CatalogFolder>();
    public DbSet<FileItem> Files => Set<FileItem>();
    public DbSet<Thumbnail> Thumbnails => Set<Thumbnail>();
    public DbSet<Keyword> Keywords => Set<Keyword>();
    public DbSet<FileKeyword> FileKeywords => Set<FileKeyword>();
    public DbSet<Annotation> Annotations => Set<Annotation>();
    public DbSet<Gallery> Galleries => Set<Gallery>();
    public DbSet<GalleryItem> GalleryItems => Set<GalleryItem>();
    public DbSet<UserField> UserFields => Set<UserField>();
    public DbSet<FileFieldValue> FileFieldValues => Set<FileFieldValue>();
    public DbSet<SavedSearch> SavedSearches => Set<SavedSearch>();
    public DbSet<TaskRecord> TaskRecords => Set<TaskRecord>();
    public DbSet<CatalogSession> CatalogSessions => Set<CatalogSession>();

    protected override void OnModelCreating(ModelBuilder mb)
    {
        // MySQL/MariaDB: chave utf8mb4 em índice é limitada a 3072 bytes —
        // colunas indexadas não podem exceder ~760 caracteres.
        var isMySql = Database.ProviderName?.Contains("MySql") == true;
        var pathLen = isMySql ? 700 : 2048;
        var rootLen = isMySql ? 700 : 1024;

        mb.Entity<CatalogVolume>(e =>
        {
            e.Property(v => v.Label).HasMaxLength(256);
            e.Property(v => v.SerialOrEndpoint).HasMaxLength(512);
            e.Property(v => v.RootPath).HasMaxLength(rootLen);
            e.Property(v => v.CredentialRef).HasMaxLength(256);
            e.HasIndex(v => new { v.Kind, v.RootPath });
        });

        mb.Entity<CatalogFolder>(e =>
        {
            e.Property(f => f.Name).HasMaxLength(512);
            e.Property(f => f.RelativePath).HasMaxLength(pathLen);
            e.HasOne(f => f.Parent).WithMany(f => f.Children)
                .HasForeignKey(f => f.ParentFolderId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(f => new { f.VolumeId, f.ParentFolderId, f.Name }).IsUnique();
            e.HasIndex(f => new { f.VolumeId, f.RelativePath }).IsUnique();
        });

        mb.Entity<FileItem>(e =>
        {
            e.Property(f => f.Name).HasMaxLength(512);
            e.Property(f => f.Extension).HasMaxLength(32);
            e.Property(f => f.ContentHash).HasMaxLength(64);
            e.Property(f => f.ColorLabel).HasMaxLength(32);
            e.HasIndex(f => new { f.FolderId, f.Name }).IsUnique();
            e.HasIndex(f => f.Kind);
            e.HasIndex(f => f.Name);
        });

        mb.Entity<Thumbnail>(e =>
        {
            e.Property(t => t.MimeType).HasMaxLength(64);
            e.HasIndex(t => t.FileItemId).IsUnique();
        });

        mb.Entity<Keyword>(e =>
        {
            e.Property(k => k.Name).HasMaxLength(256);
            e.HasOne(k => k.Parent).WithMany(k => k.Children)
                .HasForeignKey(k => k.ParentKeywordId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(k => k.Name);
        });

        mb.Entity<FileKeyword>(e =>
        {
            e.HasKey(fk => new { fk.FileItemId, fk.KeywordId });
            e.HasOne(fk => fk.FileItem).WithMany(f => f.FileKeywords)
                .HasForeignKey(fk => fk.FileItemId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(fk => fk.Keyword).WithMany(k => k.FileKeywords)
                .HasForeignKey(fk => fk.KeywordId).OnDelete(DeleteBehavior.Cascade);
        });

        mb.Entity<Annotation>(e =>
        {
            e.HasIndex(a => a.FileItemId).IsUnique();
        });

        mb.Entity<Gallery>(e =>
        {
            e.Property(g => g.Name).HasMaxLength(256);
        });

        mb.Entity<GalleryItem>(e =>
        {
            e.HasOne(gi => gi.Gallery).WithMany(g => g.Items)
                .HasForeignKey(gi => gi.GalleryId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(gi => gi.FileItem).WithMany(f => f.GalleryItems)
                .HasForeignKey(gi => gi.FileItemId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(gi => new { gi.GalleryId, gi.SortOrder });
            e.HasIndex(gi => new { gi.GalleryId, gi.FileItemId }).IsUnique();
        });

        mb.Entity<UserField>(e =>
        {
            e.Property(u => u.Name).HasMaxLength(256);
            e.Property(u => u.DataType).HasMaxLength(64);
        });

        mb.Entity<FileFieldValue>(e =>
        {
            e.HasIndex(v => new { v.UserFieldId, v.FileItemId }).IsUnique();
        });

        mb.Entity<SavedSearch>(e =>
        {
            e.Property(s => s.Name).HasMaxLength(256);
        });

        mb.Entity<TaskRecord>(e =>
        {
            e.Property(t => t.Name).HasMaxLength(512);
            e.Property(t => t.OwnerInstance).HasMaxLength(128);
            e.HasIndex(t => t.Status);
        });

        ApplyOptimisticConcurrency(mb);
    }

    /// <summary>
    /// Concorrência otimista em todas as entidades mutáveis:
    /// rowversion (SQL Server) ou xmin (PostgreSQL) conforme o provider.
    /// </summary>
    private void ApplyOptimisticConcurrency(ModelBuilder mb)
    {
        var provider = Database.ProviderName ?? "";
        var isNpgsql = provider.Contains("Npgsql");
        var isSqlServer = provider.Contains("SqlServer");
        if (!isNpgsql && !isSqlServer) return; // InMemory/outros — sem token

        foreach (var et in mb.Model.GetEntityTypes())
        {
            var e = mb.Entity(et.ClrType);
            if (isNpgsql)
                e.Property<uint>("xmin").IsRowVersion();
            else
                e.Property<byte[]>("RowVersion").IsRowVersion();
        }
    }
}
