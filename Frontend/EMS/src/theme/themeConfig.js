
import {
  getStoredJwtPayload,
  getStoredJwtRole,
} from "../utils/authStorage";

export const FALLBACK_THEME_MODE = "light";
const USER_THEME_STORAGE_PREFIX = "ems-user-theme:";
const THEME_TRANSITION_DURATION_MS = 400;
let themeTransitionTimeout;

const LEGACY_THEME_ALIASES = {
  true: "dark-executive",
  false: "light",
  dark: "dark-executive",
};

export const THEME_OPTIONS = [
  {
    value: "light",
    label: "Light Mode",
    description: "Clean light mode with balanced aqua surfaces",
    icon: "sun",
    swatch: "linear-gradient(135deg, #0f766e 0%, #14b8a6 100%)",
    dataTheme: "professional-aqua",
    colorScheme: "light",
  },
  {
    value: "dark-executive",
    label: "Dark Mode",
    description: "Premium navy dark mode without black flash",
    icon: "moon",
    swatch: "linear-gradient(135deg, #3b82f6 0%, #22d3ee 100%)",
    dataTheme: "dark-executive",
    colorScheme: "dark",
  },
];

const THEME_BY_VALUE = THEME_OPTIONS.reduce((accumulator, option) => {
  accumulator[option.value] = option;
  return accumulator;
}, {});

export const normalizeThemeMode = (mode) => {
  const normalizedMode = LEGACY_THEME_ALIASES[mode] || mode;

  return Object.prototype.hasOwnProperty.call(
    THEME_BY_VALUE,
    normalizedMode
  )
    ? normalizedMode
    : FALLBACK_THEME_MODE;
};

export const getThemeDetails = (themeMode = FALLBACK_THEME_MODE) =>
  THEME_BY_VALUE[normalizeThemeMode(themeMode)] || THEME_BY_VALUE.light;

export const getStoredThemeIdentity = () => {
  const payload = getStoredJwtPayload();
  const role = String(getStoredJwtRole() || "").trim().toLowerCase();
  const id =
    payload?.EmployeeId ??
    payload?.employeeId ??
    payload?.AdminId ??
    payload?.adminId ??
    payload?.SuperAdminId ??
    payload?.superAdminId ??
    payload?.OnboardingId ??
    payload?.onboardingId;
  const resolvedId = String(id ?? "").trim();

  return role && resolvedId
    ? `${role}:${resolvedId}`
    : "";
};

const getUserThemeStorageKey = (identity) => {
  const resolvedIdentity = String(identity ?? "").trim();

  return resolvedIdentity
    ? `${USER_THEME_STORAGE_PREFIX}${encodeURIComponent(resolvedIdentity)}`
    : "";
};

export const getStoredThemeMode = (identity) => {
  const storageKey = getUserThemeStorageKey(identity);

  if (typeof window === "undefined" || !storageKey) {
    return FALLBACK_THEME_MODE;
  }

  return normalizeThemeMode(window.localStorage.getItem(storageKey));
};

export const storeThemeMode = (identity, themeMode) => {
  const storageKey = getUserThemeStorageKey(identity);

  if (typeof window !== "undefined" && storageKey) {
    window.localStorage.setItem(
      storageKey,
      normalizeThemeMode(themeMode)
    );
  }
};

export const getUserThemeValue = (themeMode) =>
  getThemeDetails(themeMode).colorScheme;

export const applyTheme = (
  themeMode = FALLBACK_THEME_MODE,
  { animate = true } = {}
) => {
  if (typeof document === "undefined") {
    return;
  }

  const resolvedMode = normalizeThemeMode(themeMode);
  const themeDetails = getThemeDetails(resolvedMode);
  const root = document.documentElement;
  const currentTheme = root.getAttribute("data-theme");

  if (
    animate &&
    currentTheme &&
    currentTheme !== themeDetails.dataTheme &&
    !window.matchMedia?.("(prefers-reduced-motion: reduce)")?.matches
  ) {
    root.classList.add("theme-transitioning");
    window.clearTimeout(themeTransitionTimeout);
    themeTransitionTimeout = window.setTimeout(() => {
      root.classList.remove("theme-transitioning");
    }, THEME_TRANSITION_DURATION_MS);
  }

  root.setAttribute("data-theme", themeDetails.dataTheme);

  root.setAttribute("data-theme-mode", themeDetails.colorScheme);

  root.style.colorScheme = themeDetails.colorScheme;
};
