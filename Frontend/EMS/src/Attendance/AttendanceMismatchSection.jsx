import React, { useEffect, useMemo, useState } from "react";
import AppPagination from "../components/AppPagination";
import { toast } from "../components/common/Toast/toastService";
import { TableSkeleton } from "../components/Skeletons";
import {
  approveLocationMismatch,
  getLeaveMismatchRequests,
  rejectLocationMismatch,
  sendLocationMismatchWarning,
} from "../services/leaveService";
import { getStoredToken } from "../utils/authStorage";
import { extractCollection } from "../utils/collections";
import { formatDate, parseDate } from "../utils/date";

const ROWS_PER_PAGE = 5;

const normalizeText = (value) => String(value ?? "").toLowerCase().trim();

const formatMismatchDate = (value) => {
  const parsedDate = parseDate(value);

  if (!parsedDate) {
    return "-";
  }

  const isoDateMatch = String(value ?? "")
    .trim()
    .match(/^(\d{4})-(\d{2})-(\d{2})(?:$|T|\s)/);

  if (isoDateMatch) {
    const [, yearValue, monthValue, dayValue] = isoDateMatch;
    const year = Number(yearValue);
    const month = Number(monthValue);
    const day = Number(dayValue);

    if (
      parsedDate.getFullYear() !== year ||
      parsedDate.getMonth() !== month - 1 ||
      parsedDate.getDate() !== day
    ) {
      return "-";
    }
  }

  return formatDate(parsedDate);
};

const extractMismatchErrorMessage = (error, fallbackMessage) => {
  const responseData = error?.response?.data;

  if (typeof responseData === "string" && responseData.trim()) {
    return responseData.trim();
  }

  return (
    responseData?.message ||
    responseData?.Message ||
    responseData?.title ||
    error?.message ||
    fallbackMessage
  );
};

const getMismatchConfirmConfig = (actionType) => {
  if (actionType === "approve") {
    return {
      title: "Approve Attendance Mismatch",
      message: "Are you sure you want to approve this attendance mismatch?",
      confirmLabel: "Approve",
      loadingLabel: "Approving...",
      buttonClass: "attendance-mismatch-btn attendance-mismatch-btn-approve",
    };
  }

  if (actionType === "reject") {
    return {
      title: "Reject Attendance Mismatch",
      message:
        "Are you sure you want to reject this attendance mismatch? The employee's attendance for this date will be considered Leave.",
      confirmLabel: "Reject",
      loadingLabel: "Rejecting...",
      buttonClass: "attendance-mismatch-btn attendance-mismatch-btn-reject",
    };
  }

  return {
    title: "Send Warning Email",
    message: "Are you sure you want to send a warning email to this employee?",
    confirmLabel: "Send Warning",
    loadingLabel: "Sending...",
    buttonClass: "attendance-mismatch-btn attendance-mismatch-btn-warning",
  };
};

