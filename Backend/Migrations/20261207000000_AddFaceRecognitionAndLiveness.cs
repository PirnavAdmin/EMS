using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace EmployeeManagementSystem.Migrations
{
    /// <inheritdoc />
    public partial class AddFaceRecognitionAndLiveness : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "employeefaceprofiles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    EmployeeId = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    OrganizationId = table.Column<int>(type: "int", nullable: false),
                    FaceReferenceKey = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    IsRegistered = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Status = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ConsentAcceptedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ConsentVersion = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    RegisteredAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    LastVerifiedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ReRegistrationRequestedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ReRegistrationRequestedBy = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    RevokedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    RevokedBy = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    RevocationReason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    FailureCount = table.Column<int>(type: "int", nullable: false),
                    AllowAlternativeAttendance = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    AlternativeAttendanceReason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_employeefaceprofiles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_employeefaceprofiles_employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "employees",
                        principalColumn: "Employee_Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "faceverificationsessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    EmployeeId = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    OrganizationId = table.Column<int>(type: "int", nullable: false),
                    AwsSessionId = table.Column<string>(type: "varchar(128)", maxLength: 128, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    AttendanceType = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    BlinkVerified = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    BlinkCount = table.Column<int>(type: "int", nullable: false),
                    LivenessStatus = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    LivenessConfidence = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: true),
                    ReferenceImageKey = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    FaceMatchScore = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: true),
                    VerificationStatus = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ContinuationExtended = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    FailureReason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ExpiresAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ConsumedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_faceverificationsessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_faceverificationsessions_employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "employees",
                        principalColumn: "Employee_Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "faceverificationlogs",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    EmployeeId = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    OrganizationId = table.Column<int>(type: "int", nullable: false),
                    VerificationSessionId = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci"),
                    AttendanceType = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    MatchStatus = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    MatchScore = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: true),
                    LivenessStatus = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    BlinkStatus = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    FailureReason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    IpAddress = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    UserAgent = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    VerifiedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_faceverificationlogs", x => x.Id);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.AddColumn<Guid>(
                name: "CheckInVerificationId",
                table: "attendance",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.AddColumn<Guid>(
                name: "CheckOutVerificationId",
                table: "attendance",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.CreateIndex(
                name: "IX_employeefaceprofiles_EmployeeId",
                table: "employeefaceprofiles",
                column: "EmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_employeefaceprofiles_EmployeeId_OrganizationId",
                table: "employeefaceprofiles",
                columns: new[] { "EmployeeId", "OrganizationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_employeefaceprofiles_OrganizationId",
                table: "employeefaceprofiles",
                column: "OrganizationId");

            migrationBuilder.CreateIndex(
                name: "IX_employeefaceprofiles_Status",
                table: "employeefaceprofiles",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_faceverificationsessions_AwsSessionId",
                table: "faceverificationsessions",
                column: "AwsSessionId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_faceverificationsessions_EmployeeId_OrganizationId_VerificationStatus",
                table: "faceverificationsessions",
                columns: new[] { "EmployeeId", "OrganizationId", "VerificationStatus" });

            migrationBuilder.CreateIndex(
                name: "IX_faceverificationsessions_ExpiresAt",
                table: "faceverificationsessions",
                column: "ExpiresAt");

            migrationBuilder.CreateIndex(
                name: "IX_faceverificationlogs_CreatedAt",
                table: "faceverificationlogs",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_faceverificationlogs_EmployeeId_OrganizationId_CreatedAt",
                table: "faceverificationlogs",
                columns: new[] { "EmployeeId", "OrganizationId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_faceverificationlogs_VerificationSessionId",
                table: "faceverificationlogs",
                column: "VerificationSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_attendance_CheckInVerificationId",
                table: "attendance",
                column: "CheckInVerificationId");

            migrationBuilder.CreateIndex(
                name: "IX_attendance_CheckOutVerificationId",
                table: "attendance",
                column: "CheckOutVerificationId");

            migrationBuilder.AddForeignKey(
                name: "FK_attendance_faceverificationsessions_CheckInVerificationId",
                table: "attendance",
                column: "CheckInVerificationId",
                principalTable: "faceverificationsessions",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);

            migrationBuilder.AddForeignKey(
                name: "FK_attendance_faceverificationsessions_CheckOutVerificationId",
                table: "attendance",
                column: "CheckOutVerificationId",
                principalTable: "faceverificationsessions",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_attendance_faceverificationsessions_CheckInVerificationId",
                table: "attendance");

            migrationBuilder.DropForeignKey(
                name: "FK_attendance_faceverificationsessions_CheckOutVerificationId",
                table: "attendance");

            migrationBuilder.DropIndex(
                name: "IX_attendance_CheckInVerificationId",
                table: "attendance");

            migrationBuilder.DropIndex(
                name: "IX_attendance_CheckOutVerificationId",
                table: "attendance");

            migrationBuilder.DropColumn(
                name: "CheckInVerificationId",
                table: "attendance");

            migrationBuilder.DropColumn(
                name: "CheckOutVerificationId",
                table: "attendance");

            migrationBuilder.DropTable(
                name: "faceverificationlogs");

            migrationBuilder.DropTable(
                name: "faceverificationsessions");

            migrationBuilder.DropTable(
                name: "employeefaceprofiles");
        }
    }
}
