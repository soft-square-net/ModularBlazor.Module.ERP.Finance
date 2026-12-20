using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ModularBlazor.Module.ERP.Finance.Core;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.CompanyAggregate;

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
