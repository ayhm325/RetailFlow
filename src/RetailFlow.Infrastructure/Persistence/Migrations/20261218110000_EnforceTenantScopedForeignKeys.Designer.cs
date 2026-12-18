using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RetailFlow.Infrastructure.Persistence;

#nullable disable

namespace RetailFlow.Infrastructure.Persistence.Migrations;

[DbContext(typeof(RetailFlowDbContext))]
[Migration("20261218110000_EnforceTenantScopedForeignKeys")]
public partial class EnforceTenantScopedForeignKeys
{
    protected override void BuildTargetModel(ModelBuilder modelBuilder)
    {
#pragma warning disable 612, 618
            modelBuilder
                .HasAnnotation("ProductVersion", "10.0.16")
                .HasAnnotation("Relational:MaxIdentifierLength", 128);

            SqlServerModelBuilderExtensions.UseIdentityColumns(modelBuilder);

            modelBuilder.Entity("Microsoft.AspNetCore.DataProtection.EntityFrameworkCore.DataProtectionKey", b =>
                {
                    b.Property<int>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("int");

                    SqlServerPropertyBuilderExtensions.UseIdentityColumn(b.Property<int>("Id"));

                    b.Property<string>("FriendlyName")
                        .HasColumnType("nvarchar(max)");

                    b.Property<string>("Xml")
                        .HasColumnType("nvarchar(max)");

                    b.HasKey("Id");

                    b.ToTable("DataProtectionKeys");
                });

            modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityRoleClaim<System.Guid>", b =>
                {
                    b.Property<int>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("int");

                    SqlServerPropertyBuilderExtensions.UseIdentityColumn(b.Property<int>("Id"));

                    b.Property<string>("ClaimType")
                        .HasColumnType("nvarchar(max)");

                    b.Property<string>("ClaimValue")
                        .HasColumnType("nvarchar(max)");

                    b.Property<Guid>("RoleId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("Id");

                    b.HasIndex("RoleId");

                    b.ToTable("AspNetRoleClaims", (string)null);
                });

            modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserClaim<System.Guid>", b =>
                {
                    b.Property<int>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("int");

                    SqlServerPropertyBuilderExtensions.UseIdentityColumn(b.Property<int>("Id"));

                    b.Property<string>("ClaimType")
                        .HasColumnType("nvarchar(max)");

                    b.Property<string>("ClaimValue")
                        .HasColumnType("nvarchar(max)");

                    b.Property<Guid>("UserId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("Id");

                    b.HasIndex("UserId");

                    b.ToTable("AspNetUserClaims", (string)null);
                });

            modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserLogin<System.Guid>", b =>
                {
                    b.Property<string>("LoginProvider")
                        .HasColumnType("nvarchar(450)");

                    b.Property<string>("ProviderKey")
                        .HasColumnType("nvarchar(450)");

                    b.Property<string>("ProviderDisplayName")
                        .HasColumnType("nvarchar(max)");

                    b.Property<Guid>("UserId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("LoginProvider", "ProviderKey");

                    b.HasIndex("UserId");

                    b.ToTable("AspNetUserLogins", (string)null);
                });

            modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserRole<System.Guid>", b =>
                {
                    b.Property<Guid>("UserId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("RoleId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("UserId", "RoleId");

                    b.HasIndex("RoleId");

                    b.ToTable("AspNetUserRoles", (string)null);
                });

            modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserToken<System.Guid>", b =>
                {
                    b.Property<Guid>("UserId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("LoginProvider")
                        .HasColumnType("nvarchar(450)");

                    b.Property<string>("Name")
                        .HasColumnType("nvarchar(450)");

                    b.Property<string>("Value")
                        .HasColumnType("nvarchar(max)");

                    b.HasKey("UserId", "LoginProvider", "Name");

                    b.ToTable("AspNetUserTokens", (string)null);
                });

            modelBuilder.Entity("RetailFlow.Domain.Catalog.Brand", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("Description")
                        .HasMaxLength(500)
                        .HasColumnType("nvarchar(500)");

                    b.Property<bool>("IsActive")
                        .HasColumnType("bit");

                    b.Property<string>("LogoUrl")
                        .HasMaxLength(1000)
                        .HasColumnType("nvarchar(1000)");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(120)
                        .HasColumnType("nvarchar(120)");

                    b.Property<byte[]>("RowVersion")
                        .IsConcurrencyToken()
                        .IsRequired()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("rowversion");

                    b.Property<string>("Slug")
                        .IsRequired()
                        .HasMaxLength(120)
                        .HasColumnType("nvarchar(120)");

                    b.Property<int>("SortOrder")
                        .HasColumnType("int");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("Id");

                    b.HasAlternateKey("StoreId", "Id")
                        .HasName("AK_Brands_StoreId_Id");

                    b.HasIndex("StoreId", "Slug")
                        .IsUnique()
                        .HasDatabaseName("UX_Brands_StoreId_Slug");

                    b.HasIndex("StoreId", "IsActive", "SortOrder", "Name", "Id")
                        .HasDatabaseName("IX_Brands_StoreId_IsActive_SortOrder_Name_Id");

                    b.ToTable("Brands", null, t =>
                        {
                            t.HasCheckConstraint("CK_Brands_SortOrder_NonNegative", "[SortOrder] >= 0");
                        });
                });

            modelBuilder.Entity("RetailFlow.Domain.Catalog.Category", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("Description")
                        .HasMaxLength(500)
                        .HasColumnType("nvarchar(500)");

                    b.Property<string>("IconKey")
                        .HasMaxLength(80)
                        .HasColumnType("nvarchar(80)");

                    b.Property<string>("ImageUrl")
                        .HasMaxLength(1000)
                        .HasColumnType("nvarchar(1000)");

                    b.Property<bool>("IsActive")
                        .HasColumnType("bit");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(150)
                        .HasColumnType("nvarchar(150)");

                    b.Property<string>("NameAr")
                        .HasMaxLength(150)
                        .HasColumnType("nvarchar(150)");

                    b.Property<Guid?>("ParentCategoryId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<byte[]>("RowVersion")
                        .IsConcurrencyToken()
                        .IsRequired()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("rowversion");

                    b.Property<string>("Slug")
                        .IsRequired()
                        .HasMaxLength(100)
                        .HasColumnType("nvarchar(100)");

                    b.Property<int>("SortOrder")
                        .HasColumnType("int");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("Id");

                    b.HasAlternateKey("StoreId", "Id")
                        .HasName("AK_Categories_StoreId_Id");

                    b.HasIndex("StoreId", "Slug")
                        .IsUnique()
                        .HasDatabaseName("UX_Categories_StoreId_Slug");

                    b.HasIndex("StoreId", "ParentCategoryId", "IsActive", "SortOrder", "Id")
                        .HasDatabaseName("IX_Categories_StoreId_ParentCategoryId_IsActive_SortOrder_Id");

                    b.ToTable("Categories", null, t =>
                        {
                            t.HasCheckConstraint("CK_Categories_SortOrder_NonNegative", "[SortOrder] >= 0");
                        });
                });