function AttendanceMismatchSection({ search = "" }) {
  const [mismatchData, setMismatchData] = useState([]);
  const [mismatchLoading, setMismatchLoading] = useState(true);
  const [mismatchError, setMismatchError] = useState("");
  const [mismatchRequestVersion, setMismatchRequestVersion] = useState(0);
  const [selectedMismatchReason, setSelectedMismatchReason] = useState(null);
  const [mismatchConfirmAction, setMismatchConfirmAction] = useState(null);
  const [mismatchActionLoading, setMismatchActionLoading] = useState("");
  const [currentPage, setCurrentPage] = useState(1);

  useEffect(() => {
    let isCurrentRequest = true;
    setMismatchLoading(true);
    setMismatchError("");

    const fetchMismatchRequests = async () => {
      try {
        const token = getStoredToken();
        const response = await getLeaveMismatchRequests({
          cacheTTL: 0,
          headers: token
            ? {
                Authorization: `Bearer ${token}`,
              }
            : {},
        });
        const records = Array.isArray(response.data)
          ? response.data
          : extractCollection(response.data);

        if (isCurrentRequest) {
          setMismatchData(records);
        }
      } catch (error) {
        console.error("Failed to load mismatch attendance records:", error);

        if (isCurrentRequest) {
          setMismatchData([]);
          setMismatchError("Unable to load mismatch records. Please try again.");
        }
      } finally {
        if (isCurrentRequest) {
          setMismatchLoading(false);
        }
      }
    };

    void fetchMismatchRequests();

    return () => {
      isCurrentRequest = false;
    };
  }, [mismatchRequestVersion]);

  const normalizedSearch = useMemo(() => normalizeText(search), [search]);

  const filteredMismatchRecords = useMemo(
    () =>
      mismatchData.filter(
        (record) =>
          !normalizedSearch ||
          [
            record.employeeName,
            record.employeeId,
            record.reason,
            record.distance,
          ].some((value) => normalizeText(value).includes(normalizedSearch))
      ),
    [mismatchData, normalizedSearch]
  );

  const totalPages = Math.max(
    1,
    Math.ceil(filteredMismatchRecords.length / ROWS_PER_PAGE)
  );

  useEffect(() => {
    setCurrentPage(1);
  }, [normalizedSearch]);

  useEffect(() => {
    if (currentPage > totalPages) {
      setCurrentPage(totalPages);
    }
  }, [currentPage, totalPages]);

  const paginatedMismatchRecords = useMemo(() => {
    const startIndex = (currentPage - 1) * ROWS_PER_PAGE;
    return filteredMismatchRecords.slice(startIndex, startIndex + ROWS_PER_PAGE);
  }, [currentPage, filteredMismatchRecords]);

  const openMismatchReasonModal = (record, event) => {
    event?.stopPropagation?.();
    setSelectedMismatchReason({
      id: record?.id,
      employeeName: record?.employeeName || "-",
      employeeId: record?.employeeId || "-",
      date: record?.date,
      distance: record?.distance,
      reason: record?.reason ?? "",
    });
  };

  const handleMismatchActionConfirm = async () => {
    const actionType = mismatchConfirmAction?.type;
    const record = mismatchConfirmAction?.record;

    if (!actionType || !record?.id || mismatchActionLoading) {
      return;
    }

    const token = getStoredToken();
    const requestConfig = {
      headers: token
        ? {
            Authorization: `Bearer ${token}`,
          }
        : {},
    };

    try {
      setMismatchActionLoading(`${record.id}-${actionType}`);

      if (actionType === "approve") {
        const res = await approveLocationMismatch(record.id, requestConfig);
        toast.success(
          res?.data?.message || "Attendance mismatch approved successfully."
        );
        setMismatchData((prev) => prev.filter((item) => item.id !== record.id));
        setMismatchRequestVersion((version) => version + 1);
      } else if (actionType === "reject") {
        const res = await rejectLocationMismatch(record.id, requestConfig);
        toast.success(
          res?.data?.message ||
            "Attendance mismatch rejected successfully. The employee's attendance has been updated to Leave."
        );
        setMismatchData((prev) => prev.filter((item) => item.id !== record.id));
        setMismatchRequestVersion((version) => version + 1);
      } else if (actionType === "warning") {
        const res = await sendLocationMismatchWarning(record.id, requestConfig);
        toast.success(res?.data?.message || "Warning email sent successfully.");
        setMismatchData((prev) =>
          prev.map((item) =>
            item.id === record.id ? { ...item, warningSent: true } : item
          )
        );
      }

      setMismatchConfirmAction(null);
    } catch (error) {
      const fallbackMessage =
        actionType === "approve"
          ? "Unable to approve attendance mismatch."
          : actionType === "reject"
            ? "Unable to reject attendance mismatch."
            : "Unable to send warning email.";
      toast.error(extractMismatchErrorMessage(error, fallbackMessage));
    } finally {
      setMismatchActionLoading("");
    }
  };

  return (
    <>
      {mismatchLoading ? (
        <TableSkeleton
          rows={5}
          columns={[
            { width: "22%", type: "text", headerWidth: "58%" },
            { width: "24%", type: "text", headerWidth: "62%" },
            { width: "13%", type: "text", headerWidth: "54%" },
            { width: "11%", type: "text", headerWidth: "54%" },
            { width: "30%", type: "actions", headerWidth: "54%" },
          ]}
        />
      ) : (
        <div className="attendance-table attendance-mismatch-wrapper">
          <div className="attendance-table-scroll">
            <table className="attendance-daily-table attendance-mismatch-table">
              <thead>
                <tr>
                  <th scope="col">Employee</th>
                  <th scope="col">Reason</th>
                  <th scope="col">Date</th>
                  <th scope="col">Distance</th>
                  <th scope="col">Action</th>
                </tr>
              </thead>
              <tbody>
                {mismatchError ? (
                  <tr>
                    <td
                      colSpan={5}
                      role="alert"
                      className="attendance-empty attendance-empty-table"
                    >
                      {mismatchError}{" "}
                      <button
                        type="button"
                        className="attendance-mismatch-retry-btn"
                        onClick={() =>
                          setMismatchRequestVersion((version) => version + 1)
                        }
                      >
                        Retry
                      </button>
                    </td>
                  </tr>
                ) : filteredMismatchRecords.length === 0 ? (
                  <tr>
                    <td
                      colSpan={5}
                      className="attendance-empty attendance-empty-table"
                    >
                      {normalizedSearch
                        ? "No matching records found"
                        : "No mismatch records found"}
                    </td>
                  </tr>
                ) : (
                  paginatedMismatchRecords.map((record) => {
                    const reasonIsEmpty =
                      record.reason == null || String(record.reason).trim() === "";
                    const reasonText = reasonIsEmpty ? "-" : record.reason;
                    const distanceIsEmpty =
                      record.distance == null ||
                      String(record.distance).trim() === "";
                    const distanceText = distanceIsEmpty ? "-" : record.distance;
                    const isRowActionLoading = mismatchActionLoading.startsWith(
                      `${record.id}-`
                    );
                    const isWarningSent = Boolean(
                      record.warningSent ?? record.WarningSent
                    );

                    return (
                      <tr key={record.id} className="attendance-daily-row">
                        <td className="attendance-mismatch-employee-cell">
                          <div className="attendance-mismatch-employee-meta">
                            <strong className="attendance-daily-employee-name">
                              {record.employeeName || "-"}
                            </strong>
                            <span className="attendance-daily-employee-id">
                              {record.employeeId || "-"}
                            </span>
                          </div>
                        </td>
                        <td
                          className="attendance-mismatch-reason-cell"
                          title={
                            reasonIsEmpty
                              ? "No reason provided."
                              : String(reasonText)
                          }
                        >
                          <button
                            type="button"
                            className="attendance-mismatch-reason-trigger"
                            onClick={(event) =>
                              openMismatchReasonModal(record, event)
                            }
                            aria-label={`View full mismatch reason for ${
                              record.employeeName || record.employeeId || "employee"
                            }`}
                          >
                            <span className="attendance-mismatch-reason-text">
                              {reasonText}
                            </span>
                          </button>
                        </td>
                        <td className="attendance-mismatch-date-cell">
                          {formatMismatchDate(record.date)}
                        </td>
                        <td className="attendance-mismatch-distance-cell">
                          {distanceText}
                        </td>
                        <td
                          className="attendance-mismatch-action-cell"
                          onClick={(event) => event.stopPropagation()}
                        >
                          <button
                            type="button"
                            className="attendance-mismatch-btn attendance-mismatch-btn-approve"
                            disabled={
                              isRowActionLoading || Boolean(mismatchActionLoading)
                            }
                            onClick={() =>
                              setMismatchConfirmAction({
                                type: "approve",
                                record,
                              })
                            }
                          >
                            {mismatchActionLoading === `${record.id}-approve`
                              ? "Processing..."
                              : "Approve"}
                          </button>

                          <button
                            type="button"
                            className="attendance-mismatch-btn attendance-mismatch-btn-reject"
                            disabled={
                              isRowActionLoading || Boolean(mismatchActionLoading)
                            }
                            onClick={() =>
                              setMismatchConfirmAction({
                                type: "reject",
                                record,
                              })
                            }
                          >
                            {mismatchActionLoading === `${record.id}-reject`
                              ? "Processing..."
                              : "Reject"}
                          </button>

                          <button
                            type="button"
                            className="attendance-mismatch-btn attendance-mismatch-btn-warning"
                            disabled={
                              isRowActionLoading ||
                              Boolean(mismatchActionLoading) ||
                              isWarningSent
                            }
                            title={
                              isWarningSent
                                ? "Warning email already sent"
                                : "Send warning email"
                            }
                            onClick={() =>
                              setMismatchConfirmAction({
                                type: "warning",
                                record,
                              })
                            }
                          >
                            {mismatchActionLoading === `${record.id}-warning`
                              ? "Sending..."
                              : "Warning"}
                          </button>
                        </td>
                      </tr>
                    );
                  })
                )}
              </tbody>
            </table>
          </div>
        </div>
      )}

      <AppPagination
        totalItems={filteredMismatchRecords.length}
        currentPage={currentPage}
        pageSize={ROWS_PER_PAGE}
        onPageChange={setCurrentPage}
        itemLabel="mismatch records"
      />

      {selectedMismatchReason && (
        <div
          className="attendance-modal-overlay location-modal-overlay"
          role="presentation"
          onClick={() => setSelectedMismatchReason(null)}
        >
          <div
            className="location-modal attendance-mismatch-modal"
            role="dialog"
            aria-modal="true"
            aria-labelledby="attendance-mismatch-reason-title"
            onClick={(event) => event.stopPropagation()}
          >
            <div className="location-modal-header">
              <div className="location-modal-title-group">
                <h3 id="attendance-mismatch-reason-title">
                  Attendance Mismatch Reason
                </h3>
                <p>
                  {selectedMismatchReason.employeeName || "-"} (
                  {selectedMismatchReason.employeeId || "-"})
                </p>
              </div>
              <button
                type="button"
                className="location-modal-close"
                onClick={() => setSelectedMismatchReason(null)}
                aria-label="Close mismatch reason dialog"
              >
                ×
              </button>
            </div>

            <div className="location-modal-body">
              <div className="attendance-mismatch-detail-grid">
                <div className="attendance-location-summary-item">
                  <span>Employee</span>
                  <strong>{selectedMismatchReason.employeeName || "-"}</strong>
                </div>
                <div className="attendance-location-summary-item">
                  <span>Employee ID</span>
                  <strong>{selectedMismatchReason.employeeId || "-"}</strong>
                </div>
                <div className="attendance-location-summary-item">
                  <span>Date</span>
                  <strong>{formatMismatchDate(selectedMismatchReason.date)}</strong>
                </div>
                <div className="attendance-location-summary-item">
                  <span>Distance</span>
                  <strong>
                    {selectedMismatchReason.distance &&
                    String(selectedMismatchReason.distance).trim() !== ""
                      ? selectedMismatchReason.distance
                      : "-"}
                  </strong>
                </div>
              </div>

              <div className="attendance-mismatch-full-reason-section">
                <span className="attendance-mismatch-full-reason-label">
                  Reason
                </span>
                <div className="attendance-mismatch-full-reason-box">
                  {String(selectedMismatchReason.reason ?? "").trim()
                    ? String(selectedMismatchReason.reason)
                    : "No reason provided."}
                </div>
              </div>

              <div className="attendance-mismatch-modal-footer">
                <button
                  type="button"
                  className="attendance-mismatch-close-btn"
                  onClick={() => setSelectedMismatchReason(null)}
                >
                  Close
                </button>
              </div>
            </div>
          </div>
        </div>
      )}

      {mismatchConfirmAction &&
        (() => {
          const config = getMismatchConfirmConfig(mismatchConfirmAction.type);
          const record = mismatchConfirmAction.record;
          const isProcessing = Boolean(mismatchActionLoading);

          return (
            <div
              className="attendance-modal-overlay location-modal-overlay"
              role="presentation"
              onClick={() => !isProcessing && setMismatchConfirmAction(null)}
            >
              <div
                className="location-modal attendance-mismatch-modal"
                role="dialog"
                aria-modal="true"
                aria-labelledby="attendance-mismatch-confirm-title"
                onClick={(event) => event.stopPropagation()}
              >
                <div className="location-modal-header">
                  <div className="location-modal-title-group">
                    <h3 id="attendance-mismatch-confirm-title">
                      {config.title}
                    </h3>
                  </div>
                  <button
                    type="button"
                    className="location-modal-close"
                    onClick={() =>
                      !isProcessing && setMismatchConfirmAction(null)
                    }
                    disabled={isProcessing}
                    aria-label="Close confirmation dialog"
                  >
                    ×
                  </button>
                </div>

                <div className="location-modal-body">
                  <p className="attendance-mismatch-confirm-message">
                    {config.message}
                  </p>

                  <div className="attendance-mismatch-detail-grid">
                    <div className="attendance-location-summary-item">
                      <span>Employee</span>
                      <strong>
                        {record?.employeeName || "-"} (
                        {record?.employeeId || "-"})
                      </strong>
                    </div>
                    <div className="attendance-location-summary-item">
                      <span>Date</span>
                      <strong>{formatMismatchDate(record?.date)}</strong>
                    </div>
                  </div>

                  <div className="attendance-mismatch-confirm-actions">
                    <button
                      type="button"
                      className="attendance-mismatch-cancel-btn"
                      onClick={() => setMismatchConfirmAction(null)}
                      disabled={isProcessing}
                    >
                      Cancel
                    </button>

                    <button
                      type="button"
                      className={config.buttonClass}
                      onClick={handleMismatchActionConfirm}
                      disabled={isProcessing}
                    >
                      {isProcessing
                        ? config.loadingLabel
                        : config.confirmLabel}
                    </button>
                  </div>
                </div>
              </div>
            </div>
          );
        })()}
    </>
  );
}

export default AttendanceMismatchSection;
