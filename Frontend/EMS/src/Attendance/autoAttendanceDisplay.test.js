import test from "node:test";
import assert from "node:assert/strict";
import {
  formatLeaveDays,
  formatLeaveTransactionRow,
  isHalfDayLeaveStatus,
  normalizeAttendanceDisplayStatus,
  normalizePooledLeaveBalance,
  summarizeCheckoutResult,
} from "./attendanceStatusUtils.js";

test("isHalfDayLeaveStatus recognizes Half-Day Leave, Half Day, and HD", () => {
  assert.equal(isHalfDayLeaveStatus("Half-Day Leave"), true);
  assert.equal(isHalfDayLeaveStatus("Half Day"), true);
  assert.equal(isHalfDayLeaveStatus("HD"), true);
  assert.equal(isHalfDayLeaveStatus("half_day_leave"), true);
  assert.equal(isHalfDayLeaveStatus("Present"), false);
  assert.equal(isHalfDayLeaveStatus("Late"), false);
});

test("normalizeAttendanceDisplayStatus preserves Half-Day Leave and Present", () => {
  assert.equal(normalizeAttendanceDisplayStatus("Half-Day Leave"), "Half-Day Leave");
  assert.equal(normalizeAttendanceDisplayStatus("Half Day"), "Half Day");
  assert.equal(normalizeAttendanceDisplayStatus("HD"), "Half Day");
  assert.equal(normalizeAttendanceDisplayStatus("Present"), "Present");
  assert.equal(normalizeAttendanceDisplayStatus("P"), "Present");
});

test("summarizeCheckoutResult handles Half-Day Leave with 0.5 deduction", () => {
  const result = summarizeCheckoutResult({
    message: "Check-out successful",
    workingMinutes: 330,
    workingHours: "5h 30m",
    status: "Half-Day Leave",
    leaveDeduction: {
      deductionApplied: true,
      lopApplied: false,
      reversed: false,
      outcome: "Deducted",
      days: 0.5,
      paidDaysDeducted: 0.5,
      lopDaysDeducted: 0,
      remainingBalance: 1.5,
      message: "0.5 day automatically deducted from leave balance. Remaining balance: 1.5 day(s).",
    },
  });

  assert.equal(result.isHalfDay, true);
  assert.equal(result.tone, "info");
  assert.equal(result.headline, "Checked out — Half-Day Leave (5h 30m)");
  assert.equal(result.remainingBalance, 1.5);
  assert.match(result.detail, /0\.5 day automatically deducted/);
});

test("summarizeCheckoutResult handles Present (exact 6 hours)", () => {
  const result = summarizeCheckoutResult({
    workingMinutes: 360,
    workingHours: "6h 0m",
    status: "Present",
    leaveDeduction: {
      deductionApplied: false,
      outcome: "NoAction",
      days: 0,
      message: "No leave balance adjustment required.",
    },
  });

  assert.equal(result.isHalfDay, false);
  assert.equal(result.tone, "success");
  assert.equal(result.headline, "Checked out — Present (6h 0m)");
});

test("summarizeCheckoutResult surfaces insufficient balance LOP warning", () => {
  const result = summarizeCheckoutResult({
    workingHours: "4h 0m",
    status: "Half-Day Leave",
    leaveDeduction: {
      deductionApplied: false,
      lopApplied: true,
      outcome: "InsufficientBalanceLop",
      days: 0.5,
      paidDaysDeducted: 0,
      lopDaysDeducted: 0.5,
      remainingBalance: 0,
      message: "Insufficient leave balance (0 day available). 0.5 day recorded as LOP per policy.",
    },
  });

  assert.equal(result.tone, "warning");
  assert.equal(result.lopDaysDeducted, 0.5);
  assert.match(result.detail, /Insufficient leave balance/);
});

