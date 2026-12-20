using System;
using BuildingHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildingHub.Infrastructure.Migrations.SqlServer.Migrations
{
    /// <summary>
    /// The SQL Server schema as of M1 step 1.6 (ADR 0017): one schema per feature area, the tables, and the safety
    /// nets in <see cref="SafetyNetsSql"/>. It stands for the PostgreSQL migrations up to AccountsAndScopes, made
    /// before SQL Server was supported; from here on each migration exists for both engines under the same name.
    /// </summary>
    public partial class Baseline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var schema in BuildingHubDbContext.Schemas)
            {
                migrationBuilder.EnsureSchema(schema);
            }

            migrationBuilder.CreateTable(
                name: "Apartment",
                schema: "Building",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Number = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Floor = table.Column<int>(type: "int", nullable: true),
                    Note = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Apartment", x => x.Id);
                    table.CheckConstraint("CK_Apartment_Floor", "\"Floor\" IS NULL OR \"Floor\" BETWEEN -20 AND 300");
                });

            migrationBuilder.CreateTable(
                name: "AuditEvent",
                schema: "Audit",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UserId = table.Column<long>(type: "bigint", nullable: true),
                    ActingRole = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    Channel = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Action = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    EntityType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    EntityId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Changes = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    CorrelationId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    PreviousHash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: true),
                    Hash = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false, defaultValue: "")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuditEvent", x => x.Id);
                    table.CheckConstraint("CK_AuditEvent_Changes", "ISJSON(\"Changes\") = 1");
                    table.CheckConstraint("CK_AuditEvent_Channel", "\"Channel\" IN ('Web', 'Telegram', 'Bale', 'System')");
                });

            migrationBuilder.CreateTable(
                name: "Building",
                schema: "Building",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Address = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    TimeZone = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    FiscalYearStartMonth = table.Column<int>(type: "int", nullable: false),
                    FiscalYearStartDay = table.Column<int>(type: "int", nullable: false),
                    GoLiveDate = table.Column<DateOnly>(type: "date", nullable: false),
                    DefaultCurrencyUnit = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    DefaultDigits = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    IsLive = table.Column<bool>(type: "bit", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Building", x => x.Id);
                    table.CheckConstraint("CK_Building_DefaultCurrencyUnit", "\"DefaultCurrencyUnit\" IN ('Irr', 'Irt')");
                    table.CheckConstraint("CK_Building_DefaultDigits", "\"DefaultDigits\" IN ('Western', 'Persian')");
                    table.CheckConstraint("CK_Building_FiscalYearStartDay", "\"FiscalYearStartDay\" BETWEEN 1 AND 31");
                    table.CheckConstraint("CK_Building_FiscalYearStartMonth", "\"FiscalYearStartMonth\" BETWEEN 1 AND 12");
                });

            migrationBuilder.CreateTable(
                name: "DataProtectionKey",
                schema: "System",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FriendlyName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Xml = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DataProtectionKey", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "UserAccount",
                schema: "Access",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DisplayName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    LastFailedLoginAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    PreferredLanguage = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    PreferredCurrencyUnit = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    PreferredDigits = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    PreferredCalendar = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    UserName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    NormalizedUserName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    NormalizedEmail = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true),
                    EmailConfirmed = table.Column<bool>(type: "bit", nullable: false),
                    PasswordHash = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    SecurityStamp = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ConcurrencyStamp = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PhoneNumber = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    PhoneNumberConfirmed = table.Column<bool>(type: "bit", nullable: false),
                    TwoFactorEnabled = table.Column<bool>(type: "bit", nullable: false),
                    LockoutEnd = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LockoutEnabled = table.Column<bool>(type: "bit", nullable: false),
                    AccessFailedCount = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserAccount", x => x.Id);
                    table.CheckConstraint("CK_UserAccount_PhoneNumber", "\"PhoneNumber\" LIKE '+%'");
                    table.CheckConstraint("CK_UserAccount_PreferredCalendar", "\"PreferredCalendar\" IS NULL OR \"PreferredCalendar\" IN ('Jalali', 'Gregorian')");
                    table.CheckConstraint("CK_UserAccount_PreferredCurrencyUnit", "\"PreferredCurrencyUnit\" IS NULL OR \"PreferredCurrencyUnit\" IN ('Irr', 'Irt')");
                    table.CheckConstraint("CK_UserAccount_PreferredDigits", "\"PreferredDigits\" IS NULL OR \"PreferredDigits\" IN ('Western', 'Persian')");
                    table.CheckConstraint("CK_UserAccount_PreferredLanguage", "\"PreferredLanguage\" IS NULL OR \"PreferredLanguage\" IN ('Fa', 'En')");
                });

            migrationBuilder.CreateTable(
                name: "ApartmentAttributeValue",
                schema: "Building",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ApartmentId = table.Column<long>(type: "bigint", nullable: false),
                    Attribute = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Value = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: false),
                    EffectiveFrom = table.Column<DateOnly>(type: "date", nullable: false),
                    EffectiveTo = table.Column<DateOnly>(type: "date", nullable: true),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ApartmentAttributeValue", x => x.Id);
                    table.CheckConstraint("CK_ApartmentAttributeValue_Attribute", "\"Attribute\" IN ('Area', 'ParkingSpaces', 'StorageUnits')");
                    table.CheckConstraint("CK_ApartmentAttributeValue_Dates", "\"EffectiveTo\" IS NULL OR \"EffectiveTo\" >= \"EffectiveFrom\"");
                    table.CheckConstraint("CK_ApartmentAttributeValue_Value", "\"Value\" >= 0");
                    table.ForeignKey(
                        name: "FK_ApartmentAttributeValue_Apartment_ApartmentId",
                        column: x => x.ApartmentId,
                        principalSchema: "Building",
                        principalTable: "Apartment",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Headcount",
                schema: "People",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ApartmentId = table.Column<long>(type: "bigint", nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Count = table.Column<int>(type: "int", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Headcount", x => x.Id);
                    table.CheckConstraint("CK_Headcount_Count", "\"Count\" BETWEEN 0 AND 100");
                    table.CheckConstraint("CK_Headcount_Dates", "\"ToDate\" IS NULL OR \"ToDate\" >= \"FromDate\"");
                    table.ForeignKey(
                        name: "FK_Headcount_Apartment_ApartmentId",
                        column: x => x.ApartmentId,
                        principalSchema: "Building",
                        principalTable: "Apartment",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "VacancyPeriod",
                schema: "People",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ApartmentId = table.Column<long>(type: "bigint", nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VacancyPeriod", x => x.Id);
                    table.CheckConstraint("CK_VacancyPeriod_Dates", "\"ToDate\" IS NULL OR \"ToDate\" >= \"FromDate\"");
                    table.ForeignKey(
                        name: "FK_VacancyPeriod_Apartment_ApartmentId",
                        column: x => x.ApartmentId,
                        principalSchema: "Building",
                        principalTable: "Apartment",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "AccessCode",
                schema: "Access",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    Purpose = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    CodeHash = table.Column<string>(type: "nchar(64)", fixedLength: true, maxLength: 64, nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UsedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AccessCode", x => x.Id);
                    table.CheckConstraint("CK_AccessCode_Purpose", "\"Purpose\" IN ('Invitation', 'PasswordReset')");
                    table.ForeignKey(
                        name: "FK_AccessCode_UserAccount_UserId",
                        column: x => x.UserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ManagementTerm",
                schema: "Access",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    EndedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    HandoverId = table.Column<long>(type: "bigint", nullable: true),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ManagementTerm", x => x.Id);
                    table.CheckConstraint("CK_ManagementTerm_Dates", "\"EndedAt\" IS NULL OR \"EndedAt\" >= \"StartedAt\"");
                    table.ForeignKey(
                        name: "FK_ManagementTerm_UserAccount_UserId",
                        column: x => x.UserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Person",
                schema: "People",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DisplayName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Phone = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: true),
                    Email = table.Column<string>(type: "nvarchar(254)", maxLength: 254, nullable: true),
                    UserAccountId = table.Column<long>(type: "bigint", nullable: true),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Person", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Person_UserAccount_UserAccountId",
                        column: x => x.UserAccountId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RoleAssignment",
                schema: "Access",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    Role = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RoleAssignment", x => x.Id);
                    table.CheckConstraint("CK_RoleAssignment_Dates", "\"ToDate\" IS NULL OR \"ToDate\" >= \"FromDate\"");
                    table.CheckConstraint("CK_RoleAssignment_Role", "\"Role\" IN ('Administrator', 'Manager', 'IncomingManager', 'PastManager', 'Auditor', 'Owner', 'Resident')");
                    table.ForeignKey(
                        name: "FK_RoleAssignment_UserAccount_UserId",
                        column: x => x.UserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "UserClaim",
                schema: "Access",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    ClaimType = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    ClaimValue = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserClaim", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserClaim_UserAccount_UserId",
                        column: x => x.UserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UserLogin",
                schema: "Access",
                columns: table => new
                {
                    LoginProvider = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    ProviderKey = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    ProviderDisplayName = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UserId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserLogin", x => new { x.LoginProvider, x.ProviderKey });
                    table.ForeignKey(
                        name: "FK_UserLogin_UserAccount_UserId",
                        column: x => x.UserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UserToken",
                schema: "Access",
                columns: table => new
                {
                    UserId = table.Column<long>(type: "bigint", nullable: false),
                    LoginProvider = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(450)", nullable: false),
                    Value = table.Column<string>(type: "nvarchar(max)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserToken", x => new { x.UserId, x.LoginProvider, x.Name });
                    table.ForeignKey(
                        name: "FK_UserToken_UserAccount_UserId",
                        column: x => x.UserId,
                        principalSchema: "Access",
                        principalTable: "UserAccount",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Tenure",
                schema: "People",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ApartmentId = table.Column<long>(type: "bigint", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ContactPersonId = table.Column<long>(type: "bigint", nullable: true),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Tenure", x => x.Id);
                    table.CheckConstraint("CK_Tenure_Contact", "\"Kind\" = 'Residency' OR \"ContactPersonId\" IS NULL");
                    table.CheckConstraint("CK_Tenure_Dates", "\"ToDate\" IS NULL OR \"ToDate\" >= \"FromDate\"");
                    table.CheckConstraint("CK_Tenure_Kind", "\"Kind\" IN ('Ownership', 'Residency')");
                    table.ForeignKey(
                        name: "FK_Tenure_Apartment_ApartmentId",
                        column: x => x.ApartmentId,
                        principalSchema: "Building",
                        principalTable: "Apartment",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Tenure_Person_ContactPersonId",
                        column: x => x.ContactPersonId,
                        principalSchema: "People",
                        principalTable: "Person",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CoOwner",
                schema: "People",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    TenureId = table.Column<long>(type: "bigint", nullable: false),
                    PersonId = table.Column<long>(type: "bigint", nullable: false),
                    SharePercent = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    CreatedBy = table.Column<long>(type: "bigint", nullable: true),
                    ModifiedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ModifiedBy = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CoOwner", x => x.Id);
                    table.CheckConstraint("CK_CoOwner_SharePercent", "\"SharePercent\" > 0 AND \"SharePercent\" <= 100");
                    table.ForeignKey(
                        name: "FK_CoOwner_Person_PersonId",
                        column: x => x.PersonId,
                        principalSchema: "People",
                        principalTable: "Person",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CoOwner_Tenure_TenureId",
                        column: x => x.TenureId,
                        principalSchema: "People",
                        principalTable: "Tenure",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AccessCode_UserId",
                schema: "Access",
                table: "AccessCode",
                column: "UserId",
                filter: "\"UsedAt\" IS NULL AND \"RevokedAt\" IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_Apartment_Number",
                schema: "Building",
                table: "Apartment",
                column: "Number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ApartmentAttributeValue_ApartmentId",
                schema: "Building",
                table: "ApartmentAttributeValue",
                column: "ApartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvent_EntityType_EntityId",
                schema: "Audit",
                table: "AuditEvent",
                columns: new[] { "EntityType", "EntityId" });

            migrationBuilder.CreateIndex(
                name: "IX_AuditEvent_OccurredAt",
                schema: "Audit",
                table: "AuditEvent",
                column: "OccurredAt");

            migrationBuilder.CreateIndex(
                name: "IX_CoOwner_PersonId",
                schema: "People",
                table: "CoOwner",
                column: "PersonId");

            migrationBuilder.CreateIndex(
                name: "IX_CoOwner_TenureId_PersonId",
                schema: "People",
                table: "CoOwner",
                columns: new[] { "TenureId", "PersonId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Headcount_ApartmentId",
                schema: "People",
                table: "Headcount",
                column: "ApartmentId");

            migrationBuilder.CreateIndex(
                name: "IX_ManagementTerm_UserId",
                schema: "Access",
                table: "ManagementTerm",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_Person_UserAccountId",
                schema: "People",
                table: "Person",
                column: "UserAccountId",
                unique: true,
                filter: "[UserAccountId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_RoleAssignment_UserId_Role_FromDate",
                schema: "Access",
                table: "RoleAssignment",
                columns: new[] { "UserId", "Role", "FromDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Tenure_ApartmentId_Kind_FromDate",
                schema: "People",
                table: "Tenure",
                columns: new[] { "ApartmentId", "Kind", "FromDate" });

            migrationBuilder.CreateIndex(
                name: "IX_Tenure_ContactPersonId",
                schema: "People",
                table: "Tenure",
                column: "ContactPersonId");

            migrationBuilder.CreateIndex(
                name: "EmailIndex",
                schema: "Access",
                table: "UserAccount",
                column: "NormalizedEmail");

            migrationBuilder.CreateIndex(
                name: "IX_UserAccount_PhoneNumber",
                schema: "Access",
                table: "UserAccount",
                column: "PhoneNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "UserNameIndex",
                schema: "Access",
                table: "UserAccount",
                column: "NormalizedUserName",
                unique: true,
                filter: "[NormalizedUserName] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_UserClaim_UserId",
                schema: "Access",
                table: "UserClaim",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_UserLogin_UserId",
                schema: "Access",
                table: "UserLogin",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_VacancyPeriod_ApartmentId",
                schema: "People",
                table: "VacancyPeriod",
                column: "ApartmentId");

            migrationBuilder.SqlInBatches(SafetyNetsSql.Up);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlInBatches(SafetyNetsSql.Down);

            migrationBuilder.DropTable(
                name: "AccessCode",
                schema: "Access");

            migrationBuilder.DropTable(
                name: "ApartmentAttributeValue",
                schema: "Building");

            migrationBuilder.DropTable(
                name: "AuditEvent",
                schema: "Audit");

            migrationBuilder.DropTable(
                name: "Building",
                schema: "Building");

            migrationBuilder.DropTable(
                name: "CoOwner",
                schema: "People");

            migrationBuilder.DropTable(
                name: "DataProtectionKey",
                schema: "System");

            migrationBuilder.DropTable(
                name: "Headcount",
                schema: "People");

            migrationBuilder.DropTable(
                name: "ManagementTerm",
                schema: "Access");

            migrationBuilder.DropTable(
                name: "RoleAssignment",
                schema: "Access");

            migrationBuilder.DropTable(
                name: "UserClaim",
                schema: "Access");

            migrationBuilder.DropTable(
                name: "UserLogin",
                schema: "Access");

            migrationBuilder.DropTable(
                name: "UserToken",
                schema: "Access");

            migrationBuilder.DropTable(
                name: "VacancyPeriod",
                schema: "People");

            migrationBuilder.DropTable(
                name: "Tenure",
                schema: "People");

            migrationBuilder.DropTable(
                name: "Apartment",
                schema: "Building");

            migrationBuilder.DropTable(
                name: "Person",
                schema: "People");

            migrationBuilder.DropTable(
                name: "UserAccount",
                schema: "Access");

            // "System" holds the migration history table, which EF Core removes itself.
            foreach (var schema in BuildingHubDbContext.Schemas.Where(s => s != "System").Reverse())
            {
                migrationBuilder.DropSchema(schema);
            }
        }
    }
}
