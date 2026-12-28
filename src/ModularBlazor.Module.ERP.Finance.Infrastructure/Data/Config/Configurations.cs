using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using ModularBlazor.Module.ERP.Finance.Core;
using ModularBlazor.Module.ERP.Finance.Core.AccountAggregate;
using ModularBlazor.Module.ERP.Finance.Core.CompanyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.CurrencyAggregate;
using ModularBlazor.Module.ERP.Finance.Core.FiscalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.JournalAggregate;
using ModularBlazor.Module.ERP.Finance.Core.OrderAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PostingAggregate;
using ModularBlazor.Module.ERP.Finance.Core.PurchaseAggregate;
using ModularBlazor.Module.ERP.Finance.Core.ReconciliationAggregate;
using ModularBlazor.Module.ERP.Finance.Core.TreasuryAggregate;
using ModularBlazor.Module.ERP.Finance.Core.SalesAggregate;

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

public sealed class CurrencyCopyConfiguration : IEntityTypeConfiguration<CurrencyCopy>
{
    public void Configure(EntityTypeBuilder<CurrencyCopy> currency)
    {
        currency.ToTable("currencies");
        currency.Property(c => c.Code).HasMaxLength(3);
        currency.Property(c => c.NameEn).HasMaxLength(Rules.NameMaxLength);
        currency.Property(c => c.NameAr).HasMaxLength(Rules.NameMaxLength);
        currency.Property(c => c.SourceVersion).IsConcurrencyToken();
        currency.HasIndex(c => new { c.TenantId, c.Code }).IsUnique();
    }
}

public sealed class RateCopyConfiguration : IEntityTypeConfiguration<RateCopy>
{
    public void Configure(EntityTypeBuilder<RateCopy> rate)
    {
        rate.ToTable("exchange_rates");
        rate.Property(r => r.From).HasMaxLength(3);
        rate.Property(r => r.To).HasMaxLength(3);
        rate.Property(r => r.Rate).HasPrecision(19, 6);
        rate.Property(r => r.SourceVersion).IsConcurrencyToken();
        rate.HasIndex(r => new { r.TenantId, r.From, r.To, r.Date }).IsUnique();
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
        entry.Property(e => e.SourceType).HasMaxLength(NumberCounter.DocumentTypeMaxLength);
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
            line.Property(l => l.CostCentre).HasMaxLength(JournalEntry.CostCentreMaxLength);
            line.Property(l => l.PartyCode).HasMaxLength(Rules.PartyCodeMaxLength);
            line.Property(l => l.ForeignCurrency).HasMaxLength(3);
            line.Property(l => l.ForeignAmount).HasPrecision(19, 4);
            line.Property(l => l.Rate).HasPrecision(19, 6);
            line.HasIndex(l => l.AccountCode);
            line.HasIndex(l => l.PartyCode);
        });
    }
}

public sealed class PostingRuleConfiguration : IEntityTypeConfiguration<PostingRule>
{
    public void Configure(EntityTypeBuilder<PostingRule> rule)
    {
        rule.ToTable("posting_rules");
        rule.Property(r => r.CompanyCode).HasMaxLength(Rules.CompanyCodeMaxLength);
        rule.Property(r => r.DocumentType).HasMaxLength(PostingRule.KeyMaxLength);
        rule.Property(r => r.Role).HasMaxLength(PostingRule.KeyMaxLength);
        rule.Property(r => r.AccountCode).HasMaxLength(Rules.AccountCodeMaxLength);
        rule.HasIndex(r => new { r.TenantId, r.CompanyCode, r.DocumentType, r.Role }).IsUnique();
    }
}

