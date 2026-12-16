import React, { useMemo, useState } from "react";
import { FaSearch, FaSort, FaSortDown, FaSortUp } from "react-icons/fa";
import EmptyState from "./EmptyState";

/**
 * Accessible, responsive DataTable with search, chip/select filters, sorting,
 * pagination, loading skeleton, error retry, and empty state.
 */
function DataTable({
  columns = [],
  rows = [],
  rowKey = "id",
  loading = false,
  error = null,
  onRetry,
  emptyState = {},
  searchValue,
  onSearchChange,
  searchPlaceholder = "Search...",
  filters = [],
  toolbarActions = null,
  sortState: controlledSort,
  onSortChange,
  pageSizeOptions = [10, 25, 50],
  defaultPageSize = 10,
  pagination: controlledPagination,
  selectedRowKey = null,
  onRowClick,
  ariaLabel = "Logistics records table",
  tableClassName = "",
  tableColumnWidths = null,
}) {
  const [internalSort, setInternalSort] = useState({ key: "", direction: "asc" });
  const [internalPage, setInternalPage] = useState(1);
  const [internalPageSize, setInternalPageSize] = useState(defaultPageSize);

  const activeSort = controlledSort || internalSort;

  const resolveKey = (row, index) => {
    if (typeof rowKey === "function") return rowKey(row, index);
    return row?.[rowKey] ?? index;
  };

  const sortedRows = useMemo(() => {
    if (!activeSort?.key || controlledSort) return rows;
    const col = columns.find((c) => c.key === activeSort.key);
    if (!col) return rows;
    const dir = activeSort.direction === "desc" ? -1 : 1;

    return [...rows].sort((a, b) => {
      const av = typeof col.accessor === "function" ? col.accessor(a) : a?.[col.key];
      const bv = typeof col.accessor === "function" ? col.accessor(b) : b?.[col.key];
      if (av == null && bv == null) return 0;
      if (av == null) return 1;
      if (bv == null) return -1;
      if (typeof av === "number" && typeof bv === "number") return (av - bv) * dir;
      return String(av).localeCompare(String(bv), undefined, { numeric: true }) * dir;
    });
  }, [activeSort, columns, controlledSort, rows]);

  const pageSize = controlledPagination?.pageSize ?? internalPageSize;
  const totalItems = controlledPagination?.totalItems ?? sortedRows.length;
  const totalPages = Math.max(1, Math.ceil(totalItems / pageSize));
  const rawPage = controlledPagination?.page ?? internalPage;
  const safePage = Math.min(Math.max(1, rawPage), totalPages);

  const visibleRows = useMemo(() => {
    if (controlledPagination && controlledPagination.totalItems > rows.length) {
      return sortedRows;
    }
    const start = (safePage - 1) * pageSize;
    return sortedRows.slice(start, start + pageSize);
  }, [controlledPagination, pageSize, rows.length, safePage, sortedRows]);

  const handleSort = (col) => {
    if (!col.sortable) return;
    const nextDirection =
      activeSort.key === col.key && activeSort.direction === "asc" ? "desc" : "asc";
    const nextSort = { key: col.key, direction: nextDirection };
    if (typeof onSortChange === "function") {
      onSortChange(nextSort);
    } else {
      setInternalSort(nextSort);
    }
  };

  const handlePageChange = (nextPage) => {
    if (nextPage < 1 || nextPage > totalPages) return;
    if (typeof controlledPagination?.onPageChange === "function") {
      controlledPagination.onPageChange(nextPage);
    } else {
      setInternalPage(nextPage);
    }
  };

  const handlePageSizeChange = (nextSize) => {
    if (typeof controlledPagination?.onPageSizeChange === "function") {
      controlledPagination.onPageSizeChange(nextSize);
    } else {
      setInternalPageSize(nextSize);
      setInternalPage(1);
    }
  };

  const hasToolbar =
    typeof onSearchChange === "function" || filters.length > 0 || Boolean(toolbarActions);

  const startRecord = totalItems === 0 ? 0 : (safePage - 1) * pageSize + 1;
  const endRecord = totalItems === 0 ? 0 : Math.min(safePage * pageSize, totalItems);
  const tableWrapClassName = `log-table-wrap${tableClassName ? ` ${tableClassName}-wrap` : ""}`;
  const resolvedTableClassName = `log-table${tableClassName ? ` ${tableClassName}` : ""}`;

  return (
    <div className="log-card">
      {hasToolbar && (
        <div className="log-table-toolbar">
          <div className="log-table-toolbar-group">
            {filters.map((filter) =>
              filter.type === "select" ? (
                <label key={filter.key} className="log-field" style={{ flexDirection: "row", alignItems: "center", gap: "6px" }}>
                  <span className="log-field-label">{filter.label}</span>
                  <select
                    className="log-select"
                    style={{ width: "auto", minWidth: "130px" }}
                    value={filter.value}
                    onChange={(e) => {
                      filter.onChange(e.target.value);
                      setInternalPage(1);
                    }}
                  >
                    {filter.options.map((opt) => (
                      <option key={opt.value} value={opt.value}>
                        {opt.label}
                      </option>
                    ))}
                  </select>
                </label>
              ) : (
                <div key={filter.key} className="log-chip-group" role="group" aria-label={filter.label}>
                  {filter.options.map((opt) => {
                    const active = String(filter.value) === String(opt.value);
                    return (
                      <button
                        key={opt.value}
                        type="button"
                        className={`log-chip ${active ? "is-active" : ""}`.trim()}
                        aria-pressed={active}
                        onClick={() => {
                          filter.onChange(opt.value);
                          setInternalPage(1);
                        }}
                      >
                        {opt.label}
                      </button>
                    );
                  })}
                </div>
              )
            )}
          </div>

          <div className="log-table-toolbar-group">
            {typeof onSearchChange === "function" && (
              <div className="log-search-box">
                <FaSearch className="log-search-icon" aria-hidden="true" />
                <input
                  type="search"
                  className="log-input log-search-input"
                  value={searchValue ?? ""}
                  onChange={(e) => {
                    onSearchChange(e.target.value);
                    setInternalPage(1);
                  }}
                  placeholder={searchPlaceholder}
                  aria-label={searchPlaceholder}
                />
              </div>
            )}
            {toolbarActions}
          </div>
        </div>
      )}

      {loading ? (
        <div className={tableWrapClassName} aria-busy="true" aria-label="Loading table data">
          <div style={{ padding: "14px", display: "flex", flexDirection: "column", gap: "10px" }}>
            {Array.from({ length: 6 }, (_, idx) => (
              <div key={idx} className="log-skeleton" style={{ height: "40px", width: "100%" }} />
            ))}
          </div>
        </div>
      ) : error ? (
        <div className={tableWrapClassName}>
          <EmptyState
            variant="error"
            title="Could not load records"
            message={error}
            actionLabel={onRetry ? "Retry" : undefined}
            onAction={onRetry}
          />
        </div>
      ) : visibleRows.length === 0 ? (
        <div className={tableWrapClassName}>
          <EmptyState {...emptyState} />
        </div>
      ) : (
        <>
          <div className={tableWrapClassName}>
            <table className={resolvedTableClassName} aria-label={ariaLabel}>
              {tableColumnWidths?.length > 0 && (
                <colgroup>
                  {tableColumnWidths.map((width, index) => (
                    <col key={`column-${index}`} style={{ width }} />
                  ))}
                </colgroup>
              )}
              <thead>
                <tr>
                  {columns.map((col) => {
                    const isSorted = activeSort?.key === col.key;
                    const ariaSort = col.sortable
                      ? isSorted
                        ? activeSort.direction === "asc"
                          ? "ascending"
                          : "descending"
                        : "none"
                      : undefined;
                    return (
                      <th
                        key={col.key}
                        scope="col"
                        aria-sort={ariaSort}
                        style={{ textAlign: col.align || "left", width: col.width }}
                      >
                        {col.sortable ? (
                          <button
                            type="button"
                            className="log-sort-btn"
                            onClick={() => handleSort(col)}
                          >
                            <span>{col.label}</span>
                            {isSorted ? (
                              activeSort.direction === "asc" ? (
                                <FaSortUp aria-hidden="true" />
                              ) : (
                                <FaSortDown aria-hidden="true" />
                              )
                            ) : (
                              <FaSort aria-hidden="true" />
                            )}
                          </button>
                        ) : (
                          col.label
                        )}
                      </th>
                    );
                  })}
                </tr>
              </thead>
              <tbody>
                {visibleRows.map((row, index) => {
                  const key = resolveKey(row, index);
                  const selected = selectedRowKey != null && selectedRowKey === key;
                  const clickable = typeof onRowClick === "function";
                  return (
                    <tr
                      key={key}
                      className={`${clickable ? "is-clickable" : ""} ${selected ? "is-selected" : ""}`.trim()}
                      tabIndex={clickable ? 0 : undefined}
                      onClick={clickable ? () => onRowClick(row) : undefined}
                      onKeyDown={
                        clickable
                          ? (e) => {
                              if (e.key === "Enter" || e.key === " ") {
                                e.preventDefault();
                                onRowClick(row);
                              }
                            }
                          : undefined
                      }
                    >
                      {columns.map((col) => (
                        <td
                          key={col.key}
                          data-label={col.label}
                          style={{ textAlign: col.align || "left" }}
                        >
                          {typeof col.render === "function" ? col.render(row) : row?.[col.key] ?? "—"}
                        </td>
                      ))}
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>

          <div className="log-table-footer">
            <div>
              Showing <strong>{startRecord}</strong>–<strong>{endRecord}</strong> of{" "}
              <strong>{totalItems}</strong>
            </div>

            <div className="log-pagination-controls">
              {pageSizeOptions.length > 0 && (
                <label style={{ display: "inline-flex", alignItems: "center", gap: "6px" }}>
                  <span>Rows</span>
                  <select
                    className="log-select"
                    style={{ width: "auto", padding: "4px 8px", fontSize: "12px" }}
                    value={pageSize}
                    onChange={(e) => handlePageSizeChange(Number(e.target.value))}
                    aria-label="Rows per page"
                  >
                    {pageSizeOptions.map((opt) => (
                      <option key={opt} value={opt}>
                        {opt}
                      </option>
                    ))}
                  </select>
                </label>
              )}

              <button
                type="button"
                className="log-page-btn"
                onClick={() => handlePageChange(safePage - 1)}
                disabled={safePage <= 1}
                aria-label="Previous page"
              >
                Prev
              </button>

              {Array.from({ length: totalPages }, (_, idx) => idx + 1)
                .filter(
                  (pageNum) =>
                    pageNum === 1 ||
                    pageNum === totalPages ||
                    Math.abs(pageNum - safePage) <= 1
                )
                .map((pageNum, idx, arr) => {
                  const prevNum = arr[idx - 1];
                  const showEllipsis = prevNum != null && pageNum - prevNum > 1;
                  return (
                    <React.Fragment key={pageNum}>
                      {showEllipsis && <span aria-hidden="true">…</span>}
                      <button
                        type="button"
                        className={`log-page-btn ${safePage === pageNum ? "is-active" : ""}`.trim()}
                        aria-current={safePage === pageNum ? "page" : undefined}
                        onClick={() => handlePageChange(pageNum)}
                      >
                        {pageNum}
                      </button>
                    </React.Fragment>
                  );
                })}

              <button
                type="button"
                className="log-page-btn"
                onClick={() => handlePageChange(safePage + 1)}
                disabled={safePage >= totalPages}
                aria-label="Next page"
              >
                Next
              </button>
            </div>
          </div>
        </>
      )}
    </div>
  );
}

export default DataTable;
