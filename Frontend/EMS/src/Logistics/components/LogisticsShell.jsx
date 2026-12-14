import React from "react";
import { FaTruck } from "react-icons/fa";
import "./logistics.css";

const LogisticsShell = ({
  moduleId,
  showKicker = true,
  title,
  subtitle,
  icon = FaTruck,
  actions = null,
  banner = null,
  children,
}) => {
  const Icon = icon;
  return (
    <div className="logistics-page">
      <div className="logistics-shell-header">
        <div className="logistics-shell-title-wrap">
          <div className="logistics-shell-icon">
            <Icon />
          </div>
          <div>
            {showKicker && <div className="logistics-shell-kicker">
              Logistics Suite {moduleId ? `· Module #${moduleId}` : ""}
            </div>}
            <h1 className="logistics-shell-title">{title}</h1>
            {subtitle && <p className="logistics-shell-subtitle">{subtitle}</p>}
          </div>
        </div>
        {actions && <div className="logistics-shell-actions">{actions}</div>}
      </div>

      {banner}
      {children}
    </div>
  );
};

export default LogisticsShell;
