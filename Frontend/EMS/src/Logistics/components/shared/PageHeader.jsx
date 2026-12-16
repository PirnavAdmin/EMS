import React from "react";
import { Link } from "react-router-dom";
import { FaTruck } from "react-icons/fa";

/**
 * Standard Logistics PageHeader with breadcrumbs, module kicker, status badge, and permission-gated actions.
 */
function PageHeader({
  kicker,
  title,
  subtitle,
  icon = FaTruck,
  breadcrumbs = [],
  badge = null,
  actions = null,
  banner = null,
  showHeader = true,
}) {
  if (!showHeader) return null;
  const IconComponent = icon;
  return (
    <header className="log-page-header-wrap">
      <div className="log-page-header">
        <div className="log-page-header-left">
          <div className="log-page-header-icon" aria-hidden="true">
            <IconComponent />
          </div>
          <div>
            {breadcrumbs.length > 0 && (
              <nav className="log-breadcrumbs" aria-label="Breadcrumb">
                {breadcrumbs.map((crumb, index) => (
                  <React.Fragment key={`${crumb.label}-${index}`}>
                    {index > 0 && <span aria-hidden="true">/</span>}
                    {crumb.to ? (
                      <Link to={crumb.to}>{crumb.label}</Link>
                    ) : (
                      <span>{crumb.label}</span>
                    )}
                  </React.Fragment>
                ))}
              </nav>
            )}

            {kicker && <div className="log-page-kicker">{kicker}</div>}

            <div className="log-page-title-row">
              <h1 className="log-page-title">{title}</h1>
              {badge}
            </div>

            {subtitle && <p className="log-page-subtitle">{subtitle}</p>}
          </div>
        </div>

        {actions && <div className="log-page-actions">{actions}</div>}
      </div>

      {banner}
    </header>
  );
}

export default PageHeader;
