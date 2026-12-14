namespace EmployeeManagementSystem.DTOs.Logistics
{
    public class ReportPaginationDto
    {
        public int PageNumber { get; set; }
        public int PageSize { get; set; }
        public int TotalRecords { get; set; }
        public int TotalPages { get; set; }
    }

    public class LogisticsReportPagedResponseDto<T>
    {
        public bool Success { get; set; } = true;
        public string Message { get; set; } = "Report retrieved successfully";
        public List<T> Data { get; set; } = new();
        public ReportPaginationDto Pagination { get; set; } = new();
    }

    public class LogisticsReportApiResponseDto<T>
    {
        public bool Success { get; set; } = true;
        public string Message { get; set; } = "Report retrieved successfully";
        public T Data { get; set; } = default!;
    }
}
