import React from "react";
import "./logistics.css";

const LogisticsTabs = ({ tabs = [], activeTab, onChange }) => {
  return (
    <div className="logistics-tabs" role="tablist">
      {tabs.map((tab) => {
        const Icon = tab.icon;
        const active = tab.key === activeTab;
        return (
          <button
            key={tab.key}
            type="button"
            role="tab"
            aria-selected={active}
            className={`logistics-tab-btn ${active ? "is-active" : ""}`}
            onClick={() => onChange(tab.key)}
          >
            {Icon && <Icon />}
            <span>{tab.label}</span>
            {typeof tab.count === "number" && (
              <span className="logistics-tab-badge">{tab.count}</span>
            )}
          </button>
        );
      })}
    </div>
  );
};

export default LogisticsTabs;
