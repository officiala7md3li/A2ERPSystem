using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DomainDrivenERP.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class Phase4_AccountingCompanyId_ProductUomFk_DecimalTransactions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Accounts_HeadCode",
                table: "Accounts");

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                table: "Accounts",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateIndex(
                name: "IX_Accounts_CompanyId",
                table: "Accounts",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_Accounts_CompanyId_HeadCode",
                table: "Accounts",
                columns: new[] { "CompanyId", "HeadCode" },
                unique: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CompanyId",
                table: "Journals",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "SourceDocumentId",
                table: "Journals",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceDocumentType",
                table: "Journals",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Journals_CompanyId",
                table: "Journals",
                column: "CompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_Journals_SourceDocumentType_SourceDocumentId",
                table: "Journals",
                columns: new[] { "SourceDocumentType", "SourceDocumentId" });

            migrationBuilder.AlterColumn<decimal>(
                name: "Debit",
                table: "Transactions",
                type: "decimal(18,4)",
                nullable: false,
                oldClrType: typeof(double),
                oldType: "float");

            migrationBuilder.AlterColumn<decimal>(
                name: "Credit",
                table: "Transactions",
                type: "decimal(18,4)",
                nullable: false,
                oldClrType: typeof(double),
                oldType: "float");

            migrationBuilder.AddColumn<decimal>(
                name: "BaseAmount",
                table: "LineTaxBreakdowns",
                type: "decimal(18,4)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "CalculationMethod",
                table: "LineTaxBreakdowns",
                type: "nvarchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Percentage");

            migrationBuilder.Sql(@"
DECLARE @PcsId uniqueidentifier = '11111111-0000-0000-0000-000000000001';
SELECT TOP 1 @PcsId = Id FROM UnitOfMeasures WHERE Code = N'PCS';
IF NOT EXISTS (SELECT 1 FROM UnitOfMeasures WHERE Id = @PcsId)
BEGIN
    INSERT INTO UnitOfMeasures (Id, Code, NameEn, NameAr, Type, ConversionFactor, BaseUomId, IsActive, CreatedOnUtc, ModifiedOnUtc, Cancelled)
    VALUES (@PcsId, N'PCS', N'Piece', N'قطعة', N'Quantity', 1.000000, NULL, 1, GETUTCDATE(), NULL, 0);
END
UPDATE Products
SET UnitOfMeasureId = @PcsId
WHERE UnitOfMeasureId = '00000000-0000-0000-0000-000000000000'
   OR NOT EXISTS (SELECT 1 FROM UnitOfMeasures WHERE Id = Products.UnitOfMeasureId);");

            migrationBuilder.AddForeignKey(
                name: "FK_Products_UnitOfMeasures_UnitOfMeasureId",
                table: "Products",
                column: "UnitOfMeasureId",
                principalTable: "UnitOfMeasures",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Products_UnitOfMeasures_UnitOfMeasureId",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "BaseAmount",
                table: "LineTaxBreakdowns");

            migrationBuilder.DropColumn(
                name: "CalculationMethod",
                table: "LineTaxBreakdowns");

            migrationBuilder.AlterColumn<double>(
                name: "Debit",
                table: "Transactions",
                type: "float",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)");

            migrationBuilder.AlterColumn<double>(
                name: "Credit",
                table: "Transactions",
                type: "float",
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "decimal(18,4)");

            migrationBuilder.DropIndex(
                name: "IX_Journals_CompanyId",
                table: "Journals");

            migrationBuilder.DropIndex(
                name: "IX_Journals_SourceDocumentType_SourceDocumentId",
                table: "Journals");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "Journals");

            migrationBuilder.DropColumn(
                name: "SourceDocumentId",
                table: "Journals");

            migrationBuilder.DropColumn(
                name: "SourceDocumentType",
                table: "Journals");

            migrationBuilder.DropIndex(
                name: "IX_Accounts_CompanyId",
                table: "Accounts");

            migrationBuilder.DropIndex(
                name: "IX_Accounts_CompanyId_HeadCode",
                table: "Accounts");

            migrationBuilder.DropColumn(
                name: "CompanyId",
                table: "Accounts");

            migrationBuilder.CreateIndex(
                name: "IX_Accounts_HeadCode",
                table: "Accounts",
                column: "HeadCode",
                unique: true);
        }
    }
}
