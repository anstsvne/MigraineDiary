using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MigraineDiary.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddMedicationTakenDate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "TakenDate",
                table: "AttackMedications",
                type: "date",
                nullable: true);

            // Only historical one-day attacks reveal an unambiguous intake date.
            // Do not infer a calendar date for multi-day attacks from UTC timestamps:
            // the user's original timezone is no longer available.
            migrationBuilder.Sql(
                @"UPDATE ""AttackMedications"" AS medication
                  SET ""TakenDate"" = attack.""StartDate""
                  FROM ""MigraineAttacks"" AS attack
                  WHERE medication.""MigraineAttackId"" = attack.""Id""
                    AND attack.""StartDate"" = attack.""EndDate""
                    AND medication.""TakenDate"" IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TakenDate",
                table: "AttackMedications");
        }
    }
}
