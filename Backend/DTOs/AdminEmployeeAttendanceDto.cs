namespace EmployeeManagementSystem.DTOs

{

    public class AdminEmployeeAttendanceDto

    {

        public string EmployeeId { get; set; }

        public string EmployeeName { get; set; }
        public decimal TL { get; set; }

        public decimal UL { get; set; }

        public decimal BL { get; set; }

        public int TotalWorkingDays { get; set; }
     
        public List<AdminAttendanceDayDto> Days { get; set; }

    }

}
