using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AttendanceApi.Migrations
{
    /// <inheritdoc />
    public partial class StoreUnmatchedPunches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AttendanceLogs_Employees_EmployeeId",
                table: "AttendanceLogs");

            migrationBuilder.DropIndex(
                name: "IX_AttendanceLogs_DeviceId",
                table: "AttendanceLogs");

            migrationBuilder.DropIndex(
                name: "IX_AttendanceLogs_EmployeeId_DeviceId_Timestamp",
                table: "AttendanceLogs");

            migrationBuilder.AlterColumn<int>(
                name: "EmployeeId",
                table: "AttendanceLogs",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddColumn<string>(
                name: "DeviceUserId",
                table: "AttendanceLogs",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: false,
                defaultValue: "");

            // Every existing punch was matched (unknown users used to be dropped), so its
            // device user ID is its employee's. Must run before the unique index below:
            // left at "", two people punching on one device in the same second collide.
            // Wrapped in EXEC so it compiles only when it runs: an idempotent script puts it
            // in the same batch as the ADD COLUMN above, and SQL Server compiles a whole
            // batch up front - before DeviceUserId exists - failing with "Invalid column name".
            migrationBuilder.Sql("""
                EXEC(N'UPDATE l SET l.[DeviceUserId] = e.[DeviceUserId]
                FROM [AttendanceLogs] l
                INNER JOIN [Employees] e ON e.[Id] = l.[EmployeeId];');
                """);

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceLogs_DeviceId_DeviceUserId_Timestamp",
                table: "AttendanceLogs",
                columns: new[] { "DeviceId", "DeviceUserId", "Timestamp" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceLogs_EmployeeId",
                table: "AttendanceLogs",
                column: "EmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceLogs_Unmatched",
                table: "AttendanceLogs",
                column: "DeviceUserId",
                filter: "[EmployeeId] IS NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_AttendanceLogs_Employees_EmployeeId",
                table: "AttendanceLogs",
                column: "EmployeeId",
                principalTable: "Employees",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AttendanceLogs_Employees_EmployeeId",
                table: "AttendanceLogs");

            migrationBuilder.DropIndex(
                name: "IX_AttendanceLogs_DeviceId_DeviceUserId_Timestamp",
                table: "AttendanceLogs");

            migrationBuilder.DropIndex(
                name: "IX_AttendanceLogs_EmployeeId",
                table: "AttendanceLogs");

            migrationBuilder.DropIndex(
                name: "IX_AttendanceLogs_Unmatched",
                table: "AttendanceLogs");

            migrationBuilder.DropColumn(
                name: "DeviceUserId",
                table: "AttendanceLogs");

            migrationBuilder.AlterColumn<int>(
                name: "EmployeeId",
                table: "AttendanceLogs",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceLogs_DeviceId",
                table: "AttendanceLogs",
                column: "DeviceId");

            migrationBuilder.CreateIndex(
                name: "IX_AttendanceLogs_EmployeeId_DeviceId_Timestamp",
                table: "AttendanceLogs",
                columns: new[] { "EmployeeId", "DeviceId", "Timestamp" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_AttendanceLogs_Employees_EmployeeId",
                table: "AttendanceLogs",
                column: "EmployeeId",
                principalTable: "Employees",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