public sealed class PostingRecordConfiguration : IEntityTypeConfiguration<PostingRecord>
{
    public void Configure(EntityTypeBuilder<PostingRecord> record)
    {
        record.ToTable("posting_requests");
        record.Property(r => r.SourceModule).HasMaxLength(PostingRecord.SourceMaxLength);
        record.Property(r => r.DocumentType).HasMaxLength(PostingRule.KeyMaxLength);
        record.Property(r => r.DocumentId).HasMaxLength(PostingRecord.DocumentIdMaxLength);
        record.Property(r => r.CompanyCode).HasMaxLength(Rules.CompanyCodeMaxLength);
        record.Property(r => r.EntryNumber).HasMaxLength(JournalEntry.NumberMaxLength);
        record.Property(r => r.RejectionCode).HasMaxLength(PostingRecord.CodeMaxLength);
        record.Property(r => r.Reason).HasMaxLength(PostingRecord.ReasonMaxLength);
        record.Property(r => r.Version).IsConcurrencyToken();
        // One row per document, whatever the platform's inbox remembers.
        record.HasIndex(r => new { r.TenantId, r.SourceModule, r.DocumentType, r.DocumentId }).IsUnique();
        record.HasIndex(r => new { r.TenantId, r.CompanyCode, r.Status });
    }
}

public sealed class SalesDocumentConfiguration : IEntityTypeConfiguration<SalesDocument>
{
    public void Configure(EntityTypeBuilder<SalesDocument> document)
    {
        document.ToTable("sales_documents");
        document.Property(d => d.CompanyCode).HasMaxLength(Rules.CompanyCodeMaxLength);
        document.Property(d => d.Currency).HasMaxLength(3);
        document.Property(d => d.Number).HasMaxLength(SalesDocument.NumberMaxLength);
        document.Property(d => d.PartyCode).HasMaxLength(Rules.PartyCodeMaxLength);
        document.Property(d => d.PartyNameEn).HasMaxLength(Rules.NameMaxLength);
        document.Property(d => d.PartyNameAr).HasMaxLength(Rules.NameMaxLength);
        document.Property(d => d.PartyTaxNumber).HasMaxLength(50);
        document.Property(d => d.PaymentTermCode).HasMaxLength(Rules.PartyCodeMaxLength);
        document.Property(d => d.Reference).HasMaxLength(SalesDocument.ReferenceMaxLength);
        document.Property(d => d.Notes).HasMaxLength(SalesDocument.TextMaxLength);
        document.Property(d => d.OriginalNumber).HasMaxLength(SalesDocument.NumberMaxLength);
        document.Property(d => d.EtaStatus).HasMaxLength(12);
        document.Property(d => d.EtaUuid).HasMaxLength(100);
        document.Property(d => d.EtaLongId).HasMaxLength(100);
        document.Property(d => d.EtaShareUrl).HasMaxLength(400);
        document.Property(d => d.EtaReasons).HasMaxLength(SalesDocument.EtaTextMaxLength);
        document.Property(d => d.EntryNumber).HasMaxLength(JournalEntry.NumberMaxLength);
        document.Property(d => d.CreatedBy).HasMaxLength(SalesDocument.UserMaxLength);
        document.Property(d => d.ApprovedBy).HasMaxLength(SalesDocument.UserMaxLength);
        document.Property(d => d.PostedBy).HasMaxLength(SalesDocument.UserMaxLength);
        document.Property(d => d.NetTotal).HasPrecision(19, 4);
        document.Property(d => d.TaxTotal).HasPrecision(19, 4);
        document.Property(d => d.GrossTotal).HasPrecision(19, 4);
        document.Property(d => d.ForeignCurrency).HasMaxLength(3);
        document.Property(d => d.ExchangeRate).HasPrecision(19, 6);
        document.Property(d => d.ForeignNetTotal).HasPrecision(19, 4);
        document.Property(d => d.ForeignTaxTotal).HasPrecision(19, 4);
        document.Property(d => d.ForeignGrossTotal).HasPrecision(19, 4);
        document.Property(d => d.Version).IsConcurrencyToken();
        document.HasIndex(d => new { d.TenantId, d.CompanyCode, d.Date });
        document.HasIndex(d => new { d.TenantId, d.CompanyCode, d.PartyCode });
        document.HasIndex(d => new { d.TenantId, d.CompanyCode, d.OriginalId });
        // Drafts have no number; the locked counter is what keeps numbers apart, as for journal entries.
        document.HasIndex(d => new { d.TenantId, d.CompanyCode, d.Number });

        document.OwnsMany(d => d.Lines, line =>
        {
            line.ToTable("sales_lines");
            line.WithOwner().HasForeignKey("SalesDocumentId");
            line.HasKey(l => l.Id);
            line.Property(l => l.Description).HasMaxLength(SalesDocument.TextMaxLength);
            line.Property(l => l.Quantity).HasPrecision(19, 4);
            line.Property(l => l.UnitPrice).HasPrecision(19, 4);
            line.Property(l => l.DiscountPercent).HasPrecision(7, 2);
            line.Property(l => l.TaxCode).HasMaxLength(Rules.PartyCodeMaxLength);
            line.Property(l => l.TaxRate).HasPrecision(7, 4);
            line.Property(l => l.RevenueAccount).HasMaxLength(Rules.AccountCodeMaxLength);
            line.Property(l => l.Net).HasPrecision(19, 4);
            line.Property(l => l.Tax).HasPrecision(19, 4);
            line.Property(l => l.Total).HasPrecision(19, 4);
            line.Property(l => l.ForeignUnitPrice).HasPrecision(19, 4);
            line.Property(l => l.ForeignNet).HasPrecision(19, 4);
            line.Property(l => l.ForeignTax).HasPrecision(19, 4);
            line.Property(l => l.ForeignTotal).HasPrecision(19, 4);
            line.Property(l => l.OrderNumber).HasMaxLength(SalesOrderCopy.NumberMaxLength);
            line.Property(l => l.OrderUnitPrice).HasPrecision(19, 6);
            line.Property(l => l.ItemCode).HasMaxLength(30);
        });
    }
}

