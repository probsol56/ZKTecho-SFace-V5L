using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AttendanceApi.Migrations
{
    /// <inheritdoc />
    public partial class AddProcessJobs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ProcessJobs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    FromDate = table.Column<DateOnly>(type: "date", nullable: false),
                    ToDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Redownload = table.Column<bool>(type: "bit", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    Message = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    DaysProcessed = table.Column<int>(type: "int", nullable: false),
                    RowsWritten = table.Column<int>(type: "int", nullable: false),
                    AbsencesCreated = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProcessJobs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ProcessJobLocation",
                columns: table => new
                {
                    ProcessJobId = table.Column<int>(type: "int", nullable: false),
                    LocationId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProcessJobLocation", x => new { x.ProcessJobId, x.LocationId });
                    table.ForeignKey(
                        name: "FK_ProcessJobLocation_Locations_LocationId",
                        column: x => x.LocationId,
                        principalTable: "Locations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ProcessJobLocation_ProcessJobs_ProcessJobId",
                        column: x => x.ProcessJobId,
                        principalTable: "ProcessJobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProcessJobSteps",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProcessJobId = table.Column<int>(type: "int", nullable: false),
                    DeviceId = table.Column<int>(type: "int", nullable: true),
                    DeviceName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    ConnectionType = table.Column<int>(type: "int", nullable: false),
                    AgentCommandId = table.Column<int>(type: "int", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    Message = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProcessJobSteps", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProcessJobSteps_Devices_DeviceId",
                        column: x => x.DeviceId,
                        principalTable: "Devices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ProcessJobSteps_ProcessJobs_ProcessJobId",
                        column: x => x.ProcessJobId,
                        principalTable: "ProcessJobs",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProcessJobLocation_LocationId",
                table: "ProcessJobLocation",
                column: "LocationId");

            migrationBuilder.CreateIndex(
                name: "IX_ProcessJobs_Status",
                table: "ProcessJobs",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_ProcessJobSteps_DeviceId",
                table: "ProcessJobSteps",
                column: "DeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_ProcessJobSteps_ProcessJobId",
                table: "ProcessJobSteps",
                column: "ProcessJobId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProcessJobLocation");

            migrationBuilder.DropTable(
                name: "ProcessJobSteps");

            migrationBuilder.DropTable(
                name: "ProcessJobs");
        }
    }
}
