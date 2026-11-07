using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;

namespace TrendPredictionWeb.Models;

public partial class TrendPredictionDbContext : DbContext
{
    public TrendPredictionDbContext()
    {
    }

    public TrendPredictionDbContext(DbContextOptions<TrendPredictionDbContext> options)
        : base(options)
    {
    }

    public virtual DbSet<Admin> Admins { get; set; }

    public virtual DbSet<Bookmark> Bookmarks { get; set; }

    public virtual DbSet<Category> Categories { get; set; }

    public virtual DbSet<DataSource> DataSources { get; set; }

    public virtual DbSet<Keyword> Keywords { get; set; }

    public virtual DbSet<Notification> Notifications { get; set; }

    public virtual DbSet<Preference> Preferences { get; set; }

    public virtual DbSet<ProcessedDatum> ProcessedData { get; set; }

    public virtual DbSet<RawDatum> RawData { get; set; }

    public virtual DbSet<Report> Reports { get; set; }

    // [Amshaa] Added: period reports table
    public virtual DbSet<PeriodReport> PeriodReports { get; set; }

    public virtual DbSet<Trend> Trends { get; set; }

    public virtual DbSet<TrendEvidence> TrendEvidences { get; set; }

    public virtual DbSet<TrendHistory> TrendHistories { get; set; }