public sealed class PurchaseDocumentConfiguration : IEntityTypeConfiguration<PurchaseDocument>
{
    public void Configure(EntityTypeBuilder<PurchaseDocument> document)
    {
        document.ToTable("purchase_documents");
        document.Property(d => d.CompanyCode).HasMaxLength(Rules.CompanyCodeMaxLength);
        document.Property(d => d.Currency).HasMaxLength(3);
        document.Property(d => d.Number).HasMaxLength(PurchaseDocument.NumberMaxLength);
        document.Property(d => d.PartyCode).HasMaxLength(Rules.PartyCodeMaxLength);
        document.Property(d => d.PartyNameEn).HasMaxLength(Rules.NameMaxLength);
        document.Property(d => d.PartyNameAr).HasMaxLength(Rules.NameMaxLength);
        document.Property(d => d.PartyTaxNumber).HasMaxLength(50);
        document.Property(d => d.PaymentTermCode).HasMaxLength(Rules.PartyCodeMaxLength);
        document.Property(d => d.SupplierNumber).HasMaxLength(PurchaseDocument.SupplierNumberMaxLength);
        document.Property(d => d.Reference).HasMaxLength(PurchaseDocument.ReferenceMaxLength);
        document.Property(d => d.Notes).HasMaxLength(PurchaseDocument.TextMaxLength);
        document.Property(d => d.OriginalNumber).HasMaxLength(PurchaseDocument.NumberMaxLength);
        document.Property(d => d.EntryNumber).HasMaxLength(JournalEntry.NumberMaxLength);
        document.Property(d => d.CreatedBy).HasMaxLength(PurchaseDocument.UserMaxLength);
        document.Property(d => d.ApprovedBy).HasMaxLength(PurchaseDocument.UserMaxLength);
        document.Property(d => d.PostedBy).HasMaxLength(PurchaseDocument.UserMaxLength);
        document.Property(d => d.NetTotal).HasPrecision(19, 4);
        document.Property(d => d.TaxTotal).HasPrecision(19, 4);
        document.Property(d => d.GrossTotal).HasPrecision(19, 4);
        document.Property(d => d.ForeignCurrency).HasMaxLength(3);
        document.Property(d => d.ExchangeRate).HasPrecision(19, 6);
        document.Property(d => d.ForeignNetTotal).HasPrecision(19, 4);
        document.Property(d => d.ForeignTaxTotal).HasPrecision(19, 4);
        document.Property(d => d.ForeignGrossTotal).HasPrecision(19, 4);
        document.Property(d => d.Version).IsConcurrencyToken();
        document.HasIndex(d => new { d.TenantId, d.CompanyCode, d.Date });
        document.HasIndex(d => new { d.TenantId, d.CompanyCode, d.PartyCode });
        document.HasIndex(d => new { d.TenantId, d.CompanyCode, d.OriginalId });
        document.HasIndex(d => new { d.TenantId, d.CompanyCode, d.PartyCode, d.SupplierNumber });
        // Drafts have no number; the locked counter is what keeps numbers apart, as for journal entries.
        document.HasIndex(d => new { d.TenantId, d.CompanyCode, d.Number });

        document.OwnsMany(d => d.Lines, line =>
        {
            line.ToTable("purchase_lines");
            line.WithOwner().HasForeignKey("PurchaseDocumentId");
            line.HasKey(l => l.Id);
            line.Property(l => l.Description).HasMaxLength(PurchaseDocument.TextMaxLength);
            line.Property(l => l.Quantity).HasPrecision(19, 4);
            line.Property(l => l.UnitPrice).HasPrecision(19, 4);
            line.Property(l => l.DiscountPercent).HasPrecision(7, 2);
            line.Property(l => l.TaxCode).HasMaxLength(Rules.PartyCodeMaxLength);
            line.Property(l => l.TaxRate).HasPrecision(7, 4);
            line.Property(l => l.ExpenseAccount).HasMaxLength(Rules.AccountCodeMaxLength);
            line.Property(l => l.ProjectCode).HasMaxLength(Rules.ProjectCodeMaxLength);
            line.Property(l => l.Net).HasPrecision(19, 4);
            line.Property(l => l.Tax).HasPrecision(19, 4);
            line.Property(l => l.Total).HasPrecision(19, 4);
            line.Property(l => l.ForeignUnitPrice).HasPrecision(19, 4);
            line.Property(l => l.ForeignNet).HasPrecision(19, 4);
            line.Property(l => l.ForeignTax).HasPrecision(19, 4);
            line.Property(l => l.ForeignTotal).HasPrecision(19, 4);
            line.Property(l => l.OrderNumber).HasMaxLength(OrderCopy.NumberMaxLength);
            line.Property(l => l.OrderUnitPrice).HasPrecision(19, 6);
        });
    }
}

