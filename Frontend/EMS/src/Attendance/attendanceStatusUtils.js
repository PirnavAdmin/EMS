/**
 * Shared pure helpers for displaying backend-calculated attendance statuses,
 * half-day leave deductions, reversals, and leave balance summaries.
 * No authoritative attendance calculation or leave deduction is performed here.
 */

export const isHalfDayLeaveStatus = (status) => {
  const normalized = String(status ?? "")
    .trim()
    .toLowerCase()
    .replace(/[\s_-]+/g, "");

  return ["halfday", "halfdayleave", "hd"].includes(normalized);
};

export const normalizeAttendanceDisplayStatus = (status) => {
  const raw = String(status ?? "").trim();
  const normalized = raw.toLowerCase().replace(/[\s_-]+/g, "");

  if (normalized === "halfdayleave") return "Half-Day Leave";
  if (normalized === "halfday" || normalized === "hd") return "Half Day";
  if (normalized === "present" || normalized === "p") return "Present";
  if (normalized === "absent" || normalized === "a") return "Absent";
  if (normalized === "late" || normalized === "lt") return "Late";
  if (normalized === "onleave" || normalized === "leave" || normalized === "ol") return "On Leave";
  if (normalized === "lossofpay" || normalized === "lop") return "Loss Of Pay";
  if (normalized === "missedcheckout" || normalized === "mc") return "Missed Checkout";
  if (normalized === "late&missedcheckout" || normalized === "latemissedcheckout" || normalized === "lmc") {
    return "Late & Missed Checkout";
  }

  return raw || "-";
};

export const formatLeaveDays = (value) => {
  const num = Number(value);
  if (!Number.isFinite(num)) return "0";
  return Number.isInteger(num) ? String(num) : num.toFixed(2).replace(/0$/, "");
};

export const summarizeCheckoutResult = (responseData) => {
  const data = responseData?.data || responseData || {};
  const status = data.status ?? data.Status ?? "";
  const workingHours = data.workingHours ?? data.WorkingHours ?? "";
  const workingMinutes = data.workingMinutes ?? data.WorkingMinutes ?? null;
  const deduction = data.leaveDeduction ?? data.LeaveDeduction ?? null;
  const outcome = deduction?.outcome ?? deduction?.Outcome ?? "NoAction";
  const deductionDays = Number(deduction?.days ?? deduction?.Days ?? 0);
  const paidDaysDeducted = Number(deduction?.paidDaysDeducted ?? deduction?.PaidDaysDeducted ?? 0);
  const lopDaysDeducted = Number(deduction?.lopDaysDeducted ?? deduction?.LopDaysDeducted ?? 0);
  const remainingBalance = deduction?.remainingBalance ?? deduction?.RemainingBalance ?? null;
  const deductionMessage = deduction?.message ?? deduction?.Message ?? "";
  const isHalfDay = isHalfDayLeaveStatus(status);

  let tone = "success";
  let headline = `Checked out — ${status || "Completed"}`;
  if (workingHours) {
    headline += ` (${workingHours})`;
  }

  if (outcome === "InsufficientBalanceLop" || outcome === "Failed") {
    tone = "warning";
  } else if (isHalfDay) {
    tone = "info";
  }

  let detail = deductionMessage;
  if (!detail) {
    if (outcome === "Deducted") {
      detail = `${formatLeaveDays(paidDaysDeducted || deductionDays)} day deducted from leave balance.`;
    } else if (outcome === "Reversed") {
      detail = `Previous automatic half-day deduction reversed.`;
    } else if (outcome === "AlreadyDeducted") {
      detail = `Automatic half-day deduction was already applied for this date.`;
    } else if (outcome === "InsufficientBalanceLop") {
      detail = `Insufficient leave balance. ${formatLeaveDays(lopDaysDeducted || deductionDays)} day recorded as LOP.`;
    } else if (outcome === "SkippedHoliday") {
      detail = `No leave deducted (holiday).`;
    } else if (outcome === "SkippedWeeklyOff") {
      detail = `No leave deducted (weekly off).`;
    } else if (outcome === "SkippedApprovedLeave") {
      detail = `No leave deducted (approved leave already covers this date).`;
    }
  }

  return {
    status,
    workingHours,
    workingMinutes,
    outcome,
    days: deductionDays,
    paidDaysDeducted,
    lopDaysDeducted,
    remainingBalance,
    isHalfDay,
    tone,
    headline,
    detail,
  };
};

