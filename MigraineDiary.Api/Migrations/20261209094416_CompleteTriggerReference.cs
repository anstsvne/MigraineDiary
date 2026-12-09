using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace MigraineDiary.Api.Migrations
{
    /// <inheritdoc />
    public partial class CompleteTriggerReference : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "Triggers",
                columns: new[] { "Id", "Name" },
                values: new object[,]
                {
                    { new Guid("8aaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"), "ExcessSleep" },
                    { new Guid("8bbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"), "Caffeine" },
                    { new Guid("8ccccccc-cccc-cccc-cccc-cccccccccccc"), "ChangeSleepSchedule" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "Triggers",
                keyColumn: "Id",
                keyValue: new Guid("8aaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));

            migrationBuilder.DeleteData(
                table: "Triggers",
                keyColumn: "Id",
                keyValue: new Guid("8bbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"));

            migrationBuilder.DeleteData(
                table: "Triggers",
                keyColumn: "Id",
                keyValue: new Guid("8ccccccc-cccc-cccc-cccc-cccccccccccc"));
        }
    }
}
