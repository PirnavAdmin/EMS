using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using EmployeeManagementSystem.DTOs;
using EmployeeManagementSystem.Helpers;
using EmployeeManagementSystem.Models;

namespace EmployeeManagementSystem.Helpers
{
    // Automated verification suite for Face Recognition domain rules, authorization helpers, and security invariants.
    public class FaceRecognitionVerificationRunner
    {
        private int _passed;
        private int _failed;

        public bool RunAllTests()
        {
            Console.WriteLine("================================================================================");
            Console.WriteLine("   EMS FACE RECOGNITION, LIVENESS & ATTENDANCE TICKET VERIFICATION SUITE        ");
            Console.WriteLine("================================================================================\n");

            Assert("1. AttendanceType normalization supports Registration, CheckIn, CheckOut", () =>
            {
                if (FaceRecognitionContextHelper.NormalizeAttendanceType("registration") != "Registration") return false;
                if (FaceRecognitionContextHelper.NormalizeAttendanceType("check-in") != "CheckIn") return false;
                if (FaceRecognitionContextHelper.NormalizeAttendanceType("checkOut") != "CheckOut") return false;

                try
                {
                    FaceRecognitionContextHelper.NormalizeAttendanceType("admin_bypass");
                    return false;
                }
                catch (FaceVerificationException ex)
                {
                    return ex.StatusCode == 400;
                }
            });

            Assert("2. HR/Admin role authorization strictly allows Admin, HR, SuperAdmin and blocks regular Employee", () =>
            {
                var employeeUser = new ClaimsPrincipal(new ClaimsIdentity(new[]
                {
                    new Claim("EmployeeId", "EMP001"),
                    new Claim("AdminId", "1"), // Employees carry AdminId in EMS JWTs; must NOT grant HR/Admin access
                    new Claim(ClaimTypes.Role, "Employee")
                }, "Test"));

                var hrUser = new ClaimsPrincipal(new ClaimsIdentity(new[]
                {
                    new Claim("EmployeeId", "EMP002"),
                    new Claim(ClaimTypes.Role, "HR")
                }, "Test"));

                var adminUser = new ClaimsPrincipal(new ClaimsIdentity(new[]
                {
                    new Claim("AdminId", "1"),
                    new Claim(ClaimTypes.Role, "Admin")
                }, "Test"));

                return !FaceRecognitionContextHelper.IsHrOrAdmin(employeeUser)
                    && FaceRecognitionContextHelper.IsHrOrAdmin(hrUser)
                    && FaceRecognitionContextHelper.IsHrOrAdmin(adminUser);
            });

            Assert("3. Employee key sanitization strips path traversal characters", () =>
            {
                var safe = FaceRecognitionContextHelper.SanitizeEmployeeKeySegment("../EMP-001/../../secret");
                return safe == "EMP001secret";
            });

            Assert("4. DTO contracts bind verification ticket fields cleanly", () =>
            {
                var id = Guid.NewGuid();
                var checkInDto = new CheckInLocationDto
                {
                    Latitude = 17.3850m,
                    Longitude = 78.4867m,
                    VerificationId = id
                };
                var checkOutDto = new CheckOutLocationDto
                {
                    Latitude = 17.3850m,
                    Longitude = 78.4867m,
                    VerificationId = id,
                    LocationChangeReason = "Client site meeting"
                };

                return checkInDto.VerificationId == id && checkOutDto.VerificationId == id;
            });

            Console.WriteLine($"\nVERIFICATION SUMMARY: {_passed} PASSED, {_failed} FAILED");
            return _failed == 0;
        }

        private void Assert(string name, Func<bool> check)
        {
            try
            {
                if (check())
                {
                    _passed++;
                    Console.WriteLine($"[PASS] {name}");
                }
                else
                {
                    _failed++;
                    Console.WriteLine($"[FAIL] {name}");
                }
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine($"[FAIL] {name} -> {ex.Message}");
            }
        }
    }
}