public sealed class OrderCopyConfiguration : IEntityTypeConfiguration<OrderCopy>
{
    public void Configure(EntityTypeBuilder<OrderCopy> order)
    {
        order.ToTable("purchase_orders");
        order.Property(o => o.CompanyCode).HasMaxLength(Rules.CompanyCodeMaxLength);
        order.Property(o => o.Number).HasMaxLength(OrderCopy.NumberMaxLength);
        order.Property(o => o.Status).HasMaxLength(20);
        order.Property(o => o.SupplierCode).HasMaxLength(Rules.PartyCodeMaxLength);
        order.Property(o => o.Currency).HasMaxLength(3);
        order.HasIndex(o => new { o.TenantId, o.CompanyCode, o.Number }).IsUnique();
        order.OwnsMany(o => o.Lines, line =>
        {
            line.ToTable("purchase_order_lines");
            line.WithOwner().HasForeignKey("OrderCopyId");
            line.HasKey(l => l.Id);
            line.Property(l => l.ItemCode).HasMaxLength(30);
            line.Property(l => l.Quantity).HasPrecision(19, 4);
            line.Property(l => l.UnitPrice).HasPrecision(19, 6);
            line.Property(l => l.ReceivedQuantity).HasPrecision(19, 4);
            line.Property(l => l.BilledQuantity).HasPrecision(19, 4);
        });
        order.Navigation(o => o.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class SalesOrderCopyConfiguration : IEntityTypeConfiguration<SalesOrderCopy>
{
    public void Configure(EntityTypeBuilder<SalesOrderCopy> order)
    {
        order.ToTable("sales_orders");
        order.Property(o => o.CompanyCode).HasMaxLength(Rules.CompanyCodeMaxLength);
        order.Property(o => o.Number).HasMaxLength(SalesOrderCopy.NumberMaxLength);
        order.Property(o => o.Status).HasMaxLength(20);
        order.Property(o => o.CustomerCode).HasMaxLength(Rules.PartyCodeMaxLength);
        order.Property(o => o.Currency).HasMaxLength(3);
        order.HasIndex(o => new { o.TenantId, o.CompanyCode, o.Number }).IsUnique();
        order.OwnsMany(o => o.Lines, line =>
        {
            line.ToTable("sales_order_lines");
            line.WithOwner().HasForeignKey("SalesOrderCopyId");
            line.HasKey(l => l.Id);
            line.Property(l => l.ItemCode).HasMaxLength(30);
            line.Property(l => l.Quantity).HasPrecision(19, 4);
            line.Property(l => l.UnitPrice).HasPrecision(19, 6);
            line.Property(l => l.DeliveredQuantity).HasPrecision(19, 4);
            line.Property(l => l.InvoicedQuantity).HasPrecision(19, 4);
        });
        order.Navigation(o => o.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

public sealed class BankAccountConfiguration : IEntityTypeConfiguration<BankAccount>
{
    public void Configure(EntityTypeBuilder<BankAccount> bank)
    {
        bank.ToTable("bank_accounts");
        bank.Property(b => b.CompanyCode).HasMaxLength(Rules.CompanyCodeMaxLength);
        bank.Property(b => b.Code).HasMaxLength(Rules.AccountCodeMaxLength);
        bank.Property(b => b.NameEn).HasMaxLength(Rules.NameMaxLength);
        bank.Property(b => b.NameAr).HasMaxLength(Rules.NameMaxLength);
        bank.Property(b => b.AccountCode).HasMaxLength(Rules.AccountCodeMaxLength);
        bank.Property(b => b.AccountNumber).HasMaxLength(BankAccount.AccountNumberMaxLength);
        bank.Property(b => b.Version).IsConcurrencyToken();
        bank.HasIndex(b => new { b.TenantId, b.CompanyCode, b.Code }).IsUnique();
        bank.HasIndex(b => new { b.TenantId, b.CompanyCode, b.AccountCode }).IsUnique();
    }
}

public sealed class BankRuleConfiguration : IEntityTypeConfiguration<BankRule>
{
    public void Configure(EntityTypeBuilder<BankRule> rule)
    {
        rule.ToTable("bank_rules");
        rule.Property(r => r.CompanyCode).HasMaxLength(Rules.CompanyCodeMaxLength);
        rule.Property(r => r.BankAccountCode).HasMaxLength(Rules.AccountCodeMaxLength);
        rule.Property(r => r.Contains).HasMaxLength(BankRule.ContainsMaxLength);
        rule.Property(r => r.AccountCode).HasMaxLength(Rules.AccountCodeMaxLength);
        rule.Property(r => r.Description).HasMaxLength(BankRule.DescriptionMaxLength);
        rule.Property(r => r.Version).IsConcurrencyToken();
        rule.HasIndex(r => new { r.TenantId, r.CompanyCode, r.BankAccountCode });
    }
}

public sealed class TreasuryDocumentConfiguration : IEntityTypeConfiguration<TreasuryDocument>
{
    public void Configure(EntityTypeBuilder<TreasuryDocument> document)
    {
        document.ToTable("treasury_documents");
        document.Property(d => d.CompanyCode).HasMaxLength(Rules.CompanyCodeMaxLength);
        document.Property(d => d.Currency).HasMaxLength(3);
        document.Property(d => d.Number).HasMaxLength(TreasuryDocument.NumberMaxLength);
        document.Property(d => d.BankAccountCode).HasMaxLength(Rules.AccountCodeMaxLength);
        document.Property(d => d.PartyCode).HasMaxLength(Rules.PartyCodeMaxLength);
        document.Property(d => d.PartyNameEn).HasMaxLength(Rules.NameMaxLength);
        document.Property(d => d.PartyNameAr).HasMaxLength(Rules.NameMaxLength);
        document.Property(d => d.PartyTaxNumber).HasMaxLength(50);
        document.Property(d => d.Amount).HasPrecision(19, 4);
        document.Property(d => d.WithholdingCode).HasMaxLength(Rules.PartyCodeMaxLength);
        document.Property(d => d.WithholdingRate).HasPrecision(7, 4);
        document.Property(d => d.WithholdingBase).HasPrecision(19, 4);
        document.Property(d => d.WithholdingAmount).HasPrecision(19, 4);
        document.Property(d => d.Reference).HasMaxLength(TreasuryDocument.ReferenceMaxLength);
        document.Property(d => d.Notes).HasMaxLength(TreasuryDocument.TextMaxLength);
        document.Property(d => d.EntryNumber).HasMaxLength(JournalEntry.NumberMaxLength);
        document.Property(d => d.CreatedBy).HasMaxLength(TreasuryDocument.UserMaxLength);
        document.Property(d => d.ApprovedBy).HasMaxLength(TreasuryDocument.UserMaxLength);
        document.Property(d => d.PostedBy).HasMaxLength(TreasuryDocument.UserMaxLength);
        document.Property(d => d.Version).IsConcurrencyToken();
        document.Ignore(d => d.Settled);
        document.Ignore(d => d.Allocated);
        document.Ignore(d => d.Advance);
        document.HasIndex(d => new { d.TenantId, d.CompanyCode, d.Date });
        document.HasIndex(d => new { d.TenantId, d.CompanyCode, d.PartyCode });
        document.HasIndex(d => new { d.TenantId, d.CompanyCode, d.Number });

        document.OwnsMany(d => d.Allocations, part =>
        {
            part.ToTable("treasury_allocations");
            part.WithOwner().HasForeignKey("TreasuryDocumentId");
            part.HasKey(a => a.Id);
            part.Property(a => a.DocumentNumber).HasMaxLength(TreasuryDocument.NumberMaxLength);
            part.Property(a => a.Amount).HasPrecision(19, 4);
            part.HasIndex(a => a.DocumentId);
        });
    }
}

public sealed class BankStatementConfiguration : IEntityTypeConfiguration<BankStatement>
{
    public void Configure(EntityTypeBuilder<BankStatement> statement)
    {
        statement.ToTable("bank_statements");
        statement.Property(s => s.CompanyCode).HasMaxLength(Rules.CompanyCodeMaxLength);
        statement.Property(s => s.BankAccountCode).HasMaxLength(Rules.AccountCodeMaxLength);
        statement.Property(s => s.FileName).HasMaxLength(BankStatement.FileNameMaxLength);
        statement.Property(s => s.FileHash).HasMaxLength(64);
        statement.Property(s => s.ImportedBy).HasMaxLength(200);
        statement.Property(s => s.SignedBy).HasMaxLength(200);
        statement.Property(s => s.ReopenedBy).HasMaxLength(200);
        statement.Property(s => s.SignedNote).HasMaxLength(BankStatement.NoteMaxLength);
        statement.Property(s => s.ReopenedReason).HasMaxLength(BankStatement.NoteMaxLength);
        statement.Property(s => s.SignedDifference).HasPrecision(18, 2);
        statement.Ignore(s => s.IsSigned);
        statement.Property(s => s.OpeningBalance).HasPrecision(18, 2);
        statement.Property(s => s.ClosingBalance).HasPrecision(18, 2);
        statement.Property(s => s.Version).IsConcurrencyToken();
        statement.Ignore(s => s.HasMatches);
        statement.HasIndex(s => new { s.TenantId, s.CompanyCode, s.BankAccountCode, s.FileHash }).IsUnique();

        statement.OwnsMany(s => s.Lines, line =>
        {
            line.ToTable("bank_statement_lines");
            line.WithOwner().HasForeignKey("BankStatementId");
            line.HasKey(l => l.Id);
            line.Property(l => l.Description).HasMaxLength(BankStatement.DescriptionMaxLength);
            line.Property(l => l.Reference).HasMaxLength(BankStatement.ReferenceMaxLength);
            line.Property(l => l.Amount).HasPrecision(19, 4);
            line.Property(l => l.MatchedBy).HasMaxLength(200);
            line.HasIndex(l => l.MatchedLineId);
            line.OwnsMany(l => l.Extra, extra =>
            {
                extra.ToTable("bank_statement_line_matches");
                extra.WithOwner().HasForeignKey("StatementLineId");
                extra.HasKey(e => e.Id);
                extra.HasIndex(e => e.JournalLineId);
            });
            line.Ignore(l => l.MatchedLineIds);
        });
    }
}
