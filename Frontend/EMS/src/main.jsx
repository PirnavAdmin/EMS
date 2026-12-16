import React from "react";
import ReactDOM from "react-dom/client";
import { BrowserRouter } from "react-router-dom";
import "react-datepicker/dist/react-datepicker.css";
import "./index.css";
import "./theme/theme.css";
import App from "./App.jsx";
import AppErrorBoundary from "./components/AppErrorBoundary.jsx";
import { AdminPermissionProvider } from "./context/AdminPermissionContext";
import { EmployeePermissionProvider } from "./context/EmployeePermissionContext";
import { TenantFeatureProvider } from "./context/TenantFeatureContext";
import { ThemeProvider } from "./theme/ThemeContext.jsx";
import { applyTheme, getStoredThemeMode } from "./theme/themeConfig";

applyTheme(getStoredThemeMode());

ReactDOM.createRoot(document.getElementById("root")).render(
  <BrowserRouter>
    <ThemeProvider>
      <TenantFeatureProvider>
        <AdminPermissionProvider>
          <EmployeePermissionProvider>
            <AppErrorBoundary>
              <App />
            </AppErrorBoundary>
          </EmployeePermissionProvider>
        </AdminPermissionProvider>
      </TenantFeatureProvider>
    </ThemeProvider>
  </BrowserRouter>
);
