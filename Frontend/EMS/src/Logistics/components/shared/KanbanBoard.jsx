import React, { useState } from "react";
import StatusPill from "./StatusPill";

/**
 * Reusable accessible Kanban board with optional drag-and-drop and card renderer.
 */
function KanbanBoard({
  columns = [],
  items = [],
  getColumnKey = (item) => item.status,
  getItemKey = (item) => item.id,
  onMoveItem,
  renderCard,
  emptyColumnText = "No items",
}) {
  const [draggingKey, setDraggingKey] = useState(null);
  const [dropTargetCol, setDropTargetCol] = useState(null);

  return (
    <div className="log-kanban-grid" role="region" aria-label="Kanban workflow board">
      {columns.map((col) => {
        const colItems = items.filter((item) => getColumnKey(item) === col.key);
        const isDrop = dropTargetCol === col.key;

        return (
          <section
            key={col.key}
            className={`log-kanban-col ${isDrop ? "is-drop-target" : ""}`.trim()}
            aria-label={col.label}
            onDragOver={(e) => {
              if (!onMoveItem) return;
              e.preventDefault();
              setDropTargetCol(col.key);
            }}
            onDragLeave={() => setDropTargetCol((prev) => (prev === col.key ? null : prev))}
            onDrop={(e) => {
              if (!onMoveItem) return;
              e.preventDefault();
              setDropTargetCol(null);
              const rawKey = e.dataTransfer.getData("text/plain") || draggingKey;
              if (rawKey) {
                onMoveItem(rawKey, col.key);
              }
              setDraggingKey(null);
            }}
          >
            <header className="log-kanban-col-header">
              <h2 className="log-kanban-col-title">{col.label}</h2>
              <StatusPill
                status={col.status || "INFO"}
                tone={col.tone}
                label={String(colItems.length)}
                size="sm"
                dot={false}
              />
            </header>

            <div className="log-kanban-col-body">
              {colItems.length === 0 ? (
                <div className="log-muted" style={{ fontSize: "12.5px", padding: "12px 4px" }}>
                  {emptyColumnText}
                </div>
              ) : (
                colItems.map((item) => {
                  const key = String(getItemKey(item));
                  return (
                    <article
                      key={key}
                      className="log-kanban-card"
                      draggable={Boolean(onMoveItem)}
                      onDragStart={(e) => {
                        setDraggingKey(key);
                        e.dataTransfer.setData("text/plain", key);
                      }}
                      onDragEnd={() => {
                        setDraggingKey(null);
                        setDropTargetCol(null);
                      }}
                    >
                      {renderCard ? renderCard(item, col) : <strong>{key}</strong>}
                    </article>
                  );
                })
              )}
            </div>
          </section>
        );
      })}
    </div>
  );
}

export default KanbanBoard;

