import React from "react";
import { AlertTriangle, UserCheck, UserX, Users } from "lucide-react";

const CARDS = [
  {
    key: "totalEmployees",
    label: "Total Employees",
    iconClass: "total",
    Icon: Users,
  },
  {
    key: "registeredFaces",
    label: "Registered Faces",
    iconClass: "registered",
    Icon: UserCheck,
  },
  {
    key: "notRegisteredFaces",
    label: "Not Registered",
    iconClass: "not-registered",
    Icon: UserX,
  },
  {
    key: "needsReRegistration",
    label: "Needs Re-registration",
    iconClass: "re-register",
    Icon: AlertTriangle,
  },
];

function FaceIdentitySummary({ summary = null, loading = false }) {
  return (
    <section className="fi-summary-grid" aria-label="Face identity summary metrics">
      {CARDS.map((card) => {
        const CardIcon = card.Icon;
        const value = summary?.[card.key] ?? 0;

        return (
          <article key={card.key} className="fi-summary-card">
            <div className="fi-summary-meta">
              <span className="fi-summary-label">{card.label}</span>
              <strong className="fi-summary-value">
                {loading && !summary ? "—" : Number(value).toLocaleString()}
              </strong>
            </div>
            <span className={`fi-summary-icon ${card.iconClass}`} aria-hidden="true">
              <CardIcon size={20} />
            </span>
          </article>
        );
      })}
    </section>
  );
}

export default FaceIdentitySummary;