    public virtual DbSet<User> Users { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Admin>(entity =>
        {
            entity.HasKey(e => e.AdminId).HasName("PK__Admin__AD0500A60651433A");

            entity.ToTable("Admin");

            entity.HasIndex(e => e.UserId, "UQ__Admin__CB9A1CFEFAE7BB06").IsUnique();

            entity.Property(e => e.AdminId).HasColumnName("adminId");
            entity.Property(e => e.UserId).HasColumnName("userId");

            entity.HasOne(d => d.User).WithOne(p => p.Admin)
                .HasForeignKey<Admin>(d => d.UserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Admin_User");
        });

        modelBuilder.Entity<Bookmark>(entity =>
        {
            entity.HasKey(e => e.BookmarkId).HasName("PK__Bookmark__56F21458A5C5A872");

            entity.ToTable("Bookmark");

            entity.HasIndex(e => new { e.UserId, e.TrendId }, "UQ_Bookmark_User_Trend").IsUnique();

            entity.Property(e => e.BookmarkId).HasColumnName("bookmarkId");
            entity.Property(e => e.SavedDate)
                .HasDefaultValueSql("(getdate())")
                .HasColumnName("savedDate");
            entity.Property(e => e.TrendId).HasColumnName("trendId");
            entity.Property(e => e.UserId).HasColumnName("userId");

            entity.HasOne(d => d.Trend).WithMany(p => p.Bookmarks)
                .HasForeignKey(d => d.TrendId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Bookmark_Trend");

            entity.HasOne(d => d.User).WithMany(p => p.Bookmarks)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Bookmark_User");
        });

        modelBuilder.Entity<Category>(entity =>
        {
            entity.HasKey(e => e.CategoryId).HasName("PK__Category__23CAF1D80C0AE5CF");

            entity.ToTable("Category");

            entity.HasIndex(e => e.Name, "UQ__Category__72E12F1B6294798B").IsUnique();

            entity.Property(e => e.CategoryId).HasColumnName("categoryId");
            entity.Property(e => e.Description).HasColumnName("description");
            entity.Property(e => e.Name)
                .HasMaxLength(100)
                .IsUnicode(false)
                .HasColumnName("name");
        });

        modelBuilder.Entity<DataSource>(entity =>
        {
            entity.HasKey(e => e.DataSourceId).HasName("PK__DataSour__A5EEB3378505B5C3");

            entity.ToTable("DataSource");

            entity.HasIndex(e => e.SourceName, "UQ__DataSour__7435EC7D347EBAF6").IsUnique();

            entity.Property(e => e.DataSourceId).HasColumnName("dataSourceId");
            entity.Property(e => e.AdminId).HasColumnName("adminId");
            entity.Property(e => e.LastCheckedAt).HasColumnName("lastCheckedAt");
            entity.Property(e => e.LastError).HasColumnName("lastError");
            entity.Property(e => e.SourceName)
                .HasMaxLength(100)
                .IsUnicode(false)
                .HasColumnName("sourceName");
            entity.Property(e => e.SourceRole)
                .HasMaxLength(20)
                .IsUnicode(false)
                .HasColumnName("sourceRole");
            entity.Property(e => e.SourceType)
                .HasMaxLength(50)
                .IsUnicode(false)
                .HasColumnName("sourceType");
            entity.Property(e => e.Status)
                .HasMaxLength(20)
                .IsUnicode(false)
                .HasDefaultValue("Active")
                .HasColumnName("status");

            entity.HasOne(d => d.Admin).WithMany(p => p.DataSources)
                .HasForeignKey(d => d.AdminId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_DataSource_Admin");
        });

        modelBuilder.Entity<Keyword>(entity =>
        {
            entity.HasKey(e => e.KeywordId).HasName("PK__Keyword__A6DC9B8A74D789B6");

            entity.ToTable("Keyword");

            entity.HasIndex(e => new { e.CategoryId, e.Keyword1 }, "UQ_Keyword_Category").IsUnique();

            entity.Property(e => e.KeywordId).HasColumnName("keywordId");
            entity.Property(e => e.CategoryId).HasColumnName("categoryId");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("(getdate())")
                .HasColumnName("createdAt");
            entity.Property(e => e.CreatedByUserId).HasColumnName("createdByUserId");
            entity.Property(e => e.Keyword1)
                .HasMaxLength(150)
                .IsUnicode(false)
                .HasColumnName("keyword");
            entity.Property(e => e.KeywordType)
                .HasMaxLength(20)
                .IsUnicode(false)
                .HasDefaultValue("System")
                .HasColumnName("keywordType");
            entity.Property(e => e.Status)
                .HasMaxLength(20)
                .IsUnicode(false)
                .HasDefaultValue("Active")
                .HasColumnName("status");

            entity.HasOne(d => d.Category).WithMany(p => p.Keywords)
                .HasForeignKey(d => d.CategoryId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Keyword_Category");

            entity.HasOne(d => d.CreatedByUser).WithMany(p => p.Keywords)
                .HasForeignKey(d => d.CreatedByUserId)
                .HasConstraintName("FK_Keyword_User");
        });

        modelBuilder.Entity<Notification>(entity =>
        {
            entity.HasKey(e => e.NotificationId).HasName("PK__Notifica__4BA5CEA94E877FAF");

            entity.ToTable("Notification");

            entity.Property(e => e.NotificationId).HasColumnName("notificationId");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("(getdate())")
                .HasColumnName("createdAt");
            entity.Property(e => e.IsRead).HasColumnName("isRead");
            entity.Property(e => e.Message).HasColumnName("message");
            entity.Property(e => e.TrendId).HasColumnName("trendId");
            entity.Property(e => e.UserId).HasColumnName("userId");

            entity.HasOne(d => d.Trend).WithMany(p => p.Notifications)
                .HasForeignKey(d => d.TrendId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Notification_Trend");

            entity.HasOne(d => d.User).WithMany(p => p.Notifications)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Notification_User");
        });

        modelBuilder.Entity<Preference>(entity =>
        {
            entity.HasKey(e => e.PreferenceId).HasName("PK__Preferen__B60A9E30C02453A4");

            entity.ToTable("Preference");

            entity.Property(e => e.PreferenceId).HasColumnName("preferenceId");
            entity.Property(e => e.CategoryId).HasColumnName("categoryId");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("(getdate())")
                .HasColumnName("createdAt");
            entity.Property(e => e.UserId).HasColumnName("userId");

            entity.HasOne(d => d.Category).WithMany(p => p.Preferences)
                .HasForeignKey(d => d.CategoryId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Preference_Category");

            entity.HasOne(d => d.User).WithMany(p => p.Preferences)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Preference_User");

            entity.HasMany(d => d.Keywords).WithMany(p => p.Preferences)
                .UsingEntity<Dictionary<string, object>>(
                    "PreferenceKeyword",
                    r => r.HasOne<Keyword>().WithMany()
                        .HasForeignKey("KeywordId")
                        .OnDelete(DeleteBehavior.ClientSetNull)
                        .HasConstraintName("FK_PreferenceKeyword_Keyword"),
                    l => l.HasOne<Preference>().WithMany()
                        .HasForeignKey("PreferenceId")
                        .OnDelete(DeleteBehavior.ClientSetNull)
                        .HasConstraintName("FK_PreferenceKeyword_Preference"),
                    j =>
                    {
                        j.HasKey("PreferenceId", "KeywordId");
                        j.ToTable("PreferenceKeyword");
                        j.IndexerProperty<int>("PreferenceId").HasColumnName("preferenceId");
                        j.IndexerProperty<int>("KeywordId").HasColumnName("keywordId");
                    });
        });

        modelBuilder.Entity<ProcessedDatum>(entity =>
        {
            entity.HasKey(e => e.ProcessedDataId).HasName("PK__Processe__9813C16B0F476779");

            entity.Property(e => e.ProcessedDataId).HasColumnName("processedDataId");
            entity.Property(e => e.CleanText).HasColumnName("cleanText");
            entity.Property(e => e.Engagement)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("engagement");
            entity.Property(e => e.Keywords).HasColumnName("keywords");
            entity.Property(e => e.ProcessedAt)
                .HasDefaultValueSql("(getdate())")
                .HasColumnName("processedAt");
            entity.Property(e => e.RawDataId).HasColumnName("rawDataId");
            entity.Property(e => e.RelevanceScore)
                .HasColumnType("decimal(5, 4)")
                .HasColumnName("relevanceScore");
            entity.Property(e => e.Sentiment)
                .HasMaxLength(20)
                .IsUnicode(false)
                .HasColumnName("sentiment");
            entity.Property(e => e.Velocity)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("velocity");
            entity.Property(e => e.Volume).HasColumnName("volume");

            entity.HasOne(d => d.RawData).WithMany(p => p.ProcessedData)
                .HasForeignKey(d => d.RawDataId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_ProcessedData_RawData");
        });

        modelBuilder.Entity<RawDatum>(entity =>
        {
            entity.HasKey(e => e.RawDataId).HasName("PK__RawData__DB10AC970B694278");

            entity.Property(e => e.RawDataId).HasColumnName("rawDataId");
            entity.Property(e => e.CategoryId).HasColumnName("categoryId");
            entity.Property(e => e.CollectedAt)
                .HasDefaultValueSql("(getdate())")
                .HasColumnName("collectedAt");
            entity.Property(e => e.DataSourceId).HasColumnName("dataSourceId");
            entity.Property(e => e.Engagement).HasColumnName("engagement");
            entity.Property(e => e.ExternalId)
                .HasMaxLength(255)
                .IsUnicode(false)
                .HasColumnName("externalId");
            entity.Property(e => e.RawPayload).HasColumnName("rawPayload");
            entity.Property(e => e.TextContent).HasColumnName("textContent");
            entity.Property(e => e.Timestamp).HasColumnName("timestamp");

            entity.HasOne(d => d.Category).WithMany(p => p.RawData)
                .HasForeignKey(d => d.CategoryId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_RawData_Category");

            entity.HasOne(d => d.DataSource).WithMany(p => p.RawData)
                .HasForeignKey(d => d.DataSourceId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_RawData_DataSource");
        });

        // [Amshaa] Added: mapping for the PeriodReport table
        modelBuilder.Entity<PeriodReport>(entity =>
        {
            entity.HasKey(e => e.PeriodReportId).HasName("PK_PeriodReport");

            entity.ToTable("PeriodReport");

            entity.Property(e => e.PeriodReportId).HasColumnName("periodReportId");
            entity.Property(e => e.UserId).HasColumnName("userId");
            entity.Property(e => e.ReportType).HasMaxLength(10).IsUnicode(false).HasColumnName("reportType");
            entity.Property(e => e.CategoryId).HasColumnName("categoryId");
            entity.Property(e => e.Prediction).HasMaxLength(20).IsUnicode(false).HasColumnName("prediction");
            entity.Property(e => e.MinStrength).HasColumnName("minStrength");
            entity.Property(e => e.Format).HasMaxLength(10).IsUnicode(false).HasColumnName("format");
            entity.Property(e => e.GeneratedAt).HasDefaultValueSql("(getdate())").HasColumnName("generatedAt");
            entity.Property(e => e.FileName).HasMaxLength(200).HasColumnName("fileName");
            entity.Property(e => e.FileData).HasColumnName("fileData");
        });

        modelBuilder.Entity<Report>(entity =>
        {
            entity.HasKey(e => e.ReportId).HasName("PK__Report__1C9B4E2D26F471D5");

            entity.ToTable("Report");

            entity.Property(e => e.ReportId).HasColumnName("reportId");
            entity.Property(e => e.Format)
                .HasMaxLength(10)
                .IsUnicode(false)
                .HasColumnName("format");
            entity.Property(e => e.GeneratedAt)
                .HasDefaultValueSql("(getdate())")
                .HasColumnName("generatedAt");
            entity.Property(e => e.TrendId).HasColumnName("trendId");
            entity.Property(e => e.UserId).HasColumnName("userId");

            entity.HasOne(d => d.Trend).WithMany(p => p.Reports)
                .HasForeignKey(d => d.TrendId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Report_Trend");

            entity.HasOne(d => d.User).WithMany(p => p.Reports)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Report_User");
        });

        modelBuilder.Entity<Trend>(entity =>
        {
            entity.HasKey(e => e.TrendId).HasName("PK__Trend__B5622423E7422637");

            entity.ToTable("Trend");

            entity.Property(e => e.TrendId).HasColumnName("trendId");
            entity.Property(e => e.CategoryId).HasColumnName("categoryId");
            entity.Property(e => e.ConfidenceScore)
                .HasColumnType("decimal(5, 4)")
                .HasColumnName("confidenceScore");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("(getdate())")
                .HasColumnName("createdAt");
            entity.Property(e => e.Description).HasColumnName("description");
            entity.Property(e => e.GrowthRate)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("growthRate");
            entity.Property(e => e.Name)
                .HasMaxLength(150)
                .IsUnicode(false)
                .HasColumnName("name");
            entity.Property(e => e.Prediction)
                .HasMaxLength(20)
                .IsUnicode(false)
                .HasColumnName("prediction");
            entity.Property(e => e.SentimentScore)
                .HasColumnType("decimal(5, 4)")
                .HasColumnName("sentimentScore");
            entity.Property(e => e.TrendScore)
                .HasColumnType("decimal(5, 4)")
                .HasColumnName("trendScore");
            entity.Property(e => e.ValidationStatus)
                .HasMaxLength(20)
                .IsUnicode(false)
                .HasDefaultValue("Pending")
                .HasColumnName("validationStatus");

            entity.HasOne(d => d.Category).WithMany(p => p.Trends)
                .HasForeignKey(d => d.CategoryId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_Trend_Category");
        });

        modelBuilder.Entity<TrendEvidence>(entity =>
        {
            entity.HasKey(e => e.TrendEvidenceId).HasName("PK__TrendEvi__368654064A523A32");

            entity.ToTable("TrendEvidence");

            entity.HasIndex(e => new { e.TrendId, e.DataSourceId, e.ProcessedDataId }, "UQ_TrendEvidence").IsUnique();

            entity.Property(e => e.TrendEvidenceId).HasColumnName("trendEvidenceId");
            entity.Property(e => e.CheckedAt)
                .HasDefaultValueSql("(getdate())")
                .HasColumnName("checkedAt");
            entity.Property(e => e.DataSourceId).HasColumnName("dataSourceId");
            entity.Property(e => e.EvidenceScore)
                .HasColumnType("decimal(5, 4)")
                .HasColumnName("evidenceScore");
            entity.Property(e => e.ProcessedDataId).HasColumnName("processedDataId");
            entity.Property(e => e.TrendId).HasColumnName("trendId");

            entity.HasOne(d => d.DataSource).WithMany(p => p.TrendEvidences)
                .HasForeignKey(d => d.DataSourceId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_TrendEvidence_DataSource");

            entity.HasOne(d => d.ProcessedData).WithMany(p => p.TrendEvidences)
                .HasForeignKey(d => d.ProcessedDataId)
                .HasConstraintName("FK_TrendEvidence_ProcessedData");

            entity.HasOne(d => d.Trend).WithMany(p => p.TrendEvidences)
                .HasForeignKey(d => d.TrendId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_TrendEvidence_Trend");
        });

        modelBuilder.Entity<TrendHistory>(entity =>
        {
            entity.HasKey(e => e.TrendHistoryId).HasName("PK__TrendHis__512CBBFA943CDADF");

            entity.ToTable("TrendHistory");

            entity.Property(e => e.TrendHistoryId).HasColumnName("trendHistoryId");
            entity.Property(e => e.ConfidenceScore)
                .HasColumnType("decimal(5, 4)")
                .HasColumnName("confidenceScore");
            entity.Property(e => e.Engagement).HasColumnName("engagement");
            entity.Property(e => e.GrowthRate)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("growthRate");
            entity.Property(e => e.RecordedAt).HasColumnName("recordedAt");
            entity.Property(e => e.RelevanceScore)
                .HasColumnType("decimal(5, 4)")
                .HasColumnName("relevanceScore");
            entity.Property(e => e.SentimentScore)
                .HasColumnType("decimal(5, 4)")
                .HasColumnName("sentimentScore");
            entity.Property(e => e.TrendId).HasColumnName("trendId");
            entity.Property(e => e.TrendScore)
                .HasColumnType("decimal(5, 4)")
                .HasColumnName("trendScore");
            entity.Property(e => e.Velocity)
                .HasColumnType("decimal(10, 4)")
                .HasColumnName("velocity");
            entity.Property(e => e.Volume).HasColumnName("volume");

            entity.HasOne(d => d.Trend).WithMany(p => p.TrendHistories)
                .HasForeignKey(d => d.TrendId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK_TrendHistory_Trend");
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(e => e.UserId).HasName("PK__User__CB9A1CFF3131CEC4");

            entity.ToTable("User");

            entity.HasIndex(e => e.Email, "UQ__User__AB6E61648668DEDC").IsUnique();

            entity.Property(e => e.UserId).HasColumnName("userId");
            entity.Property(e => e.AccountStatus)
                .HasMaxLength(20)
                .IsUnicode(false)
                .HasColumnName("accountStatus");
            entity.Property(e => e.CreatedAt)
                .HasDefaultValueSql("(getdate())")
                .HasColumnName("createdAt");
            entity.Property(e => e.Email)
                .HasMaxLength(150)
                .HasColumnName("email");
            entity.Property(e => e.FullName)
                .HasMaxLength(100)
                .HasColumnName("fullName");
            entity.Property(e => e.PasswordHash)
                .HasMaxLength(255)
                .HasColumnName("passwordHash");
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}