            modelBuilder.Entity("RetailFlow.Domain.Catalog.CustomerSavedProduct", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uniqueidentifier");

                    b.Property<DateTimeOffset>("CreatedAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<Guid>("CustomerId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("ProductId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("Id");

                    b.HasIndex("StoreId", "ProductId");

                    b.HasIndex("StoreId", "CustomerId", "CreatedAtUtc")
                        .HasDatabaseName("IX_CustomerSavedProducts_StoreId_CustomerId_CreatedAtUtc");

                    b.HasIndex("StoreId", "CustomerId", "ProductId")
                        .IsUnique()
                        .HasDatabaseName("UX_CustomerSavedProducts_StoreId_CustomerId_ProductId");

                    b.ToTable("CustomerSavedProducts", (string)null);
                });

            modelBuilder.Entity("RetailFlow.Domain.Catalog.Product", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid?>("BrandId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("CategoryId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<decimal?>("CompareAtPrice")
                        .HasPrecision(19, 4)
                        .HasColumnType("decimal(19,4)");

                    b.Property<DateTimeOffset>("CreatedAtUtc")
                        .HasPrecision(3)
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<string>("Description")
                        .HasMaxLength(2000)
                        .HasColumnType("nvarchar(2000)");

                    b.Property<bool>("HasVariants")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("bit")
                        .HasDefaultValue(false);

                    b.Property<bool>("IsFeatured")
                        .HasColumnType("bit");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(200)
                        .HasColumnType("nvarchar(200)");

                    b.Property<decimal>("Price")
                        .HasPrecision(19, 4)
                        .HasColumnType("decimal(19,4)");

                    b.Property<byte[]>("RowVersion")
                        .IsConcurrencyToken()
                        .IsRequired()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("rowversion");

                    b.Property<string>("Sku")
                        .HasMaxLength(64)
                        .HasColumnType("nvarchar(64)");

                    b.Property<short>("Status")
                        .HasColumnType("smallint");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("Warranty")
                        .HasMaxLength(200)
                        .HasColumnType("nvarchar(200)");

                    b.HasKey("Id");

                    b.HasAlternateKey("StoreId", "Id")
                        .HasName("AK_Products_StoreId_Id");

                    b.HasIndex("StoreId", "CategoryId");

                    b.HasIndex("StoreId", "Sku")
                        .IsUnique()
                        .HasDatabaseName("UX_Products_StoreId_Sku")
                        .HasFilter("[Sku] IS NOT NULL");

                    b.HasIndex("StoreId", "Status", "CategoryId")
                        .HasDatabaseName("IX_Products_StoreId_Status_CategoryId");

                    b.HasIndex("StoreId", "BrandId", "Status", "Id")
                        .HasDatabaseName("IX_Products_StoreId_BrandId_Status_Id");

                    b.HasIndex("StoreId", "Status", "CreatedAtUtc", "Id")
                        .IsDescending(false, false, true, false)
                        .HasDatabaseName("IX_Products_StoreId_Status_CreatedAtUtc_Id");

                    b.HasIndex("StoreId", "Status", "Price", "Id")
                        .HasDatabaseName("IX_Products_StoreId_Status_Price_Id");

                    b.HasIndex("StoreId", "Status", "IsFeatured", "CreatedAtUtc", "Id")
                        .IsDescending(false, false, false, true, false)
                        .HasDatabaseName("IX_Products_StoreId_Status_IsFeatured_CreatedAtUtc_Id");

                    b.ToTable("Products", null, t =>
                        {
                            t.HasTrigger("TR_Products_ProductSkuRegistry");

                            t.HasCheckConstraint("CK_Products_CompareAtPrice_GreaterThanPrice", "[CompareAtPrice] IS NULL OR [CompareAtPrice] > [Price]");

                            t.HasCheckConstraint("CK_Products_Price_NonNegative", "[Price] >= 0");

                            t.HasCheckConstraint("CK_Products_Status", "[Status] IN (1, 2, 3)");
                        });

                    b.HasAnnotation("SqlServer:UseSqlOutputClause", false);
                });

            modelBuilder.Entity("RetailFlow.Domain.Catalog.ProductImage", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("AltText")
                        .HasMaxLength(250)
                        .HasColumnType("nvarchar(250)");

                    b.Property<string>("ImageUrl")
                        .IsRequired()
                        .HasMaxLength(1000)
                        .HasColumnType("nvarchar(1000)");

                    b.Property<Guid>("ProductId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<int>("SortOrder")
                        .HasColumnType("int");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("Id");

                    b.HasIndex("StoreId", "ProductId", "SortOrder")
                        .IsUnique()
                        .HasDatabaseName("UX_ProductImages_StoreId_ProductId_SortOrder");

                    b.ToTable("ProductImages", (string)null);
                });

            modelBuilder.Entity("RetailFlow.Domain.Catalog.ProductOption", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(80)
                        .HasColumnType("nvarchar(80)");

                    b.Property<string>("NormalizedName")
                        .IsRequired()
                        .HasMaxLength(80)
                        .HasColumnType("nvarchar(80)");

                    b.Property<Guid>("ProductId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<int>("SortOrder")
                        .HasColumnType("int");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("Id");

                    b.HasAlternateKey("StoreId", "ProductId", "Id")
                        .HasName("AK_ProductOptions_StoreId_ProductId_Id");

                    b.HasIndex("StoreId", "ProductId", "NormalizedName")
                        .IsUnique()
                        .HasDatabaseName("UX_ProductOptions_StoreId_ProductId_NormalizedName");

                    b.ToTable("ProductOptions", null, t =>
                        {
                            t.HasCheckConstraint("CK_ProductOptions_SortOrder_NonNegative", "[SortOrder] >= 0");
                        });
                });

            modelBuilder.Entity("RetailFlow.Domain.Catalog.ProductSpecification", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("GroupName")
                        .IsRequired()
                        .HasMaxLength(100)
                        .HasColumnType("nvarchar(100)");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(100)
                        .HasColumnType("nvarchar(100)");

                    b.Property<Guid>("ProductId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<int>("SortOrder")
                        .HasColumnType("int");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("Value")
                        .IsRequired()
                        .HasMaxLength(500)
                        .HasColumnType("nvarchar(500)");

                    b.HasKey("Id");

                    b.HasIndex("StoreId", "GroupName", "Name", "Value")
                        .HasDatabaseName("IX_ProductSpecifications_StoreId_GroupName_Name_Value");

                    b.HasIndex("StoreId", "ProductId", "GroupName", "Name")
                        .IsUnique()
                        .HasDatabaseName("UX_ProductSpecifications_StoreId_ProductId_GroupName_Name");

                    b.HasIndex("StoreId", "ProductId", "GroupName", "SortOrder", "Id")
                        .HasDatabaseName("IX_ProductSpecifications_StoreId_ProductId_GroupName_SortOrder_Id");

                    b.ToTable("ProductSpecifications", null, t =>
                        {
                            t.HasCheckConstraint("CK_ProductSpecifications_SortOrder_NonNegative", "[SortOrder] >= 0");
                        });
                });

            modelBuilder.Entity("RetailFlow.Domain.Catalog.ProductVariant", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("CombinationKey")
                        .IsRequired()
                        .HasMaxLength(400)
                        .HasColumnType("nvarchar(400)");

                    b.Property<bool>("IsActive")
                        .HasColumnType("bit");

                    b.Property<string>("OptionSummary")
                        .IsRequired()
                        .HasMaxLength(400)
                        .HasColumnType("nvarchar(400)");

                    b.Property<decimal?>("Price")
                        .HasPrecision(19, 4)
                        .HasColumnType("decimal(19,4)");

                    b.Property<Guid>("ProductId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<byte[]>("RowVersion")
                        .IsConcurrencyToken()
                        .IsRequired()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("rowversion");

                    b.Property<string>("Sku")
                        .HasMaxLength(64)
                        .HasColumnType("nvarchar(64)");

                    b.Property<int>("SortOrder")
                        .HasColumnType("int");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("Id");

                    b.HasAlternateKey("StoreId", "Id")
                        .HasName("AK_ProductVariants_StoreId_Id");

                    b.HasAlternateKey("StoreId", "ProductId", "Id")
                        .HasName("AK_ProductVariants_StoreId_ProductId_Id");

                    b.HasIndex("StoreId", "Sku")
                        .IsUnique()
                        .HasDatabaseName("UX_ProductVariants_StoreId_Sku")
                        .HasFilter("[Sku] IS NOT NULL");

                    b.HasIndex("StoreId", "ProductId", "CombinationKey")
                        .IsUnique()
                        .HasDatabaseName("UX_ProductVariants_StoreId_ProductId_CombinationKey");

                    b.ToTable("ProductVariants", null, t =>
                        {
                            t.HasTrigger("TR_ProductVariants_ProductSkuRegistry");

                            t.HasCheckConstraint("CK_ProductVariants_Price_NonNegative", "[Price] IS NULL OR [Price] >= 0");

                            t.HasCheckConstraint("CK_ProductVariants_SortOrder_NonNegative", "[SortOrder] >= 0");
                        });

                    b.HasAnnotation("SqlServer:UseSqlOutputClause", false);
                });

            modelBuilder.Entity("RetailFlow.Domain.Catalog.ProductVariantOptionValue", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("NormalizedValue")
                        .IsRequired()
                        .HasMaxLength(100)
                        .HasColumnType("nvarchar(100)");

                    b.Property<Guid>("OptionId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("ProductId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("Value")
                        .IsRequired()
                        .HasMaxLength(100)
                        .HasColumnType("nvarchar(100)");

                    b.Property<Guid>("VariantId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("Id");

                    b.HasIndex("StoreId", "ProductId", "OptionId");

                    b.HasIndex("StoreId", "ProductId", "VariantId");

                    b.HasIndex("StoreId", "VariantId", "OptionId")
                        .IsUnique()
                        .HasDatabaseName("UX_ProductVariantOptionValues_StoreId_VariantId_OptionId");

                    b.ToTable("ProductVariantOptionValues", (string)null);
                });

            modelBuilder.Entity("RetailFlow.Domain.Currencies.Currency", b =>
                {
                    b.Property<string>("Code")
                        .HasMaxLength(3)
                        .IsUnicode(false)
                        .HasColumnType("char(3)")
                        .IsFixedLength();

                    b.Property<bool>("IsActive")
                        .HasColumnType("bit");

                    b.Property<byte>("MinorUnit")
                        .HasColumnType("tinyint");

                    b.Property<string>("NumericCode")
                        .IsRequired()
                        .HasMaxLength(3)
                        .IsUnicode(false)
                        .HasColumnType("char(3)")
                        .IsFixedLength();

                    b.HasKey("Code");

                    b.HasIndex("NumericCode")
                        .IsUnique()
                        .HasDatabaseName("UX_Currencies_NumericCode");

                    b.ToTable("Currencies", null, t =>
                        {
                            t.HasCheckConstraint("CK_Currencies_Code_Format", "LEN([Code]) = 3 AND [Code] COLLATE Latin1_General_BIN2 NOT LIKE '%[^A-Z]%'");

                            t.HasCheckConstraint("CK_Currencies_MinorUnit_Range", "[MinorUnit] >= 0 AND [MinorUnit] <= 4");

                            t.HasCheckConstraint("CK_Currencies_NumericCode_Format", "LEN([NumericCode]) = 3 AND [NumericCode] NOT LIKE '%[^0-9]%'");
                        });

                    b.HasData(
                        new
                        {
                            Code = "JOD",
                            IsActive = true,
                            MinorUnit = (byte)3,
                            NumericCode = "400"
                        },
                        new
                        {
                            Code = "KWD",
                            IsActive = true,
                            MinorUnit = (byte)3,
                            NumericCode = "414"
                        },
                        new
                        {
                            Code = "SAR",
                            IsActive = true,
                            MinorUnit = (byte)2,
                            NumericCode = "682"
                        },
                        new
                        {
                            Code = "AED",
                            IsActive = true,
                            MinorUnit = (byte)2,
                            NumericCode = "784"
                        },
                        new
                        {
                            Code = "USD",
                            IsActive = true,
                            MinorUnit = (byte)2,
                            NumericCode = "840"
                        },
                        new
                        {
                            Code = "EUR",
                            IsActive = true,
                            MinorUnit = (byte)2,
                            NumericCode = "978"
                        },
                        new
                        {
                            Code = "GBP",
                            IsActive = true,
                            MinorUnit = (byte)2,
                            NumericCode = "826"
                        },
                        new
                        {
                            Code = "JPY",
                            IsActive = true,
                            MinorUnit = (byte)0,
                            NumericCode = "392"
                        });
                });

            modelBuilder.Entity("RetailFlow.Domain.Finance.CashReconciliationSession", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<DateTimeOffset?>("ClosedAtUtc")
                        .HasColumnType("datetimeoffset");

                    b.Property<Guid?>("ClosedByUserId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<decimal>("CountedRemittedAmount")
                        .HasPrecision(18, 3)
                        .HasColumnType("decimal(18,3)");

                    b.Property<string>("CurrencyCode")
                        .IsRequired()
                        .HasMaxLength(8)
                        .HasColumnType("nvarchar(8)");

                    b.Property<decimal>("ExpectedAmount")
                        .HasPrecision(18, 3)
                        .HasColumnType("decimal(18,3)");

                    b.Property<DateTimeOffset>("OpenedAtUtc")
                        .HasColumnType("datetimeoffset");

                    b.Property<Guid>("OpenedByUserId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<byte[]>("RowVersion")
                        .IsConcurrencyToken()
                        .IsRequired()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("rowversion");

                    b.Property<string>("SessionReference")
                        .IsRequired()
                        .HasMaxLength(60)
                        .HasColumnType("nvarchar(60)");

                    b.Property<byte>("Status")
                        .HasColumnType("tinyint");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<decimal>("VarianceAmount")
                        .HasPrecision(18, 3)
                        .HasColumnType("decimal(18,3)");

                    b.Property<string>("VarianceReason")
                        .HasMaxLength(500)
                        .HasColumnType("nvarchar(500)");

                    b.HasKey("Id");

                    b.HasAlternateKey("StoreId", "Id")
                        .HasName("AK_CashReconciliationSessions_StoreId_Id");

                    b.HasIndex("StoreId", "SessionReference")
                        .IsUnique()
                        .HasDatabaseName("UX_CashReconciliationSessions_StoreId_SessionReference");

                    b.HasIndex("StoreId", "Status", "OpenedAtUtc")
                        .HasDatabaseName("IX_CashReconciliationSessions_StoreId_Status_OpenedAtUtc");

                    b.ToTable("CashReconciliationSessions", null, t =>
                        {
                            t.HasCheckConstraint("CK_CashReconciliationSessions_Counted_NonNegative", "[CountedRemittedAmount] >= 0");
                        });
                });

            modelBuilder.Entity("RetailFlow.Domain.Finance.CodCollectionLedgerEntry", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("ActorUserId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid?>("CashSessionId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<decimal>("CollectedAmount")
                        .HasPrecision(18, 3)
                        .HasColumnType("decimal(18,3)");

                    b.Property<string>("CollectionReference")
                        .IsRequired()
                        .HasMaxLength(80)
                        .HasColumnType("nvarchar(80)");

                    b.Property<string>("CurrencyCode")
                        .IsRequired()
                        .HasMaxLength(8)
                        .HasColumnType("nvarchar(8)");

                    b.Property<byte>("EntryType")
                        .HasColumnType("tinyint");

                    b.Property<decimal>("ExpectedAmount")
                        .HasPrecision(18, 3)
                        .HasColumnType("decimal(18,3)");

                    b.Property<string>("IdempotencyKey")
                        .HasMaxLength(100)
                        .HasColumnType("nvarchar(100)");

                    b.Property<DateTimeOffset>("OccurredAtUtc")
                        .HasColumnType("datetimeoffset");

                    b.Property<Guid>("OrderId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid?>("ParentEntryId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("Reason")
                        .HasMaxLength(500)
                        .HasColumnType("nvarchar(500)");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("Id");

                    b.HasAlternateKey("StoreId", "Id")
                        .HasName("AK_CodCollectionLedger_StoreId_Id");

                    b.HasIndex("StoreId", "CashSessionId")
                        .HasDatabaseName("IX_CodCollectionLedger_StoreId_CashSessionId");

                    b.HasIndex("StoreId", "ParentEntryId")
                        .HasDatabaseName("IX_CodCollectionLedger_StoreId_ParentEntryId");

                    b.HasIndex("StoreId", "CollectionReference")
                        .IsUnique()
                        .HasDatabaseName("UX_CodCollectionLedger_StoreId_CollectionReference");

                    b.HasIndex("StoreId", "IdempotencyKey")
                        .IsUnique()
                        .HasDatabaseName("UX_CodCollectionLedger_StoreId_IdempotencyKey")
                        .HasFilter("[IdempotencyKey] IS NOT NULL");

                    b.HasIndex("StoreId", "OrderId", "OccurredAtUtc")
                        .HasDatabaseName("IX_CodCollectionLedger_StoreId_OrderId_OccurredAtUtc");

                    b.ToTable("CodCollectionLedgerEntries", (string)null);
                });

            modelBuilder.Entity("RetailFlow.Domain.Fulfillment.DeliveryZone", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uniqueidentifier");

                    b.Property<DateTimeOffset>("CreatedAtUtc")
                        .HasPrecision(3)
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<decimal>("FlatFee")
                        .HasPrecision(19, 4)
                        .HasColumnType("decimal(19,4)");

                    b.Property<bool>("IsEnabled")
                        .HasColumnType("bit");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(200)
                        .HasColumnType("nvarchar(200)");

                    b.Property<string>("NormalizedName")
                        .IsRequired()
                        .HasMaxLength(200)
                        .HasColumnType("nvarchar(200)");

                    b.Property<byte[]>("RowVersion")
                        .IsConcurrencyToken()
                        .IsRequired()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("rowversion");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("Id");

                    b.HasAlternateKey("StoreId", "Id")
                        .HasName("AK_DeliveryZones_StoreId_Id");

                    b.HasIndex("StoreId", "NormalizedName")
                        .IsUnique()
                        .HasDatabaseName("UX_DeliveryZones_StoreId_NormalizedName");

                    b.ToTable("DeliveryZones", null, t =>
                        {
                            t.HasCheckConstraint("CK_DeliveryZones_FlatFee_NonNegative", "[FlatFee] >= 0");
                        });
                });

            modelBuilder.Entity("RetailFlow.Domain.Identity.MerchantInvitation", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<DateTimeOffset?>("AcceptedAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<Guid?>("AcceptedUserId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<DateTimeOffset>("CreatedAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<DateTimeOffset>("ExpiresAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<string>("IntendedEmail")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("nvarchar(256)");

                    b.Property<Guid>("InvitedByUserId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("NormalizedEmail")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("nvarchar(256)");

                    b.Property<string>("ProtectedDeliveryToken")
                        .HasMaxLength(1024)
                        .HasColumnType("nvarchar(1024)");

                    b.Property<DateTimeOffset?>("RevokedAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<int>("Role")
                        .HasColumnType("int");

                    b.Property<byte[]>("RowVersion")
                        .IsConcurrencyToken()
                        .IsRequired()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("rowversion");

                    b.Property<byte>("Status")
                        .HasColumnType("tinyint");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<byte[]>("TokenHash")
                        .IsRequired()
                        .HasColumnType("binary(32)");

                    b.HasKey("Id")
                        .HasName("PK_MerchantInvitations");

                    b.HasIndex("TokenHash")
                        .HasDatabaseName("IX_MerchantInvitations_TokenHash");

                    b.HasIndex("StoreId", "NormalizedEmail")
                        .IsUnique()
                        .HasDatabaseName("UX_MerchantInvitations_StoreId_NormalizedEmail_Pending")
                        .HasFilter("[Status] = 1");

                    b.HasIndex("StoreId", "Status")
                        .HasDatabaseName("IX_MerchantInvitations_StoreId_Status");

                    b.ToTable("MerchantInvitations", null, t =>
                        {
                            t.HasCheckConstraint("CK_MerchantInvitations_Role", "[Role] = 2");

                            t.HasCheckConstraint("CK_MerchantInvitations_Status", "[Status] IN (1, 2, 3, 4)");

                            t.HasCheckConstraint("CK_MerchantInvitations_TokenHash_Len", "DATALENGTH([TokenHash]) = 32");
                        });
                });

            modelBuilder.Entity("RetailFlow.Domain.Identity.SessionTicket", b =>
                {
                    b.Property<string>("Key")
                        .HasMaxLength(256)
                        .HasColumnType("nvarchar(256)");

                    b.Property<DateTimeOffset>("AbsoluteExpiresAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<DateTimeOffset>("CreatedAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<DateTimeOffset>("ExpiresAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<DateTimeOffset>("LastSeenAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<byte[]>("RowVersion")
                        .IsConcurrencyToken()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("rowversion");

                    b.Property<Guid?>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("UserId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<byte[]>("Value")
                        .IsRequired()
                        .HasColumnType("varbinary(max)");

                    b.HasKey("Key");

                    b.HasIndex("AbsoluteExpiresAtUtc")
                        .HasDatabaseName("IX_SessionTickets_AbsoluteExpiresAtUtc");

                    b.HasIndex("ExpiresAtUtc")
                        .HasDatabaseName("IX_SessionTickets_ExpiresAtUtc");

                    b.HasIndex("StoreId");

                    b.HasIndex("UserId");

                    b.ToTable("SessionTickets", (string)null);
                });

            modelBuilder.Entity("RetailFlow.Domain.Inventory.InventoryAdjustment", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid?>("ActorUserId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid?>("FulfillmentAttemptItemId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("Note")
                        .HasMaxLength(500)
                        .HasColumnType("nvarchar(500)");

                    b.Property<DateTimeOffset>("OccurredAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<int>("OnHandDelta")
                        .HasColumnType("int");

                    b.Property<int>("OperationType")
                        .HasColumnType("int");

                    b.Property<Guid?>("OrderId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid?>("OrderItemId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("ProductId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<int?>("ReasonCode")
                        .HasColumnType("int");

                    b.Property<int>("ReservedDelta")
                        .HasColumnType("int");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid?>("VariantId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("Id");

                    b.HasAlternateKey("StoreId", "Id")
                        .HasName("AK_InventoryAdjustments_StoreId_Id");

                    b.HasIndex("StoreId", "FulfillmentAttemptItemId");

                    b.HasIndex("StoreId", "OccurredAtUtc")
                        .HasDatabaseName("IX_InventoryAdjustments_StoreId_OccurredAtUtc");

                    b.HasIndex("StoreId", "OrderId", "OrderItemId");

                    b.HasIndex("StoreId", "ProductId", "VariantId");

                    b.HasIndex(new[] { "StoreId", "OrderItemId" }, "UX_InventoryAdjustments_OrderItem_Commit")
                        .IsUnique()
                        .HasFilter("[OperationType] = 6");

                    b.HasIndex(new[] { "StoreId", "OrderItemId" }, "UX_InventoryAdjustments_OrderItem_WriteOff")
                        .IsUnique()
                        .HasFilter("[OperationType] IN (1, 2)");

                    b.ToTable("InventoryAdjustments", null, t =>
                        {
                            t.HasCheckConstraint("CK_InventoryAdjustments_Deltas_ByOperationType", "([OperationType] IN (1, 2, 6) AND [OnHandDelta] < 0 AND [ReservedDelta] = [OnHandDelta]) OR ([OperationType] IN (3, 4) AND [OnHandDelta] > 0 AND [ReservedDelta] = 0) OR ([OperationType] = 5 AND [OnHandDelta] < 0 AND [ReservedDelta] = 0)");

                            t.HasCheckConstraint("CK_InventoryAdjustments_OperationType", "[OperationType] IN (1, 2, 3, 4, 5, 6)");

                            t.HasCheckConstraint("CK_InventoryAdjustments_OrderReference_ByOperationType", "([OperationType] IN (1, 2, 6) AND [OrderId] IS NOT NULL AND [OrderItemId] IS NOT NULL) OR ([OperationType] IN (3, 4, 5) AND [OrderId] IS NULL AND [OrderItemId] IS NULL)");
                        });
                });

            modelBuilder.Entity("RetailFlow.Domain.Inventory.InventoryItem", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uniqueidentifier");

                    b.Property<int>("OnHand")
                        .HasColumnType("int");

                    b.Property<Guid>("ProductId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<int>("Reserved")
                        .HasColumnType("int");

                    b.Property<byte[]>("RowVersion")
                        .IsConcurrencyToken()
                        .IsRequired()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("rowversion");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid?>("VariantId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("Id");

                    b.HasIndex("StoreId", "ProductId")
                        .IsUnique()
                        .HasDatabaseName("UX_InventoryItems_StoreId_ProductId_Simple")
                        .HasFilter("[VariantId] IS NULL");

                    b.HasIndex("StoreId", "VariantId")
                        .IsUnique()
                        .HasDatabaseName("UX_InventoryItems_StoreId_VariantId")
                        .HasFilter("[VariantId] IS NOT NULL");

                    b.HasIndex("StoreId", "ProductId", "VariantId")
                        .IsUnique()
                        .HasFilter("[VariantId] IS NOT NULL");

                    b.ToTable("InventoryItems", null, t =>
                        {
                            t.HasCheckConstraint("CK_InventoryItems_OnHand_NonNegative", "[OnHand] >= 0");

                            t.HasCheckConstraint("CK_InventoryItems_Reserved_NonNegative", "[Reserved] >= 0");

                            t.HasCheckConstraint("CK_InventoryItems_Reserved_NotExceed_OnHand", "[Reserved] <= [OnHand]");
                        });
                });

            modelBuilder.Entity("RetailFlow.Domain.Inventory.StockCountLine", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<int?>("AppliedAdjustmentDelta")
                        .HasColumnType("int");

                    b.Property<DateTimeOffset?>("CountObservedAtUtc")
                        .HasColumnType("datetimeoffset");

                    b.Property<int?>("CountedOnHand")
                        .HasColumnType("int");

                    b.Property<string>("DecisionNote")
                        .HasMaxLength(500)
                        .HasColumnType("nvarchar(500)");

                    b.Property<bool>("HasActiveLease")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("bit")
                        .HasDefaultValue(false);

                    b.Property<Guid?>("InventoryAdjustmentId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<DateTimeOffset?>("LeaseAcquiredAtUtc")
                        .HasColumnType("datetimeoffset");

                    b.Property<DateTimeOffset?>("LeaseExpiresAtUtc")
                        .HasColumnType("datetimeoffset");

                    b.Property<Guid?>("LeaseOwnerUserId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<byte>("LineStatus")
                        .HasColumnType("tinyint");

                    b.Property<int?>("LiveOnHandAtReconciliation")
                        .HasColumnType("int");

                    b.Property<int?>("ObservedOnHand")
                        .HasColumnType("int");

                    b.Property<int?>("ObservedReserved")
                        .HasColumnType("int");

                    b.Property<byte[]>("ObservedRowVersion")
                        .HasMaxLength(16)
                        .HasColumnType("varbinary(16)");

                    b.Property<Guid>("ProductId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("ProductName")
                        .IsRequired()
                        .HasMaxLength(200)
                        .HasColumnType("nvarchar(200)");

                    b.Property<DateTimeOffset?>("ReconciledAtUtc")
                        .HasColumnType("datetimeoffset");

                    b.Property<Guid?>("ReconciledByUserId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("Sku")
                        .HasMaxLength(80)
                        .HasColumnType("nvarchar(80)");

                    b.Property<int>("SnapshotOnHand")
                        .HasColumnType("int");

                    b.Property<int>("SnapshotReserved")
                        .HasColumnType("int");

                    b.Property<Guid>("StockCountSessionId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<int?>("VarianceAtCount")
                        .HasColumnType("int");

                    b.Property<byte?>("VarianceReasonCode")
                        .HasColumnType("tinyint");

                    b.Property<Guid?>("VariantId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("Id");

                    b.HasIndex("StoreId", "ProductId")
                        .IsUnique()
                        .HasDatabaseName("UX_StockCountLines_ActiveLease_Simple")
                        .HasFilter("[VariantId] IS NULL AND [HasActiveLease] = 1");

                    b.HasIndex("StoreId", "StockCountSessionId")
                        .HasDatabaseName("IX_StockCountLines_StoreId_SessionId");

                    b.HasIndex("StoreId", "ProductId")
                        .HasDatabaseName("IX_StockCountLines_StoreId_ProductId");

                    b.HasIndex("StoreId", "ProductId", "VariantId")
                        .HasDatabaseName("IX_StockCountLines_StoreId_ProductId_VariantId");

                    b.HasIndex("StoreId", "InventoryAdjustmentId")
                        .HasDatabaseName("IX_StockCountLines_StoreId_InventoryAdjustmentId");

                    b.HasIndex("StoreId", "HasActiveLease", "LeaseExpiresAtUtc")
                        .HasDatabaseName("IX_StockCountLines_StoreId_ActiveLease");

                    b.HasIndex("StoreId", "ProductId", "VariantId")
                        .IsUnique()
                        .HasDatabaseName("UX_StockCountLines_ActiveLease_Variant")
                        .HasFilter("[VariantId] IS NOT NULL AND [HasActiveLease] = 1");

                    b.ToTable("StockCountLines", (string)null);
                });

            modelBuilder.Entity("RetailFlow.Domain.Inventory.StockCountSession", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<DateTimeOffset?>("CompletedAtUtc")
                        .HasColumnType("datetimeoffset");

                    b.Property<Guid?>("CompletedByUserId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("CountReference")
                        .IsRequired()
                        .HasMaxLength(60)
                        .HasColumnType("nvarchar(60)");

                    b.Property<DateTimeOffset>("CreatedAtUtc")
                        .HasColumnType("datetimeoffset");

                    b.Property<Guid>("CreatedByUserId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("Note")
                        .HasMaxLength(500)
                        .HasColumnType("nvarchar(500)");

                    b.Property<byte[]>("RowVersion")
                        .IsConcurrencyToken()
                        .IsRequired()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("rowversion");

                    b.Property<byte>("Status")
                        .HasColumnType("tinyint");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("Id");

                    b.HasAlternateKey("StoreId", "Id")
                        .HasName("AK_StockCountSessions_StoreId_Id");

                    b.HasIndex("StoreId", "CountReference")
                        .IsUnique()
                        .HasDatabaseName("UX_StockCountSessions_StoreId_CountReference");

                    b.HasIndex("StoreId", "Status", "CreatedAtUtc")
                        .HasDatabaseName("IX_StockCountSessions_StoreId_Status_CreatedAtUtc");

                    b.ToTable("StockCountSessions", (string)null);
                });

            modelBuilder.Entity("RetailFlow.Domain.Notifications.MerchantNotification", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("BodyKey")
                        .IsRequired()
                        .HasMaxLength(80)
                        .HasColumnType("nvarchar(80)");

                    b.Property<DateTimeOffset>("CreatedAtUtc")
                        .HasColumnType("datetimeoffset");

                    b.Property<string>("DataJson")
                        .IsRequired()
                        .HasMaxLength(2000)
                        .HasColumnType("nvarchar(2000)");

                    b.Property<string>("DeduplicationKey")
                        .IsRequired()
                        .HasMaxLength(160)
                        .HasColumnType("nvarchar(160)");

                    b.Property<byte>("EventType")
                        .HasColumnType("tinyint");

                    b.Property<bool>("IsRead")
                        .HasColumnType("bit");

                    b.Property<Guid>("OutboxEventId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<DateTimeOffset?>("ReadAtUtc")
                        .HasColumnType("datetimeoffset");

                    b.Property<Guid>("RecipientUserId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("ResourceId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("ResourceType")
                        .IsRequired()
                        .HasMaxLength(40)
                        .HasColumnType("nvarchar(40)");

                    b.Property<byte>("Severity")
                        .HasColumnType("tinyint");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("TitleKey")
                        .IsRequired()
                        .HasMaxLength(80)
                        .HasColumnType("nvarchar(80)");

                    b.HasKey("Id");

                    b.HasIndex("RecipientUserId");

                    b.HasIndex("StoreId", "RecipientUserId", "DeduplicationKey")
                        .IsUnique()
                        .HasDatabaseName("UX_MerchantNotifications_StoreId_Recipient_DeduplicationKey");

                    b.HasIndex("StoreId", "RecipientUserId", "IsRead", "CreatedAtUtc")
                        .HasDatabaseName("IX_MerchantNotifications_StoreId_Recipient_IsRead_CreatedAtUtc");

                    b.ToTable("MerchantNotifications", (string)null);
                });

            modelBuilder.Entity("RetailFlow.Domain.Notifications.MerchantNotificationOutboxMessage", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("AggregateId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("AggregateType")
                        .IsRequired()
                        .HasMaxLength(40)
                        .HasColumnType("nvarchar(40)");

                    b.Property<int>("AttemptCount")
                        .HasColumnType("int");

                    b.Property<Guid?>("ClaimToken")
                        .HasColumnType("uniqueidentifier");

                    b.Property<DateTimeOffset?>("CompletedAtUtc")
                        .HasColumnType("datetimeoffset");

                    b.Property<DateTimeOffset>("CreatedAtUtc")
                        .HasColumnType("datetimeoffset");

                    b.Property<DateTimeOffset?>("DeadLetteredAtUtc")
                        .HasColumnType("datetimeoffset");

                    b.Property<string>("DeduplicationKey")
                        .IsRequired()
                        .HasMaxLength(160)
                        .HasColumnType("nvarchar(160)");

                    b.Property<byte>("EventType")
                        .HasColumnType("tinyint");

                    b.Property<string>("LastFailureCode")
                        .HasMaxLength(120)
                        .HasColumnType("nvarchar(120)");

                    b.Property<DateTimeOffset?>("LeaseExpiresAtUtc")
                        .HasColumnType("datetimeoffset");

                    b.Property<DateTimeOffset>("NextAttemptAtUtc")
                        .HasColumnType("datetimeoffset");

                    b.Property<string>("PayloadJson")
                        .IsRequired()
                        .HasMaxLength(2000)
                        .HasColumnType("nvarchar(2000)");

                    b.Property<int>("PayloadVersion")
                        .HasColumnType("int");

                    b.Property<byte>("Status")
                        .HasColumnType("tinyint");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<DateTimeOffset?>("TerminalAtUtc")
                        .HasColumnType("datetimeoffset");

                    b.HasKey("Id");

                    b.HasIndex("Status", "TerminalAtUtc")
                        .HasDatabaseName("IX_MerchantNotificationOutbox_Status_TerminalAtUtc");

                    b.HasIndex("StoreId", "DeduplicationKey")
                        .IsUnique()
                        .HasDatabaseName("UX_MerchantNotificationOutbox_StoreId_DeduplicationKey");

                    b.HasIndex("Status", "NextAttemptAtUtc", "CreatedAtUtc")
                        .HasDatabaseName("IX_MerchantNotificationOutbox_Status_NextAttempt_Created");

                    b.ToTable("MerchantNotificationOutboxMessages", null, t =>
                        {
                            t.HasCheckConstraint("CK_MerchantNotificationOutboxMessages_AttemptCount_NonNegative", "[AttemptCount] >= 0");

                            t.HasCheckConstraint("CK_MerchantNotificationOutboxMessages_PayloadVersion_Positive", "[PayloadVersion] >= 1");
                        });
                });

            modelBuilder.Entity("RetailFlow.Domain.Orders.Cart", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("CustomerId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<byte[]>("RowVersion")
                        .IsConcurrencyToken()
                        .IsRequired()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("rowversion");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<DateTimeOffset>("UpdatedAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.HasKey("Id");

                    b.HasAlternateKey("StoreId", "Id")
                        .HasName("AK_Carts_StoreId_Id");

                    b.HasIndex("StoreId", "CustomerId")
                        .IsUnique()
                        .HasDatabaseName("UX_Carts_StoreId_CustomerId");

                    b.ToTable("Carts", (string)null);
                });

            modelBuilder.Entity("RetailFlow.Domain.Orders.CartItem", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("CartId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("ProductId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<int>("Quantity")
                        .HasColumnType("int");

                    b.Property<byte[]>("RowVersion")
                        .IsConcurrencyToken()
                        .IsRequired()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("rowversion");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid?>("VariantId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("Id");

                    b.HasIndex("StoreId", "CartId", "ProductId")
                        .IsUnique()
                        .HasDatabaseName("UX_CartItems_StoreId_CartId_ProductId_Simple")
                        .HasFilter("[VariantId] IS NULL");

                    b.HasIndex("StoreId", "CartId", "VariantId")
                        .IsUnique()
                        .HasDatabaseName("UX_CartItems_StoreId_CartId_VariantId")
                        .HasFilter("[VariantId] IS NOT NULL");

                    b.HasIndex("StoreId", "ProductId", "VariantId");

                    b.ToTable("CartItems", null, t =>
                        {
                            t.HasCheckConstraint("CK_CartItems_Quantity_Positive", "[Quantity] > 0");
                        });
                });

            modelBuilder.Entity("RetailFlow.Domain.Orders.CheckoutRequest", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("ClaimToken")
                        .HasColumnType("uniqueidentifier");

                    b.Property<DateTimeOffset?>("CompletedAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<DateTimeOffset>("CreatedAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<Guid>("CustomerId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<DateTimeOffset>("ExpiresAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<string>("IdempotencyKey")
                        .IsRequired()
                        .HasMaxLength(128)
                        .HasColumnType("nvarchar(128)");

                    b.Property<DateTimeOffset>("LastAttemptAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<DateTimeOffset>("LeaseExpiresAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<Guid?>("OrderId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("RequestHash")
                        .IsRequired()
                        .HasColumnType("char(64)");

                    b.Property<int?>("ResponseStatusCode")
                        .HasColumnType("int");

                    b.Property<int>("Status")
                        .HasColumnType("int");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("Id");

                    b.HasIndex("ExpiresAtUtc", "Id")
                        .HasDatabaseName("IX_CheckoutRequests_ExpiresAtUtc_Id");

                    b.HasIndex("StoreId", "OrderId");

                    b.HasIndex("StoreId", "CustomerId", "IdempotencyKey")
                        .IsUnique()
                        .HasDatabaseName("UX_CheckoutRequests_StoreId_CustomerId_IdempotencyKey");

                    b.ToTable("CheckoutRequests", null, t =>
                        {
                            t.HasCheckConstraint("CK_CheckoutRequests_Status", "[Status] IN (1, 2, 3)");
                        });
                });

            modelBuilder.Entity("RetailFlow.Domain.Orders.FulfillmentAttempt", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<int?>("AttemptNumber")
                        .HasColumnType("int");

                    b.Property<DateTimeOffset?>("CancelledAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<DateTimeOffset?>("DeliveredAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<DateTimeOffset?>("DispatchedAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<DateTimeOffset?>("FailedAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<int?>("FailureCategory")
                        .HasColumnType("int");

                    b.Property<string>("FailureNote")
                        .HasMaxLength(500)
                        .HasColumnType("nvarchar(500)");

                    b.Property<int?>("FailureReasonCode")
                        .HasColumnType("int");

                    b.Property<bool>("IsActive")
                        .HasColumnType("bit");

                    b.Property<Guid>("OrderId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<DateTimeOffset>("PreparedAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<string>("ResolutionNote")
                        .HasMaxLength(500)
                        .HasColumnType("nvarchar(500)");

                    b.Property<DateTimeOffset?>("ResolvedAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<Guid?>("ResolvedByUserId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("RetryIdempotencyKey")
                        .HasMaxLength(128)
                        .HasColumnType("nvarchar(128)");

                    b.Property<string>("RetryRequestHash")
                        .HasColumnType("char(64)");

                    b.Property<int>("Status")
                        .HasColumnType("int");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("Id");

                    b.HasAlternateKey("StoreId", "OrderId", "Id")
                        .HasName("AK_FulfillmentAttempts_StoreId_OrderId_Id");

                    b.HasIndex("StoreId", "OrderId")
                        .IsUnique()
                        .HasDatabaseName("UX_FulfillmentAttempts_StoreId_OrderId_Active")
                        .HasFilter("[IsActive] = 1");

                    b.HasIndex("StoreId", "OrderId", "AttemptNumber")
                        .IsUnique()
                        .HasDatabaseName("UX_FulfillmentAttempts_StoreId_OrderId_AttemptNumber")
                        .HasFilter("[AttemptNumber] IS NOT NULL");

                    b.HasIndex("StoreId", "OrderId", "RetryIdempotencyKey")
                        .IsUnique()
                        .HasDatabaseName("UX_FulfillmentAttempts_StoreId_OrderId_RetryIdempotencyKey")
                        .HasFilter("[RetryIdempotencyKey] IS NOT NULL");

                    b.ToTable("FulfillmentAttempts", null, t =>
                        {
                            t.HasCheckConstraint("CK_FulfillmentAttempts_AttemptNumber", "[AttemptNumber] IS NULL OR ([AttemptNumber] >= 1 AND [AttemptNumber] <= 3)");

                            t.HasCheckConstraint("CK_FulfillmentAttempts_FailureCategory", "[FailureCategory] IS NULL OR [FailureCategory] IN (1, 2, 3)");

                            t.HasCheckConstraint("CK_FulfillmentAttempts_IsActive_Status", "([IsActive] = 1 AND [Status] IN (1, 2)) OR ([IsActive] = 0 AND [Status] IN (3, 4, 5, 6))");

                            t.HasCheckConstraint("CK_FulfillmentAttempts_Status", "[Status] IN (1, 2, 3, 4, 5, 6)");
                        });
                });

            modelBuilder.Entity("RetailFlow.Domain.Orders.FulfillmentAttemptItem", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("FulfillmentAttemptId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("OrderId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("OrderItemId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("ProductId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<int>("Quantity")
                        .HasColumnType("int");

                    b.Property<string>("ResolutionNote")
                        .HasMaxLength(500)
                        .HasColumnType("nvarchar(500)");

                    b.Property<DateTimeOffset?>("ResolvedAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<Guid?>("ResolvedByUserId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<int>("ReturnDisposition")
                        .HasColumnType("int");

                    b.Property<DateTimeOffset?>("ReturnedAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<byte[]>("RowVersion")
                        .IsConcurrencyToken()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("rowversion");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("Id");

                    b.HasAlternateKey("StoreId", "Id")
                        .HasName("AK_FulfillmentAttemptItems_StoreId_Id");

                    b.HasIndex("StoreId", "FulfillmentAttemptId", "OrderItemId")
                        .IsUnique()
                        .HasDatabaseName("UX_FulfillmentAttemptItems_Attempt_OrderItem");

                    b.HasIndex("StoreId", "OrderId", "FulfillmentAttemptId");

                    b.HasIndex("StoreId", "OrderId", "OrderItemId");

                    b.ToTable("FulfillmentAttemptItems", null, t =>
                        {
                            t.HasCheckConstraint("CK_FulfillmentAttemptItems_Quantity_Positive", "[Quantity] > 0");

                            t.HasCheckConstraint("CK_FulfillmentAttemptItems_ReturnDisposition", "[ReturnDisposition] IN (0, 1, 2, 3, 4)");

                            t.HasCheckConstraint("CK_FulfillmentAttemptItems_ReturnedAtUtc_Semantics", "(([ReturnDisposition] IN (2, 3) AND [ReturnedAtUtc] IS NOT NULL) OR ([ReturnDisposition] IN (0, 1, 4) AND [ReturnedAtUtc] IS NULL))");
                        });
                });

            modelBuilder.Entity("RetailFlow.Domain.Orders.MerchantSavedOrderView", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<DateTimeOffset>("CreatedUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<string>("DefinitionJson")
                        .IsRequired()
                        .HasMaxLength(2000)
                        .HasColumnType("nvarchar(2000)");

                    b.Property<int>("DefinitionVersion")
                        .HasColumnType("int");

                    b.Property<bool>("IsDefault")
                        .HasColumnType("bit");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(80)
                        .HasColumnType("nvarchar(80)");

                    b.Property<string>("NormalizedName")
                        .IsRequired()
                        .HasMaxLength(80)
                        .HasColumnType("nvarchar(80)");

                    b.Property<Guid>("OwnerUserId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<byte[]>("RowVersion")
                        .IsConcurrencyToken()
                        .IsRequired()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("rowversion");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<DateTimeOffset>("UpdatedUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.HasKey("Id");

                    b.HasIndex("OwnerUserId");

                    b.HasIndex("StoreId", "OwnerUserId")
                        .IsUnique()
                        .HasDatabaseName("UX_MerchantSavedOrderViews_StoreId_OwnerUserId_Default")
                        .HasFilter("[IsDefault] = 1");

                    b.HasIndex("StoreId", "OwnerUserId", "NormalizedName")
                        .IsUnique()
                        .HasDatabaseName("UX_MerchantSavedOrderViews_StoreId_OwnerUserId_NormalizedName");

                    b.HasIndex("StoreId", "OwnerUserId", "UpdatedUtc")
                        .HasDatabaseName("IX_MerchantSavedOrderViews_StoreId_OwnerUserId_UpdatedUtc");

                    b.ToTable("MerchantSavedOrderViews", null, t =>
                        {
                            t.HasCheckConstraint("CK_MerchantSavedOrderViews_DefinitionVersion_Positive", "[DefinitionVersion] >= 1");

                            t.HasCheckConstraint("CK_MerchantSavedOrderViews_Name_NotEmpty", "LEN(LTRIM(RTRIM([Name]))) > 0");
                        });
                });

            modelBuilder.Entity("RetailFlow.Domain.Orders.Order", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("CancellationReason")
                        .HasMaxLength(500)
                        .HasColumnType("nvarchar(500)");

                    b.Property<DateTimeOffset>("CreatedAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<string>("CurrencyCode")
                        .IsRequired()
                        .HasColumnType("char(3)");

                    b.Property<Guid>("CustomerId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("CustomerPhone")
                        .HasMaxLength(24)
                        .HasColumnType("nvarchar(24)");

                    b.Property<string>("DeliveryAddress")
                        .HasMaxLength(500)
                        .HasColumnType("nvarchar(500)");

                    b.Property<decimal>("DeliveryFee")
                        .HasPrecision(19, 4)
                        .HasColumnType("decimal(19,4)");

                    b.Property<Guid?>("DeliveryZoneId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("DeliveryZoneName")
                        .HasMaxLength(200)
                        .HasColumnType("nvarchar(200)");

                    b.Property<int>("FulfillmentMode")
                        .HasColumnType("int");

                    b.Property<int>("FulfillmentStatus")
                        .HasColumnType("int");

                    b.Property<string>("OrderNumber")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("nvarchar(64)");

                    b.Property<int>("OrderStatus")
                        .HasColumnType("int");

                    b.Property<int>("PaymentStatus")
                        .HasColumnType("int");

                    b.Property<DateTimeOffset>("ReservationExpiresAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<byte[]>("RowVersion")
                        .IsConcurrencyToken()
                        .IsRequired()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("rowversion");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<decimal>("Subtotal")
                        .HasPrecision(19, 4)
                        .HasColumnType("decimal(19,4)");

                    b.Property<decimal>("Total")
                        .HasPrecision(19, 4)
                        .HasColumnType("decimal(19,4)");

                    b.Property<int>("Version")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("int")
                        .HasDefaultValue(0);

                    b.HasKey("Id");

                    b.HasAlternateKey("StoreId", "Id")
                        .HasName("AK_Orders_StoreId_Id");

                    b.HasIndex("CurrencyCode");

                    b.HasIndex("StoreId", "DeliveryZoneId");

                    b.HasIndex("StoreId", "OrderNumber")
                        .IsUnique()
                        .HasDatabaseName("UX_Orders_StoreId_OrderNumber");

                    b.HasIndex("OrderStatus", "ReservationExpiresAtUtc", "Id")
                        .HasDatabaseName("IX_Orders_Pending_ReservationExpiresAtUtc_Id")
                        .HasFilter("[OrderStatus] = 1");

                    b.HasIndex("StoreId", "CreatedAtUtc", "Id")
                        .IsDescending(false, true, false)
                        .HasDatabaseName("IX_Orders_StoreId_CreatedAtUtc_Id");

                    b.HasIndex("StoreId", "CustomerId", "CreatedAtUtc")
                        .HasDatabaseName("IX_Orders_StoreId_CustomerId_CreatedAtUtc");

                    b.ToTable("Orders", null, t =>
                        {
                            t.HasCheckConstraint("CK_Orders_FulfillmentMode", "[FulfillmentMode] IN (1, 2)");

                            t.HasCheckConstraint("CK_Orders_FulfillmentStatus", "[FulfillmentStatus] IN (1, 2, 3, 4, 5, 6, 7, 8)");

                            t.HasCheckConstraint("CK_Orders_OrderStatus", "[OrderStatus] IN (1, 2, 3, 4, 5)");

                            t.HasCheckConstraint("CK_Orders_PaymentStatus", "[PaymentStatus] IN (1, 2, 3)");

                            t.HasCheckConstraint("CK_Orders_Totals_NonNegative", "[Subtotal] >= 0 AND [DeliveryFee] >= 0 AND [Total] >= 0");
                        });
                });

            modelBuilder.Entity("RetailFlow.Domain.Orders.OrderItem", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<decimal>("LineTotal")
                        .HasPrecision(19, 4)
                        .HasColumnType("decimal(19,4)");

                    b.Property<Guid>("OrderId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("ProductId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("ProductName")
                        .IsRequired()
                        .HasMaxLength(200)
                        .HasColumnType("nvarchar(200)");

                    b.Property<int>("Quantity")
                        .HasColumnType("int");

                    b.Property<int>("ReservationStatus")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("int")
                        .HasDefaultValue(1)
                        .HasSentinel(1)
                        .HasColumnName("InventoryReservationStatus");

                    b.Property<string>("Sku")
                        .HasMaxLength(64)
                        .HasColumnType("nvarchar(64)");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<decimal>("UnitPrice")
                        .HasPrecision(19, 4)
                        .HasColumnType("decimal(19,4)");

                    b.Property<Guid?>("VariantId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("VariantSummary")
                        .HasMaxLength(400)
                        .HasColumnType("nvarchar(400)");

                    b.HasKey("Id");

                    b.HasAlternateKey("StoreId", "Id")
                        .HasName("AK_OrderItems_StoreId_Id");

                    b.HasAlternateKey("StoreId", "OrderId", "Id")
                        .HasName("AK_OrderItems_StoreId_OrderId_Id");

                    b.HasIndex("StoreId", "ProductId")
                        .HasDatabaseName("IX_OrderItems_StoreId_ProductId");

                    b.HasIndex("StoreId", "ProductId", "VariantId");

                    b.ToTable("OrderItems", null, t =>
                        {
                            t.HasCheckConstraint("CK_OrderItems_InventoryReservationStatus", "[InventoryReservationStatus] IN (1, 2, 3, 4, 5)");

                            t.HasCheckConstraint("CK_OrderItems_Prices_NonNegative", "[UnitPrice] >= 0 AND [LineTotal] >= 0");

                            t.HasCheckConstraint("CK_OrderItems_Quantity_Positive", "[Quantity] > 0");
                        });
                });

            modelBuilder.Entity("RetailFlow.Domain.Orders.OrderStatusHistory", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("ActorRole")
                        .IsRequired()
                        .HasMaxLength(64)
                        .HasColumnType("nvarchar(64)");

                    b.Property<Guid?>("ActorUserId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<int?>("FromFulfillmentStatus")
                        .HasColumnType("int");

                    b.Property<int?>("FromOrderStatus")
                        .HasColumnType("int");

                    b.Property<string>("Note")
                        .HasMaxLength(500)
                        .HasColumnType("nvarchar(500)");

                    b.Property<DateTimeOffset>("OccurredAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<Guid>("OrderId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<int>("ToFulfillmentStatus")
                        .HasColumnType("int");

                    b.Property<int>("ToOrderStatus")
                        .HasColumnType("int");

                    b.HasKey("Id");

                    b.HasIndex("StoreId", "OrderId", "OccurredAtUtc")
                        .HasDatabaseName("IX_OrderStatusHistories_StoreId_OrderId_OccurredAtUtc");

                    b.ToTable("OrderStatusHistories", null, t =>
                        {
                            t.HasCheckConstraint("CK_OrderStatusHistories_FromFulfillmentStatus", "[FromFulfillmentStatus] IS NULL OR [FromFulfillmentStatus] IN (1, 2, 3, 4, 5, 6, 7, 8)");

                            t.HasCheckConstraint("CK_OrderStatusHistories_FromOrderStatus", "[FromOrderStatus] IS NULL OR [FromOrderStatus] IN (1, 2, 3, 4, 5)");

                            t.HasCheckConstraint("CK_OrderStatusHistories_ToFulfillmentStatus", "[ToFulfillmentStatus] IN (1, 2, 3, 4, 5, 6, 7, 8)");

                            t.HasCheckConstraint("CK_OrderStatusHistories_ToOrderStatus", "[ToOrderStatus] IN (1, 2, 3, 4, 5)");
                        });
                });

            modelBuilder.Entity("RetailFlow.Domain.Returns.CustomerReturn", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<DateTimeOffset?>("CompletedAtUtc")
                        .HasColumnType("datetimeoffset");

                    b.Property<DateTimeOffset>("CreatedAtUtc")
                        .HasColumnType("datetimeoffset");

                    b.Property<string>("CurrencyCode")
                        .IsRequired()
                        .HasMaxLength(8)
                        .HasColumnType("nvarchar(8)");

                    b.Property<Guid>("CustomerId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<decimal>("EligibleRefundAmount")
                        .HasPrecision(18, 3)
                        .HasColumnType("decimal(18,3)");

                    b.Property<Guid>("OrderId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("Reason")
                        .IsRequired()
                        .HasMaxLength(500)
                        .HasColumnType("nvarchar(500)");

                    b.Property<string>("RefundIdempotencyKey")
                        .HasMaxLength(100)
                        .HasColumnType("nvarchar(100)");

                    b.Property<string>("RefundReference")
                        .HasMaxLength(100)
                        .HasColumnType("nvarchar(100)");

                    b.Property<byte>("RefundStatus")
                        .HasColumnType("tinyint");

                    b.Property<string>("RejectionReason")
                        .HasMaxLength(500)
                        .HasColumnType("nvarchar(500)");

                    b.Property<string>("ReturnNumber")
                        .IsRequired()
                        .HasMaxLength(40)
                        .HasColumnType("nvarchar(40)");

                    b.Property<byte[]>("RowVersion")
                        .IsConcurrencyToken()
                        .IsRequired()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("rowversion");

                    b.Property<byte>("Status")
                        .HasColumnType("tinyint");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<DateTimeOffset>("UpdatedAtUtc")
                        .HasColumnType("datetimeoffset");

                    b.HasKey("Id");

                    b.HasAlternateKey("StoreId", "Id")
                        .HasName("AK_CustomerReturns_StoreId_Id");

                    b.HasIndex("StoreId", "ReturnNumber")
                        .IsUnique()
                        .HasDatabaseName("UX_CustomerReturns_StoreId_ReturnNumber");

                    b.HasIndex("StoreId", "OrderId", "CreatedAtUtc")
                        .HasDatabaseName("IX_CustomerReturns_StoreId_OrderId_CreatedAtUtc");

                    b.ToTable("CustomerReturns", (string)null);
                });

            modelBuilder.Entity("RetailFlow.Domain.Returns.CustomerReturnItem", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("CustomerReturnId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<byte>("Disposition")
                        .HasColumnType("tinyint");

                    b.Property<Guid>("OrderItemId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("ProductId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("ProductName")
                        .IsRequired()
                        .HasMaxLength(200)
                        .HasColumnType("nvarchar(200)");

                    b.Property<int>("Quantity")
                        .HasColumnType("int");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<decimal>("UnitPrice")
                        .HasPrecision(18, 3)
                        .HasColumnType("decimal(18,3)");

                    b.Property<Guid?>("VariantId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("Id");

                    b.HasIndex("StoreId", "CustomerReturnId")
                        .HasDatabaseName("IX_CustomerReturnItems_StoreId_CustomerReturnId");

                    b.HasIndex("StoreId", "OrderItemId")
                        .HasDatabaseName("IX_CustomerReturnItems_StoreId_OrderItemId");

                    b.HasIndex("StoreId", "ProductId")
                        .HasDatabaseName("IX_CustomerReturnItems_StoreId_ProductId");

                    b.HasIndex("StoreId", "ProductId", "VariantId")
                        .HasDatabaseName("IX_CustomerReturnItems_StoreId_ProductId_VariantId");

                    b.ToTable("CustomerReturnItems", null, t =>
                        {
                            t.HasCheckConstraint("CK_CustomerReturnItems_Quantity_Positive", "[Quantity] >= 1");
                        });
                });

            modelBuilder.Entity("RetailFlow.Domain.Stores.Store", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("ContactEmail")
                        .HasMaxLength(256)
                        .HasColumnType("nvarchar(256)");

                    b.Property<string>("ContactPhone")
                        .HasMaxLength(32)
                        .HasColumnType("nvarchar(32)");

                    b.Property<DateTimeOffset>("CreatedAtUtc")
                        .HasPrecision(3)
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<string>("LogoUrl")
                        .HasMaxLength(500)
                        .HasColumnType("nvarchar(500)");

                    b.Property<string>("Name")
                        .IsRequired()
                        .HasMaxLength(200)
                        .HasColumnType("nvarchar(200)");

                    b.Property<string>("PrimaryColor")
                        .HasMaxLength(32)
                        .HasColumnType("nvarchar(32)");

                    b.Property<byte[]>("RowVersion")
                        .IsConcurrencyToken()
                        .IsRequired()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("rowversion");

                    b.Property<string>("Slug")
                        .IsRequired()
                        .HasMaxLength(100)
                        .HasColumnType("nvarchar(100)");

                    b.Property<short>("Status")
                        .HasColumnType("smallint");

                    b.Property<short>("StoreType")
                        .HasColumnType("smallint");

                    b.HasKey("Id");

                    b.HasIndex("Slug")
                        .IsUnique()
                        .HasDatabaseName("UX_Stores_Slug");

                    b.ToTable("Stores", null, t =>
                        {
                            t.HasCheckConstraint("CK_Stores_Status", "[Status] IN (1, 2, 3, 4)");

                            t.HasCheckConstraint("CK_Stores_StoreType", "[StoreType] IN (1, 2)");
                        });
                });

            modelBuilder.Entity("RetailFlow.Domain.Stores.StoreSettings", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("CurrencyCode")
                        .IsRequired()
                        .HasMaxLength(3)
                        .IsUnicode(false)
                        .HasColumnType("char(3)")
                        .IsFixedLength();

                    b.Property<bool>("DeliveryEnabled")
                        .HasColumnType("bit");

                    b.Property<string>("FulfillmentAddress")
                        .HasMaxLength(500)
                        .HasColumnType("nvarchar(500)");

                    b.Property<int>("LowStockThreshold")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("int")
                        .HasDefaultValue(5);

                    b.Property<int>("MinDiscountBadgePercent")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("int")
                        .HasDefaultValue(5);

                    b.Property<int>("NewProductBadgeDays")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("int")
                        .HasDefaultValue(14);

                    b.Property<bool>("PickupEnabled")
                        .HasColumnType("bit");

                    b.Property<string>("PublicAddress")
                        .HasMaxLength(500)
                        .HasColumnType("nvarchar(500)");

                    b.Property<byte[]>("RowVersion")
                        .IsConcurrencyToken()
                        .IsRequired()
                        .ValueGeneratedOnAddOrUpdate()
                        .HasColumnType("rowversion");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("TimeZoneId")
                        .IsRequired()
                        .HasMaxLength(100)
                        .HasColumnType("nvarchar(100)");

                    b.HasKey("Id");

                    b.HasIndex("CurrencyCode");

                    b.HasIndex("StoreId")
                        .IsUnique()
                        .HasDatabaseName("UX_StoreSettings_StoreId");

                    b.ToTable("StoreSettings", (string)null);
                });

            modelBuilder.Entity("RetailFlow.Infrastructure.Identity.MfaChallenge", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uniqueidentifier");

                    b.Property<DateTimeOffset?>("ConsumedAtUtc")
                        .HasColumnType("datetimeoffset");

                    b.Property<DateTimeOffset>("CreatedAtUtc")
                        .HasColumnType("datetimeoffset");

                    b.Property<DateTimeOffset>("ExpiresAtUtc")
                        .HasColumnType("datetimeoffset");

                    b.Property<string>("Purpose")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("nvarchar(32)");

                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<byte[]>("TokenHash")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("binary(32)")
                        .IsFixedLength();

                    b.Property<Guid>("UserId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("Id");

                    b.HasIndex("ExpiresAtUtc")
                        .HasDatabaseName("IX_MfaChallenges_ExpiresAtUtc");

                    b.HasIndex("StoreId");

                    b.HasIndex("TokenHash")
                        .IsUnique()
                        .HasDatabaseName("UX_MfaChallenges_TokenHash");

                    b.HasIndex("UserId", "StoreId")
                        .HasDatabaseName("IX_MfaChallenges_UserId_StoreId");

                    b.ToTable("MfaChallenges", (string)null);
                });

            modelBuilder.Entity("RetailFlow.Infrastructure.Identity.RetailFlowIdentityRole", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("ConcurrencyStamp")
                        .IsConcurrencyToken()
                        .HasColumnType("nvarchar(max)");

                    b.Property<string>("Name")
                        .HasMaxLength(256)
                        .HasColumnType("nvarchar(256)");

                    b.Property<string>("NormalizedName")
                        .HasMaxLength(256)
                        .HasColumnType("nvarchar(256)");

                    b.HasKey("Id");

                    b.HasIndex("NormalizedName")
                        .IsUnique()
                        .HasDatabaseName("RoleNameIndex")
                        .HasFilter("[NormalizedName] IS NOT NULL");

                    b.ToTable("AspNetRoles", (string)null);
                });

            modelBuilder.Entity("RetailFlow.Infrastructure.Identity.RetailFlowIdentityUser", b =>
                {
                    b.Property<Guid>("Id")
                        .ValueGeneratedOnAdd()
                        .HasColumnType("uniqueidentifier");

                    b.Property<int>("AccessFailedCount")
                        .HasColumnType("int");

                    b.Property<string>("ConcurrencyStamp")
                        .IsConcurrencyToken()
                        .HasColumnType("nvarchar(max)");

                    b.Property<DateTimeOffset>("CreatedAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<string>("DisplayName")
                        .IsRequired()
                        .HasMaxLength(150)
                        .HasColumnType("nvarchar(150)");

                    b.Property<string>("Email")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("nvarchar(256)");

                    b.Property<bool>("EmailConfirmed")
                        .HasColumnType("bit");

                    b.Property<bool>("IsActive")
                        .HasColumnType("bit");

                    b.Property<long?>("LastUsedTotpTimeStep")
                        .HasColumnType("bigint");

                    b.Property<bool>("LockoutEnabled")
                        .HasColumnType("bit");

                    b.Property<DateTimeOffset?>("LockoutEnd")
                        .HasColumnType("datetimeoffset");

                    b.Property<int>("MfaEnrollmentStatus")
                        .HasColumnType("int");

                    b.Property<int>("MfaFailedAttempts")
                        .HasColumnType("int");

                    b.Property<DateTimeOffset?>("MfaLockoutEndUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<DateTimeOffset?>("MfaPendingExpiresAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<string>("NormalizedEmail")
                        .IsRequired()
                        .HasMaxLength(256)
                        .HasColumnType("nvarchar(256)");

                    b.Property<string>("NormalizedUserName")
                        .HasMaxLength(256)
                        .HasColumnType("nvarchar(256)");

                    b.Property<string>("PasswordHash")
                        .HasColumnType("nvarchar(max)");

                    b.Property<string>("PhoneNumber")
                        .HasColumnType("nvarchar(max)");

                    b.Property<bool>("PhoneNumberConfirmed")
                        .HasColumnType("bit");

                    b.Property<string>("ProtectedPendingAuthenticatorKey")
                        .HasMaxLength(1024)
                        .HasColumnType("nvarchar(1024)");

                    b.Property<string>("SecurityStamp")
                        .HasColumnType("nvarchar(max)");

                    b.Property<Guid?>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<bool>("TwoFactorEnabled")
                        .HasColumnType("bit");

                    b.Property<string>("UserName")
                        .HasMaxLength(256)
                        .HasColumnType("nvarchar(256)");

                    b.HasKey("Id");

                    b.HasIndex("NormalizedEmail")
                        .IsUnique()
                        .HasDatabaseName("UX_AspNetUsers_Platform_NormalizedEmail")
                        .HasFilter("[StoreId] IS NULL");

                    b.HasIndex("NormalizedUserName")
                        .IsUnique()
                        .HasDatabaseName("UserNameIndex")
                        .HasFilter("[NormalizedUserName] IS NOT NULL");

                    b.HasIndex("StoreId", "NormalizedEmail")
                        .IsUnique()
                        .HasDatabaseName("UX_AspNetUsers_StoreId_NormalizedEmail")
                        .HasFilter("[StoreId] IS NOT NULL");

                    b.ToTable("AspNetUsers", (string)null);
                });

            modelBuilder.Entity("RetailFlow.Infrastructure.Persistence.CartAddOperation", b =>
                {
                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("CustomerId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("OperationId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid>("ProductId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<int>("Quantity")
                        .HasColumnType("int");

                    b.Property<Guid?>("VariantId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("StoreId", "CustomerId", "OperationId")
                        .HasName("PK_CartAddOperations");

                    b.HasIndex("StoreId", "ProductId", "VariantId")
                        .HasDatabaseName("IX_CartAddOperations_StoreId_ProductId_VariantId");

                    b.ToTable("CartAddOperations", (string)null);
                });

            modelBuilder.Entity("RetailFlow.Infrastructure.Persistence.EmailCooldownReservation", b =>
                {
                    b.Property<byte>("Scope")
                        .HasColumnType("tinyint");

                    b.Property<byte>("Purpose")
                        .HasColumnType("tinyint");

                    b.Property<byte[]>("KeyHash")
                        .HasColumnType("binary(32)");

                    b.Property<DateTimeOffset>("NextAllowedAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.HasKey("Scope", "Purpose", "KeyHash")
                        .HasName("PK_EmailCooldownReservations");

                    b.HasIndex("NextAllowedAtUtc")
                        .HasDatabaseName("IX_EmailCooldownReservations_NextAllowedAtUtc");

                    b.ToTable("EmailCooldownReservations", null, t =>
                        {
                            t.HasCheckConstraint("CK_EmailCooldownReservations_Purpose", "[Purpose] IN (1, 2)");

                            t.HasCheckConstraint("CK_EmailCooldownReservations_Scope", "[Scope] IN (1, 2)");
                        });
                });

            modelBuilder.Entity("RetailFlow.Infrastructure.Persistence.EmailOutboxMessage", b =>
                {
                    b.Property<Guid>("Id")
                        .HasColumnType("uniqueidentifier");

                    b.Property<int>("AttemptCount")
                        .HasColumnType("int");

                    b.Property<Guid?>("ClaimToken")
                        .HasColumnType("uniqueidentifier");

                    b.Property<DateTimeOffset?>("CompletedAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<DateTimeOffset>("CreatedAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<DateTimeOffset?>("DeadLetteredAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<string>("LastFailureCode")
                        .HasMaxLength(64)
                        .HasColumnType("nvarchar(64)");

                    b.Property<DateTimeOffset?>("LeaseExpiresAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<DateTimeOffset>("NextAttemptAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<byte>("Purpose")
                        .HasColumnType("tinyint");

                    b.Property<byte[]>("SecurityStampHash")
                        .IsRequired()
                        .HasColumnType("binary(32)");

                    b.Property<byte>("Status")
                        .HasColumnType("tinyint");

                    b.Property<Guid?>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<DateTimeOffset?>("TerminalAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<Guid>("UserId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("Id")
                        .HasName("PK_EmailOutboxMessages");

                    b.HasIndex("Status", "LeaseExpiresAtUtc")
                        .HasDatabaseName("IX_EmailOutboxMessages_Status_LeaseExpiresAtUtc");

                    b.HasIndex("Status", "NextAttemptAtUtc")
                        .HasDatabaseName("IX_EmailOutboxMessages_Status_NextAttemptAtUtc");

                    b.HasIndex("Status", "TerminalAtUtc", "Id")
                        .HasDatabaseName("IX_EmailOutboxMessages_Status_TerminalAtUtc_Id")
                        .HasFilter("[Status] IN (3, 4, 5) AND [TerminalAtUtc] IS NOT NULL");

                    b.ToTable("EmailOutboxMessages", null, t =>
                        {
                            t.HasCheckConstraint("CK_EmailOutboxMessages_AttemptCount", "[AttemptCount] >= 0");

                            t.HasCheckConstraint("CK_EmailOutboxMessages_Purpose", "[Purpose] IN (1, 2, 3)");

                            t.HasCheckConstraint("CK_EmailOutboxMessages_Status", "[Status] IN (1, 2, 3, 4, 5)");

                            t.HasCheckConstraint("CK_EmailOutboxMessages_TerminalAtUtc", "(([Status] IN (1, 2) AND [TerminalAtUtc] IS NULL) OR ([Status] IN (3, 4, 5) AND [TerminalAtUtc] IS NOT NULL))");
                        });
                });

            modelBuilder.Entity("RetailFlow.Infrastructure.Persistence.EmailSuppression", b =>
                {
                    b.Property<byte[]>("RecipientKeyHash")
                        .HasColumnType("binary(32)");

                    b.Property<DateTimeOffset>("CreatedAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.Property<string>("EventType")
                        .IsRequired()
                        .HasMaxLength(32)
                        .HasColumnType("nvarchar(32)");

                    b.Property<string>("MessageId")
                        .HasMaxLength(256)
                        .HasColumnType("nvarchar(256)");

                    b.Property<string>("Reason")
                        .HasMaxLength(512)
                        .HasColumnType("nvarchar(512)");

                    b.Property<DateTimeOffset>("UpdatedAtUtc")
                        .HasColumnType("datetimeoffset(3)");

                    b.HasKey("RecipientKeyHash")
                        .HasName("PK_EmailSuppressions");

                    b.HasIndex("UpdatedAtUtc")
                        .HasDatabaseName("IX_EmailSuppressions_UpdatedAtUtc");

                    b.ToTable("EmailSuppressions", (string)null);
                });

            modelBuilder.Entity("RetailFlow.Infrastructure.Persistence.ProductSkuRegistryEntry", b =>
                {
                    b.Property<Guid>("StoreId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<string>("NormalizedSku")
                        .HasMaxLength(64)
                        .HasColumnType("nvarchar(64)");

                    b.Property<Guid>("ProductId")
                        .HasColumnType("uniqueidentifier");

                    b.Property<Guid?>("VariantId")
                        .HasColumnType("uniqueidentifier");

                    b.HasKey("StoreId", "NormalizedSku")
                        .HasName("PK_ProductSkuRegistry");

                    b.HasIndex("StoreId", "ProductId")
                        .IsUnique()
                        .HasDatabaseName("UX_ProductSkuRegistry_ProductOwner")
                        .HasFilter("[VariantId] IS NULL");

                    b.HasIndex("StoreId", "VariantId")
                        .IsUnique()
                        .HasDatabaseName("UX_ProductSkuRegistry_VariantOwner")
                        .HasFilter("[VariantId] IS NOT NULL");

                    b.HasIndex("StoreId", "ProductId", "VariantId");

                    b.ToTable("ProductSkuRegistry", null, t =>
                        {
                            t.HasCheckConstraint("CK_ProductSkuRegistry_Owner", "[ProductId] <> '00000000-0000-0000-0000-000000000000'");
                        });
                });

            modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityRoleClaim<System.Guid>", b =>
                {
                    b.HasOne("RetailFlow.Infrastructure.Identity.RetailFlowIdentityRole", null)
                        .WithMany()
                        .HasForeignKey("RoleId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();
                });

            modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserClaim<System.Guid>", b =>
                {
                    b.HasOne("RetailFlow.Infrastructure.Identity.RetailFlowIdentityUser", null)
                        .WithMany()
                        .HasForeignKey("UserId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();
                });

            modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserLogin<System.Guid>", b =>
                {
                    b.HasOne("RetailFlow.Infrastructure.Identity.RetailFlowIdentityUser", null)
                        .WithMany()
                        .HasForeignKey("UserId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();
                });

            modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserRole<System.Guid>", b =>
                {
                    b.HasOne("RetailFlow.Infrastructure.Identity.RetailFlowIdentityRole", null)
                        .WithMany()
                        .HasForeignKey("RoleId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.HasOne("RetailFlow.Infrastructure.Identity.RetailFlowIdentityUser", null)
                        .WithMany()
                        .HasForeignKey("UserId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();
                });

            modelBuilder.Entity("Microsoft.AspNetCore.Identity.IdentityUserToken<System.Guid>", b =>
                {
                    b.HasOne("RetailFlow.Infrastructure.Identity.RetailFlowIdentityUser", null)
                        .WithMany()
                        .HasForeignKey("UserId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();
                });

            modelBuilder.Entity("RetailFlow.Domain.Catalog.Brand", b =>
                {
                    b.HasOne("RetailFlow.Domain.Stores.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_Brands_Stores_StoreId");
                });

            modelBuilder.Entity("RetailFlow.Domain.Catalog.Category", b =>
                {
                    b.HasOne("RetailFlow.Domain.Stores.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_Categories_Stores_StoreId");

                    b.HasOne("RetailFlow.Domain.Catalog.Category", "ParentCategory")
                        .WithMany("Children")
                        .HasForeignKey("StoreId", "ParentCategoryId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .HasConstraintName("FK_Categories_Categories_StoreId_ParentCategoryId");

                    b.Navigation("ParentCategory");
                });

            modelBuilder.Entity("RetailFlow.Domain.Catalog.CustomerSavedProduct", b =>
                {
                    b.HasOne("RetailFlow.Domain.Stores.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("RetailFlow.Domain.Catalog.Product", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "ProductId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("RetailFlow.Domain.Catalog.Product", b =>
                {
                    b.HasOne("RetailFlow.Domain.Stores.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_Products_Stores_StoreId");

                    b.HasOne("RetailFlow.Domain.Catalog.Brand", "Brand")
                        .WithMany()
                        .HasForeignKey("StoreId", "BrandId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .HasConstraintName("FK_Products_Brands_StoreId_BrandId");

                    b.HasOne("RetailFlow.Domain.Catalog.Category", "Category")
                        .WithMany()
                        .HasForeignKey("StoreId", "CategoryId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_Products_Categories_StoreId_CategoryId");

                    b.Navigation("Brand");

                    b.Navigation("Category");
                });

            modelBuilder.Entity("RetailFlow.Domain.Catalog.ProductImage", b =>
                {
                    b.HasOne("RetailFlow.Domain.Catalog.Product", null)
                        .WithMany("Images")
                        .HasForeignKey("StoreId", "ProductId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_ProductImages_Products_StoreId_ProductId");
                });

            modelBuilder.Entity("RetailFlow.Domain.Catalog.ProductOption", b =>
                {
                    b.HasOne("RetailFlow.Domain.Catalog.Product", null)
                        .WithMany("Options")
                        .HasForeignKey("StoreId", "ProductId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_ProductOptions_Products_StoreId_ProductId");
                });

            modelBuilder.Entity("RetailFlow.Domain.Catalog.ProductSpecification", b =>
                {
                    b.HasOne("RetailFlow.Domain.Catalog.Product", null)
                        .WithMany("Specifications")
                        .HasForeignKey("StoreId", "ProductId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_ProductSpecifications_Products_StoreId_ProductId");
                });

            modelBuilder.Entity("RetailFlow.Domain.Catalog.ProductVariant", b =>
                {
                    b.HasOne("RetailFlow.Domain.Catalog.Product", null)
                        .WithMany("Variants")
                        .HasForeignKey("StoreId", "ProductId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_ProductVariants_Products_StoreId_ProductId");
                });

            modelBuilder.Entity("RetailFlow.Domain.Catalog.ProductVariantOptionValue", b =>
                {
                    b.HasOne("RetailFlow.Domain.Catalog.ProductOption", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "ProductId", "OptionId")
                        .HasPrincipalKey("StoreId", "ProductId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_ProductVariantOptionValues_ProductOptions");

                    b.HasOne("RetailFlow.Domain.Catalog.ProductVariant", null)
                        .WithMany("OptionValues")
                        .HasForeignKey("StoreId", "ProductId", "VariantId")
                        .HasPrincipalKey("StoreId", "ProductId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_ProductVariantOptionValues_ProductVariants");
                });

            modelBuilder.Entity("RetailFlow.Domain.Finance.CashReconciliationSession", b =>
                {
                    b.HasOne("RetailFlow.Domain.Stores.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("RetailFlow.Domain.Finance.CodCollectionLedgerEntry", b =>
                {
                    b.HasOne("RetailFlow.Domain.Finance.CashReconciliationSession", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "CashSessionId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .HasConstraintName("FK_CodCollectionLedgerEntries_CashSessions_StoreId_CashSessionId");

                    b.HasOne("RetailFlow.Domain.Finance.CodCollectionLedgerEntry", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "ParentEntryId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .HasConstraintName("FK_CodCollectionLedgerEntries_Parent_StoreId_ParentEntryId");

                    b.HasOne("RetailFlow.Domain.Orders.Order", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "OrderId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_CodCollectionLedgerEntries_Orders_StoreId_OrderId");

                    b.HasOne("RetailFlow.Domain.Stores.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("RetailFlow.Domain.Fulfillment.DeliveryZone", b =>
                {
                    b.HasOne("RetailFlow.Domain.Stores.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_DeliveryZones_Stores_StoreId");
                });

            modelBuilder.Entity("RetailFlow.Domain.Identity.MerchantInvitation", b =>
                {
                    b.HasOne("RetailFlow.Domain.Stores.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_MerchantInvitations_Stores_StoreId");
                });

            modelBuilder.Entity("RetailFlow.Domain.Identity.SessionTicket", b =>
                {
                    b.HasOne("RetailFlow.Domain.Stores.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.NoAction)
                        .HasConstraintName("FK_SessionTickets_Stores_StoreId");

                    b.HasOne("RetailFlow.Infrastructure.Identity.RetailFlowIdentityUser", null)
                        .WithMany()
                        .HasForeignKey("UserId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("FK_SessionTickets_AspNetUsers_UserId");
                });

            modelBuilder.Entity("RetailFlow.Domain.Inventory.InventoryAdjustment", b =>
                {
                    b.HasOne("RetailFlow.Domain.Orders.FulfillmentAttemptItem", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "FulfillmentAttemptItemId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict);

                    b.HasOne("RetailFlow.Domain.Orders.Order", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "OrderId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict);

                    b.HasOne("RetailFlow.Domain.Catalog.Product", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "ProductId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("RetailFlow.Domain.Orders.OrderItem", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "OrderId", "OrderItemId")
                        .HasPrincipalKey("StoreId", "OrderId", "Id")
                        .OnDelete(DeleteBehavior.Restrict);

                    b.HasOne("RetailFlow.Domain.Catalog.ProductVariant", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "ProductId", "VariantId")
                        .HasPrincipalKey("StoreId", "ProductId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .HasConstraintName("FK_InventoryAdjustments_ProductVariants");
                });

            modelBuilder.Entity("RetailFlow.Domain.Inventory.InventoryItem", b =>
                {
                    b.HasOne("RetailFlow.Domain.Catalog.Product", null)
                        .WithMany("InventoryItems")
                        .HasForeignKey("StoreId", "ProductId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_InventoryItems_Products_StoreId_ProductId");

                    b.HasOne("RetailFlow.Domain.Catalog.ProductVariant", null)
                        .WithOne("InventoryItem")
                        .HasForeignKey("RetailFlow.Domain.Inventory.InventoryItem", "StoreId", "ProductId", "VariantId")
                        .HasPrincipalKey("RetailFlow.Domain.Catalog.ProductVariant", "StoreId", "ProductId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .HasConstraintName("FK_InventoryItems_ProductVariants_StoreId_ProductId_VariantId");
                });

            modelBuilder.Entity("RetailFlow.Domain.Inventory.StockCountLine", b =>
                {
                    b.HasOne("RetailFlow.Domain.Catalog.Product", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "ProductId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_StockCountLines_Products_StoreId_ProductId");

                    b.HasOne("RetailFlow.Domain.Catalog.ProductVariant", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "ProductId", "VariantId")
                        .HasPrincipalKey("StoreId", "ProductId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .HasConstraintName("FK_StockCountLines_Variants_StoreId_ProductId_VariantId");

                    b.HasOne("RetailFlow.Domain.Inventory.InventoryAdjustment", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "InventoryAdjustmentId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .HasConstraintName("FK_StockCountLines_InventoryAdjustments_StoreId_InventoryAdjustmentId");

                    b.HasOne("RetailFlow.Domain.Inventory.StockCountSession", null)
                        .WithMany("Lines")
                        .HasForeignKey("StoreId", "StockCountSessionId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("FK_StockCountLines_Sessions_StoreId_StockCountSessionId");
                });

            modelBuilder.Entity("RetailFlow.Domain.Inventory.StockCountSession", b =>
                {
                    b.HasOne("RetailFlow.Domain.Stores.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("RetailFlow.Domain.Notifications.MerchantNotification", b =>
                {
                    b.HasOne("RetailFlow.Infrastructure.Identity.RetailFlowIdentityUser", null)
                        .WithMany()
                        .HasForeignKey("RecipientUserId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.HasOne("RetailFlow.Domain.Stores.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("RetailFlow.Domain.Notifications.MerchantNotificationOutboxMessage", b =>
                {
                    b.HasOne("RetailFlow.Domain.Stores.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("RetailFlow.Domain.Orders.Cart", b =>
                {
                    b.HasOne("RetailFlow.Domain.Stores.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("RetailFlow.Domain.Orders.CartItem", b =>
                {
                    b.HasOne("RetailFlow.Domain.Orders.Cart", null)
                        .WithMany("Items")
                        .HasForeignKey("StoreId", "CartId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.HasOne("RetailFlow.Domain.Catalog.Product", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "ProductId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_CartItems_Products_StoreId_ProductId");

                    b.HasOne("RetailFlow.Domain.Catalog.ProductVariant", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "ProductId", "VariantId")
                        .HasPrincipalKey("StoreId", "ProductId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .HasConstraintName("FK_CartItems_ProductVariants_StoreId_ProductId_VariantId");
                });

            modelBuilder.Entity("RetailFlow.Domain.Orders.CheckoutRequest", b =>
                {
                    b.HasOne("RetailFlow.Domain.Stores.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("RetailFlow.Domain.Orders.Order", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "OrderId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .HasConstraintName("FK_CheckoutRequests_Orders_StoreId_OrderId");
                });

            modelBuilder.Entity("RetailFlow.Domain.Orders.FulfillmentAttempt", b =>
                {
                    b.HasOne("RetailFlow.Domain.Orders.Order", null)
                        .WithMany("FulfillmentAttempts")
                        .HasForeignKey("StoreId", "OrderId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("RetailFlow.Domain.Orders.FulfillmentAttemptItem", b =>
                {
                    b.HasOne("RetailFlow.Domain.Orders.FulfillmentAttempt", null)
                        .WithMany("Items")
                        .HasForeignKey("StoreId", "OrderId", "FulfillmentAttemptId")
                        .HasPrincipalKey("StoreId", "OrderId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("RetailFlow.Domain.Orders.OrderItem", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "OrderId", "OrderItemId")
                        .HasPrincipalKey("StoreId", "OrderId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("RetailFlow.Domain.Orders.MerchantSavedOrderView", b =>
                {
                    b.HasOne("RetailFlow.Infrastructure.Identity.RetailFlowIdentityUser", null)
                        .WithMany()
                        .HasForeignKey("OwnerUserId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired();

                    b.HasOne("RetailFlow.Domain.Stores.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("RetailFlow.Domain.Orders.Order", b =>
                {
                    b.HasOne("RetailFlow.Domain.Currencies.Currency", null)
                        .WithMany()
                        .HasForeignKey("CurrencyCode")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("RetailFlow.Domain.Stores.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("RetailFlow.Domain.Fulfillment.DeliveryZone", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "DeliveryZoneId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .HasConstraintName("FK_Orders_DeliveryZones_StoreId_DeliveryZoneId");
                });

            modelBuilder.Entity("RetailFlow.Domain.Orders.OrderItem", b =>
                {
                    b.HasOne("RetailFlow.Domain.Orders.Order", null)
                        .WithMany("Items")
                        .HasForeignKey("StoreId", "OrderId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();

                    b.HasOne("RetailFlow.Domain.Catalog.Product", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "ProductId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_OrderItems_Products_StoreId_ProductId");

                    b.HasOne("RetailFlow.Domain.Catalog.ProductVariant", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "ProductId", "VariantId")
                        .HasPrincipalKey("StoreId", "ProductId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .HasConstraintName("FK_OrderItems_ProductVariants_StoreId_ProductId_VariantId");
                });

            modelBuilder.Entity("RetailFlow.Domain.Orders.OrderStatusHistory", b =>
                {
                    b.HasOne("RetailFlow.Domain.Orders.Order", null)
                        .WithMany("History")
                        .HasForeignKey("StoreId", "OrderId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("RetailFlow.Domain.Returns.CustomerReturn", b =>
                {
                    b.HasOne("RetailFlow.Domain.Orders.Order", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "OrderId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_CustomerReturns_Orders_StoreId_OrderId");

                    b.HasOne("RetailFlow.Domain.Stores.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired();
                });

            modelBuilder.Entity("RetailFlow.Domain.Returns.CustomerReturnItem", b =>
                {
                    b.HasOne("RetailFlow.Domain.Catalog.Product", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "ProductId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_CustomerReturnItems_Products_StoreId_ProductId");

                    b.HasOne("RetailFlow.Domain.Catalog.ProductVariant", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "ProductId", "VariantId")
                        .HasPrincipalKey("StoreId", "ProductId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .HasConstraintName("FK_CustomerReturnItems_Variants_StoreId_ProductId_VariantId");

                    b.HasOne("RetailFlow.Domain.Orders.OrderItem", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "OrderItemId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_CustomerReturnItems_OrderItems_StoreId_OrderItemId");

                    b.HasOne("RetailFlow.Domain.Returns.CustomerReturn", null)
                        .WithMany("Items")
                        .HasForeignKey("StoreId", "CustomerReturnId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("FK_CustomerReturnItems_Returns_StoreId_CustomerReturnId");
                });

            modelBuilder.Entity("RetailFlow.Domain.Stores.StoreSettings", b =>
                {
                    b.HasOne("RetailFlow.Domain.Currencies.Currency", "Currency")
                        .WithMany()
                        .HasForeignKey("CurrencyCode")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_StoreSettings_Currencies_CurrencyCode");

                    b.HasOne("RetailFlow.Domain.Stores.Store", null)
                        .WithOne("Settings")
                        .HasForeignKey("RetailFlow.Domain.Stores.StoreSettings", "StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .IsRequired()
                        .HasConstraintName("FK_StoreSettings_Stores_StoreId");

                    b.Navigation("Currency");
                });

            modelBuilder.Entity("RetailFlow.Infrastructure.Identity.MfaChallenge", b =>
                {
                    b.HasOne("RetailFlow.Domain.Stores.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.NoAction)
                        .IsRequired()
                        .HasConstraintName("FK_MfaChallenges_Stores_StoreId");

                    b.HasOne("RetailFlow.Infrastructure.Identity.RetailFlowIdentityUser", null)
                        .WithMany()
                        .HasForeignKey("UserId")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("FK_MfaChallenges_AspNetUsers_UserId");
                });

            modelBuilder.Entity("RetailFlow.Infrastructure.Identity.RetailFlowIdentityUser", b =>
                {
                    b.HasOne("RetailFlow.Domain.Stores.Store", null)
                        .WithMany()
                        .HasForeignKey("StoreId")
                        .OnDelete(DeleteBehavior.Restrict)
                        .HasConstraintName("FK_AspNetUsers_Stores_StoreId");
                });

            modelBuilder.Entity("RetailFlow.Infrastructure.Persistence.ProductSkuRegistryEntry", b =>
                {
                    b.HasOne("RetailFlow.Domain.Catalog.Product", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "ProductId")
                        .HasPrincipalKey("StoreId", "Id")
                        .OnDelete(DeleteBehavior.Cascade)
                        .IsRequired()
                        .HasConstraintName("FK_ProductSkuRegistry_Products");

                    b.HasOne("RetailFlow.Domain.Catalog.ProductVariant", null)
                        .WithMany()
                        .HasForeignKey("StoreId", "ProductId", "VariantId")
                        .HasPrincipalKey("StoreId", "ProductId", "Id")
                        .OnDelete(DeleteBehavior.Cascade)
                        .HasConstraintName("FK_ProductSkuRegistry_ProductVariants");
                });

            modelBuilder.Entity("RetailFlow.Domain.Catalog.Category", b =>
                {
                    b.Navigation("Children");
                });

            modelBuilder.Entity("RetailFlow.Domain.Catalog.Product", b =>
                {
                    b.Navigation("Images");

                    b.Navigation("InventoryItems");

                    b.Navigation("Options");

                    b.Navigation("Specifications");

                    b.Navigation("Variants");
                });

            modelBuilder.Entity("RetailFlow.Domain.Catalog.ProductVariant", b =>
                {
                    b.Navigation("InventoryItem");

                    b.Navigation("OptionValues");
                });

            modelBuilder.Entity("RetailFlow.Domain.Inventory.StockCountSession", b =>
                {
                    b.Navigation("Lines");
                });

            modelBuilder.Entity("RetailFlow.Domain.Orders.Cart", b =>
                {
                    b.Navigation("Items");
                });

            modelBuilder.Entity("RetailFlow.Domain.Orders.FulfillmentAttempt", b =>
                {
                    b.Navigation("Items");
                });

            modelBuilder.Entity("RetailFlow.Domain.Orders.Order", b =>
                {
                    b.Navigation("FulfillmentAttempts");

                    b.Navigation("History");

                    b.Navigation("Items");
                });

            modelBuilder.Entity("RetailFlow.Domain.Returns.CustomerReturn", b =>
                {
                    b.Navigation("Items");
                });

            modelBuilder.Entity("RetailFlow.Domain.Stores.Store", b =>
                {
                    b.Navigation("Settings");
                });
#pragma warning restore 612, 618
        
    }
}
