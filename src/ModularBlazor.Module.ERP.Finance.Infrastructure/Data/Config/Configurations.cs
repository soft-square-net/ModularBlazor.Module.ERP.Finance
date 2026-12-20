using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ModularBlazor.Module.ERP.Finance.Core;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;

namespace ModularBlazor.Module.ERP.Finance.Infrastructure.Data.Config;

public sealed class AccountConfiguration : IEntityTypeConfiguration<Account>
{
    public void Configure(EntityTypeBuilder<Account> account)
    {
        account.ToTable("accounts");
        account.Property(a => a.CompanyCode).HasMaxLength(Rules.CompanyCodeMaxLength);
        account.Property(a => a.Code).HasMaxLength(Rules.AccountCodeMaxLength);
        account.Property(a => a.ParentCode).HasMaxLength(Rules.AccountCodeMaxLength);
        account.Property(a => a.NameEn).HasMaxLength(Rules.NameMaxLength);
        account.Property(a => a.NameAr).HasMaxLength(Rules.NameMaxLength);
        account.Property(a => a.Version).IsConcurrencyToken();
        account.HasIndex(a => new { a.TenantId, a.CompanyCode, a.Code }).IsUnique();
    }
}

public sealed class CompanyCopyConfiguration : IEntityTypeConfiguration<CompanyCopy>
{
    public void Configure(EntityTypeBuilder<CompanyCopy> company)
    {
        company.ToTable("companies");
        company.Property(c => c.Code).HasMaxLength(Rules.CompanyCodeMaxLength);
        company.Property(c => c.NameEn).HasMaxLength(Rules.NameMaxLength);
        company.Property(c => c.NameAr).HasMaxLength(Rules.NameMaxLength);
        company.Property(c => c.BaseCurrency).HasMaxLength(3);
        company.Property(c => c.SourceVersion).IsConcurrencyToken();
        company.HasIndex(c => new { c.TenantId, c.Code }).IsUnique();
    }
}

public sealed class FiscalYearConfiguration : IEntityTypeConfiguration<FiscalYear>
{
    public void Configure(EntityTypeBuilder<FiscalYear> year)
    {
        year.ToTable("fiscal_years");
        year.Property(y => y.CompanyCode).HasMaxLength(Rules.CompanyCodeMaxLength);
        year.Property(y => y.Code).HasMaxLength(FiscalYear.CodeMaxLength);
        year.Property(y => y.Version).IsConcurrencyToken();
        year.HasIndex(y => new { y.TenantId, y.CompanyCode, y.Code }).IsUnique();

        year.OwnsMany(y => y.Periods, period =>
        {
            period.ToTable("fiscal_periods");
            period.WithOwner().HasForeignKey("FiscalYearId");
            period.HasKey("FiscalYearId", nameof(FiscalPeriod.Number));
            period.Property(p => p.Number).ValueGeneratedNever();
            period.Property(p => p.ReopenReason).HasMaxLength(FiscalYear.ReasonMaxLength);
        });
        year.HasMany(y => y.Numbering).WithOne().HasForeignKey(c => c.FiscalYearId).OnDelete(DeleteBehavior.Cascade);
    }
}

public sealed class NumberCounterConfiguration : IEntityTypeConfiguration<NumberCounter>
{
    public void Configure(EntityTypeBuilder<NumberCounter> counter)
    {
        counter.ToTable("number_counters");
        counter.Property(c => c.DocumentType).HasMaxLength(NumberCounter.DocumentTypeMaxLength);
        counter.Property(c => c.Prefix).HasMaxLength(NumberCounter.PrefixMaxLength);
        counter.HasIndex(c => new { c.FiscalYearId, c.DocumentType }).IsUnique();
    }
}

public sealed class JournalEntryConfiguration : IEntityTypeConfiguration<JournalEntry>
{
    public void Configure(EntityTypeBuilder<JournalEntry> entry)
    {
        entry.ToTable("journal_entries");
        entry.Property(e => e.CompanyCode).HasMaxLength(Rules.CompanyCodeMaxLength);
        entry.Property(e => e.Currency).HasMaxLength(3);
        entry.Property(e => e.Description).HasMaxLength(JournalEntry.DescriptionMaxLength);
        entry.Property(e => e.Number).HasMaxLength(JournalEntry.NumberMaxLength);
        entry.Property(e => e.ReversesNumber).HasMaxLength(JournalEntry.NumberMaxLength);
        entry.Property(e => e.ReversedByNumber).HasMaxLength(JournalEntry.NumberMaxLength);
        entry.Property(e => e.CreatedBy).HasMaxLength(JournalEntry.UserMaxLength);
        entry.Property(e => e.PostedBy).HasMaxLength(JournalEntry.UserMaxLength);
        entry.Property(e => e.Version).IsConcurrencyToken();
        entry.HasIndex(e => new { e.TenantId, e.CompanyCode, e.Date });
        // Drafts have no number, and engines treat several nulls in a unique index differently, so it is not unique:
        // the locked counter is what keeps numbers apart.
        entry.HasIndex(e => new { e.TenantId, e.CompanyCode, e.Number });

        entry.OwnsMany(e => e.Lines, line =>
        {
            line.ToTable("journal_lines");
            line.WithOwner().HasForeignKey("JournalEntryId");
            line.HasKey(l => l.Id);
            line.Property(l => l.AccountCode).HasMaxLength(Rules.AccountCodeMaxLength);
            line.Property(l => l.Description).HasMaxLength(JournalEntry.DescriptionMaxLength);
            line.Property(l => l.Debit).HasPrecision(19, 4);
            line.Property(l => l.Credit).HasPrecision(19, 4);
            line.HasIndex(l => l.AccountCode);
        });
    }
}
