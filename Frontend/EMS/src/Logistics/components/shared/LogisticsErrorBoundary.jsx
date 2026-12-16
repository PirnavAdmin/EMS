import React from "react";
import { Link } from "react-router-dom";
import { FaExclamationTriangle, FaRedo } from "react-icons/fa";
import "../../styles/logistics-tokens.css";
import "../../styles/logistics-shared.css";

/**
 * React ErrorBoundary isolating Logistics screens from propagating unhandled UI or API errors
 * to the top-level shell or dev overlay.
 */
class LogisticsErrorBoundary extends React.Component {
  constructor(props) {
    super(props);
    this.state = { hasError: false, errorMessage: "" };
    this.handleRetry = this.handleRetry.bind(this);
  }

  static getDerivedStateFromError(error) {
    return {
      hasError: true,
      errorMessage: error?.message || "Unexpected rendering error in this module.",
    };
  }

  componentDidCatch(error, info) {
    if (typeof this.props.onError === "function") {
      this.props.onError(error, info);
    }
  }

  handleRetry() {
    this.setState({ hasError: false, errorMessage: "" });
    if (typeof this.props.onRetry === "function") {
      this.props.onRetry();
    }
  }

  render() {
    if (this.state.hasError) {
      const { moduleName = "Logistics screen", fallback = null } = this.props;
      if (fallback) {
        return typeof fallback === "function"
          ? fallback({ errorMessage: this.state.errorMessage, retry: this.handleRetry })
          : fallback;
      }

      return (
        <div className="logistics-scope log-app-shell">
          <div className="log-app-shell-main">
            <section className="log-card log-empty" role="alert">
              <div className="log-empty-icon" aria-hidden="true">
                <FaExclamationTriangle />
              </div>
              <h2 className="log-empty-title">Unable to render {moduleName}</h2>
              <p className="log-empty-msg">
                {this.state.errorMessage || "An unexpected client error occurred."}
              </p>
              <div style={{ display: "flex", gap: "10px", flexWrap: "wrap", justifyContent: "center" }}>
                <button
                  type="button"
                  className="log-btn log-btn-primary"
                  onClick={this.handleRetry}
                >
                  <FaRedo /> Retry Screen
                </button>
                <Link to="/logistics/dashboard" className="log-btn">
                  Back to Logistics Dashboard
                </Link>
              </div>
            </section>
          </div>
        </div>
      );
    }

    return this.props.children;
  }
}

export default LogisticsErrorBoundary;

