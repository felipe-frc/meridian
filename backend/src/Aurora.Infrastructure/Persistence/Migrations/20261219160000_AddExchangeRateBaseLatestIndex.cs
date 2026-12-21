using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Aurora.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AuroraDbContext))]
[Migration("20261219160000_AddExchangeRateBaseLatestIndex")]
public sealed class AddExchangeRateBaseLatestIndex : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "ix_exchange_rates_base_ref_ingested_desc",
            table: "exchange_rates",
            columns: ["base_currency", "reference_timestamp", "ingested_at_utc"],
            descending: [false, true, true]);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_exchange_rates_base_ref_ingested_desc",
            table: "exchange_rates");
    }
}
