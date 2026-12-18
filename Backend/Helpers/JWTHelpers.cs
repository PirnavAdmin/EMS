
using EmployeeManagementSystem.Models;
using Microsoft.IdentityModel.Tokens;
using System;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace EmployeeManagementSystem.Helpers
{
    public class JwtHelper
    {
        private readonly IConfiguration _config;

        // Fixed JWT session duration: 24 hours
        private static readonly TimeSpan SessionDuration =
            TimeSpan.FromHours(24);

        public JwtHelper(IConfiguration config)
        {
            _config = config;
        }

        public string GenerateToken(
            Register user,
            string roleName,
            string employeeId,
            int? adminId,
            int? organizationId = null,
            string? organizationCode = null)
        {
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Email, user.Email),

                new Claim(
                    ClaimTypes.NameIdentifier,
                    user.RoleId.ToString()),

                new Claim(
                    "RoleId",
                    user.RoleId.ToString()),

                new Claim(
                    ClaimTypes.Role,
                    roleName),

                new Claim(
                    "EmployeeId",
                    employeeId)
            };

            // Add AdminId only when available
            if (adminId.HasValue)
            {
                claims.Add(
                    new Claim(
                        "AdminId",
                        adminId.Value.ToString()));
            }

            // Add OrganizationId only when available
            if (organizationId.HasValue)
            {
                claims.Add(
                    new Claim(
                        "OrganizationId",
                        organizationId.Value.ToString()));
            }

            // Add OrganizationCode only when available
            if (!string.IsNullOrEmpty(organizationCode))
            {
                claims.Add(
                    new Claim(
                        "OrganizationCode",
                        organizationCode));
            }

            var jwtKey = _config["Jwt:Key"];

            if (string.IsNullOrWhiteSpace(jwtKey))
            {
                throw new InvalidOperationException(
                    "JWT signing key is not configured.");
            }

            var key = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(jwtKey));

            var creds = new SigningCredentials(
                key,
                SecurityAlgorithms.HmacSha256);

            var token = new JwtSecurityToken(
                issuer: _config["Jwt:Issuer"],
                audience: _config["Jwt:Audience"],
                claims: claims,
                expires: DateTime.UtcNow.Add(SessionDuration),
                signingCredentials: creds);

            return new JwtSecurityTokenHandler()
                .WriteToken(token);
        }

        public string GenerateOnboardingToken(
            OnboardingCandidate candidate)
        {
            var claims = new List<Claim>
            {
                new Claim(
                    ClaimTypes.Email,
                    candidate.Email),

                // Identify login type
                new Claim(
                    "UserType",
                    "Onboarding"),

                // Candidate Id
                new Claim(
                    "OnboardingId",
                    candidate.OnboardingId),

                // Onboarding role
                new Claim(
                    ClaimTypes.Role,
                    "Onboarding")
            };

            if (candidate.OrganizationId.HasValue)
            {
                claims.Add(
                    new Claim(
                        "OrganizationId",
                        candidate.OrganizationId.Value.ToString()));
            }

            var jwtKey = _config["Jwt:Key"];

            if (string.IsNullOrWhiteSpace(jwtKey))
            {
                throw new InvalidOperationException(
                    "JWT signing key is not configured.");
            }

            var key = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(jwtKey));

            var creds = new SigningCredentials(
                key,
                SecurityAlgorithms.HmacSha256);

            var token = new JwtSecurityToken(
                issuer: _config["Jwt:Issuer"],
                audience: _config["Jwt:Audience"],
                claims: claims,
                expires: DateTime.UtcNow.Add(SessionDuration),
                signingCredentials: creds);

            return new JwtSecurityTokenHandler()
                .WriteToken(token);
        }
    }
}
