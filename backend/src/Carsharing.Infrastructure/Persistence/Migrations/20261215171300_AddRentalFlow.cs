using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NetTopologySuite.Geometries;

#nullable disable

namespace Carsharing.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddRentalFlow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Rentals_CarId",
                table: "Rentals");

            migrationBuilder.RenameColumn(
                name: "StartedAt",
                table: "Rentals",
                newName: "PhaseStartedAt");

            migrationBuilder.AlterColumn<string>(
                name: "Status",
                table: "Rentals",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "text");

            migrationBuilder.AddColumn<string>(
                name: "CancellationReason",
                table: "Rentals",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "DrivingRateTyiynPerMinute",
                table: "Rentals",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<int>(
                name: "DrivingSeconds",
                table: "Rentals",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "DrivingStartedAt",
                table: "Rentals",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Point>(
                name: "EndLocation",
                table: "Rentals",
                type: "geography (point, 4326)",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "FreeInspectionMinutes",
                table: "Rentals",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "InspectionSeconds",
                table: "Rentals",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "InspectionStartedAt",
                table: "Rentals",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ParkingRateTyiynPerMinute",
                table: "Rentals",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<int>(
                name: "ParkingSeconds",
                table: "Rentals",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReservationExpiresAt",
                table: "Rentals",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<Point>(
                name: "StartLocation",
                table: "Rentals",
                type: "geography (point, 4326)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Rentals_CarId_Active",
                table: "Rentals",
                column: "CarId",
                unique: true,
                filter: "\"Status\" IN ('Reserved', 'Inspection', 'Driving', 'Parked')");

            migrationBuilder.CreateIndex(
                name: "IX_Rentals_ReservedAt",
                table: "Rentals",
                column: "ReservedAt");

            migrationBuilder.CreateIndex(
                name: "IX_Rentals_UserId_Active",
                table: "Rentals",
                column: "UserId",
                unique: true,
                filter: "\"Status\" IN ('Reserved', 'Inspection', 'Driving', 'Parked')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Rentals_CarId_Active",
                table: "Rentals");

            migrationBuilder.DropIndex(
                name: "IX_Rentals_ReservedAt",
                table: "Rentals");

            migrationBuilder.DropIndex(
                name: "IX_Rentals_UserId_Active",
                table: "Rentals");

            migrationBuilder.DropColumn(
                name: "CancellationReason",
                table: "Rentals");

            migrationBuilder.DropColumn(
                name: "DrivingRateTyiynPerMinute",
                table: "Rentals");

            migrationBuilder.DropColumn(
                name: "DrivingSeconds",
                table: "Rentals");

            migrationBuilder.DropColumn(
                name: "DrivingStartedAt",
                table: "Rentals");

            migrationBuilder.DropColumn(
                name: "EndLocation",
                table: "Rentals");

            migrationBuilder.DropColumn(
                name: "FreeInspectionMinutes",
                table: "Rentals");

            migrationBuilder.DropColumn(
                name: "InspectionSeconds",
                table: "Rentals");

            migrationBuilder.DropColumn(
                name: "InspectionStartedAt",
                table: "Rentals");

            migrationBuilder.DropColumn(
                name: "ParkingRateTyiynPerMinute",
                table: "Rentals");

            migrationBuilder.DropColumn(
                name: "ParkingSeconds",
                table: "Rentals");

            migrationBuilder.DropColumn(
                name: "ReservationExpiresAt",
                table: "Rentals");

            migrationBuilder.DropColumn(
                name: "StartLocation",
                table: "Rentals");

            migrationBuilder.RenameColumn(
                name: "PhaseStartedAt",
                table: "Rentals",
                newName: "StartedAt");

            migrationBuilder.AlterColumn<string>(
                name: "Status",
                table: "Rentals",
                type: "text",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldMaxLength: 20);

            migrationBuilder.CreateIndex(
                name: "IX_Rentals_CarId",
                table: "Rentals",
                column: "CarId");
        }
    }
}
