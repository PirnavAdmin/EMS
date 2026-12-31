using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

[Table("EmployeeMonthlyLeaveBalance")]
public class EmployeeMonthlyLeaveBalance
{
    [Key]
    public int Id { get; set; }

    public string Employee_Id { get; set; }

    public int? OrganizationId { get; set; }

    public int LeaveYear { get; set; }

    public int LeaveMonth { get; set; }

    [Column(TypeName = "decimal(10,2)")]
    public decimal MonthlyCredit { get; set; } = 1m;

    [Column(TypeName = "decimal(10,2)")]
    public decimal CarryForward { get; set; } = 0m;

    [Column(TypeName = "decimal(10,2)")]
    public decimal AvailableLeaves { get; set; } = 1m;

    [Column(TypeName = "decimal(10,2)")]
    public decimal UsedLeaves { get; set; } = 0m;

    [Column(TypeName = "decimal(10,2)")]
    public decimal LopLeaves { get; set; } = 0m;

    [Column(TypeName = "decimal(10,2)")]
    public decimal RemainingLeaves { get; set; } = 1m;

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}