export const normalizePooledLeaveBalance = (payload) => {
  const data = payload?.data || payload || {};

  const toNumber = (value, fallback = 0) => {
    const n = Number(value);
    return Number.isFinite(n) ? n : fallback;
  };

  const totalLeaves = toNumber(data.totalLeaves ?? data.TotalLeaves ?? data.tl ?? data.TL, 0);
  const usedLeaves = toNumber(data.usedLeaves ?? data.UsedLeaves ?? data.ul ?? data.UL, 0);
  const remainingLeaves = toNumber(
    data.remainingLeaves ?? data.RemainingLeaves ?? data.bl ?? data.BL,
    Math.max(0, totalLeaves - usedLeaves)
  );
  const lopLeaves = toNumber(data.lopLeaves ?? data.LopLeaves, 0);
  const autoHalfDayDeductions = toNumber(
    data.autoHalfDayDeductions ?? data.AutoHalfDayDeductions,
    0
  );
  const leaveCategoryConfigured = Boolean(
    data.leaveCategoryConfigured ?? data.LeaveCategoryConfigured ?? false
  );
  const policyNote = data.halfDayLeavePolicyNote ?? data.HalfDayLeavePolicyNote ?? "";

  return {
    totalLeaves,
    usedLeaves,
    remainingLeaves,
    lopLeaves,
    autoHalfDayDeductions,
    leaveCategoryConfigured,
    policyNote,
    cards: [
      { key: "total", label: "Total Leaves", value: formatLeaveDays(totalLeaves), tone: "earned" },
      { key: "used", label: "Used Leaves", value: formatLeaveDays(usedLeaves), tone: "casual" },
      { key: "remaining", label: "Remaining Balance", value: formatLeaveDays(remainingLeaves), tone: "remaining" },
      { key: "autoHalfDay", label: "Auto Half-Day Deductions", value: formatLeaveDays(autoHalfDayDeductions), tone: "halfday" },
      { key: "lop", label: "LOP Days", value: formatLeaveDays(lopLeaves), tone: "sick" },
    ],
  };
};

export const formatLeaveTransactionRow = (tx) => {
  const transactionType = tx?.transactionType ?? tx?.TransactionType ?? "Deduction";
  const paidDays = Number(tx?.paidDaysDeducted ?? tx?.PaidDaysDeducted ?? 0);
  const lopDays = Number(tx?.lopDaysDeducted ?? tx?.LopDaysDeducted ?? 0);
  const days = Number(tx?.days ?? tx?.Days ?? 0);
  const isReversed = Boolean(tx?.isReversed ?? tx?.IsReversed ?? false);
  const balanceBefore = Number(tx?.balanceBefore ?? tx?.BalanceBefore ?? 0);
  const balanceAfter = Number(tx?.balanceAfter ?? tx?.BalanceAfter ?? 0);
  const source = tx?.source ?? tx?.Source ?? "AutoAttendance";

  let typeLabel = transactionType;
  let badgeClass = "pending";

  if (transactionType === "Reversal") {
    typeLabel = "Reversal (+Restored)";
    badgeClass = "approved";
  } else if (transactionType === "Deduction") {
    if (isReversed) {
      typeLabel = "Deduction (Reversed)";
      badgeClass = "cancelled";
    } else if (lopDays > 0 && paidDays === 0) {
      typeLabel = "Insufficient Balance (LOP)";
      badgeClass = "rejected";
    } else {
      typeLabel = "Auto Half-Day Deduction";
      badgeClass = "pending";
    }
  } else if (transactionType === "DeductionFailed") {
    typeLabel = "Deduction Failed";
    badgeClass = "rejected";
  }

  return {
    id: tx?.id ?? tx?.Id,
    attendanceDate: tx?.attendanceDate ?? tx?.AttendanceDate ?? "",
    transactionType,
    typeLabel,
    badgeClass,
    daysLabel: formatLeaveDays(days),
    paidDaysLabel: formatLeaveDays(paidDays),
    lopDaysLabel: formatLeaveDays(lopDays),
    balanceChangeLabel: `${formatLeaveDays(balanceBefore)} → ${formatLeaveDays(balanceAfter)}`,
    sourceLabel: source === "AutoAttendance" ? "Automatic Attendance" : source,
    leaveCategory: tx?.leaveCategory ?? tx?.LeaveCategory ?? "Pooled Balance",
    reason: tx?.reason ?? tx?.Reason ?? "-",
    isReversed,
  };
};
