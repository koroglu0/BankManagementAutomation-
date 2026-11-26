using BankManagement.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace BankManagement.DataAccess.Configurations;

/// <summary>Müşteri kalıtımı: Table-Per-Type (customers / individual_customers / corporate_customers).</summary>
public class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable("customers");
        builder.UseTptMappingStrategy();
        builder.HasKey(c => c.Id);

        builder.Property(c => c.CustomerNo)
               .HasMaxLength(10)
               .HasDefaultValueSql("nextval('bank.customer_no_seq')::text")
               .ValueGeneratedOnAdd();
        builder.HasIndex(c => c.CustomerNo).IsUnique();

        builder.Property(c => c.CustomerType).HasConversion<string>().HasMaxLength(12);
        builder.Property(c => c.Status).HasConversion<string>().HasMaxLength(10);
        builder.Property(c => c.Phone).HasMaxLength(20).IsRequired();
        builder.Property(c => c.Email).HasMaxLength(120);
        builder.Property(c => c.Address).HasMaxLength(250);
        builder.Property(c => c.City).HasMaxLength(50);

        builder.HasOne(c => c.Branch)
               .WithMany()
               .HasForeignKey(c => c.BranchId)
               .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(c => c.CreatedBy)
               .WithMany()
               .HasForeignKey(c => c.CreatedByUserId)
               .OnDelete(DeleteBehavior.Restrict);
    }
}

public class IndividualCustomerConfiguration : IEntityTypeConfiguration<IndividualCustomer>
{
    public void Configure(EntityTypeBuilder<IndividualCustomer> builder)
    {
        builder.ToTable("individual_customers");
        builder.Property(c => c.NationalId).HasMaxLength(11).IsFixedLength().IsRequired();
        builder.Property(c => c.FirstName).HasMaxLength(50).IsRequired();
        builder.Property(c => c.LastName).HasMaxLength(50).IsRequired();
        builder.Property(c => c.Occupation).HasMaxLength(80);
        builder.Property(c => c.MonthlyIncome).HasPrecision(18, 2);
        builder.HasIndex(c => c.NationalId).IsUnique();
    }
}

public class CorporateCustomerConfiguration : IEntityTypeConfiguration<CorporateCustomer>
{
    public void Configure(EntityTypeBuilder<CorporateCustomer> builder)
    {
        builder.ToTable("corporate_customers");
        builder.Property(c => c.TaxNo).HasMaxLength(10).IsFixedLength().IsRequired();
        builder.Property(c => c.CompanyName).HasMaxLength(150).IsRequired();
        builder.Property(c => c.TaxOffice).HasMaxLength(80).IsRequired();
        builder.Property(c => c.ContactPerson).HasMaxLength(100);
        builder.HasIndex(c => c.TaxNo).IsUnique();
    }
}

/// <summary>bank.v_customer_overview görünümü (anahtarsız).</summary>
public class CustomerOverviewConfiguration : IEntityTypeConfiguration<CustomerOverview>
{
    public void Configure(EntityTypeBuilder<CustomerOverview> builder)
    {
        builder.HasNoKey();
        builder.ToView("v_customer_overview");
        builder.Property(c => c.CustomerType).HasConversion<string>();
        builder.Property(c => c.Status).HasConversion<string>();
        builder.Property(c => c.TotalTryBalance).HasPrecision(18, 2);
    }
}
