
import { clearAuthData, getStoredToken } from "./authStorage";

export const SESSION_TIMEOUT_MS = 24 * 60 * 60 * 1000;

let sessionTimerId = null;
let activeExpiryTime = null;
let autoLogoutInProgress = false;

// Read expiry from JWT.
const getTokenExpiryTime = () => {
  if (typeof window === "undefined") {
    return null;
  }

  const token = getStoredToken();

  if (!token) {
    return null;
  }

  try {
    const parts = token.split(".");

    if (parts.length !== 3) {
      return null;
    }

    const payload = parts[1]
      .replace(/-/g, "+")
      .replace(/_/g, "/");

    const decodedPayload = atob(
      payload.padEnd(
        payload.length + (4 - payload.length % 4) % 4,
        "="
      )
    );

    const claims = JSON.parse(decodedPayload);

    if (!claims.exp || !Number.isFinite(Number(claims.exp))) {
      return null;
    }

    return Number(claims.exp) * 1000;
  } catch (error) {
    console.error("Unable to read JWT expiry:", error);
    return null;
  }
};

export const clearSessionTimer = () => {
  if (
    sessionTimerId !== null &&
    typeof window !== "undefined"
  ) {
    window.clearTimeout(sessionTimerId);
  }

  sessionTimerId = null;
  activeExpiryTime = null;
};

export const isSessionExpired = () => {
  if (typeof window === "undefined") {
    return false;
  }

  const token = getStoredToken();

  if (!token) {
    return false;
  }

  const expiryTime = getTokenExpiryTime();

  if (!expiryTime) {
    return false;
  }

  return Date.now() >= expiryTime;
};

export const handleAutoLogout = ({
  redirect = true,
  reason = ""
} = {}) => {
  if (autoLogoutInProgress) {
    return;
  }

  autoLogoutInProgress = true;

  clearSessionTimer();
  clearAuthData();

  console.info("Session ended:", reason);

  if (typeof window !== "undefined") {
    if (redirect && window.location.pathname !== "/login") {
      window.location.replace("/login");
    }

    window.setTimeout(() => {
      autoLogoutInProgress = false;
    }, 1000);
  } else {
    autoLogoutInProgress = false;
  }
};

export const startSessionTimer = () => {
  if (typeof window === "undefined") {
    return;
  }

  const token = getStoredToken();

  if (!token) {
    clearSessionTimer();
    return;
  }

  const expiryTime = getTokenExpiryTime();

  if (!expiryTime) {
    clearSessionTimer();
    return;
  }

  if (Date.now() >= expiryTime) {
    handleAutoLogout({
      reason: "24-hour JWT session expired"
    });
    return;
  }

  if (
    sessionTimerId !== null &&
    activeExpiryTime === expiryTime
  ) {
    return;
  }

  clearSessionTimer();

  activeExpiryTime = expiryTime;

  const remainingTime = expiryTime - Date.now();

  sessionTimerId = window.setTimeout(() => {
    handleAutoLogout({
      reason: "24-hour JWT session expired"
    });
  }, remainingTime);
};

// Check expiry when the user returns to the browser.
if (typeof window !== "undefined") {
  window.addEventListener("focus", () => {
    if (isSessionExpired()) {
      handleAutoLogout({
        reason: "Session expired while browser was inactive"
      });
    } else {
      startSessionTimer();
    }
  });

  document.addEventListener("visibilitychange", () => {
    if (document.visibilityState === "visible") {
      if (isSessionExpired()) {
        handleAutoLogout({
          reason: "Session expired"
        });
      } else {
        startSessionTimer();
      }
    }
  });
}