test("summarizeCheckoutResult handles reversal after HR correction", () => {
  const result = summarizeCheckoutResult({
    status: "Present",
    workingHours: "6h 15m",
    leaveDeduction: {
      reversed: true,
      outcome: "Reversed",
      days: 0.5,
      paidDaysDeducted: 0.5,
      remainingBalance: 2,
      message: "Automatic 0.5-day leave deduction reversed. Updated remaining balance: 2 day(s).",
    },
  });

  assert.equal(result.tone, "success");
  assert.equal(result.outcome, "Reversed");
  assert.match(result.detail, /reversed/i);
});

test("normalizePooledLeaveBalance maps backend fields with 0.5 precision", () => {
  const normalized = normalizePooledLeaveBalance({
    employeeId: "EMP001",
    TL: 12,
    UL: 0.5,
    BL: 11.5,
    totalLeaves: 12,
    usedLeaves: 0.5,
    remainingLeaves: 1.5,
    lopLeaves: 0.5,
    autoHalfDayDeductions: 0.5,
    leaveCategoryConfigured: false,
    halfDayLeavePolicyNote: "Pooled monthly leave balance is used.",
  });

  assert.equal(normalized.usedLeaves, 0.5);
  assert.equal(normalized.remainingLeaves, 1.5);
  assert.equal(normalized.autoHalfDayDeductions, 0.5);
  assert.equal(normalized.lopLeaves, 0.5);
  assert.equal(normalized.leaveCategoryConfigured, false);
  assert.equal(normalized.cards.find((c) => c.key === "remaining")?.value, "1.5");
  assert.equal(normalized.cards.find((c) => c.key === "used")?.value, "0.5");
});

test("formatLeaveTransactionRow differentiates Deduction, Reversed, and LOP rows", () => {
  const activeDeduction = formatLeaveTransactionRow({
    id: 1,
    attendanceDate: "2026-12-30T00:00:00Z",
    transactionType: "Deduction",
    days: 0.5,
    paidDaysDeducted: 0.5,
    lopDaysDeducted: 0,
    balanceBefore: 2,
    balanceAfter: 1.5,
    source: "AutoAttendance",
    isReversed: false,
  });
  assert.equal(activeDeduction.typeLabel, "Auto Half-Day Deduction");
  assert.equal(activeDeduction.balanceChangeLabel, "2 → 1.5");
  assert.equal(activeDeduction.sourceLabel, "Automatic Attendance");

  const reversedDeduction = formatLeaveTransactionRow({
    id: 1,
    transactionType: "Deduction",
    days: 0.5,
    paidDaysDeducted: 0.5,
    lopDaysDeducted: 0,
    balanceBefore: 2,
    balanceAfter: 1.5,
    isReversed: true,
  });
  assert.equal(reversedDeduction.typeLabel, "Deduction (Reversed)");
  assert.equal(reversedDeduction.badgeClass, "cancelled");

  const reversal = formatLeaveTransactionRow({
    id: 2,
    transactionType: "Reversal",
    days: 0.5,
    paidDaysDeducted: 0.5,
    lopDaysDeducted: 0,
    balanceBefore: 1.5,
    balanceAfter: 2,
  });
  assert.equal(reversal.typeLabel, "Reversal (+Restored)");
  assert.equal(reversal.badgeClass, "approved");

  const lopRow = formatLeaveTransactionRow({
    id: 3,
    transactionType: "Deduction",
    days: 0.5,
    paidDaysDeducted: 0,
    lopDaysDeducted: 0.5,
    balanceBefore: 0,
    balanceAfter: 0,
  });
  assert.equal(lopRow.typeLabel, "Insufficient Balance (LOP)");
  assert.equal(lopRow.badgeClass, "rejected");
});

test("formatLeaveDays formats integers and half-day decimals cleanly", () => {
  assert.equal(formatLeaveDays(2), "2");
  assert.equal(formatLeaveDays(1.5), "1.5");
  assert.equal(formatLeaveDays(0.5), "0.5");
  assert.equal(formatLeaveDays(null), "0");
});
